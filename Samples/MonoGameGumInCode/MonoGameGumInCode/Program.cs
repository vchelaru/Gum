
using var game = new MonoGameGumInCode.Game1();
#if DEBUG
Gum.Automation.GumAutomationHost.Run(game, System.Environment.GetCommandLineArgs());
#else
game.Run();
#endif
