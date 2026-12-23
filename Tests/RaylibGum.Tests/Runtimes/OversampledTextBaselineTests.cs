using Gum.Forms;
using Gum.GueDeriving;
using GumCrossRuntimeTests;
using KernSmith.Gum;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Graphics.Fonts;

namespace RaylibGum.Tests.Runtimes;

/// <inheritdoc/>
public class OversampledTextBaselineTests : OversampledTextBaselineTestsBase
{
    /// <inheritdoc/>
    protected override void WithFontCreator(Action test)
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            FormsUtilities.InitializeDefaults(SystemManagers.Default, DefaultVisualsVersion.V3);
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            TextRuntime.UseFontOversampling = true;
            test();
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }
}
