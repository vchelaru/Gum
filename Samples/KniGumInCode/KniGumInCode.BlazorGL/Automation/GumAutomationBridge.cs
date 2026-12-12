// DEBUG/TEST ONLY. This bridge can find, read and set properties on ANY Gum object in the running
// game, so it must never ship in a player build. The whole file compiles to nothing unless the
// GUM_AUTOMATION constant is defined (see the README: build with -p:GumAutomation=true).
#if GUM_AUTOMATION
using System;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gum;
using Gum.Automation;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;

namespace KniGumInCode.Automation;

/// <summary>
/// Lets browser automation (Playwright, Selenium, the dev tools console) find named Gum elements,
/// read and set their variables, and get their on-screen bounds. The page sees one JS object,
/// <c>window.gumAutomation</c>, installed by <see cref="Install"/>. It uses only .NET's own
/// JavaScript interop ([JSImport]), so the same file serves the KNI BlazorGL head and the MonoGame
/// web sample (Samples/MonoGameGumInCode/MonoGameGumInCode.Web links it).
/// </summary>
public static partial class GumAutomationBridge
{
    static GumService GumUI => GumService.Default;

    static Game _game;

    // window.gumAutomation.call(command, args) runs a command and returns its result, or throws.
    // find, get, set and bounds are one-liners on top of call.
    //
    // bounds() returns CSS pixels in the page's viewport, which is what Playwright's mouse uses.
    // C# reports the element in canvas pixels (back buffer pixels, Gum camera zoom applied).
    // The canvas drawing buffer (canvas.width) is not necessarily the size the canvas is displayed
    // at (CSS layout, device pixel ratio), so the script scales canvas pixels by
    // getBoundingClientRect().width / canvas.width and adds the canvas's offset in the page.
    // Browser zoom needs no extra handling: getBoundingClientRect already reports CSS pixels,
    // and Playwright clicks in CSS pixels.
    const string Script = @"
globalThis.gumAutomationConnect = (execute) => {
  const call = (command, args) => {
    const reply = JSON.parse(execute(command, JSON.stringify(args || {})));
    if (!reply.ok) throw new Error(reply.error);
    return reply.result;
  };
  window.gumAutomation = {
    call,
    ready: () => call('ready'),
    find: (name) => call('find', { name }),
    findByText: (text) => call('find', { text }),
    cursor: () => call('cursor'),
    get: (name, property) => call('get', { name, property }),
    set: (name, property, value) => call('set', { name, property, value }),
    ariaSnapshot: () => call('ariaSnapshot'),
    focused: () => call('focused'),
    setKeepTabInGame: (value) => call('setKeepTabInGame', { value }),
    bounds: (target) => {
      const b = call('bounds', typeof target === 'string' ? { name: target } : target);
      const canvas = document.querySelector('canvas');
      const rect = canvas.getBoundingClientRect();
      const sx = rect.width / canvas.width, sy = rect.height / canvas.height;
      const left = rect.left + b.left * sx, top = rect.top + b.top * sy;
      const width = b.width * sx, height = b.height * sy;
      return { left, top, width, height, centerX: left + width / 2, centerY: top + height / 2, visible: b.visible };
    }
  };
};";

    /// <summary>
    /// Call once after the game object exists. Defines window.gumAutomation in the page.
    /// </summary>
    public static void Install(Game game)
    {
        _game = game;
        // eval keeps the JS in this file, so a build without the constant leaves no trace in index.html.
        Eval(Script);
        Connect(Execute);
    }

    [JSImport("globalThis.eval")]
    private static partial void Eval(string code);

    [JSImport("globalThis.gumAutomationConnect")]
    private static partial void Connect(
        [JSMarshalAs<JSType.Function<JSType.String, JSType.String, JSType.String>>] Func<string, string, string> execute);

    /// <summary>
    /// Runs one command. Arguments and reply are JSON: {"ok":true,"result":...} or {"ok":false,"error":"..."}.
    /// </summary>
    public static string Execute(string command, string argsJson)
    {
        try
        {
            using JsonDocument args = JsonDocument.Parse(string.IsNullOrEmpty(argsJson) ? "{}" : argsJson);
            JsonNode result = Run(command, args.RootElement);
            return new JsonObject { ["ok"] = true, ["result"] = result }.ToJsonString();
        }
        catch (Exception e)
        {
            return new JsonObject { ["ok"] = false, ["error"] = e.Message }.ToJsonString();
        }
    }

    // Replies are built as JsonNode, not serialized from anonymous types: a trimmed WebAssembly
    // build (MonoGame web) has reflection-based JSON off and strips the names it needs.
    static JsonNode Run(string command, JsonElement args)
    {
        switch (command)
        {
            case "ready":
                // The game is created on the first frame, so the Gum roots exist a moment later.
                return GumUI.Root != null && _game.GraphicsDevice != null;
            case "cursor":
                // What Gum's cursor read from the mouse on the last frame, in canvas pixels.
                Gum.Input.Cursor cursor = GumUI.Cursor;
                return new JsonObject
                {
                    ["x"] = cursor.X,
                    ["y"] = cursor.Y,
                    ["primaryDown"] = cursor.PrimaryDown,
                    ["over"] = cursor.VisualOver?.Name,
                };
            case "find":
                return Describe(Require(args));
            case "focused":
                // The name of the visual of the control that has keyboard focus, or null.
                return (InteractiveGue.CurrentInputReceiver as Gum.Forms.Controls.FrameworkElement)?.Visual?.Name;
            case "setKeepTabInGame":
                GumUI.Keyboard.KeepTabInGame = args.GetProperty("value").GetBoolean();
                return true;
            case "ariaSnapshot":
                // Playwright ARIA snapshot YAML; a test can pass it to toMatchAriaSnapshot.
                return GumUI.GetAriaSnapshot();
            case "bounds":
                return GetBounds(Require(args));
            case "get":
                string property = args.GetProperty("property").GetString();
                if (!Require(args).TryGetProperty(property, out object value))
                {
                    throw new InvalidOperationException($"Unknown property '{property}'");
                }
                return ToJson(value);
            case "set":
                Require(args).SetProperty(args.GetProperty("property").GetString(), ToClrValue(args.GetProperty("value")));
                return true;
            default:
                throw new InvalidOperationException($"Unknown command '{command}'");
        }
    }

    // args names the element with "name", or with "text" for the Text element showing that text.
    static GraphicalUiElement Require(JsonElement args)
    {
        if (args.TryGetProperty("text", out JsonElement text))
        {
            string shown = text.GetString();
            return GumElementLookup.FindByText(GumUI, shown) ?? throw new InvalidOperationException($"No Text element shows '{shown}'");
        }
        string name = args.GetProperty("name").GetString();
        return GumElementLookup.Find(GumUI, name) ?? throw new InvalidOperationException($"No element named '{name}'");
    }

    static JsonNode Describe(GraphicalUiElement element) => new JsonObject
    {
        ["name"] = element.Name,
        ["type"] = element.GetType().Name,
        ["visible"] = element.AbsoluteVisible,
    };

    // Canvas (back buffer) pixels. The camera maps Gum units to the screen with
    // (gum - camera position) * zoom, offset by the viewport. This is the inverse of what
    // Cursor.XRespectingGumZoomAndBounds does for mouse input. Rotation is ignored, so a rotated
    // element reports its unrotated box.
    static JsonNode GetBounds(GraphicalUiElement element)
    {
        Camera camera = SystemManagers.Default.Renderer.Camera;
        float zoom = camera.Zoom;
        Viewport viewport = _game.GraphicsDevice.Viewport;
        return new JsonObject
        {
            ["left"] = (element.AbsoluteLeft - camera.X) * zoom + viewport.X,
            ["top"] = (element.AbsoluteTop - camera.Y) * zoom + viewport.Y,
            ["width"] = element.AbsoluteWidth * zoom,
            ["height"] = element.AbsoluteHeight * zoom,
            ["visible"] = element.AbsoluteVisible,
        };
    }

    // A Gum variable's value as JSON. Enums go by name; other values are numbers, booleans or text.
    static JsonNode ToJson(object value) => value switch
    {
        null => null,
        Enum e => e.ToString(),
        bool b => b,
        string str => str,
        float f => f,
        double d => d,
        int i => i,
        long l => l,
        decimal m => m,
        _ => value.ToString(),
    };

    // JSON has one number type and Gum variables are mostly float. SetProperty converts the float
    // to int, and enum names to enums, for typed properties.
    static object ToClrValue(JsonElement json) => json.ValueKind switch
    {
        JsonValueKind.Number => json.GetSingle(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => json.GetString(),
        JsonValueKind.Null => null,
        _ => throw new InvalidOperationException("Value must be a number, string, boolean or null"),
    };
}
#endif
