#if MONOGAME || KNI
using Gum.Forms.Controls;
using System;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace Gum.Input;

/// <summary>
/// The text box web builds open over the game (KNI and MonoGame, #9980): an HTML text field with OK and
/// Cancel, so a phone shows its own keyboard.
/// </summary>
/// <remarks>
/// It is a modal <c>dialog</c> element, which makes the rest of the page inert, shows above a fullscreen
/// canvas, closes on Escape and gives focus back when it closes. iPhones open the keyboard only inside a
/// tap's own event, so there the player taps the field once more.
/// </remarks>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserTextInput : ITapOpenedTextInput
{
    const string OkValue = "ok";

    // The engine and the page listen on the window, and some of those listeners call preventDefault, which
    // would block typing a space or tapping a button here. Mouse and key releases are left out on purpose:
    // they may end a press that began in the game. A touch's events all go to the element it began on.
    static readonly string[] EventsKeptFromGame =
    {
        "pointerdown", "pointermove", "mousedown", "mousemove", "click", "wheel",
        "touchstart", "touchmove", "touchend", "touchcancel", "keydown", "keypress"
    };

    public Task<string?> ShowAsync(string title, string description, string initialText, bool isPassword) =>
        ShowAsync(title, description, initialText, isPassword, isMultiLine: false, CancellationToken.None);

    public Task<string?> ShowAsync(string title, string description, string initialText, bool isPassword, bool isMultiLine,
        CancellationToken closeToken)
    {
        JSObject dialog = CreateElement("dialog", "position:fixed; top:16px; left:0; right:0; bottom:auto; margin:0 auto; " +
            "width:calc(100% - 32px); max-width:480px; box-sizing:border-box; padding:16px; border:1px solid #888; " +
            "border-radius:8px; background:#fff; color:#000; font:16px sans-serif; touch-action:manipulation");

        // Submitting a form with method "dialog" closes the dialog with the pressed button's value. Enter in
        // a single-line field presses the first button.
        using JSObject form = CreateElement("form", "margin:0");
        form.SetProperty("method", "dialog");
        AppendChild(dialog, form);

        // The field is inside its label, so tapping the title focuses it too.
        using JSObject label = CreateElement("label", "display:block; margin:0");
        AppendChild(form, label);
        AppendText(label, title, "font-weight:bold");
        if (description.Length > 0)
        {
            AppendText(label, description, "margin-top:4px");
        }

        // iOS zooms the page in on a field whose text is smaller than 16px.
        JSObject field = CreateElement(isMultiLine ? "textarea" : "input", "display:block; width:100%; " +
            "box-sizing:border-box; margin:12px 0; padding:8px; border:1px solid #888; border-radius:4px; " +
            "background:#fff; color:#000; font:16px sans-serif");
        if (isMultiLine)
        {
            field.SetProperty("rows", 4);
        }
        else
        {
            field.SetProperty("type", isPassword ? "password" : "text");
        }
        field.SetProperty("value", initialText);
        AppendChild(label, field);

        using JSObject buttons = CreateElement("div", "display:flex; gap:12px");
        AppendChild(form, buttons);
        AppendButton(buttons, "OK", OkValue);
        AppendButton(buttons, "Cancel", "cancel");

        Action<JSObject> keepFromGame = browserEvent =>
        {
            using (browserEvent)
            {
                StopPropagation(browserEvent);
            }
        };
        foreach (string type in EventsKeptFromGame)
        {
            AddEventListener(dialog, type, keepFromGame);
        }

        TaskCompletionSource<string?> result = new TaskCompletionSource<string?>();
        CancellationTokenRegistration closeRegistration = default;
        AddEventListener(dialog, "close", closeEvent =>
        {
            closeEvent.Dispose();
            closeRegistration.Dispose();
            string? text = dialog.GetPropertyAsString("returnValue") == OkValue
                ? field.GetPropertyAsString("value")
                : null;
            Remove(dialog);
            field.Dispose();
            dialog.Dispose();
            result.SetResult(text);
        });

        // Not disposed: see SharedProxyNote in BrowserInputEvents.
        JSObject body = JSHost.GlobalThis.GetPropertyAsJSObject("document")!.GetPropertyAsJSObject("body")!;
        AppendChild(body, dialog);
        // Also focuses the field, the first element that can take focus.
        ShowModal(dialog);
        closeRegistration = closeToken.Register(() => Close(dialog));
        return result.Task;
    }

    static JSObject CreateElement(string tagName, string css)
    {
        JSObject element = CreateElement(tagName);
        using JSObject style = element.GetPropertyAsJSObject("style")!;
        style.SetProperty("cssText", css);
        return element;
    }

    static void AppendText(JSObject parent, string text, string css)
    {
        using JSObject element = CreateElement("div", css);
        element.SetProperty("textContent", text);
        AppendChild(parent, element);
    }

    static void AppendButton(JSObject parent, string text, string value)
    {
        using JSObject button = CreateElement("button", "flex:1; min-height:44px; border:1px solid #888; " +
            "border-radius:4px; background:#eee; color:#000; font:16px sans-serif");
        button.SetProperty("textContent", text);
        button.SetProperty("value", value);
        AppendChild(parent, button);
    }

    [JSImport("globalThis.document.createElement")]
    private static partial JSObject CreateElement(string tagName);

    // JSObject has no way to call a method, so these go through Function.prototype.call.
    [JSImport("globalThis.Node.prototype.appendChild.call")]
    private static partial void AppendChild(JSObject parent, JSObject child);

    [JSImport("globalThis.Element.prototype.remove.call")]
    private static partial void Remove(JSObject element);

    [JSImport("globalThis.HTMLDialogElement.prototype.showModal.call")]
    private static partial void ShowModal(JSObject dialog);

    [JSImport("globalThis.HTMLDialogElement.prototype.close.call")]
    private static partial void Close(JSObject dialog);

    [JSImport("globalThis.Event.prototype.stopPropagation.call")]
    private static partial void StopPropagation(JSObject browserEvent);

    [JSImport("globalThis.EventTarget.prototype.addEventListener.call")]
    private static partial void AddEventListener(JSObject target, string type,
        [JSMarshalAs<JSType.Function<JSType.Object>>] Action<JSObject> listener);
}
#endif
