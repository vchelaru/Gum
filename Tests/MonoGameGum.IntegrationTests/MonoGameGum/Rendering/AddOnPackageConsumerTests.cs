using System.Diagnostics;
using System.Text;
using Shouldly;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Packs the add-on packages that set themselves up (Gum.MonoGame.ShadowDusk, Gum.Shapes.MonoGame, KernSmith.MonoGameGum,
/// Gum.Expressions and Gum.DesignTokens, with what they depend on) into a temp feed, builds a fresh MonoGame game that only references them and
/// makes no Use...() setup call, and runs it (#9367, #9366). Every result needs a package's buildTransitive targets to have
/// compiled its module initializer into the game: a red square drawn through Grayscale.fx comes out gray, a rectangle with a
/// CornerRadius draws rounded, a text gets a KernSmith-generated font, an arithmetic variable reference evaluates, and a
/// .gumx that lists a token file loads and applies its token row (#9372). On CI
/// the game gets the Mesa llvmpipe GL this test project's output holds.
/// </summary>
public class AddOnPackageConsumerTests
{
    private const string Version = "0.0.0-consumertest";

    [Fact]
    public void FreshConsumerOfThePackages_SetsEveryPackageUp_WithNoSetupCall()
    {
        string repoRoot = FindRepoRoot();
        string temp = Path.Combine(Path.GetTempPath(), "GumAddOnConsumer_" + Guid.NewGuid().ToString("N"));
        string feed = Path.Combine(temp, "feed");
        string game = Path.Combine(temp, "Game");
        Directory.CreateDirectory(Path.Combine(game, "Content", "Shaders"));
        try
        {
            foreach (string project in new[]
            {
                "GumCommon/GumCommon.csproj", "MonoGameGum/MonoGameGum.csproj", "Runtimes/GumShadowDusk/MonoGameGum.ShadowDusk.csproj",
                "Runtimes/GumShapes/MonoGameGumShapes.csproj", "Integrations/KernSmith/KernSmith.GumCommon/KernSmith.GumCommon.csproj",
                "Integrations/KernSmith/KernSmith.MonoGameGum/KernSmith.MonoGameGum.csproj", "Runtimes/GumExpressions/GumExpressions.csproj",
                "Runtimes/GumDesignTokens/GumDesignTokens.csproj",
            })
            {
                string csproj = Path.Combine(repoRoot, project.Replace('/', Path.DirectorySeparatorChar));
                Run($"pack \"{csproj}\" -c Release -o \"{feed}\" -p:Version={Version} -p:IncludeSymbols=false --nologo -v q", repoRoot);
            }

            File.Copy(
                Path.Combine(repoRoot, "Tests", "NativeAotSmoke.Harness", "Content", "GumProject", "Shaders", "Grayscale.fx"),
                Path.Combine(game, "Content", "Shaders", "Grayscale.fx"));
            File.WriteAllText(Path.Combine(game, "Game.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net8.0</TargetFramework>
                    <!-- Keeps this run's Gum packages out of the machine's package cache; everything else comes from it. -->
                    <RestorePackagesPath>{Path.Combine(temp, "packages")}</RestorePackagesPath>
                    <RestoreAdditionalProjectFallbackFolders>$(NuGetPackageRoot)</RestoreAdditionalProjectFallbackFolders>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="MonoGame.Framework.DesktopGL" Version="3.8.4.1" />
                    <PackageReference Include="Gum.MonoGame.ShadowDusk" Version="{Version}" />
                    <PackageReference Include="Gum.Shapes.MonoGame" Version="{Version}" />
                    <PackageReference Include="KernSmith.MonoGameGum" Version="{Version}" />
                    <PackageReference Include="Gum.Expressions" Version="{Version}" />
                    <PackageReference Include="Gum.DesignTokens" Version="{Version}" />
                    <None Update="Content\**\*.*" CopyToOutputDirectory="PreserveNewest" />
                  </ItemGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(game, "nuget.config"), $"""
                <configuration>
                  <packageSources>
                    <clear />
                    <add key="local" value="{feed}" />
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                  </packageSources>
                </configuration>
                """);
            File.WriteAllText(Path.Combine(game, "Program.cs"), ConsumerProgram);

            Run("build -c Release --nologo -v q", game);
            string output = Path.Combine(game, "bin", "Release", "net8.0");
            CopyMesaInto(output);
            // The apphost, not "dotnet Game.dll": Windows looks for opengl32.dll next to the exe first, and Mesa's copy sits
            // next to Game.exe, not next to dotnet.exe.
            string printed = Run("", output, Path.Combine(output, OperatingSystem.IsWindows() ? "Game.exe" : "Game"));

            int[] shaded = ReadPixel(printed, "shaded=");
            int[] plain = ReadPixel(printed, "plain=");
            (Math.Abs(shaded[0] - shaded[1]) < 10 && shaded[0] > 30 && shaded[0] < 140).ShouldBeTrue($"Expected gray through Grayscale.fx.\n{printed}");
            (plain[0] > 200 && plain[1] < 40).ShouldBeTrue($"Expected the square without a shader to stay red.\n{printed}");
            // The core rectangle ignores CornerRadius, so an orange corner means Gum.Shapes did not set itself up.
            int[] shapeCorner = ReadPixel(printed, "shapeCorner=");
            int[] shapeCenter = ReadPixel(printed, "shapeCenter=");
            (shapeCenter[0] > 200 && shapeCenter[1] is > 110 and < 170 && shapeCenter[2] < 40).ShouldBeTrue($"Expected the shape to draw orange.\n{printed}");
            (shapeCorner[1] is > 110 and < 170).ShouldBeFalse($"Expected Gum.Shapes to round the corner.\n{printed}");
            printed.ShouldContain("kernSmithFont=True", Case.Sensitive, printed);
            printed.ShouldContain("expressionWidth=100", Case.Sensitive, printed);
            printed.ShouldContain("tokenWidth=24", Case.Sensitive, printed);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // No Use...() setup call anywhere: only the packages' module initializers can set them up.
    private const string ConsumerProgram = """
        using Gum;
        using Gum.DataTypes;
        using Gum.DataTypes.Variables;
        using Gum.GueDeriving;
        using Gum.Wireframe;
        using GumRuntime;
        using Microsoft.Xna.Framework;
        using Microsoft.Xna.Framework.Graphics;
        using RenderingLibrary;

        using ConsumerGame game = new ConsumerGame();
        game.RunOneFrame();
        System.Console.WriteLine("shaded=" + Format(game.Shaded) + " plain=" + Format(game.Plain) +
            " shapeCorner=" + Format(game.ShapeCorner) + " shapeCenter=" + Format(game.ShapeCenter) +
            " kernSmithFont=" + game.KernSmithFont + " expressionWidth=" + game.ExpressionWidth + " tokenWidth=" + game.TokenWidth);

        static string Format(Color color) => $"{color.R},{color.G},{color.B}";

        sealed class ConsumerGame : Game
        {
            public Color Shaded;
            public Color Plain;
            public Color ShapeCorner;
            public Color ShapeCenter;
            public bool KernSmithFont;
            public float ExpressionWidth;
            public float TokenWidth;
            private TextRuntime _text = null!;

            // Gum.Shapes needs the HiDef profile.
            public ConsumerGame() => new GraphicsDeviceManager(this) { GraphicsProfile = GraphicsProfile.HiDef };

            protected override void Initialize()
            {
                Window.Position = new Point(-20000, -20000);
                base.Initialize();
                // Without Gum.DesignTokens this Initialize throws, since the project lists a token file.
                GumProjectSave project = GumService.Default.Initialize(this, WriteTokenProject())!;
                TokenWidth = project.Screens[0].ToGraphicalUiElement(SystemManagers.Default, addToManagers: false)
                    .GetGraphicalUiElementByName("Box")!.Width;
                Square(0).SourceShaderFile = "Shaders/Grayscale.fx";
                Square(128);
                new RectangleRuntime
                {
                    X = 300, Width = 100, Height = 100, CornerRadius = 30, IsFilled = true, FillColor = new Color(255, 140, 0),
                }.AddToRoot();
                _text = new TextRuntime { Y = 200, FontSize = 37, Text = "Kern" };
                _text.AddToRoot();
                ExpressionWidth = BuildExpressionBox().Width;
            }

            // A Box whose stored Width is 33 and whose token row gives 24.
            private static string WriteTokenProject()
            {
                // In Content, where the game's other files are: loading a project makes its folder the relative directory.
                string directory = System.IO.Path.Combine(System.AppContext.BaseDirectory, "Content");
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(directory, "Tokens"));
                System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "Tokens", "Brand.tokens.json"),
                    "{ \"spacing\": { \"md\": { \"$type\": \"dimension\", \"$value\": { \"value\": 24, \"unit\": \"px\" } } } }");
                GumProjectSave project = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
                StandardElementSave container = new StandardElementSave { Name = "Container" };
                container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
                project.StandardElements.Add(container);
                project.StandardElementReferences.Add(new ElementReference { Name = "Container", ElementType = ElementType.Standard });
                project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });
                ScreenSave screen = new ScreenSave { Name = "TokenScreen" };
                StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
                screen.States.Add(state);
                screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = screen });
                state.Variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = 33f, SetsValue = true });
                VariableListSave<string> rows = new VariableListSave<string> { Name = "Box.VariableReferences", Type = "string" };
                rows.Value.Add("Width = {Brand:spacing.md}");
                state.VariableLists.Add(rows);
                project.Screens.Add(screen);
                project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });
                string gumx = System.IO.Path.Combine(directory, "Project.gumx");
                project.Save(gumx, saveElements: true);
                return gumx;
            }

            // "40 + 60" is arithmetic, which only Gum.Expressions evaluates; without it Width keeps its stored 10.
            private static GraphicalUiElement BuildExpressionBox()
            {
                ComponentSave component = new ComponentSave { Name = "ExpressionBox", BaseType = "Container" };
                StateSave state = new StateSave { Name = "Default", ParentContainer = component };
                state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
                VariableListSave<string> rows = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
                rows.Value.Add("Width = 40 + 60");
                state.VariableLists.Add(rows);
                component.States.Add(state);
                return component.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
            }

            protected override void Draw(GameTime gameTime)
            {
                int width = GraphicsDevice.PresentationParameters.BackBufferWidth;
                int height = GraphicsDevice.PresentationParameters.BackBufferHeight;
                using RenderTarget2D target = new RenderTarget2D(
                    GraphicsDevice, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(Color.Black);
                SystemManagers.Default.Draw();
                GraphicsDevice.SetRenderTarget(null);
                Color[] pixels = new Color[width * height];
                target.GetData(pixels);
                Shaded = pixels[64 * width + 64];
                Plain = pixels[64 * width + 192];
                ShapeCorner = pixels[2 * width + 302];
                ShapeCenter = pixels[50 * width + 350];
                Texture2D? texture = _text.Typeface?.Texture;
                KernSmithFont = texture != null
                    && CustomSetPropertyOnRenderable.InMemoryFontCreator is KernSmith.Gum.KernSmithFontCreator creator
                    && System.Linq.Enumerable.Contains(creator.AtlasPages, texture);
            }

            private static ContainerRuntime Square(float x)
            {
                ContainerRuntime container = new ContainerRuntime
                {
                    X = x, Width = 128, Height = 128,
                    WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute,
                    IsRenderTarget = true,
                };
                container.AddChild(new RectangleRuntime { Width = 128, Height = 128, IsFilled = true, FillColor = Color.Red });
                container.AddToRoot();
                return container;
            }
        }
        """;

    // CI copies Mesa's software GL next to this project's binaries; the consumer game needs the same files beside its own.
    private static void CopyMesaInto(string output)
    {
        foreach (string dll in Directory.GetFiles(AppContext.BaseDirectory, "*.dll"))
        {
            string name = Path.GetFileName(dll);
            if (name.Equals("opengl32.dll", StringComparison.OrdinalIgnoreCase)
                || name.Contains("gallium", StringComparison.OrdinalIgnoreCase)
                || name.Contains("glapi", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(dll, Path.Combine(output, name), overwrite: true);
            }
        }
    }

    private static int[] ReadPixel(string printed, string label)
    {
        int start = printed.IndexOf(label, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, printed);
        string value = printed.Substring(start + label.Length).Split(' ', '\r', '\n')[0];
        return value.Split(',').Select(int.Parse).ToArray();
    }

    private static string FindRepoRoot()
    {
        string? current = AppContext.BaseDirectory;
        while (current != null && !File.Exists(Path.Combine(current, "GumFull.sln")))
        {
            current = Path.GetDirectoryName(current);
        }
        return current ?? throw new InvalidOperationException("Run from a Gum checkout.");
    }

    private static string Run(string arguments, string workingDirectory, string fileName = "dotnet")
    {
        ProcessStartInfo startInfo = new(fileName, arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // A build server the child starts (MSBuild node, compiler server) can inherit the redirected pipes and hold them open
        // after the child exits, so a read to the end of the output would never return.
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        startInfo.Environment["UseSharedCompilation"] = "false";

        StringBuilder output = new();
        using ManualResetEventSlim stdoutClosed = new();
        using ManualResetEventSlim stderrClosed = new();
        using Process process = new() { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => Append(e.Data, stdoutClosed);
        process.ErrorDataReceived += (_, e) => Append(e.Data, stderrClosed);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // Bounded, so a hung step fails with what it printed instead of using up the CI stream's time limit.
        if (!process.WaitForExit(StepTimeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{fileName} {arguments} did not exit within {StepTimeout}.\n{Snapshot()}");
        }
        stdoutClosed.Wait(TimeSpan.FromSeconds(30));
        stderrClosed.Wait(TimeSpan.FromSeconds(30));
        string printed = Snapshot();
        process.ExitCode.ShouldBe(0, $"{fileName} {arguments}\n{printed}");
        return printed;

        void Append(string? line, ManualResetEventSlim closed)
        {
            if (line == null)
            {
                closed.Set();
                return;
            }
            lock (output)
            {
                output.AppendLine(line);
            }
        }

        string Snapshot()
        {
            lock (output)
            {
                return output.ToString();
            }
        }
    }

    private static readonly TimeSpan StepTimeout = TimeSpan.FromMinutes(4);
}
