using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System.Reflection;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeOverriddenReferenceLineTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeOverriddenReferenceLineTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_InstanceLineAndOwnDefaultLine_KeepWinning(OutputLibrary outputLibrary)
    {
        string suffix = outputLibrary == OutputLibrary.GumForms ? "" : "Runtime";
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: AddElements);
            LoadProjectForFindByName();

            GraphicalUiElement card = RootVisual(ConstructWithDefaults(generated, "LineCard" + suffix));
            GraphicalUiElement one = Child(card, "One");
            one.Height.ShouldBe(300);
            one.Width = 60;
            one.Height.ShouldBe(300, "the source of the line the instance overrides changed");
            Child(card, "Outside").Width = 310;
            one.Height.ShouldBe(310);

            // Its Default picks Lined, and the Default's own line wins over the line of a state it picks.
            GraphicalUiElement picked = RootVisual(ConstructWithDefaults(generated, "LinePicked" + suffix));
            picked.Width = 60;
            picked.Height.ShouldBe(60);
            Child(picked, "Other").Width = 170;
            picked.Height.ShouldBe(60);
        });
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_StateWithALineSetInCode_WinsOverTheDefaultLine(OutputLibrary outputLibrary)
    {
        string suffix = outputLibrary == OutputLibrary.GumForms ? "" : "Runtime";
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: project =>
            {
                ComponentSave lineBase = AddIcon(project, "Lines/LineBase");
                lineBase.Categories[0].States.Add(new StateSave { Name = "Plain", ParentContainer = lineBase });
                ComponentSave derived = AddComponent(project, "Lines/LineDerived", "Lines/LineBase", ("Extra", "Container"));
                SetValue(derived, "StyleState", "Style", "Lined");
            });
            LoadProjectForFindByName();

            foreach (string name in new[] { "LineBase", "LineDerived" })
            {
                object generatedIcon = ConstructWithDefaults(generated, name + suffix);
                GraphicalUiElement icon = RootVisual(generatedIcon);
                icon.Width = 60;
                icon.Height.ShouldBe(60, name + ": the Default's line wins over the state the Default picks");

                SetGeneratedState(generatedIcon, "Style", "Lined").ShouldBeNull();
                float stored = icon.Height;
                icon.Width = 70;
                icon.Height.ShouldBe(stored, name + ": the state's line wins once the state is set in code");

                SetGeneratedState(generatedIcon, "Style", "Plain").ShouldBeNull();
                icon.Width = 80;
                icon.Height.ShouldBe(80, name + ": the state with the line ended");
            }
        });
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_LinesOnAnExposedVariable_FollowTheSameOrder(OutputLibrary outputLibrary)
    {
        string suffix = outputLibrary == OutputLibrary.GumForms ? "" : "Runtime";
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: AddExposedElements);
            LoadProjectForFindByName();

            // A Forms control applies a state by name, then the game sets one in code that stores the exposed name.
            object generatedIcon = ConstructWithDefaults(generated, "ExposedIcon" + suffix);
            GraphicalUiElement icon = RootVisual(generatedIcon);
            icon.ApplyState("Style", "Lined");
            SetGeneratedState(generatedIcon, "Style", "Plain").ShouldBeNull();
            Child(icon, "Inner").Width.ShouldBe(44);

            GraphicalUiElement generatedCard = RootVisual(ConstructWithDefaults(generated, "ExposedCard" + suffix));
            foreach (GraphicalUiElement card in new[] { generatedCard, BuildByReference("Lines/ExposedCard") })
            {
                GraphicalUiElement one = Child(card, "One");
                GraphicalUiElement inner = Child(one, "Inner");
                Child(one, "Source").Width = 61;
                inner.Width.ShouldBe(300, "the type's own line ran over the container's");
                one.ApplyState("Style", "Lined");
                inner.Width.ShouldBe(100, "the value the state stores");
                Child(one, "Other").Width = 121;
                inner.Width.ShouldBe(100, "the line of the applied state ran over the container's");
                one.ApplyState("Style", "Empty");
                inner.Width.ShouldBe(300, "the line of the applied state ended");
                Child(card, "Outside").Width = 310;
                inner.Width.ShouldBe(310);
            }
        });
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_LineReadingAnExposedName_FollowsTheInstance(OutputLibrary outputLibrary)
    {
        string suffix = outputLibrary == OutputLibrary.GumForms ? "" : "Runtime";
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: project =>
            {
                ComponentSave component = AddComponent(project, "Lines/ExposedReader", "Container", ("Inner", "Container"));
                component.Instances.Add(new InstanceSave { Name = "Mirror", BaseType = "Container", ParentContainer = component });
                SetValue(component, "Inner.Width", "float", 50f);
                SetValue(component, "Mirror.Width", "float", 50f);
                component.DefaultState!.GetVariableSave("Inner.Width")!.ExposedAsName = "InnerWidth";
                AddLine(component.DefaultState!, "Mirror.VariableReferences", "Width = InnerWidth");
                AddCard(project, "Lines/ExposedReaderCard", component.Name, "InnerWidth");
            });
            LoadProjectForFindByName();

            GraphicalUiElement reader = RootVisual(ConstructWithDefaults(generated, "ExposedReader" + suffix));
            Child(reader, "Inner").Width = 70;
            Child(reader, "Mirror").Width.ShouldBe(70);

            GraphicalUiElement card = RootVisual(ConstructWithDefaults(generated, "ExposedReaderCard" + suffix));
            Child(Child(card, "One"), "Mirror").Width.ShouldBe(300);
            Child(card, "Outside").Width = 310;
            Child(Child(card, "One"), "Mirror").Width.ShouldBe(310);
        });
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms, "SB.LeafW")]
    [InlineData(OutputLibrary.GumForms, "XSB")]
    [InlineData(OutputLibrary.MonoGame, "SB.LeafW")]
    [InlineData(OutputLibrary.MonoGame, "XSB")]
    public void FullyInCode_PlainStateStoresAnUnchangedNestedSource_KeepsItsStoredValue(OutputLibrary outputLibrary, string source)
    {
        string suffix = outputLibrary == OutputLibrary.GumForms ? "" : "Runtime";
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: project =>
            {
                ComponentSave leaf = AddComponent(project, "Lines/NestedLeaf", "Container", ("Src", "Container"));
                SetValue(leaf, "Src.Width", "float", 50f);
                leaf.DefaultState!.GetVariableSave("Src.Width")!.ExposedAsName = "LeafW";
                ComponentSave icon = AddComponent(project, "Lines/NestedIcon", "Container", ("SB", leaf.Name));
                icon.Instances.Add(new InstanceSave { Name = "T", BaseType = "Container", ParentContainer = icon });
                icon.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Container", ParentContainer = icon });
                SetValue(icon, "SB.LeafW", "float", 33f);
                icon.DefaultState!.GetVariableSave("SB.LeafW")!.ExposedAsName = "XSB";
                SetValue(icon, "T.Width", "float", 300f);
                SetValue(icon, "Inner.Width", "float", 33f);
                AddLine(icon.DefaultState!, "Inner.VariableReferences", "Width = " + source);
                AddCategory(icon, "Tone", ("T1", new (string, string, object)[] { ("Inner.Width", "float", 300f) }));
                AddLine(icon.Categories[0].States[0], "Inner.VariableReferences", "Width = T.Width");
                AddCategory(icon, "Style", ("P", new (string, string, object)[] { ("Inner.Width", "float", 44f), ("SB.LeafW", "float", 33f) }));
            });
            LoadProjectForFindByName();

            object generatedIcon = ConstructWithDefaults(generated, "NestedIcon" + suffix);
            GraphicalUiElement icon = RootVisual(generatedIcon);
            SetGeneratedState(generatedIcon, "Tone", "T1").ShouldBeNull();
            icon.ApplyState("Style", "P");

            Child(icon, "Inner").Width.ShouldBe(44);
        });
    }

    // Default: Inner.Width = Source.Width. Lined: Inner.Width = Other.Width. The card: One.InnerWidth = Outside.Width.
    private static void AddExposedElements(GumProjectSave project)
    {
        ComponentSave icon = AddComponent(project, "Lines/ExposedIcon", "Container", ("Source", "Container"));
        icon.Instances.Add(new InstanceSave { Name = "Other", BaseType = "Container", ParentContainer = icon });
        icon.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Container", ParentContainer = icon });
        SetValue(icon, "Source.Width", "float", 50f);
        SetValue(icon, "Other.Width", "float", 100f);
        SetValue(icon, "Inner.Width", "float", 50f);
        icon.DefaultState!.GetVariableSave("Inner.Width")!.ExposedAsName = "InnerWidth";
        AddLine(icon.DefaultState!, "Inner.VariableReferences", "Width = Source.Width");
        AddCategory(icon, "Style",
            ("Lined", new (string, string, object)[] { ("Inner.Width", "float", 100f) }),
            ("Plain", new (string, string, object)[] { ("InnerWidth", "float", 44f) }),
            ("Empty", new (string, string, object)[0]));
        AddLine(icon.Categories[0].States[0], "Inner.VariableReferences", "Width = Other.Width");
        AddCard(project, "Lines/ExposedCard", icon.Name, "InnerWidth");
    }

    private static void AddElements(GumProjectSave project)
    {
        AddIcon(project, "Lines/LineIcon");
        SetValue(AddIcon(project, "Lines/LinePicked"), "StyleState", "Style", "Lined");
        AddCard(project, "Lines/LineCard", "Lines/LineIcon", "Height");
    }

    private static void AddCard(GumProjectSave project, string name, string iconName, string variable)
    {
        ComponentSave card = AddComponent(project, name, "Container", ("One", iconName));
        card.Instances.Add(new InstanceSave { Name = "Outside", BaseType = "Container", ParentContainer = card });
        SetValue(card, "Outside.Width", "float", 300f);
        SetValue(card, "One." + variable, "float", 300f);
        AddLine(card.DefaultState!, "One.VariableReferences", variable + " = Outside.Width");
    }

    // Default: Height = Width. Lined: Height = Other.Width.
    private static ComponentSave AddIcon(GumProjectSave project, string name)
    {
        ComponentSave icon = AddComponent(project, name, "Container", ("Other", "Container"));
        SetValue(icon, "Width", "float", 44f);
        SetValue(icon, "Height", "float", 44f);
        SetValue(icon, "Other.Width", "float", 20f);
        AddLine(icon.DefaultState!, "VariableReferences", "Height = Width");
        AddCategory(icon, "Style", ("Lined", new (string, string, object)[] { ("Height", "float", 20f) }));
        AddLine(icon.Categories[0].States[0], "VariableReferences", "Height = Other.Width");
        return icon;
    }

    private static void AddLine(StateSave state, string listName, string line)
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = listName };
        list.Value.Add(line);
        state.VariableLists.Add(list);
    }
}
