using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.Reflection;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Moq.AutoMock;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Presentation.Tests.VariableGrid;

public class PropertyGridManagerFontSourceToggleTests : BaseTestClass
{
    private readonly AutoMocker _mocker = new();

    [Fact]
    public void FontSourceToggle_FontRowAssignedByReference_IsReadOnlyAndIgnoresEdits()
    {
        // A variable set through a variable reference gets a read-only row with no setter,
        // so the toggle must not try to write the row's value.
        ComponentSave component = new ComponentSave { Name = "FontToggleComponent", BaseType = "Text" };
        component.States.Add(new StateSave());
        component.DefaultState.ParentContainer = component;
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave.Components.Add(component);
        component.DefaultState.SetValue("Font", "Fonts/Some.ttf");

        StateReferencingInstanceMember fontMember = new StateReferencingInstanceMember(
            Array.Empty<Attribute>(), null, typeof(string),
            isReadOnly: true, isAssignedByReference: true, isVariable: true,
            component.DefaultState, null, "Font", null, component,
            _mocker.Get<ISelectedState>(),
            _mocker.Get<IUndoManager>(),
            _mocker.Get<IGuiCommands>(),
            _mocker.Get<IFileCommands>(),
            _mocker.Get<ISetVariableLogic>(),
            _mocker.Get<IWireframeObjectManager>(),
            _mocker.Get<IPluginManager>(),
            _mocker.Get<IHotkeyManager>(),
            _mocker.Get<IDeleteVariableService>(),
            _mocker.Get<IExposeVariableService>(),
            _mocker.Get<IEditVariableService>(),
            _mocker.Get<ITypeManager>(),
            _mocker.Get<IClipboardService>());
        MemberCategory category = new MemberCategory("Font");
        category.Members.Add(fontMember);
        List<MemberCategory> categories = new() { category };
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();

        sut.AdjustFontSourceToggle(categories, component.DefaultState, null);
        InstanceMember toggle = category.Members.First(member => member.Name == "Font Source");
        toggle.Value = "System Font";

        toggle.IsReadOnly.ShouldBeTrue();
        component.DefaultState.GetValueRecursive("Font").ShouldBe("Fonts/Some.ttf");
    }

    [Theory]
    [InlineData("Fonts/Some.ttf")]
    [InlineData("Fonts/Some.otf")]
    [InlineData("Fonts/Some.ttc")]
    [InlineData("Fonts/Some.woff")]
    public void FontSourceToggle_FontFileRow_OffersEveryRasterizableFontFormatInThePicker(string fontValue)
    {
        ComponentSave component = new ComponentSave { Name = "FontFilterComponent", BaseType = "Text" };
        StateSave defaultState = new StateSave { ParentContainer = component };
        component.States.Add(defaultState);
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        defaultState.SetValue("Font", fontValue);
        StateReferencingInstanceMember fontMember = CreateFontMember(component, defaultState);
        MemberCategory category = new MemberCategory("Font");
        category.Members.Add(fontMember);
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();

        sut.AdjustFontSourceToggle(new List<MemberCategory> { category }, defaultState, null);

        string filter = (string)fontMember.PropertiesToSetOnDisplayer["Filter"];
        foreach (string extension in new[] { "*.ttf", "*.otf", "*.ttc", "*.woff" })
        {
            filter.ShouldContain(extension);
        }
        filter.ShouldNotContain("*.woff2");
    }

    // Off Windows a BMFont project's fonts are made by KernSmith, which can do both.
    [Theory]
    [InlineData(FontGeneratorType.BmFont, true, true)]
    [InlineData(FontGeneratorType.BmFont, false, false)]
    [InlineData(FontGeneratorType.KernSmith, true, false)]
    public void GeneratorWarnings_GoByTheGeneratorThatRunsOnThisOs(FontGeneratorType saved, bool isWindows, bool expectsWarnings)
    {
        ComponentSave component = new ComponentSave { Name = "WarnedComponent", BaseType = "Text" };
        StateSave defaultState = new StateSave { ParentContainer = component };
        component.States.Add(defaultState);
        GumProjectSave project = new GumProjectSave { FontGenerator = saved };
        project.Components.Add(component);
        project.StandardElements.Add(new StandardElementSave { Name = "Text", States = { new StateSave() } });
        ObjectFinder.Self.GumProjectSave = project;
        _mocker.GetMock<IProjectState>().Setup(state => state.GumProjectSave).Returns(project);
        _mocker.GetMock<IOperatingSystemInfo>().Setup(os => os.IsWindows).Returns(isWindows);
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();

        defaultState.SetValue("Font", "Fonts/Some.ttf");
        StateReferencingInstanceMember fontFile = CreateFontMember(component, defaultState);
        sut.AdjustFontSourceToggle(new List<MemberCategory> { CategoryOf("Font", fontFile) }, defaultState, null);

        defaultState.SetValue("Font", "Arial");
        StateReferencingInstanceMember switchedToFile = CreateFontMember(component, defaultState);
        MemberCategory switched = CategoryOf("Font", switchedToFile);
        sut.AdjustFontSourceToggle(new List<MemberCategory> { switched }, defaultState, null);
        switched.Members.First(member => member.Name == "Font Source").Value = "From File";

        StateReferencingInstanceMember dropshadow = CreateFontMember(component, defaultState, "HasDropshadow", typeof(bool));
        sut.AdjustDropshadowFontGeneratorWarning(new List<MemberCategory> { CategoryOf("Dropshadow", dropshadow) }, component, null);

        (fontFile.DetailText == FontGeneratorWarningText.CannotGenerateFromFontFiles).ShouldBe(expectsWarnings);
        (switchedToFile.DetailText == FontGeneratorWarningText.CannotGenerateFromFontFiles).ShouldBe(expectsWarnings);
        (dropshadow.DetailText == FontGeneratorWarningText.CannotBakeDropshadows).ShouldBe(expectsWarnings);
    }

    private static MemberCategory CategoryOf(string name, InstanceMember member)
    {
        MemberCategory category = new MemberCategory(name);
        category.Members.Add(member);
        return category;
    }

    private StateReferencingInstanceMember CreateFontMember(ComponentSave component, StateSave state,
        string variableName = "Font", Type? type = null) =>
        new StateReferencingInstanceMember(
            Array.Empty<Attribute>(), null, type ?? typeof(string),
            isReadOnly: false, isAssignedByReference: false, isVariable: true,
            state, null, variableName, null, component,
            _mocker.Get<ISelectedState>(),
            _mocker.Get<IUndoManager>(),
            _mocker.Get<IGuiCommands>(),
            _mocker.Get<IFileCommands>(),
            _mocker.Get<ISetVariableLogic>(),
            _mocker.Get<IWireframeObjectManager>(),
            _mocker.Get<IPluginManager>(),
            _mocker.Get<IHotkeyManager>(),
            _mocker.Get<IDeleteVariableService>(),
            _mocker.Get<IExposeVariableService>(),
            _mocker.Get<IEditVariableService>(),
            _mocker.Get<ITypeManager>(),
            _mocker.Get<IClipboardService>());
}
