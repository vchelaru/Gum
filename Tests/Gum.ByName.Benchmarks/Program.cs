using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Gum.ByName.Benchmarks;

// Modes (run.ps1 drives them):
//   bench [batches] [builds] [warmup]      build BallGum in this process, print one BenchResult JSON line
//   desktop <dirA> <dirB> [pairs]          run the bench exe in two publish folders, alternating A,B
//   web <wwwrootA> <wwwrootB> [pairs] [query]  serve both WASM publishes, load each in headless Chrome, alternating
string mode = args.Length > 0 ? args[0] : "bench";
switch (mode)
{
    case "bench":
        ByNameBench.Setup();
        Console.WriteLine(ByNameBench.ToJson(ByNameBench.Run(
            batches: ArgInt(1, 8), buildsPerBatch: ArgInt(2, 2000), warmupBatches: ArgInt(3, 4))));
        return 0;
    case "desktop":
        return Report(await Alternate(args[1], args[2], ArgInt(3, 6), RunDesktop));
    case "web":
        return await RunWebAsync(args[1], args[2], ArgInt(3, 4), args.Length > 4 ? args[4] : "");
    default:
        Console.Error.WriteLine($"Unknown mode {mode}");
        return 1;
}

int ArgInt(int index, int fallback) =>
    args.Length > index ? int.Parse(args[index], CultureInfo.InvariantCulture) : fallback;

static async Task<List<(string Label, BenchResult Result)>> Alternate(
    string a, string b, int pairs, Func<string, Task<BenchResult>> run)
{
    var results = new List<(string, BenchResult)>();
    for (int pair = 0; pair < pairs; pair++)
    {
        // Swap the order every other pair so neither side always runs first.
        foreach (string target in pair % 2 == 0 ? new[] { a, b } : new[] { b, a })
        {
            BenchResult result = await run(target);
            Console.Error.WriteLine($"pair {pair} {result.GumConfiguration}: " +
                string.Join(", ", result.Rows.Select(row => $"{row.Name} {Median(row.BatchMsPerBuild):F4}")) + " ms/build");
            results.Add((target == a ? "A" : "B", result));
        }
    }
    return results;
}

static async Task<BenchResult> RunDesktop(string folder)
{
    string exe = Path.Combine(folder, OperatingSystem.IsWindows() ? "Gum.ByName.Benchmarks.exe" : "Gum.ByName.Benchmarks");
    var start = new ProcessStartInfo(exe, "bench") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
    using Process process = Process.Start(start)!;
    string output = await process.StandardOutput.ReadToEndAsync();
    await process.WaitForExitAsync();
    if (process.ExitCode != 0) throw new InvalidOperationException($"{exe} exited {process.ExitCode}");
    return JsonSerializer.Deserialize<BenchResult>(output.Trim().Split('\n').Last())!;
}

static async Task<int> RunWebAsync(string wwwrootA, string wwwrootB, int pairs, string query)
{
    string chrome = Environment.GetEnvironmentVariable("GUM_CHROME")
        ?? (OperatingSystem.IsWindows() ? @"C:\Program Files\Google\Chrome\Application\chrome.exe" : "google-chrome");
    string profile = Path.Combine(Path.GetTempPath(), "gum-byname-bench-chrome-" + Environment.ProcessId);
    using var server = new StaticServer();
    string? posted = null;
    var resultReady = new SemaphoreSlim(0);
    server.OnResult = body => { posted = body; resultReady.Release(); };

    async Task<BenchResult> RunPage(string wwwroot)
    {
        server.Root = wwwroot;
        posted = null;
        // A private profile keeps this headless Chrome separate from any Chrome the user has open.
        var start = new ProcessStartInfo(chrome)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (string arg in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check",
                     "--disable-background-timer-throttling", "--disable-renderer-backgrounding",
                     "--user-data-dir=" + profile, server.Url + query })
        {
            start.ArgumentList.Add(arg);
        }
        using Process browser = Process.Start(start)!;
        try
        {
            if (!await resultReady.WaitAsync(TimeSpan.FromSeconds(120)))
            {
                throw new TimeoutException("No result from the page in 120 s");
            }
        }
        finally
        {
            browser.Kill(entireProcessTree: true);
            await browser.WaitForExitAsync();
        }
        if (posted!.StartsWith("ERROR", StringComparison.Ordinal)) throw new InvalidOperationException(posted);
        return JsonSerializer.Deserialize<BenchResult>(posted)!;
    }

    int exit = Report(await Alternate(wwwrootA, wwwrootB, pairs, RunPage));
    try { Directory.Delete(profile, recursive: true); } catch (IOException) { }
    return exit;
}

static double Median(IEnumerable<double> values) => Percentile(values, 0.5);

static double Percentile(IEnumerable<double> values, double p)
{
    double[] sorted = values.OrderBy(v => v).ToArray();
    double position = (sorted.Length - 1) * p;
    int low = (int)Math.Floor(position);
    int high = (int)Math.Ceiling(position);
    return sorted[low] + (sorted[high] - sorted[low]) * (position - low);
}

static int Report(List<(string Label, BenchResult Result)> runs)
{
    BenchResult first = runs[0].Result;
    Console.WriteLine($"{runs.Count / 2} runs per side x {first.Rows[0].BatchMsPerBuild.Length} batches x {first.BuildsPerBatch} builds per row");
    foreach (string label in new[] { "A", "B" })
    {
        var side = runs.Where(r => r.Label == label).ToList();
        Console.WriteLine($"{label} ({side[0].Result.GumConfiguration}):");
        for (int row = 0; row < first.Rows.Length; row++)
        {
            double[] all = side.SelectMany(r => r.Result.Rows[row].BatchMsPerBuild).ToArray();
            double bytes = side.Average(r => r.Result.Rows[row].BytesPerBuild);
            Console.WriteLine($"  {first.Rows[row].Name,-10} median {Median(all):F4} ms/build, p25 {Percentile(all, 0.25):F4}, {bytes:F0} bytes/build");
        }
    }

    // Per row and pair: B/A of the run medians. Same sign in every pair and two halves agreeing = a real gap.
    for (int row = 0; row < first.Rows.Length; row++)
    {
        var a = runs.Where(r => r.Label == "A").Select(r => Median(r.Result.Rows[row].BatchMsPerBuild)).ToArray();
        var b = runs.Where(r => r.Label == "B").Select(r => Median(r.Result.Rows[row].BatchMsPerBuild)).ToArray();
        double[] ratios = a.Zip(b, (x, y) => y / x).ToArray();
        string line = $"{first.Rows[row].Name,-10} B/A per pair: " + string.Join(" ", ratios.Select(r => r.ToString("F3", CultureInfo.InvariantCulture)));
        int half = ratios.Length / 2;
        if (half > 0)
        {
            line += $"; median all {Median(ratios):F3}, halves {Median(ratios.Take(half)):F3} / {Median(ratios.Skip(half)):F3}";
        }
        Console.WriteLine(line);
    }
    return 0;
}

/// <summary>Serves one folder over HTTP and accepts the page's POST /result.</summary>
sealed class StaticServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Task _loop;

    public string Root { get; set; } = "";
    public Action<string>? OnResult { get; set; }
    public string Url { get; }

    public StaticServer()
    {
        int port = 5300 + Random.Shared.Next(400);
        Url = $"http://localhost:{port}/";
        _listener.Prefixes.Add(Url);
        _listener.Start();
        _loop = Task.Run(LoopAsync);
    }

    private async Task LoopAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception) { return; }
            _ = Task.Run(() => Handle(context));
        }
    }

    private void Handle(HttpListenerContext context)
    {
        try
        {
            string path = context.Request.Url!.AbsolutePath.TrimStart('/');
            if (context.Request.HttpMethod == "POST" && path == "result")
            {
                using var reader = new StreamReader(context.Request.InputStream);
                string body = reader.ReadToEnd();
                context.Response.StatusCode = 204;
                context.Response.Close();
                OnResult?.Invoke(body);
                return;
            }
            string file = Path.Combine(Root, path.Length == 0 ? "index.html" : Uri.UnescapeDataString(path));
            if (!File.Exists(file))
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }
            context.Response.ContentType = Path.GetExtension(file) switch
            {
                ".html" => "text/html",
                ".js" or ".mjs" => "text/javascript",
                ".json" => "application/json",
                ".wasm" => "application/wasm",
                ".css" => "text/css",
                _ => "application/octet-stream",
            };
            byte[] bytes = File.ReadAllBytes(file);
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes);
            context.Response.Close();
        }
        catch (Exception)
        {
            try { context.Response.Abort(); } catch (Exception) { }
        }
    }

    public void Dispose()
    {
        _listener.Stop();
        _listener.Close();
    }
}
