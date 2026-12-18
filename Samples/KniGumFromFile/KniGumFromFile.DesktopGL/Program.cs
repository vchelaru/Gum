using System;

namespace KniGumFromFile
{
    /// <summary>
    /// The main class.
    /// </summary>
    public static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            Console.WriteLine("[Main] entered");
            using (var game = new KniGumFromFileGame())
                game.Run();
        }
    }
}
