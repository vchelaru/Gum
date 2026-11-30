using System.Globalization;
using Gum.ByName.Benchmarks;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;

WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
WebAssemblyHost host = builder.Build();
IJSRuntime js = host.Services.GetRequiredService<IJSRuntime>();

// Starts on load. ?batches=8&builds=200&warmup=4 overrides the defaults. The page posts the result to /result
// (the runner's server) and shows it.
try
{
    string query = await js.InvokeAsync<string>("gumBench.query");
    var options = query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
        .Select(pair => pair.Split('=', 2))
        .ToDictionary(parts => parts[0], parts => parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 0);
    int Option(string name, int fallback) => options.TryGetValue(name, out int value) ? value : fallback;

    ByNameBench.Row = Option("row", 0);
    ByNameBench.Setup();
    BenchResult result = ByNameBench.Run(Option("batches", 8), Option("builds", 200), Option("warmup", 4));
    await js.InvokeVoidAsync("gumBench.done", ByNameBench.ToJson(result));
}
catch (Exception exception)
{
    await js.InvokeVoidAsync("gumBench.done", "ERROR " + exception);
}

await host.RunAsync();
