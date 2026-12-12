using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gum.Wireframe;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Automation;

/// <summary>
/// One line of an NDJSON Gum script: a JSON object whose <see cref="Cmd"/> names one
/// <see cref="GumDriver"/> call. Unknown fields are errors, so a typo cannot be silently ignored.
/// </summary>
/// <remarks>
/// Commands (positions are screen pixels; <c>target</c> is an element name, searched topmost root first).
/// Every command that takes <c>target</c> also takes <c>"text":"New Game"</c> instead: the Text element
/// showing exactly that text, ignoring case. Giving both fails the line, as do several matching Texts.
/// <list type="bullet">
/// <item><c>{"cmd":"step","frames":3}</c> runs frames (default 1).</item>
/// <item><c>{"cmd":"move","target":"OkButton"}</c> or <c>{"cmd":"move","x":10,"y":20}</c> moves the cursor.</item>
/// <item><c>{"cmd":"click","target":"OkButton","button":"secondary"}</c> moves, pushes, releases. <c>button</c> is primary (default), secondary or middle; x/y work instead of target.</item>
/// <item><c>{"cmd":"down"}</c> / <c>{"cmd":"up"}</c> hold or release <c>button</c> where the cursor is.</item>
/// <item><c>{"cmd":"drag","target":"ThumbInstance","toX":300,"toY":40}</c> pushes on target, moves, releases.</item>
/// <item><c>{"cmd":"scroll","target":"List","detents":-2}</c> turns the wheel over target; negative scrolls down.</item>
/// <item><c>{"cmd":"type","text":"hello"}</c> types into the focused control.</item>
/// <item><c>{"cmd":"key","key":"Enter"}</c> presses a key (Gum.Forms.Input.Keys name); add <c>"down":true|false</c> to only hold or release it.</item>
/// <item><c>{"cmd":"assert","target":"AgreeBox","property":"IsChecked","equals":true}</c> reads the Forms control's property, else the visual's, and compares.</item>
/// <item><c>{"cmd":"until","target":"MainMenu","visible":true,"within":10}</c> runs frames until the element is visible (false: hidden or gone), or with <c>property</c>/<c>equals</c> instead of <c>visible</c>, until assert would pass. Fails once <c>within</c> seconds of real time pass.</item>
/// <item><c>{"cmd":"screenshot","path":"out.png"}</c> writes the frame (needs a host screenshot writer).</item>
/// <item><c>{"cmd":"quit"}</c> ends the run; the lines after it do not run.</item>
/// </list>
/// Blank lines and lines starting with <c>//</c> are skipped. move, click, drag and scroll fail with
/// "'&lt;target&gt;' is not visible" when the target or an ancestor is hidden; assert still reads it.
/// </remarks>
public sealed class GumScriptCommand
{
    /// <summary>The command name; see the remarks on <see cref="GumScriptCommand"/>.</summary>
    public string Cmd { get; set; } = "";

    /// <summary>Element name for move, click, drag, scroll, assert and until. Use <see cref="Text"/> instead to target by displayed text.</summary>
    public string? Target { get; set; }

    /// <summary>Screen x for move or click when no target is given.</summary>
    public int? X { get; set; }

    /// <summary>Screen y for move or click when no target is given.</summary>
    public int? Y { get; set; }

    /// <summary>Drag end x.</summary>
    public int? ToX { get; set; }

    /// <summary>Drag end y.</summary>
    public int? ToY { get; set; }

    /// <summary>primary (default), secondary or middle.</summary>
    public string? Button { get; set; }

    /// <summary>Frames for step (default 1).</summary>
    public int? Frames { get; set; }

    /// <summary>Wheel detents for scroll; negative scrolls down.</summary>
    public int? Detents { get; set; }

    /// <summary>Text for type; for move, click, drag, scroll, assert and until, the displayed text of the target, in place of <see cref="Target"/>.</summary>
    public string? Text { get; set; }

    /// <summary>Key name for key, from <c>Gum.Forms.Input.Keys</c>.</summary>
    public string? Key { get; set; }

    /// <summary>For key: true holds, false releases; absent presses and releases.</summary>
    public bool? Down { get; set; }

    /// <summary>Property read by assert.</summary>
    public string? Property { get; set; }

    /// <summary>Expected value for assert: a string, number, bool or null.</summary>
    [JsonPropertyName("equals")]
    public JsonElement? Expected { get; set; }

    /// <summary>For until: true waits for the element to be visible, false for it to be hidden or gone.</summary>
    public bool? Visible { get; set; }

    /// <summary>For until: the real-time limit in seconds. Required and positive.</summary>
    public double? Within { get; set; }

    /// <summary>Output file for screenshot.</summary>
    public string? Path { get; set; }
}

/// <summary>The outcome of one script line.</summary>
/// <param name="LineNumber">1-based line number in the script.</param>
/// <param name="Text">The line as written.</param>
/// <param name="Error">Why the line failed, or null when it passed.</param>
public sealed record LineResult(int LineNumber, string Text, string? Error)
{
    /// <summary>Whether the line ran without error.</summary>
    public bool Passed => Error == null;

    /// <summary>The value a passing assert read, otherwise null.</summary>
    public object? Value { get; init; }

    /// <summary>The full path a passing screenshot wrote, otherwise null.</summary>
    public string? ScreenshotPath { get; init; }

    /// <summary>Whether the line was a passing quit, which ends the run.</summary>
    public bool IsQuit { get; init; }
}

/// <summary>The outcome of a script run: every line that ran, stopping at the first failure.</summary>
public sealed class GumScriptResult
{
    internal GumScriptResult(IReadOnlyList<LineResult> lines) => Lines = lines;

    /// <summary>The lines that ran, in order; comments and blank lines are not listed.</summary>
    public IReadOnlyList<LineResult> Lines { get; }

    /// <summary>The failed line, or null when every line passed.</summary>
    public LineResult? FirstFailure => Lines.FirstOrDefault(l => !l.Passed);

    /// <summary>Whether every line passed.</summary>
    public bool Passed => FirstFailure == null;

    /// <summary>One report line per script line: <c>PASS line 3: ...</c> or <c>FAIL line 3: ... -> error</c>.</summary>
    public override string ToString()
    {
        StringBuilder builder = new StringBuilder();
        foreach (LineResult line in Lines)
        {
            builder.Append(line.Passed ? "PASS" : "FAIL").Append(" line ").Append(line.LineNumber)
                .Append(": ").Append(line.Text);
            if (!line.Passed)
            {
                builder.Append(" -> ").Append(line.Error);
            }
            builder.AppendLine();
        }
        return builder.ToString();
    }
}

/// <summary>Plays an NDJSON script (see <see cref="GumScriptCommand"/>) through a <see cref="GumDriver"/>.</summary>
public static class GumScriptRunner
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        // Named explicitly so scripts still parse in an app that turns off reflection-based
        // serialization by default (JsonSerializerIsReflectionEnabledByDefault=false).
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };

    /// <summary>Runs the script file at <paramref name="path"/>.</summary>
    public static GumScriptResult RunFile(GumDriver driver, string path) => Run(driver, File.ReadAllText(path));

    /// <summary>Runs <paramref name="script"/> line by line and stops at the first failing line or a quit.</summary>
    public static GumScriptResult Run(GumDriver driver, string script)
    {
        List<LineResult> results = new();
        string[] lines = script.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            LineResult? result = RunLine(driver, lines[i], i + 1);
            if (result == null)
            {
                continue;
            }
            results.Add(result);
            if (!result.Passed || result.IsQuit)
            {
                break;
            }
        }
        return new GumScriptResult(results);
    }

    /// <summary>
    /// Runs one script line. Returns null for a blank line or a <c>//</c> comment, otherwise the line's
    /// result; invalid JSON, a failed command and an app exception all fail the line instead of throwing.
    /// </summary>
    public static LineResult? RunLine(GumDriver driver, string line, int lineNumber)
    {
        string text = line.Trim();
        if (text.Length == 0 || text.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            GumScriptCommand command = JsonSerializer.Deserialize<GumScriptCommand>(text, Options)
                ?? throw new GumAutomationException("Line is JSON null.");
            return Execute(driver, command) with { LineNumber = lineNumber, Text = text };
        }
        catch (JsonException exception)
        {
            return new LineResult(lineNumber, text, "Invalid JSON: " + exception.Message);
        }
        catch (GumAutomationException exception)
        {
            return new LineResult(lineNumber, text, exception.Message);
        }
        catch (Exception exception)
        {
            // An app exception thrown while a line runs is that line's failure, not a runner crash.
            return new LineResult(lineNumber, text, $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>Runs <paramref name="command"/>; the caller fills in the result's line number and text.</summary>
    private static LineResult Execute(GumDriver driver, GumScriptCommand command)
    {
        LineResult passed = new LineResult(0, "", null);
        switch (command.Cmd.ToLowerInvariant())
        {
            case "step":
                driver.Step(command.Frames ?? 1);
                break;
            case "move":
                if (OptionalTarget(driver, command) is GraphicalUiElement moveTarget) { driver.MoveTo(moveTarget, Label(command)); }
                else { driver.MoveTo(Required(command.X, "x"), Required(command.Y, "y")); }
                break;
            case "click":
                if (OptionalTarget(driver, command) is GraphicalUiElement clickTarget) { driver.Click(clickTarget, ParseButton(command.Button), Label(command)); }
                else { driver.Click(Required(command.X, "x"), Required(command.Y, "y"), ParseButton(command.Button)); }
                break;
            case "down":
            case "up":
                driver.SetButton(ParseButton(command.Button), held: command.Cmd.Equals("down", StringComparison.OrdinalIgnoreCase));
                break;
            case "drag":
                driver.Drag(RequiredTarget(driver, command), Required(command.ToX, "toX"), Required(command.ToY, "toY"), 4, Label(command));
                break;
            case "scroll":
                driver.Scroll(RequiredTarget(driver, command), Required(command.Detents, "detents"), Label(command));
                break;
            case "type":
                driver.Type(Required(command.Text, "text"));
                break;
            case "key":
                GumKeys key = Enum.TryParse(Required(command.Key, "key"), ignoreCase: true, out GumKeys parsed)
                    ? parsed
                    : throw new GumAutomationException($"Unknown key '{command.Key}'.");
                if (command.Down is bool down) { driver.SetKey(key, down); }
                else { driver.PressKey(key); }
                break;
            case "assert":
                return passed with { Value = Assert(driver, command) };
            case "until":
                Until(driver, command);
                break;
            case "screenshot":
                string path = Required(command.Path, "path");
                driver.Screenshot(path);
                return passed with { ScreenshotPath = System.IO.Path.GetFullPath(path) };
            case "quit":
                return passed with { IsQuit = true };
            default:
                throw new GumAutomationException(
                    $"Unknown cmd '{command.Cmd}'. Known: step, move, click, down, up, drag, scroll, type, key, assert, until, screenshot, quit.");
        }
        return passed;
    }

    private static object? Assert(GumDriver driver, GumScriptCommand command)
    {
        GraphicalUiElement element = RequiredTarget(driver, command);
        string target = command.Target ?? $"text '{command.Text}'";
        string property = Required(command.Property, "property");
        JsonElement expected = command.Expected
            ?? throw new GumAutomationException("assert needs 'equals'.");
        object? actual = driver.Read(element, property, Label(command));
        if (!Matches(actual, expected))
        {
            throw new GumAutomationException($"{target}.{property} is {GumDriver.Describe(actual)}, expected {expected.GetRawText()}.");
        }
        return actual;
    }

    private static void Until(GumDriver driver, GumScriptCommand command)
    {
        Func<GraphicalUiElement?> find = TargetLookup(driver, command);
        string label = Label(command);
        double seconds = Required(command.Within, "within");
        if (seconds <= 0)
        {
            throw new GumAutomationException("'within' must be a positive number of seconds.");
        }
        TimeSpan within = TimeSpan.FromSeconds(seconds);

        if (command.Visible is bool visible)
        {
            if (command.Property != null || command.Expected != null)
            {
                throw new GumAutomationException("until takes 'visible' or 'property'/'equals', not both.");
            }
            driver.UntilVisible(find, label, visible, within);
            return;
        }
        if (command.Property == null && command.Expected == null)
        {
            throw new GumAutomationException("until needs 'visible', or 'property' and 'equals'.");
        }
        string property = Required(command.Property, "property");
        JsonElement expected = command.Expected
            ?? throw new GumAutomationException("until needs 'equals' with 'property'.");
        ValidateExpected(expected);
        driver.UntilProperty(find, label, property, actual => Matches(actual, expected), expected.GetRawText(), within);
    }

    private static void ValidateExpected(JsonElement expected)
    {
        if (expected.ValueKind is not (JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False
            or JsonValueKind.Number or JsonValueKind.String))
        {
            throw new GumAutomationException("'equals' must be a string, number, bool or null.");
        }
    }

    private static bool Matches(object? actual, JsonElement expected)
    {
        ValidateExpected(expected);
        return expected.ValueKind switch
        {
            JsonValueKind.Null => actual == null,
            JsonValueKind.True => actual is true,
            JsonValueKind.False => actual is false,
            JsonValueKind.Number => actual is IConvertible && actual is not bool && actual is not string
                && Math.Abs(Convert.ToDouble(actual, CultureInfo.InvariantCulture) - expected.GetDouble()) < 0.0001,
            _ => Convert.ToString(actual, CultureInfo.InvariantCulture) == expected.GetString(),
        };
    }

    // The element named by 'target' or shown by 'text', or null when the line gives neither.
    private static GraphicalUiElement? OptionalTarget(GumDriver driver, GumScriptCommand command)
    {
        if (command.Target != null && command.Text != null)
        {
            throw new GumAutomationException("Give 'target' or 'text', not both.");
        }
        if (command.Target != null)
        {
            return driver.Find(command.Target);
        }
        return command.Text != null ? driver.FindByText(command.Text) : null;
    }

    // Like RequiredTarget, but looks the element up when called, so until can wait for one that does
    // not exist yet. Both-given and neither-given fail at once.
    private static Func<GraphicalUiElement?> TargetLookup(GumDriver driver, GumScriptCommand command)
    {
        if (command.Target != null && command.Text != null)
        {
            throw new GumAutomationException("Give 'target' or 'text', not both.");
        }
        if (command.Target is string name)
        {
            return () => driver.TryFind(name);
        }
        if (command.Text is string text)
        {
            return () => driver.TryFindByText(text);
        }
        throw new GumAutomationException("Missing 'target' or 'text'.");
    }

    // How errors name the line's target: "'OkButton'" or "text 'New Game'".
    private static string Label(GumScriptCommand command) =>
        command.Target != null ? $"'{command.Target}'" : $"text '{command.Text}'";

    private static GraphicalUiElement RequiredTarget(GumDriver driver, GumScriptCommand command) =>
        OptionalTarget(driver, command) ?? throw new GumAutomationException("Missing 'target' or 'text'.");

    private static MouseButton ParseButton(string? button) => button?.ToLowerInvariant() switch
    {
        null or "primary" or "left" => MouseButton.Primary,
        "secondary" or "right" => MouseButton.Secondary,
        "middle" => MouseButton.Middle,
        _ => throw new GumAutomationException($"Unknown button '{button}'. Use primary, secondary or middle."),
    };

    private static T Required<T>(T? value, string field) where T : struct =>
        value ?? throw new GumAutomationException($"Missing '{field}'.");

    private static string Required(string? value, string field) =>
        value ?? throw new GumAutomationException($"Missing '{field}'.");
}
