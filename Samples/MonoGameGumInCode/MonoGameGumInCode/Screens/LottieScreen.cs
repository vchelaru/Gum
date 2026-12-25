using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;

#if SKIA
namespace SilkNetGum.Screens;
#else
namespace MonoGameGumInCode.Screens;
#endif

// Lottie gallery (#9895), shared like SvgScreen. MonoGame and KNI draw it with Apos.Shapes and Skia with Skottie, and
// raylib has no Lottie support. Tests/Shared/LottieFiles/SOURCES.md says where the files come from.
internal class LottieScreen : FrameworkElement
{
    public LottieScreen() : base(new ContainerRuntime())
    {
        Dock(Gum.Wireframe.Dock.Fill);

        ContainerRuntime root = new();
        root.X = 10;
        root.Y = 10;
        root.Width = -20;
        root.WidthUnits = DimensionUnitType.RelativeToParent;
        root.Height = 0;
        root.HeightUnits = DimensionUnitType.RelativeToChildren;
        root.ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack;
        root.WrapsChildren = true;
        root.StackSpacing = 16;
        AddChild(root);

        root.AddChild(BuildCell("Morphing shapes", "IconTransitions.json"));
        root.AddChild(BuildCell("Gradients", "pr_1734.json"));
        root.AddChild(BuildCell("Trimmed strokes", "LottieLogo1.json"));
#if !SKIA
        // Skottie reads the colors of a file this old wrong and draws it nearly white.
        root.AddChild(BuildCell("Mask", "adrock.json"));
#endif
        ContainerRuntime faded = BuildCell("Container at half alpha", "HamburgerArrow.json");
        faded.Alpha = 128;
        root.AddChild(faded);

        // Plays once and stays on its last picture until the button restarts it.
        ContainerRuntime once = BuildCell("Loops = false", "HamburgerArrow.json");
        LottieAnimationRuntime animation = (LottieAnimationRuntime)once.Children[1];
        animation.Loops = false;
        Button restart = new Button();
        restart.Text = "Restart";
        restart.Click += (_, _) => animation.Restart();
        once.AddChild(restart.Visual);
        root.AddChild(once);
    }

    private static ContainerRuntime BuildCell(string label, string file)
    {
        ContainerRuntime cell = new();
        cell.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;
        cell.StackSpacing = 6;
        cell.Width = 0;
        cell.WidthUnits = DimensionUnitType.RelativeToChildren;
        cell.Height = 0;
        cell.HeightUnits = DimensionUnitType.RelativeToChildren;

        TextRuntime text = new();
        text.Text = label;
        cell.AddChild(text);

        LottieAnimationRuntime animation = new();
        animation.SourceFile = file;
        animation.Width = 240;
        animation.Height = 240;
        cell.AddChild(animation);

        return cell;
    }
}
