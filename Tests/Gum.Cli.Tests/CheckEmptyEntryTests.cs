using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli check</c> on project files with an empty list entry, which XML writes as <c>xsi:nil</c> or as a tag with
/// nothing in it (#9876). An entry Gum cannot use is an error that names the file; one Gum loads stays as it was.
/// </summary>
public class CheckEmptyEntryTests : CheckHandWrittenJsonFileHarness
{
    private const string AttributeInstance = """<Instance Name="Box" BaseType="Container" />""";
    private const string XsiNamespace = """xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" """;

    [Theory]
    [InlineData("Components", "<State><Name>Default</Name><Variable xsi:nil=\"true\" /></State>", "the state \"Default\" has a Variable without a name")]
    [InlineData("Components", "<State><Name>Default</Name><Variable /></State>", "the state \"Default\" has a Variable without a name")]
    [InlineData("Components", "<State><Name>Default</Name><Variable xsi:nil=\"true\" /></State>" + AttributeInstance, "the state \"Default\" has a Variable without a name")]
    [InlineData("Components", "<Category><Name>Look</Name><State><Name>On</Name><Variable xsi:nil=\"true\" /></State></Category>", "the state \"On\" in the category \"Look\" has a Variable without a name")]
    [InlineData("Components", "<Behaviors><ElementBehaviorReference xsi:nil=\"true\" /></Behaviors>", "\"Behaviors\" has an empty entry")]
    [InlineData("Components", "<AnimationFiles><AnimationFile xsi:nil=\"true\" /></AnimationFiles>", "\"AnimationFiles\" has an empty entry")]
    [InlineData("Screens", "<State><Name>Default</Name><Variable xsi:nil=\"true\" /></State>", "the state \"Default\" has a Variable without a name")]
    [InlineData("Screens", "<State><Name>Default</Name><Variable xsi:nil=\"true\" /></State>" + AttributeInstance, "the state \"Default\" has a Variable without a name")]
    [InlineData("Standards", "<State><Name>Default</Name><Variable xsi:nil=\"true\" /></State>", "the state \"Default\" has a Variable without a name")]
    public void Check_ElementWithAnEntryGumCannotUse_IsOneRow_AndTheRestIsChecked(string folder, string body, string expected)
    {
        string project = CreateProject("EmptyEntry");
        (string name, string extension) = AddDamagedElement(project, folder, body);
        AddScreen(project, "Other", null, DefaultState() + Instance("Lost", "Nowhere"));

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(1);
        CheckEntry damaged = run.Entries.Where(entry => entry.Element == name).ShouldHaveSingleItem();
        damaged.Code.ShouldBe("GUM0038");
        damaged.Message.ShouldContain($"{folder}/{name}.{extension}: {expected}");
        run.Entries.Where(entry => entry.Element == "Other").ShouldHaveSingleItem().Message.ShouldContain("Nowhere");
        run.Entries.ShouldNotContain(entry => entry.Code == "GUM0056");
    }

    // A version 1 project reads its element files through a path of its own.
    [Fact]
    public void Check_Version1ElementWithAVariableWithoutAName_IsOneRow()
    {
        string project = Path.Combine(TempDirectory, "Old.gumx");
        File.WriteAllText(project, """
            <GumProjectSave>
              <Version>1</Version>
              <ComponentReference><Name>Holder</Name><ElementType>Component</ElementType></ComponentReference>
            </GumProjectSave>
            """);
        WriteFile(project, "Components", "Holder.gucx", ElementXml("ComponentSave", "Holder", null, DefaultState("<Variable xsi:nil=\"true\" />")));

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(1);
        CheckEntry row = run.Entries.Where(entry => entry.Element == "Holder").ShouldHaveSingleItem();
        row.Code.ShouldBe("GUM0038");
        row.Message.ShouldContain("Components/Holder.gucx: the state \"Default\" has a Variable without a name");
    }

    [Theory]
    [InlineData("ScreenReference", true)]
    [InlineData("ScreenReference", false)]
    [InlineData("ComponentReference", true)]
    [InlineData("ComponentReference", false)]
    [InlineData("StandardElementReference", true)]
    [InlineData("StandardElementReference", false)]
    public void Check_ProjectWithAReferenceWithoutAName_Exits2AndNamesTheFileAndTheEntry(string tag, bool isNil)
    {
        string project = CreateProject("EmptyReference");
        AddReference(project, isNil ? $"<{tag} {XsiNamespace} xsi:nil=\"true\" />" : $"<{tag} />");

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(2);
        run.StandardError.ShouldContain($"EmptyReference.gumx: a {tag} has no name.");
    }

    [Fact]
    public void Check_ProjectWhoseRootIsNil_Exits2AndNamesTheFile()
    {
        string project = CreateProject("NilRoot");
        File.WriteAllText(project, $"<GumProjectSave {XsiNamespace} xsi:nil=\"true\" />");

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(2);
        run.StandardError.ShouldContain("NilRoot.gumx: the file holds null");
    }

    [Fact]
    public void Check_ElementWhoseRootIsNil_IsOneRow()
    {
        string project = CreateProject("NilElement");
        WriteFile(project, "Components", "Holder.gucx", $"<ComponentSave {XsiNamespace} xsi:nil=\"true\" />");
        AddReference(project, """<ComponentReference Name="Holder" />""");

        CheckEntry row = Check(project).Entries.ShouldHaveSingleItem();

        row.Element.ShouldBe("Holder");
        row.Message.ShouldContain("holds null");
    }

    [Theory]
    [InlineData("\"States\":[{\"Name\":\"Default\",\"Variables\":[{\"Name\":null}]}]", "the state \"Default\" has a Variable without a name")]
    [InlineData("\"AnimationFiles\":[null]", "\"AnimationFiles\" has an empty entry")]
    public void Check_JsonElementWithAnEntryGumCannotUse_IsOneRow(string property, string expected)
    {
        string project = CreateJsonProject("EmptyEntryJson");
        AddJsonComponent(project, "Holder", "Container", property);

        CheckEntry row = Check(project).Entries.ShouldHaveSingleItem();

        row.Element.ShouldBe("Holder");
        row.Code.ShouldBe("GUM0038");
        row.Message.ShouldContain("Components/Holder.gucj: " + expected);
    }

    [Theory]
    [InlineData("\"ComponentReferences\":[{\"Name\":null}]", "a ComponentReference has no name")]
    [InlineData("\"ComponentReferences\":[null]", "\"ComponentReferences\" has a null entry")]
    public void Check_JsonProjectWithAnEmptyReference_Exits2AndNamesTheFileAndTheEntry(string property, string expected)
    {
        string project = CreateJsonProject("EmptyReferenceJson");
        File.WriteAllText(project, "{" + property + "}");

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(2);
        run.StandardError.ShouldContain("EmptyReferenceJson.gumj: ");
        run.StandardError.ShouldContain(expected);
    }

    // Each of these loaded before #9876 and still does, with the same rows.
    [Theory]
    [InlineData("Components", "<State xsi:nil=\"true\" />", null)]
    [InlineData("Components", "<Category xsi:nil=\"true\" />", null)]
    [InlineData("Components", "<Category><Name>Look</Name><State xsi:nil=\"true\" /></Category>", null)]
    [InlineData("Components", "<Instance xsi:nil=\"true\" />", "GUM0035")]
    [InlineData("Components", "<Event xsi:nil=\"true\" />", null)]
    [InlineData("Components", "<Behaviors><ElementBehaviorReference /></Behaviors>", "GUM0032")]
    [InlineData("Components", "<Behaviors xsi:nil=\"true\" />", null)]
    [InlineData("Components", "<AnimationFiles><AnimationFile /></AnimationFiles>", null)]
    [InlineData("Components", "<AnimationFiles xsi:nil=\"true\" />", null)]
    [InlineData("Components", "<VariablesHiddenFromInstances><string xsi:nil=\"true\" /></VariablesHiddenFromInstances>", null)]
    [InlineData("Screens", "<State xsi:nil=\"true\" />", null)]
    [InlineData("Screens", "<Category xsi:nil=\"true\" />", null)]
    [InlineData("Screens", "<Instance xsi:nil=\"true\" />", "GUM0035")]
    [InlineData("Screens", "<Event xsi:nil=\"true\" />", null)]
    [InlineData("Screens", "<Behaviors><ElementBehaviorReference xsi:nil=\"true\" /></Behaviors>", null)]
    [InlineData("Standards", "<Behaviors><ElementBehaviorReference xsi:nil=\"true\" /></Behaviors>", null)]
    public void Check_ElementWithAnEmptyEntryGumLoads_LoadsAsBefore(string folder, string body, string? expectedCode)
    {
        string project = CreateProject("LoadedEntry");
        (string name, _) = AddDamagedElement(project, folder, DefaultState() + body);

        CheckRun run = Check(project);

        run.Entries.Select(entry => entry.Code).ShouldBe(expectedCode == null ? [] : [expectedCode]);
        new ProjectLoader().Load(project).Project!.AllElements.ShouldContain(element => element.Name == name);
    }

    [Theory]
    [InlineData("<RequiredInstances><InstanceSave xsi:nil=\"true\" /></RequiredInstances>")]
    [InlineData("<RequiredVariables><Variable xsi:nil=\"true\" /></RequiredVariables>")]
    [InlineData("<Category xsi:nil=\"true\" />")]
    public void Check_BehaviorWithAnEmptyEntry_LoadsAsBefore(string body)
    {
        string project = CreateProject("LoadedBehavior");
        WriteFile(project, "Behaviors", "Clickable.behx", ElementXml("BehaviorSave", "Clickable", null, body));
        AddReference(project, """<BehaviorReference Name="Clickable" />""");

        Check(project).Entries.ShouldBeEmpty();
        new ProjectLoader().Load(project).Project!.Behaviors.ShouldHaveSingleItem().Name.ShouldBe("Clickable");
    }

    [Fact]
    public void Check_ProjectWithAnEmptyBehaviorReference_LoadsAsBefore()
    {
        string project = CreateProject("LoadedReference");
        AddReference(project, $"<BehaviorReference {XsiNamespace} xsi:nil=\"true\" />");

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(0);
        run.Entries.ShouldHaveSingleItem().Code.ShouldBe("GUM0031");
    }

    // A standard element is one the project already lists, so its file is replaced.
    private static (string Name, string Extension) AddDamagedElement(string project, string folder, string body)
    {
        switch (folder)
        {
            case "Components":
                AddComponent(project, "Holder", "Container", body);
                return ("Holder", GumProjectSave.ComponentExtension);
            case "Screens":
                AddScreen(project, "Holder", null, body);
                return ("Holder", GumProjectSave.ScreenExtension);
            default:
                WriteFile(project, folder, "Container.gutx", ElementXml("StandardElementSave", "Container", null, body));
                return ("Container", GumProjectSave.StandardExtension);
        }
    }
}
