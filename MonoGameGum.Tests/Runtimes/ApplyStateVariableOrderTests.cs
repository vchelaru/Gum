using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// ApplyState applies Parent variables first (by instance order), then category-state variables, then the rest
/// in list order, so a plain variable listed before a state still wins over what that state sets.
/// ApplyState_ParentVariables_ShouldAddChildrenInInstanceOrder covers the Parent ordering.
/// </summary>
public class ApplyStateVariableOrderTests : BaseTestClass
{
    private static (ContainerRuntime Root, StateSave State) Create()
    {
        ComponentSave component = new() { Name = "OrderComponent" };
        StateSaveCategory category = new() { Name = "Look" };
        StateSave moved = new() { Name = "Moved", ParentContainer = component };
        moved.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 5f, SetsValue = true });
        category.States.Add(moved);
        component.Categories.Add(category);

        ContainerRuntime root = new() { ElementSave = component };
        root.AddCategory(category);
        StateSave state = new() { Name = "Applied", ParentContainer = component };
        return (root, state);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ApplyState_CategoryStatesSettingSourceFileAndTextureRectangle_SwitchBothTogether(bool isFileStoredFirst)
    {
        Mock<IContentLoader> loader = new();
        loader.Setup(x => x.LoadContent<Texture2D>(It.IsAny<string>())).Returns((string name) => MakeTexture(256, 256, name));
        LoaderManager.Self.ContentLoader = loader.Object;
        ComponentSave component = new() { Name = "Holder" };
        component.Instances.Add(new InstanceSave { Name = "Spr", BaseType = "Sprite", ParentContainer = component });
        StateSaveCategory category = new() { Name = "Look" };
        category.States.Add(CreateState("First", "First.png", 8, 16, 24, 32));
        category.States.Add(CreateState("Second", "Second.png", 40, 48, 12, 10));
        component.Categories.Add(category);
        SpriteRuntime sprite = new() { Name = "Spr" };
        sprite.Width = 100;
        sprite.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.Height = 100;
        sprite.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.TextureAddress = TextureAddress.Custom;
        ContainerRuntime holder = new() { ElementSave = component };
        holder.AddChild(sprite);

        for (int i = 0; i < 2; i++)
        {
            holder.ApplyState(category.States[0]);
            ShouldShow("First.png", 8, 16, 24, 32);
            holder.ApplyState(category.States[1]);
            ShouldShow("Second.png", 40, 48, 12, 10);
        }

        StateSave CreateState(string name, string file, int left, int top, int width, int height)
        {
            StateSave state = new() { Name = name, ParentContainer = component };
            VariableSave sourceFile = new() { Name = "Spr.SourceFile", Type = "string", Value = file, SetsValue = true };
            if (isFileStoredFirst)
            {
                state.Variables.Add(sourceFile);
            }
            state.Variables.Add(new VariableSave { Name = "Spr.TextureLeft", Type = "int", Value = left, SetsValue = true });
            state.Variables.Add(new VariableSave { Name = "Spr.TextureTop", Type = "int", Value = top, SetsValue = true });
            state.Variables.Add(new VariableSave { Name = "Spr.TextureWidth", Type = "int", Value = width, SetsValue = true });
            state.Variables.Add(new VariableSave { Name = "Spr.TextureHeight", Type = "int", Value = height, SetsValue = true });
            if (!isFileStoredFirst)
            {
                state.Variables.Add(sourceFile);
            }
            return state;
        }

        void ShouldShow(string file, int left, int top, int width, int height)
        {
            Sprite contained = (Sprite)sprite.RenderableComponent!;
            contained.Texture!.Name.ShouldEndWith(file);
            contained.SourceRectangle.ShouldBe(new System.Drawing.Rectangle(left, top, width, height));
            sprite.AbsoluteWidth.ShouldBe(width);
            sprite.AbsoluteHeight.ShouldBe(height);
        }
    }

    // A texture that only knows its size and name, so no graphics device is needed.
    private static Texture2D MakeTexture(int width, int height, string name)
    {
        System.Type type = typeof(Texture2D);
        Texture2D texture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        type.GetField("width", flags)!.SetValue(texture, width);
        type.GetField("height", flags)!.SetValue(texture, height);
        texture.Name = name;
        return texture;
    }

    [Fact]
    public void ApplyState_PlainVariableListedBeforeAStateVariable_PlainVariableWins()
    {
        (ContainerRuntime root, StateSave state) = Create();
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 10f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "LookState", Type = "LookState", Value = "Moved", SetsValue = true });

        root.ApplyState(state);

        root.X.ShouldBe(10);
    }

    [Fact]
    public void ApplyState_TwoPlainVariablesForTheSameProperty_LaterOneWins()
    {
        (ContainerRuntime root, StateSave state) = Create();
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 1f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "LookState", Type = "LookState", Value = "Moved", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 2f, SetsValue = true });

        root.ApplyState(state);

        root.X.ShouldBe(2);
    }

    [Fact]
    public void ApplyState_SameVariableObjectListedTwice_AppliesItOnce()
    {
        (ContainerRuntime root, StateSave state) = Create();
        VariableSave x = new() { Name = "X", Type = "float", Value = 10f, SetsValue = true };
        state.Variables.Add(x);
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 3f, SetsValue = true });
        // Applied only at its first position, so the 3 above still wins.
        state.Variables.Add(x);

        root.ApplyState(state);

        root.X.ShouldBe(3);
    }

    [Fact]
    public void ApplyState_VariableThatDoesNotSetValue_IsSkipped()
    {
        (ContainerRuntime root, StateSave state) = Create();
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 10f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 20f, SetsValue = false });

        root.ApplyState(state);

        root.X.ShouldBe(10);
    }
}
