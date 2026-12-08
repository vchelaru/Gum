using Gum.Converters;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;

using RenderingLibrary.Graphics;

using System.Linq;

using Gum.GueDeriving;


namespace GumFormsSample.Screens;

partial class TestScreenRuntime : Gum.Wireframe.GraphicalUiElement
{
    partial void CustomInitialize()
    {
        var instance = new NineSliceRuntime();

        instance.AddToManagers();
    }
}
