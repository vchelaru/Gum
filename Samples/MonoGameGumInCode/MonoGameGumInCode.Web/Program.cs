using System.Runtime.Versioning;
using System.Threading.Tasks;
using KniGumInCode;
using MonoGame.Runtime.Browser.WebGL2;

namespace MonoGameGumInCode.Web;

[SupportedOSPlatform("browser")]
internal static class Program
{
    private static async Task Main()
    {
        KniGumInCodeGame game = new KniGumInCodeGame();
#if GUM_AUTOMATION
        KniGumInCode.Automation.GumAutomationBridge.Install(game);
#endif
        await BrowserGame.RunAsync(game);
    }
}
