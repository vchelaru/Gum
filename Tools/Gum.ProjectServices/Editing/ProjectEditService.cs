using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Gum.DataTypes;
using Gum.ProjectServices.Upgrading;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Why a <see cref="IProjectEditService.Apply"/> call failed.
/// </summary>
public enum ProjectEditFailure
{
    /// <summary>Every operation applied.</summary>
    None,
    /// <summary>The operations file is not valid: bad JSON, an unknown version, op or field, or a missing field.</summary>
    InvalidFile,
    /// <summary>An operation could not apply to the project, such as a missing element or a name the type does not define.</summary>
    OperationFailed
}

/// <summary>
/// The outcome of applying an operations file.
/// </summary>
public class ProjectEditResult
{
    /// <summary>Why the edit failed, or <see cref="ProjectEditFailure.None"/>.</summary>
    public ProjectEditFailure Failure { get; init; }

    /// <summary>What went wrong, naming the operation; empty on success.</summary>
    public string Message { get; init; } = "";

    /// <summary>Whether every operation applied.</summary>
    public bool Succeeded => Failure == ProjectEditFailure.None;

    /// <summary>
    /// The animation, code settings and behavior files the operations changed beyond what the project's save writes.
    /// The caller commits them after the save. Null when the edit failed.
    /// </summary>
    public PendingFileChanges? PendingFiles { get; init; }

    /// <summary>What a <c>setProjectProperty Version</c> operation changes in the game, or null when none raised the version.</summary>
    public ProjectUpgradeReport? UpgradeReport { get; init; }

    /// <summary>
    /// What the operations changed that the user may not expect, one line each: a derived element's own instance
    /// order changed by a move in its base, the references an extraction to a component dropped, and the names a copy got
    /// with what it left behind. Empty when the edit failed.
    /// </summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    /// <summary>The category states the operations stored. Empty when the edit failed.</summary>
    public IReadOnlyList<StoredState> StoredStates { get; init; } = Array.Empty<StoredState>();

    /// <summary>The elements the operations named, including those they created. Empty when the edit failed.</summary>
    public IReadOnlyCollection<ElementSave> NamedElements { get; init; } = Array.Empty<ElementSave>();
}

/// <summary>
/// The JSON value an operation field accepts.
/// </summary>
public enum EditFieldType
{
    /// <summary>A JSON string.</summary>
    String,
    /// <summary>JSON <c>true</c> or <c>false</c>.</summary>
    Bool,
    /// <summary>Any JSON value.</summary>
    Any,
    /// <summary>A JSON array of strings.</summary>
    StringArray,
    /// <summary>A JSON whole number.</summary>
    Integer,
    /// <summary>A JSON number.</summary>
    Number,
    /// <summary>A JSON object that maps variable names to values.</summary>
    Object,
    /// <summary>A JSON string, or an array of them.</summary>
    StringOrArray,
    /// <summary>A JSON array of objects.</summary>
    ObjectArray,
}

/// <summary>
/// A field of an operation and the JSON value it accepts.
/// </summary>
/// <param name="Name">The field's name in the operation object.</param>
/// <param name="Type">The JSON value the field accepts.</param>
public record EditField(string Name, EditFieldType Type)
{
    /// <summary>The type as the schema prints it, such as <c>string</c> or <c>any</c>.</summary>
    public string TypeName => Type switch
    {
        EditFieldType.String => "string",
        EditFieldType.Bool => "bool",
        EditFieldType.StringArray => "string[]",
        EditFieldType.Integer => "int",
        EditFieldType.Number => "number",
        EditFieldType.Object => "object",
        EditFieldType.StringOrArray => "string | string[]",
        EditFieldType.ObjectArray => "object[]",
        _ => "any",
    };
}

/// <summary>
/// An operation the operations file accepts and its fields.
/// </summary>
/// <param name="Op">The operation's <c>op</c> value.</param>
/// <param name="Required">The fields the operation must have.</param>
/// <param name="Optional">The fields the operation may have.</param>
/// <param name="AppliesToStandardElements">Whether the operation's <c>element</c> may be a standard element such as Text.</param>
public record EditOperationSchema(string Op, IReadOnlyList<EditField> Required, IReadOnlyList<EditField> Optional, bool AppliesToStandardElements);

/// <summary>
/// Applies an operations file (<c>{ "version": 1, "operations": [ { "op": ..., ... } ] }</c>) to a loaded project,
/// through the same logic the tool uses for each change. The project must be the one
/// <see cref="ObjectFinder"/> resolves. On failure the project may be partly changed, so the caller discards it.
/// </summary>
public interface IProjectEditService
{
    /// <summary>
    /// Validates the whole file, then applies its operations in order, stopping at the first that fails.
    /// </summary>
    ProjectEditResult Apply(GumProjectSave project, string operationsJson);

    /// <summary>
    /// Every operation <see cref="Apply"/> accepts, with its required and optional fields.
    /// </summary>
    IReadOnlyList<EditOperationSchema> GetOperationSchemas();

    /// <summary>
    /// Every project property the <c>setProjectProperty</c> operation sets, with its value type and allowed values.
    /// </summary>
    IReadOnlyList<ProjectPropertySchema> GetProjectPropertySchemas();
}

/// <inheritdoc/>
public partial class ProjectEditService : IProjectEditService
{
    /// <summary>The operations file format version this service reads.</summary>
    public const int SupportedVersion = 1;

    private sealed record OperationSpec(EditField[] Required, EditField[] Optional, Action<GumProjectSave, JsonElement> Apply, bool StandardElements = false)
    {
        public EditField? Find(string name) =>
            Required.FirstOrDefault(field => field.Name == name) ?? Optional.FirstOrDefault(field => field.Name == name);
    }

    private static EditField[] Strings(params string[] names) =>
        names.Select(name => new EditField(name, EditFieldType.String)).ToArray();

    private static EditField[] Fields(params EditField[] fields) => fields;

    private static EditField Str(string name) => new EditField(name, EditFieldType.String);

    private static readonly EditField[] None = Array.Empty<EditField>();

    private static readonly EditField KeepValues = new EditField("keepValues", EditFieldType.Bool);
    private static readonly EditField AllowHidden = new EditField("allowHidden", EditFieldType.Bool);

    private readonly Dictionary<string, OperationSpec> _operations;
    private readonly IElementCreationLogic _elementCreation;
    private readonly PendingAnimationEdits _pendingAnimations;
    private readonly IInstanceCreationLogic _instanceCreation;
    private readonly IInstanceAddRules _instanceAddRules;
    private readonly IStateCreationLogic _stateCreation;
    private readonly ICategoryVariablePropagator _propagator;
    private readonly ICustomVariableLogic _customVariables;
    private readonly IExposeVariableLogic _exposeVariables;
    private readonly IStateVariableWriter _variableWriter;
    private readonly IVariableDefinedByTypeLogic _variableDefinedByType;
    private readonly IElementNameValidator _nameValidator;
    private readonly VariableValueConverter _values;
    private readonly IInstanceRemovalLogic _instanceRemoval;
    private readonly IStateRemovalLogic _stateRemoval;
    private readonly IVariableRemovalLogic _variableRemoval;
    private readonly IVariableOverrideRemover _overrideRemover;
    private readonly IReferenceFinder _referenceFinder;
    private readonly ICustomVariableTypeChanger _typeChanger;
    private readonly IVariableClearLogic _variableClear;
    private readonly IComponentExtractionLogic _componentExtraction;
    private readonly IMovedInstanceReferenceDropLogic _movedReferenceDrop;
    private readonly IElementRemovalLogic _elementRemoval;
    private readonly IVariableReferenceValidator _referenceValidator;
    private readonly IVariableReferenceCascade _referenceCascade;
    private readonly IComponentBehaviorLogic _componentBehaviors;
    private readonly IInheritanceSync _inheritanceSync;
    private readonly IInstanceCopyLogic _instanceCopy;
    private readonly PastedReferenceFinder _pastedReferences = new PastedReferenceFinder();
    private readonly ReorderEditOperations _reorder;
    private readonly IBaseTypeChangeLogic _baseTypeChange;
    private readonly ContainedTypeRule _containedTypeRule;
    private readonly ParentRule _parentRule;
    private readonly DefaultSlotRule _defaultSlotRule;
    private readonly InstancePropertyLogic _instanceProperties = new InstancePropertyLogic();
    private readonly IProjectUpgradeChecker _upgradeChecker = new ProjectUpgradeChecker();
    private ProjectUpgradeReport? _upgradeReport;
    private readonly List<string> _extractionNotes = new List<string>();
    private readonly EditedValueNotes _valueNotes = new EditedValueNotes();
    private bool _setsOversampling;

    public ProjectEditService(
        IElementCreationLogic elementCreation,
        IInstanceCreationLogic instanceCreation,
        IInstanceAddRules instanceAddRules,
        IStateCreationLogic stateCreation,
        ICategoryVariablePropagator propagator,
        ICustomVariableLogic customVariables,
        IExposeVariableLogic exposeVariables,
        IStateVariableWriter variableWriter,
        IVariableDefinedByTypeLogic variableDefinedByType,
        IElementNameValidator nameValidator,
        ITypeResolver typeResolver,
        IInstanceRemovalLogic instanceRemoval,
        IStateRemovalLogic stateRemoval,
        IVariableRemovalLogic variableRemoval,
        IVariableOverrideRemover overrideRemover,
        IReferenceFinder referenceFinder,
        IVariableClearLogic variableClear,
        IComponentExtractionLogic componentExtraction,
        IMovedInstanceReferenceDropLogic movedReferenceDrop,
        IElementRemovalLogic elementRemoval,
        IVariableReferenceValidator referenceValidator,
        IVariableReferenceCascade referenceCascade,
        IInheritanceSync inheritanceSync,
        IBaseTypeChangeLogic baseTypeChange,
        IInstanceCopyLogic instanceCopy,
        AnimationEditOperations animationOperations)
    {
        _reorder = new ReorderEditOperations(inheritanceSync, stateRemoval, propagator, nameValidator);
        _elementCreation = elementCreation;
        _pendingAnimations = animationOperations.Pending;
        _instanceCreation = instanceCreation;
        _instanceAddRules = instanceAddRules;
        _stateCreation = stateCreation;
        _propagator = propagator;
        _customVariables = customVariables;
        _exposeVariables = exposeVariables;
        _variableWriter = variableWriter;
        _variableDefinedByType = variableDefinedByType;
        _nameValidator = nameValidator;
        _values = new VariableValueConverter(variableDefinedByType, typeResolver);
        _instanceRemoval = instanceRemoval;
        _stateRemoval = stateRemoval;
        _variableRemoval = variableRemoval;
        _overrideRemover = overrideRemover;
        _referenceFinder = referenceFinder;
        _typeChanger = new CustomVariableTypeChanger(referenceFinder);
        _variableClear = variableClear;
        _componentExtraction = componentExtraction;
        _movedReferenceDrop = movedReferenceDrop;
        _elementRemoval = elementRemoval;
        _referenceValidator = referenceValidator;
        _referenceCascade = referenceCascade;
        _componentBehaviors = new ComponentBehaviorLogic(stateCreation, propagator);
        _inheritanceSync = inheritanceSync;
        _baseTypeChange = baseTypeChange;
        _instanceCopy = instanceCopy;
        _containedTypeRule = new ContainedTypeRule();
        _parentRule = new ParentRule();
        _defaultSlotRule = new DefaultSlotRule();

        _operations = new Dictionary<string, OperationSpec>
        {
            ["addScreen"] = new(Strings("name"), None, AddScreen),
            ["addComponent"] = new(Strings("name"), Strings("baseType"), AddComponent),
            ["addInstance"] = new(Strings("element", "name", "type"), Fields(Str("parent"), Values, Anchor, Dock, Margin, Children), DerivingMovedInstances(AddInstance)),
            ["addVariable"] = new(Strings("element", "name", "type"), Fields(new EditField("value", EditFieldType.Any)), AddVariable),
            ["setVariable"] = new(Fields(Str("element"), Str("name"), new EditField("value", EditFieldType.Any)),
                Fields(Str("state"), Str("category"), AllowHidden), SetVariable, StandardElements: true),
            ["setVariables"] = new(Strings("element"),
                Fields(Instances, Values, Add, Multiply, Anchor, Dock, Margin, Str("state"), Str("category"), AllowHidden), SetVariables, StandardElements: true),
            ["addCategory"] = new(Strings("element", "name"), None, AddCategory, StandardElements: true),
            ["addState"] = new(Strings("element", "name"), Strings("category"), AddState, StandardElements: true),
            ["exposeVariable"] = new(Strings("element", "instance", "variable", "name"), None, ExposeVariable),
            ["unexposeVariable"] = new(Strings("element", "name"), Fields(KeepValues), UnexposeVariable),
            ["setVariableType"] = new(Strings("element", "name", "type"), None, SetVariableType),
            ["moveInstance"] = new(Strings("element", "name"), Fields(Str("before"), Str("after"),
                new EditField("toFront", EditFieldType.Bool), new EditField("toBack", EditFieldType.Bool),
                new EditField("index", EditFieldType.Integer)), DerivingMovedInstances(_reorder.MoveInstance)),
            ["copyInstance"] = new(Fields(Str("element"), Instances),
                Fields(Str("toElement"), NewName, Str("parent"), Str("state"), Str("category"), Values, Add, Multiply, Anchor, Dock, Margin), CopyInstance),
            ["moveInstanceToElement"] = new(Fields(Str("element"), Instances, Str("toElement")),
                Fields(NewName, Str("parent"), Str("state"), Str("category"), Values, Add, Multiply, Anchor, Dock, Margin), MoveInstanceToElement),
            ["moveState"] = new(Strings("element", "name"), Fields(Str("category"), Str("toCategory"), Str("before"), Str("after"),
                new EditField("toStart", EditFieldType.Bool), new EditField("toEnd", EditFieldType.Bool)), _reorder.MoveState),
            ["removeScreen"] = new(Strings("name"), None, RemoveScreen),
            ["removeComponent"] = new(Strings("name"), None, RemoveComponent),
            ["removeStandard"] = new(Strings("name"), None, RemoveStandard),
            ["duplicateScreen"] = new(Strings("name", "newName"), None, DuplicateScreen),
            ["duplicateComponent"] = new(Strings("name", "newName"), None, DuplicateComponent),
            ["addBehavior"] = new(Strings("element", "behavior"), None, AddBehavior),
            ["removeBehavior"] = new(Strings("element", "behavior"), None, RemoveBehavior),
            ["removeInstance"] = new(Strings("element", "name"), Fields(new EditField("withChildren", EditFieldType.Bool)), DerivingMovedInstances(RemoveInstance)),
            ["removeState"] = new(Strings("element", "name"), Strings("category"), RemoveState, StandardElements: true),
            ["removeCategory"] = new(Strings("element", "name"), None, RemoveCategory, StandardElements: true),
            ["removeVariable"] = new(Strings("element", "name"), None, RemoveVariable),
            ["clearVariable"] = new(Strings("element", "name"), Strings("state", "category"), ClearVariable, StandardElements: true),
            ["extractToComponent"] = new(Fields(Str("element"), Str("instance"), Str("name"), new EditField("replace", EditFieldType.Bool)),
                None, DerivingMovedInstances(ExtractToComponent)),
            ["setVariableReferences"] = new(Fields(Str("element"), new EditField("lines", EditFieldType.StringArray)),
                Fields(Str("instance"), Str("state"), Str("category"), AllowHidden), SetVariableReferences, StandardElements: true),
            ["renameElement"] = new(Strings("name", "newName"), None, RenameElement),
            ["renameInstance"] = new(Strings("element", "name", "newName"), None, RenameInstance),
            ["renameState"] = new(Strings("element", "name", "newName"), Strings("category"), RenameState),
            ["renameCategory"] = new(Strings("element", "name", "newName"), None, RenameCategory),
            ["renameVariable"] = new(Strings("element", "name", "newName"), None, RenameVariable),
            ["renameBehavior"] = new(Strings("name", "newName"), None, RenameBehavior),
            ["setBaseType"] = new(Strings("element", "baseType"), Strings("instance"), DerivingMovedInstances(SetBaseType)),
            ["setInstanceProperty"] = new(Fields(Str("element"), Str("instance"), Str("property"), new EditField("value", EditFieldType.Bool)), None, SetInstanceProperty),
            ["setProjectProperty"] = new(Fields(Str("name"), new EditField("value", EditFieldType.Any)), None, SetProjectProperty),
            ["addAnimation"] = new(Strings("element", "name"), Fields(new EditField("loops", EditFieldType.Bool)), animationOperations.AddAnimation),
            ["removeAnimation"] = new(Strings("element", "name"), None, animationOperations.RemoveAnimation),
            ["setAnimationLoops"] = new(Fields(Str("element"), Str("animation"), new EditField("loops", EditFieldType.Bool)), None, animationOperations.SetAnimationLoops),
            ["addKeyframe"] = new(Fields(Str("element"), Str("animation"), Str("state"), new EditField("time", EditFieldType.Any)),
                Strings("interpolation", "easing"), animationOperations.AddKeyframe),
            ["removeKeyframe"] = new(Fields(Str("element"), Str("animation"), Str("state"), new EditField("time", EditFieldType.Any)), None, animationOperations.RemoveKeyframe),
        };
    }

    /// <inheritdoc/>
    public IReadOnlyList<ProjectPropertySchema> GetProjectPropertySchemas() => ProjectPropertySetter.GetSchemas();

    /// <inheritdoc/>
    public IReadOnlyList<EditOperationSchema> GetOperationSchemas() =>
        _operations.Select(pair => new EditOperationSchema(pair.Key, pair.Value.Required, pair.Value.Optional, pair.Value.StandardElements)).ToList();

    /// <inheritdoc/>
    public ProjectEditResult Apply(GumProjectSave project, string operationsJson)
    {
        StartRenames(project);
        _upgradeReport = null;
        _reorder.ClearNotes();
        _extractionNotes.Clear();
        _copyNotes.Clear();
        _valueNotes.Clear();
        _setsOversampling = false;
        _namedElements.Clear();
        _colorSets.Clear();
        _colorUses.Clear();
        List<(string Path, string Op, JsonElement Operation)> operations;
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(operationsJson);
        }
        catch (JsonException ex)
        {
            return Fail(ProjectEditFailure.InvalidFile, $"The operations file is not valid JSON: {ex.Message}");
        }

        using (document)
        {
            if ((ReadOperations(document.RootElement, out operations) ?? ReadColorSets(document.RootElement)) is { } fileError)
            {
                return Fail(ProjectEditFailure.InvalidFile, fileError);
            }

            _editsAnimations = operations.Any(item => AnimationOps.Contains(item.Op));
            if (GetWhyCannotMixRenamesAndAnimations(operations.Select(item => item.Op)) is { } whyNot)
            {
                return Fail(ProjectEditFailure.OperationFailed, whyNot);
            }

            try
            {
                AddColorsToStyles(project);
            }
            catch (EditException ex)
            {
                return Fail(ProjectEditFailure.OperationFailed, $"{ColorSetsField}: {ex.Message}");
            }

            for (int i = 0; i < operations.Count; i++)
            {
                try
                {
                    OperationSpec spec = _operations[operations[i].Op];
                    RefuseStandardElement(project, operations[i].Op, spec, operations[i].Operation);
                    ApplyAndCompleteCategories(project, spec, operations[i].Operation);
                    LinkUsedColors(project);
                    AddNamedElements(project, operations[i].Op, operations[i].Operation);
                }
                catch (EditException ex)
                {
                    return Fail(ProjectEditFailure.OperationFailed, $"{Describe(operations[i].Path, operations[i].Op, operations[i].Operation, ex.VariableName)}: {ex.Message}");
                }
            }
        }

        return new ProjectEditResult { PendingFiles = _pendingFiles, UpgradeReport = _upgradeReport, Notes = _reorder.Notes.Concat(_extractionNotes).Concat(_copyNotes).Concat(_valueNotes.GetLines(project)).Concat(GetOversamplingNote(project)).ToList(), StoredStates = _valueNotes.GetStoredStates(project), NamedElements = _namedElements.ToList() };
    }

    // Every op that edits a state names its element, so the categories' missing variables are set here for all of them,
    // as the tool does when it records or saves an edit.
    private void ApplyAndCompleteCategories(GumProjectSave project, OperationSpec spec, JsonElement operation)
    {
        ElementSave? element = operation.TryGetProperty("element", out JsonElement name)
            ? ProjectElementFinder.Find(project, name.GetString()!)
            : null;
        ElementSave? before = element == null ? null : CopyForCategoryEdits(element);

        spec.Apply(project, operation);

        if (element != null && before != null)
        {
            _propagator.CompleteEditedCategories(element, before);
        }
    }

    // Holds what CompleteEditedCategories compares. ElementSave.Clone round trips the whole element through XML,
    // which is too slow to run for every op of a large file.
    private static ElementSave CopyForCategoryEdits(ElementSave element)
    {
        ComponentSave copy = new ComponentSave { Name = element.Name };
        copy.States.AddRange(element.States.Select(state => state.Clone()));
        copy.Categories.AddRange(element.Categories.Select(category => category.Clone()));
        copy.Instances.AddRange(element.Instances.Select(instance => new InstanceSave { Name = instance.Name }));
        return copy;
    }

    // An op that works on instances or custom variables has nothing to do on a standard element.
    private static void RefuseStandardElement(GumProjectSave project, string op, OperationSpec spec, JsonElement operation)
    {
        if (!spec.StandardElements
            && operation.TryGetProperty("element", out JsonElement element)
            && ProjectElementFinder.Find(project, element.GetString()!) is StandardElementSave standard)
        {
            throw new EditException(
                $"\"{standard.Name}\" is a standard element, which has no instances or custom variables. Apply {op} to a Screen or Component.");
        }
    }

    private static ProjectEditResult Fail(ProjectEditFailure failure, string message) =>
        new ProjectEditResult { Failure = failure, Message = message };

    private string? ReadOperations(JsonElement root, out List<(string Path, string Op, JsonElement Operation)> operations)
    {
        operations = new List<(string, string, JsonElement)>();
        if (root.ValueKind != JsonValueKind.Object)
        {
            return "The operations file must be a JSON object with \"version\" and \"operations\".";
        }

        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (property.Name is not ("version" or "operations" or ColorSetsField))
            {
                return $"The operations file has an unknown field \"{property.Name}\".";
            }
        }

        if (!root.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number
            || !version.TryGetInt32(out int versionNumber))
        {
            return "The operations file needs a numeric \"version\".";
        }
        if (versionNumber != SupportedVersion)
        {
            return $"The operations file has version {versionNumber}; this gumcli reads version {SupportedVersion}.";
        }

        if (!root.TryGetProperty("operations", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return "The operations file needs an \"operations\" array.";
        }

        int index = 0;
        foreach (JsonElement operation in list.EnumerateArray())
        {
            if (ReadOperation($"operations[{index}]", operation, operations) is { } error)
            {
                return error;
            }
            index++;
        }
        return null;
    }

    // The operation with the names it edits: operations[3] (setVariables "Hud" "Play.Width").
    private static string Describe(string path, string op, JsonElement operation, string? variableName)
    {
        if (op == "")
        {
            return path;
        }
        string[] fields = variableName == null ? new[] { "element", "animation", "instance", "variable", "name" } : new[] { "element" };
        IEnumerable<string> names = fields
            .Select(field => operation.TryGetProperty(field, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null)
            .Append(variableName)
            .Where(name => name != null)
            .Select(name => $" \"{name}\"");
        return $"{path} ({op}{string.Concat(names)})";
    }

    private string? ValidateOperation(JsonElement operation, out string op)
    {
        op = "";
        if (operation.ValueKind != JsonValueKind.Object)
        {
            return "an operation must be a JSON object.";
        }
        if (!operation.TryGetProperty("op", out JsonElement opElement) || opElement.ValueKind != JsonValueKind.String)
        {
            return "an operation needs an \"op\" string.";
        }
        op = opElement.GetString()!;
        if (!_operations.TryGetValue(op, out OperationSpec? spec))
        {
            return $"unknown op \"{op}\".";
        }

        foreach (JsonProperty property in operation.EnumerateObject())
        {
            if (property.Name == "op")
            {
                continue;
            }
            EditField? field = spec.Find(property.Name);
            if (field == null)
            {
                return $"{op} has an unknown field \"{property.Name}\".";
            }
            if (field.Type == EditFieldType.Bool && property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return $"{op}'s \"{property.Name}\" must be true or false.";
            }
            if (field.Type == EditFieldType.String && property.Value.ValueKind != JsonValueKind.String)
            {
                return $"{op}'s \"{property.Name}\" must be a string.";
            }
            if (field.Type == EditFieldType.Integer
                && (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out _)))
            {
                return $"{op}'s \"{property.Name}\" must be a whole number.";
            }
            if (field.Type == EditFieldType.StringArray && !IsStringArray(property.Value))
            {
                return $"{op}'s \"{property.Name}\" must be an array of strings.";
            }
            if (field.Type == EditFieldType.StringOrArray && property.Value.ValueKind != JsonValueKind.String && !IsStringArray(property.Value))
            {
                return $"{op}'s \"{property.Name}\" must be a string or an array of strings.";
            }
            if (field.Type == EditFieldType.ObjectArray
                && (property.Value.ValueKind != JsonValueKind.Array || property.Value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.Object)))
            {
                return $"{op}'s \"{property.Name}\" must be an array of objects.";
            }
            if (field.Type == EditFieldType.Number && property.Value.ValueKind != JsonValueKind.Number)
            {
                return $"{op}'s \"{property.Name}\" must be a number.";
            }
            if (field.Type == EditFieldType.Object && property.Value.ValueKind != JsonValueKind.Object)
            {
                return $"{op}'s \"{property.Name}\" must be an object of variable names and values.";
            }
            // These would apply without changing anything, or change one instance twice.
            if (field.Type == EditFieldType.Object && !property.Value.EnumerateObject().Any())
            {
                return $"{op}'s \"{property.Name}\" is empty.";
            }
            if (field.Type == EditFieldType.StringOrArray && property.Value.ValueKind == JsonValueKind.Array)
            {
                List<string> names = property.Value.EnumerateArray().Select(item => item.GetString()!).ToList();
                if (names.Count == 0)
                {
                    return $"{op}'s \"{property.Name}\" is empty.";
                }
                if (names.GroupBy(name => name).FirstOrDefault(group => group.Count() > 1) is { } repeated)
                {
                    return $"{op}'s \"{property.Name}\" lists \"{repeated.Key}\" twice.";
                }
            }
        }
        foreach (EditField required in spec.Required)
        {
            if (!operation.TryGetProperty(required.Name, out _))
            {
                return $"{op} needs \"{required.Name}\".";
            }
        }
        return null;
    }

    private static bool IsStringArray(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String);

    #region Operations

    private void AddScreen(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "name");
        ValidateNewElementName(name);
        ScreenSave screen = new ScreenSave { Name = name };
        _elementCreation.AddScreen(project, screen);
        UnlistRemovedSidecar(project, screen);
    }

    private void AddComponent(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "name");
        ValidateNewElementName(name);
        ComponentSave component = new ComponentSave();
        _elementCreation.PrepareNewComponent(component, name, GetOptionalString(operation, "baseType") ?? "Container");
        _elementCreation.AddComponent(project, component);
        UnlistRemovedSidecar(project, component);
        _inheritanceSync.ReplaceInheritedInstances(component);
    }

    private void AddInstance(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string name = GetString(operation, "name");
        string type = GetString(operation, "type");
        if (!_nameValidator.IsInstanceNameValid(name, null, element, out string? whyNotValid))
        {
            throw new EditException(whyNotValid);
        }
        // A type the project lacks is left to the error check, which reports it like check does.
        if (ObjectFinder.Self.GetElementSave(type) is { } typeElement
            && _instanceAddRules.GetWhyCannotAdd(typeElement, element) is { } whyCannotAdd)
        {
            throw new EditException(whyCannotAdd);
        }

        InstanceSave instance = new InstanceSave { Name = name, BaseType = type, ParentContainer = element };
        string? parentName = GetOptionalString(operation, "parent");
        // A slot path ("Tabs.ContentPanelInstance") or a missing instance is kept as it is; the error check reports the missing one.
        if (parentName != null && element.GetInstance(parentName) is { } parent)
        {
            parentName = _defaultSlotRule.GetParentName(parent);
        }
        RefuseParent(element, element.GetDefaultStateOrThrow(), instance, parentName);
        _instanceCreation.AddInstance(element, instance, parentName, desiredIndex: null);
        _inheritanceSync.AddInstance(element, instance);
        // A later edit derives only the instances it names, so the new one derives its lines from its parent now (#8753).
        if (element.DefaultState is { } defaultState)
        {
            BehaviorToolOnlyReferencesApplier.ApplyToInstance(element, instance, defaultState);
        }
        SetValues(project, element, element.GetDefaultStateOrThrow(), category: null, name, operation);
    }

    private void AddVariable(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string name = GetString(operation, "name");
        string type = GetCustomVariableType(operation);
        // Checked before the name rules, which refuse the same name without saying the variable can be set.
        if (_variableDefinedByType.GetIfVariableIsDefinedByType(name, element))
        {
            throw new EditException($"\"{element.Name}\" already has a variable named \"{name}\"; use setVariable to set it.");
        }
        if (!_nameValidator.IsVariableNameValid(name, element, null, out string? whyNotValid))
        {
            throw new EditException(whyNotValid);
        }

        object? value = operation.TryGetProperty("value", out JsonElement valueElement)
            ? _values.ConvertValue(valueElement, type, name)
            : _customVariables.GetDefaultValue(type);
        _customVariables.AddCustomVariable(element, name, type, value);
    }

    private void SetVariable(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string requestedName = GetString(operation, "name");
        (StateSave state, StateSaveCategory? category) = GetState(element, operation);
        SetValue(project, element, state, category, requestedName, operation.GetProperty("value"), GetOptionalBool(operation, AllowHidden.Name));
    }

    // getValue takes the stored variable's name and type.
    private void SetVariable(GumProjectSave project, ElementSave element, StateSave state, StateSaveCategory? category, string requestedName,
        Func<string, string, object?> getValue, bool allowHidden, EditedValueNote note) =>
        NameInErrors(requestedName, () =>
        {
            SetNamedVariable(project, element, state, category, requestedName, getValue, allowHidden, note);
            return true;
        });

    // An operation that sets several variables says which one failed.
    private static T NameInErrors<T>(string variableName, Func<T> apply)
    {
        try
        {
            return apply();
        }
        catch (EditException ex)
        {
            ex.VariableName ??= variableName;
            throw;
        }
    }

    private void SetNamedVariable(GumProjectSave project, ElementSave element, StateSave state, StateSaveCategory? category, string requestedName,
        Func<string, string, object?> getValue, bool allowHidden, EditedValueNote note)
    {
        (string variableName, InstanceSave? instance) = _values.ResolveVariable(element, requestedName, "set");
        // An exposed name is the element's own row, which the tool shows.
        if (!allowHidden && instance != null && VariableSave.GetSourceObject(requestedName) != null)
        {
            RefuseHiddenVariable(instance, VariableSave.GetRootName(variableName));
        }
        RefuseLockedVariable(element, instance, state, requestedName, variableName, isClear: false);
        if (category != null && OwnCategorySelector.IsOwnSelector(element, state, variableName))
        {
            throw new EditException($"\"{requestedName}\" picks a state of \"{category.Name}\", so a state of \"{category.Name}\" cannot set it (GUM0003).");
        }

        ElementSave? typeElement = instance == null ? element : ObjectFinder.Self.GetElementSave(instance);
        if (typeElement != null
            && StandardVariableVersionGate.GetVersionNeeded(typeElement, VariableSave.GetRootName(variableName)) is int versionNeeded)
        {
            throw new EditException($"{requestedName} needs project version {versionNeeded} (the project is at {project.Version}). "
                + $"Raise it with setProjectProperty Version.");
        }

        string type = _values.ResolveType(_variableWriter, element, state, variableName)
            ?? throw new EditException($"The type of \"{requestedName}\" could not be found.");
        object? value = getValue(variableName, type);
        VariableBehindName behind = new VariableBehindName(VariableSave.GetRootName(variableName), instance);
        value = GetStoredFile(project, behind, value, requestedName);
        RefuseChannelOutOfRange(element, behind, value, requestedName);

        if (variableName == DefaultSlotRule.VariableName)
        {
            RefuseDefaultSlot(element, category, value as string);
        }
        if (instance != null && _parentRule.GetWhyCannotContain(instance, VariableSave.GetRootName(variableName), state, value as string) is { } whyNot)
        {
            throw new EditException(whyNot);
        }

        IReadOnlyDictionary<ElementSave, ElementSave>? before = CopyIfParent(element, variableName);
        Dictionary<string, object?> valuesBefore = VariableReferenceCascade.SnapshotValues(state);
        if (note != EditedValueNote.None)
        {
            _valueNotes.Add(element, state, instance, variableName,
                note == EditedValueNote.Change ? state.GetValueRecursive(variableName) : null);
        }
        object? oldValue = state.GetValueRecursive(variableName);
        _variableWriter.SetVariable(element, state, variableName, value, instance, fallbackType: type);
        if (category != null)
        {
            _propagator.PropagateVariablesInCategory(variableName, element, category.States);
        }
        SetFollowingValues(project, element, state, category, instance, variableName, behind, value, oldValue);
        ReactToEdit(element, state, valuesBefore, instance, variableName, keepsValue: allowHidden);
        DeriveMovedInstances(element, before);

        // The behavior's line ran over the value just set.
        if (!allowHidden && value != null && state == element.DefaultState
            && !ElementSaveExtensions.ValueEquality(state.GetValueRecursive(variableName), value)
            && HiddenInstanceVariable.GetWhyComputed(element, instance, variableName, requestedName) is { } whyComputed)
        {
            throw new EditException(whyComputed);
        }
    }

    // Drawing wraps such a value, and the Variables tab's sliders and color picker cannot give one.
    private static void RefuseChannelOutOfRange(ElementSave element, VariableBehindName behind, object? value, string requestedName)
    {
        if (value is not int channel || (channel >= ColorChannel.Minimum && channel <= ColorChannel.Maximum)
            || !ColorChannel.IsChannel(behind.RootName))
        {
            return;
        }
        // A custom variable can have a channel's name.
        StandardElementSave? standard = behind.Instance == null
            ? ObjectFinder.Self.GetRootStandardElementSave(element)
            : ObjectFinder.Self.GetRootStandardElementSave(behind.Instance);
        if (standard?.DefaultState?.GetVariableSave(behind.RootName) != null)
        {
            throw new EditException($"\"{requestedName}\" cannot be {channel}. A color value goes from {ColorChannel.Minimum} to {ColorChannel.Maximum}.");
        }
    }

    private void RefuseParent(ElementSave element, StateSave state, InstanceSave instance, string? parentName)
    {
        if (_containedTypeRule.GetWhyCannotContain(element, state, parentName, instance.Name, instance.BaseType) is { } whyNot)
        {
            throw new EditException(whyNot);
        }
    }

    private static void RefuseLockedVariable(ElementSave element, InstanceSave? instance, StateSave state, string requestedName,
        string variableName, bool isClear)
    {
        // An exposed name is the element's own row, which a locked instance leaves editable.
        InstanceSave? editedInstance = VariableSave.GetSourceObject(requestedName) == null ? null : instance;
        string editedName = editedInstance == null ? requestedName : VariableSave.GetRootName(variableName);
        VariableLocks locks = new VariableLocks(element, editedInstance, state);
        if ((isClear ? locks.FindForClear(editedName) : locks.Find(editedName)) is { } locked)
        {
            throw LockedVariable(requestedName, locked, isClear);
        }
    }

    private static EditException LockedVariable(string requestedName, VariableLock locked, bool isClear = false) =>
        new EditException($"\"{requestedName}\" can't be {(isClear ? "cleared" : "set")}: {locked.Describe()}");

    // The Variables tab shows every row but Locked read-only on such an instance.
    private static void RefuseLockedInstance(InstanceSave instance, string whatFails)
    {
        if (instance.Locked)
        {
            throw new EditException($"{whatFails}: {new VariableLock(LockedInstance: instance).Describe()}");
        }
    }

    // The tool's Default Slot row lists the component's instances, and is read-only outside the default state.
    private static void RefuseDefaultSlot(ElementSave element, StateSaveCategory? category, string? slotName)
    {
        if (category != null)
        {
            throw new EditException($"\"{DefaultSlotRule.VariableName}\" can only be set in the default state.");
        }
        if (!string.IsNullOrEmpty(slotName) && element.GetInstance(slotName) == null)
        {
            throw new EditException($"\"{element.Name}\" has no instance named \"{slotName}\".");
        }
    }

    private static void RefuseHiddenVariable(InstanceSave instance, string rootName)
    {
        if (HiddenInstanceVariable.GetWhyCannotSet(instance, rootName) is { } whyNot)
        {
            throw new EditException(whyNot);
        }
    }

    // The reaction the tool runs after a typed edit, without the canvas, so no row that reads the edit is left
    // holding a stale value.
    private void ReactToEdit(ElementSave element, StateSave state, Dictionary<string, object?> valuesBefore,
        InstanceSave? instance, string qualifiedName, bool keepsValue = false) =>
        // ResolveVariable returns an instance variable already qualified ("Instance.Width").
        ReactToEdit(element, state, valuesBefore,
            new EditedMember(instance, VariableSave.GetRootName(qualifiedName), qualifiedName, KeepsValue: keepsValue));

    private void ReactToEdit(ElementSave element, StateSave state, Dictionary<string, object?> valuesBefore, params EditedMember[] edits)
    {
        Dictionary<string, object?> editedValues = VariableReferenceCascade.SnapshotValues(state);
        EditReaction reaction = _referenceCascade.ReactToEdit(element, state, valuesBefore, edits, _ => null);
        _valueNotes.AddReaction(element, state, editedValues, edits);
        SiblingDependentReferences.ApplyEditToDependentElements(element, state, edits, reaction.ChangedNames,
            valuesBefore, _referenceCascade, _ => null);
    }

    private Action<GumProjectSave, JsonElement> DerivingMovedInstances(Action<GumProjectSave, JsonElement> apply) =>
        (project, operation) =>
        {
            ElementSave element = GetElement(project, operation);
            IReadOnlyDictionary<ElementSave, ElementSave> before = SiblingDependentReferences.CopyBeforeEdit(element);
            apply(project, operation);
            DeriveMovedInstances(element, before);
        };

    private static IReadOnlyDictionary<ElementSave, ElementSave>? CopyIfParent(ElementSave element, string variableName) =>
        VariableSave.GetRootName(variableName) == "Parent" ? SiblingDependentReferences.CopyBeforeEdit(element) : null;

    // Re-applies what reads the place of an instance that moved, here and in the elements that inherit from this one, then
    // what reads the values that wrote. before is null when the edit cannot move an instance.
    private void DeriveMovedInstances(ElementSave element, IReadOnlyDictionary<ElementSave, ElementSave>? before)
    {
        if (before != null)
        {
            SiblingDependentReferences.ApplyWithInheritingElements(element, item => before.GetValueOrDefault(item),
                _referenceCascade, _ => null, onlyMovedInstances: true);
        }
    }

    private void AddCategory(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string name = GetString(operation, "name");
        if (!_nameValidator.IsCategoryNameValid(name, element, out string? whyNotValid))
        {
            throw new EditException(whyNotValid);
        }
        StateSaveCategory category = _stateCreation.AddCategory(element, name);
        _stateCreation.AddCategoryStateVariable(element, category.Name);
    }

    private void AddState(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string name = GetString(operation, "name");
        StateSaveCategory? category = null;
        if (GetOptionalString(operation, "category") is { } categoryName)
        {
            category = GetCategory(element, categoryName);
        }
        if (!_nameValidator.IsStateNameValid(name, category, null, out string? whyNotValid))
        {
            throw new EditException(whyNotValid);
        }

        _stateCreation.AddState(element, category, new StateSave { Name = name }, desiredIndex: null);
        if (category != null)
        {
            _propagator.PropagateAllVariablesInCategory(element, category);
        }
    }

    private void ExposeVariable(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string instanceName = GetString(operation, "instance");
        string rootName = GetString(operation, "variable");
        string exposedName = GetString(operation, "name");
        InstanceSave instance = element.GetInstance(instanceName)
            ?? throw new EditException($"\"{element.Name}\" has no instance named \"{instanceName}\".");

        VariableSave? existing = element.DefaultState?.GetVariableSave(instanceName + "." + rootName);
        if (existing == null && _exposeVariables.GetUnauthoredVariableType(instance, rootName, element) == null)
        {
            throw new EditException($"\"{instanceName}\" has no variable named \"{rootName}\" to expose.");
        }
        if (existing?.ExposedAsName == exposedName)
        {
            // So a script can be run twice.
            return;
        }
        if (!string.IsNullOrEmpty(existing?.ExposedAsName))
        {
            throw new EditException($"\"{instanceName}.{rootName}\" is already exposed as \"{existing.ExposedAsName}\"; use renameVariable to rename it.");
        }
        if (!_nameValidator.IsVariableNameValid(exposedName, element, existing, out string? whyNotValid))
        {
            throw new EditException(whyNotValid);
        }

        _exposeVariables.Expose(element, instance, rootName, exposedName);
    }

    // Like the tool's Un-expose with "clear values": the values other elements set through the exposed name go too.
    private void UnexposeVariable(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string exposedName = GetString(operation, "name");
        VariableSave variable = element.GetDefaultStateOrThrow().Variables
            .FirstOrDefault(item => item.ExposedAsName == exposedName)
            ?? throw new EditException($"\"{element.Name}\" has no variable exposed as \"{exposedName}\".");

        if (_exposeVariables.GetWhyCannotUnexpose(element, variable, out List<VariableChange> valuesToClear) is { } whyNot)
        {
            throw new EditException(whyNot);
        }

        _exposeVariables.Unexpose(element, variable);
        if (!GetOptionalBool(operation, KeepValues.Name))
        {
            _overrideRemover.Remove(valuesToClear);
        }
    }

    private void SetVariableType(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string name = GetString(operation, "name");
        VariableSave variable = GetCustomVariable(element, name);
        string type = GetCustomVariableType(operation);
        if (variable.Type == type)
        {
            throw new EditException($"\"{name}\" already has the type {type}.");
        }

        if (_typeChanger.GetWhyCannotChangeType(element, variable) is { } whyNot)
        {
            throw new EditException($"{whyNot}\n\nRemove the line with setVariableReferences first, and add it again after.");
        }

        foreach (ClearedValue cleared in _typeChanger.ChangeType(element, variable, name, type, new HashSet<ElementSave>()))
        {
            _valueNotes.AddCleared(cleared, type);
        }
    }

    private static VariableSave GetCustomVariable(ElementSave element, string name) =>
        element.GetDefaultStateOrThrow().Variables.FirstOrDefault(item => item.Name == name && item.IsCustomVariable)
            ?? throw new EditException($"\"{element.Name}\" has no custom variable named \"{name}\".");

    private string GetCustomVariableType(JsonElement operation)
    {
        string type = GetString(operation, "type");
        return _customVariables.AvailableTypes.Contains(type)
            ? type
            : throw new EditException($"\"{type}\" is not a type a custom variable can have. Use one of: {string.Join(", ", _customVariables.AvailableTypes)}.");
    }

    // An element still in use (an instance of it, or one deriving from it) is left to the error check, which names
    // what uses it, like check does.
    private void RemoveScreen(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "name");
        ScreenSave screen = project.Screens.FirstOrDefault(item => item.Name == name)
            ?? throw MissingElement(project, name, "Screen");
        _elementRemoval.RemoveElement(project, screen);
        RemoveSidecars(screen);
    }

    private void RemoveComponent(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "name");
        ComponentSave component = project.Components.FirstOrDefault(item => item.Name == name)
            ?? throw MissingElement(project, name, "Component");
        _elementRemoval.RemoveElement(project, component);
        RemoveSidecars(component);
    }

    private void RemoveStandard(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "name");
        StandardElementSave? standard = project.StandardElements.FirstOrDefault(item => item.Name == name);
        if (standard == null)
        {
            if (project.Screens.Any(item => item.Name == name))
            {
                throw new EditException($"\"{name}\" is a Screen. Use removeScreen.");
            }
            if (project.Components.Any(item => item.Name == name))
            {
                throw new EditException($"\"{name}\" is a Component. Use removeComponent.");
            }
            throw new EditException($"The project has no standard element named \"{name}\".");
        }
        // A standard still used as an instance type or base type is left to the error check, like removeComponent.
        _elementRemoval.RemoveStandardElement(project, standard);
    }

    // The tool's Duplicate: a full copy under the new name, with the source's animation and code settings files.
    private void DuplicateComponent(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "name");
        string newName = GetString(operation, "newName");
        if (project.StandardElements.Any(item => item.Name == name))
        {
            throw new EditException($"\"{name}\" is a standard element. Standard elements cannot be duplicated.");
        }
        ComponentSave source = project.Components.FirstOrDefault(item => item.Name == name)
            ?? throw new EditException(project.Screens.Any(item => item.Name == name)
                ? $"\"{name}\" is a Screen. Use duplicateScreen."
                : $"The project has no Component named \"{name}\".");
        ValidateNewElementName(newName);

        ComponentSave copy = ElementDuplication.CopyComponent(source, newName);
        _elementCreation.AddComponent(project, copy);
        _pendingFiles.ElementDuplicated(source, copy);
    }

    private void DuplicateScreen(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "name");
        string newName = GetString(operation, "newName");
        ScreenSave source = project.Screens.FirstOrDefault(item => item.Name == name)
            ?? throw new EditException(project.Components.Any(item => item.Name == name)
                ? $"\"{name}\" is a Component. Use duplicateComponent."
                : $"The project has no Screen named \"{name}\".");
        ValidateNewElementName(newName);

        ScreenSave copy = ElementDuplication.CopyScreen(source, newName);
        _elementCreation.AddScreen(project, copy);
        _pendingFiles.ElementDuplicated(source, copy);
    }

    private void RemoveInstance(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string name = GetString(operation, "name");
        InstanceSave instance = element.GetInstance(name)
            ?? throw new EditException($"\"{element.Name}\" has no instance named \"{name}\".");
        if (_instanceRemoval.GetWhyCannotRemove(instance) is { } whyNot)
        {
            throw new EditException(whyNot);
        }

        // "Delete parent and children" in the tool. Without it, children move up to the removed instance's parent.
        if (GetOptionalBool(operation, "withChildren"))
        {
            foreach (InstanceSave child in InstanceChildren.GetRemovableDescendants(instance))
            {
                _instanceRemoval.RemoveInstance(child, element);
                _inheritanceSync.RemoveInstance(element, child);
            }
        }
        _instanceRemoval.RemoveInstance(instance, element);
        _inheritanceSync.RemoveInstance(element, instance);
    }

    // Like picking another Base Type in the tool: the variables the new type lacks go, and inheriting elements follow.
    private void SetBaseType(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string baseType = GetString(operation, "baseType");
        if (GetOptionalString(operation, "instance") is { } instanceName)
        {
            InstanceSave instance = element.GetInstance(instanceName)
                ?? throw new EditException($"\"{element.Name}\" has no instance named \"{instanceName}\".");
            RefuseLockedInstance(instance, $"The type of \"{instanceName}\" can't be changed");
            if (_baseTypeChange.GetWhyCannotSetInstanceBaseType(element, instance, baseType) is { } whyNotInstance)
            {
                throw new EditException(whyNotInstance);
            }
            _baseTypeChange.SetInstanceBaseType(element, instance, baseType);
            ReactToBaseType(element, instance);
        }
        else
        {
            if (_baseTypeChange.GetWhyCannotSetElementBaseType(element, baseType) is { } whyNot)
            {
                throw new EditException(whyNot);
            }
            _baseTypeChange.SetElementBaseType(element, baseType);
            ReactToBaseType(element, null);
        }
    }

    // A line that reads the instance or an inherited variable now gets the new type's value. What the behaviors' lines
    // write follows the moved instances (DerivingMovedInstances). No state is the edited one.
    private void ReactToBaseType(ElementSave element, InstanceSave? instance)
    {
        string changedName = instance == null ? "BaseType" : instance.Name + ".BaseType";
        if (element.DefaultState is { } defaultState)
        {
            _referenceCascade.ApplyRows(element, defaultState, liveRoot: null);
        }
        _referenceCascade.ApplyOtherStatesReading(element, new StateSave(), new[] { changedName }, liveRoot: null, isFullCommit: true);
        _referenceCascade.ApplyToElementsReading(element, _ => null, isFullCommit: true);
    }

    // Each instance that had the removed state picked falls back to another value.
    private void ReactToRemoved(IReadOnlyList<RemovedVariable> removed)
    {
        foreach (RemovedVariable item in removed)
        {
            ReactToEdit(item.Container, item.State, VariableReferenceCascade.SnapshotValues(item.State),
                item.Container.GetInstance(item.Variable.SourceObject), item.Variable.Name);
        }
    }

    private void SetInstanceProperty(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string instanceName = GetString(operation, "instance");
        string property = GetString(operation, "property");
        InstanceSave instance = element.GetInstance(instanceName)
            ?? throw new EditException($"\"{element.Name}\" has no instance named \"{instanceName}\".");
        if (_instanceProperties.GetWhyCannotSet(element, instance, property) is { } whyNot)
        {
            throw new EditException(whyNot);
        }
        if (property != nameof(InstanceSave.Locked))
        {
            RefuseLockedInstance(instance, $"{property} of \"{instanceName}\" can't be set");
        }
        _instanceProperties.Set(instance, property, operation.GetProperty("value").GetBoolean());
    }

    private void RemoveState(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string name = GetString(operation, "name");
        StateSave state;
        if (GetOptionalString(operation, "category") is { } categoryName)
        {
            state = GetCategory(element, categoryName).States.FirstOrDefault(item => item.Name == name)
                ?? throw new EditException($"\"{element.Name}\"'s category \"{categoryName}\" has no state named \"{name}\".");
        }
        else
        {
            state = element.States.FirstOrDefault(item => item.Name == name)
                ?? throw new EditException($"\"{element.Name}\" has no uncategorized state named \"{name}\".");
        }
        if (_stateRemoval.GetWhyCannotRemoveState(state, element) is { } whyNot)
        {
            throw new EditException(whyNot);
        }

        ReactToRemoved(_stateRemoval.RemoveState(state, element));
    }

    private void RemoveCategory(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        StateSaveCategory category = GetCategory(element, GetString(operation, "name"));
        if (_stateRemoval.GetWhyCannotRemoveCategory(category, element) is { } whyNot)
        {
            throw new EditException(whyNot);
        }

        ReactToRemoved(_stateRemoval.RemoveCategory(category, element));
    }

    private void RemoveVariable(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string name = GetString(operation, "name");
        VariableSave variable = GetCustomVariable(element, name);
        if (_variableRemoval.GetWhyCannotRemoveCustomVariable(variable, element, out List<VariableChange> cascading) is { } whyNot)
        {
            throw new EditException(whyNot);
        }

        _variableRemoval.RemoveCustomVariable(variable, element);
        _overrideRemover.Remove(cascading);
    }

    private void ClearVariable(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string requestedName = GetString(operation, "name");
        if (GetOptionalString(operation, "state") == null && GetOptionalString(operation, "category") is { } categoryName)
        {
            // The X on a category's variable in the tool: every state of the category sets the same variables, so
            // the variable leaves all of them at once.
            StateSaveCategory wholeCategory = GetCategory(element, categoryName);
            (string categoryVariableName, InstanceSave? categoryInstance) = _values.ResolveVariable(element, requestedName, "cleared");
            if (categoryInstance != null && VariableSave.GetSourceObject(requestedName) != null)
            {
                RefuseLockedInstance(categoryInstance, $"\"{requestedName}\" can't be cleared");
            }
            if (_propagator.RemoveVariableFromCategory(categoryVariableName, wholeCategory).Count == 0)
            {
                throw new EditException($"\"{element.Name}\"'s category \"{categoryName}\" does not set \"{requestedName}\".");
            }
            return;
        }

        (StateSave state, StateSaveCategory? category) = GetState(element, operation);
        (string variableName, InstanceSave? instance) = _values.ResolveVariable(element, requestedName, "cleared");

        VariableSave? variable = state.GetVariableSave(variableName);
        VariableListSave? variableList = state.GetVariableListSave(variableName);
        if (variable == null && variableList == null)
        {
            throw new EditException($"\"{element.Name}\"'s state \"{state.Name}\" does not set \"{requestedName}\".");
        }
        RefuseLockedVariable(element, instance, state, requestedName, variableName, isClear: true);
        IReadOnlyDictionary<ElementSave, ElementSave>? before = CopyIfParent(element, variableName);
        Dictionary<string, object?> valuesBefore = VariableReferenceCascade.SnapshotValues(state);
        if (variable != null)
        {
            _variableClear.ClearVariable(element, state, variable, isPartOfCategory: category != null);
        }
        else
        {
            state.VariableLists.Remove(variableList!);
        }
        ReactToEdit(element, state, valuesBefore, instance, variableName);
        DeriveMovedInstances(element, before);
    }

    private void AddBehavior(GumProjectSave project, JsonElement operation)
    {
        ComponentSave component = GetComponentForBehavior(project, operation);
        string behaviorName = GetString(operation, "behavior");
        if (_componentBehaviors.GetWhyCannotAdd(project, component, behaviorName) is { } whyNot)
        {
            throw new EditException(whyNot);
        }
        _componentBehaviors.AddBehavior(component, project.Behaviors.First(item => item.Name == behaviorName));
    }

    private void RemoveBehavior(GumProjectSave project, JsonElement operation)
    {
        ComponentSave component = GetComponentForBehavior(project, operation);
        string behaviorName = GetString(operation, "behavior");
        if (_componentBehaviors.GetWhyCannotRemove(component, behaviorName) is { } whyNot)
        {
            throw new EditException(whyNot);
        }
        _componentBehaviors.RemoveBehavior(component, behaviorName);
    }

    private static ComponentSave GetComponentForBehavior(GumProjectSave project, JsonElement operation) =>
        GetElement(project, operation) as ComponentSave
            ?? throw new EditException($"{GetString(operation, "element")} is a Screen; only Components have behaviors.");

    private void ExtractToComponent(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string instanceName = GetString(operation, "instance");
        string name = GetString(operation, "name");
        bool replace = operation.GetProperty("replace").GetBoolean();
        InstanceSave instance = element.GetInstance(instanceName)
            ?? throw new EditException($"\"{element.Name}\" has no instance named \"{instanceName}\".");
        ValidateNewElementName(name);
        if (_componentExtraction.GetWhyCannotCreateComponent(instance, (exposedName, component) =>
                _nameValidator.IsVariableNameValid(exposedName, component, null, out string? why) ? null : why, replace) is { } whyCannotCreate)
        {
            throw new EditException(whyCannotCreate);
        }

        ComponentExtraction extraction = _componentExtraction.CreateComponent(instance, name, replace);
        _elementCreation.AddComponent(project, extraction.Component);
        UnlistRemovedSidecar(project, extraction.Component);
        if (replace)
        {
            // Runs while the moved instances are still in the element, so their references still resolve.
            MovedInstanceReferenceDrops drops = _movedReferenceDrop.Find(element, instance, extraction.MovedInstances, GetAnimations(project, element));
            _movedReferenceDrop.Drop(drops);
            foreach (string moved in drops.InstancesWithSubAnimations)
            {
                RemoveKeyframesPlaying(project, element, moved);
            }
            _extractionNotes.AddRange(MovedInstanceReference.Describe(drops.Reports, extraction.Component.Name));
            InstanceSave replacement = _componentExtraction.ReplaceWithComponentInstance(extraction,
                moved =>
                {
                    _instanceRemoval.RemoveInstance(moved, element);
                    _inheritanceSync.RemoveInstance(element, moved);
                },
                replaced =>
                {
                    _instanceRemoval.RemoveReplacedInstance(replaced, element);
                    _inheritanceSync.RemoveInstance(element, replaced);
                });
            _inheritanceSync.AddInstance(element, replacement);
        }
    }

    private void SetVariableReferences(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        string? instanceName = GetOptionalString(operation, "instance");
        InstanceSave? instance = null;
        if (instanceName != null && element is StandardElementSave)
        {
            throw new EditException(
                $"\"{element.Name}\" is a standard element, which has no instances. Remove \"instance\" to set the element's own references.");
        }
        if (instanceName != null)
        {
            instance = element.GetInstance(instanceName)
                ?? throw new EditException($"\"{element.Name}\" has no instance named \"{instanceName}\".");
        }
        if (instance != null)
        {
            RefuseLockedInstance(instance, $"The variable references of \"{instanceName}\" can't be set");
        }
        (StateSave state, StateSaveCategory? category) = GetState(element, operation);
        string listName = OwnReferenceLines.GetListName(instance);

        List<string> lines = operation.GetProperty("lines").EnumerateArray().Select(item => item.GetString()!).ToList();
        List<string> oldRows = OwnReferenceLines.Get(state, instance);
        _referenceValidator.NormalizeLines(lines, element, instance, oldRows);
        if (instance != null && !GetOptionalBool(operation, AllowHidden.Name))
        {
            RefuseLinesThatSetHiddenVariables(instance, lines.Except(oldRows));
        }
        // A row reading the alias of an unlisted token file adds the file, as typing or picking the row in the tool does.
        project.DesignTokenFiles.AddRange(DesignTokenFileDiscovery.FindUnlistedFilesReadBy(project, lines.Except(oldRows)));
        if (_referenceValidator.GetNewRowFailures(element, instance, lines, oldRows)
                .Concat(_referenceValidator.GetFailures(element, instance, lines, liveRoot: null))
                .FirstOrDefault() is { Line: { } badLine } failure)
        {
            throw new EditException($"line \"{badLine}\": {failure.Response.Message}");
        }

        // Every state in a category has the list when one has it, so clearing the lines of one leaves an empty list, as in the tool.
        bool keepsEmptyList = category != null && state.GetVariableListSave(listName) != null;
        if (lines.Count > 0 || keepsEmptyList)
        {
            // As the tool writes a typed edit: a list the state has keeps its place and its other properties.
            state.SetValue(listName, lines, instance, "string");
        }
        else
        {
            state.VariableLists.RemoveAll(item => item.Name == listName);
        }
        // The same reaction the tool runs after a typed edit, without the canvas: this state, its behaviors'
        // tool-only lines, the element's other states, the elements that read this one, and references inside
        // the instance's type.
        EditedMember edit = new EditedMember(instance, "VariableReferences", listName, oldRows);
        ReactToEdit(element, state, VariableReferenceCascade.SnapshotValues(state), edit);
    }

    // A line the list already has stays allowed, so an edit can remove another one.
    private static void RefuseLinesThatSetHiddenVariables(InstanceSave instance, IEnumerable<string> addedLines)
    {
        ElementSave? typeElement = ObjectFinder.Self.GetElementSave(instance);
        List<string> expandedLines = addedLines
            .SelectMany(line => ElementSaveExtensions.ExpandCompositeReferenceLine(line, typeElement)).ToList();
        if (expandedLines.Count > 0)
        {
            RefuseHiddenVariable(instance, "VariableReferences");
        }
        foreach (string line in expandedLines)
        {
            int equalsIndex = line.IndexOf('=');
            if (equalsIndex > 0 && !line.TrimStart().StartsWith("//"))
            {
                RefuseHiddenVariable(instance, line.Substring(0, equalsIndex).Trim());
            }
        }
    }

    private void SetProjectProperty(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "name");
        JsonElement value = operation.GetProperty("value");
        // Checked before the raise, which changes what the check looks for.
        if (name == nameof(GumProjectSave.Version) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out int version) && version > project.Version && version <= GumProjectSave.NativeVersion)
        {
            ProjectUpgradeReport report = _upgradeChecker.Check(project, version);
            _upgradeReport = _upgradeReport?.Append(report) ?? report;
        }
        ProjectPropertySetter.Set(project, name, value);
        _setsOversampling |= name is nameof(GumProjectSave.UseFontOversampling) or nameof(GumProjectSave.FontGenerator);
    }

    private IEnumerable<string> GetOversamplingNote(GumProjectSave project) =>
        _setsOversampling && FontOversamplingNote.Get(project) is { } note ? new[] { note } : Array.Empty<string>();

    #endregion

    #region Lookups and values

    /// <summary>
    /// The stored name of <paramref name="requestedName"/> on <paramref name="element"/>, and the instance it sets:
    /// <c>Instance.Var</c> for an instance's variable, or the element's own variable, where an exposed name maps to
    /// the instance variable it exposes. Fails for a name the type does not define.
    /// </summary>
    private void ValidateNewElementName(string name)
    {
        int slash = name.LastIndexOf('/');
        string? folder = slash < 0 ? null : name.Substring(0, slash);
        string nameWithoutFolder = name.Substring(slash + 1);
        if (!_nameValidator.IsElementNameValid(nameWithoutFolder, folder, null, out string? whyNotValid))
        {
            throw new EditException(whyNotValid);
        }
    }

    internal static ElementSave GetElement(GumProjectSave project, JsonElement operation)
    {
        string name = GetString(operation, "element");
        return ProjectElementFinder.Find(project, name)
            ?? throw new EditException($"The project has no Screen, Component or standard element named \"{name}\".");
    }

    private static EditException MissingElement(GumProjectSave project, string name, string kind) =>
        new EditException(project.StandardElements.Any(item => item.Name == name)
            ? $"\"{name}\" is a standard element. Use removeStandard."
            : $"The project has no {kind} named \"{name}\".");

    private static StateSaveCategory GetCategory(ElementSave element, string categoryName) =>
        element.Categories.FirstOrDefault(item => item.Name == categoryName)
            ?? throw new EditException(InheritedCategories.DescribeMissing(element, categoryName));

    private static (StateSave State, StateSaveCategory? Category) GetState(ElementSave element, JsonElement operation)
    {
        string? stateName = GetOptionalString(operation, "state");
        string? categoryName = GetOptionalString(operation, "category");
        if (categoryName != null)
        {
            StateSaveCategory category = GetCategory(element, categoryName);
            if (stateName == null)
            {
                throw new EditException("category needs state.");
            }
            StateSave categoryState = category.States.FirstOrDefault(item => item.Name == stateName)
                ?? throw new EditException($"\"{element.Name}\"'s category \"{categoryName}\" has no state named \"{stateName}\".");
            return (categoryState, category);
        }

        if (stateName == null)
        {
            return (element.GetDefaultStateOrThrow(), null);
        }

        StateSave state = element.States.FirstOrDefault(item => item.Name == stateName)
            ?? throw new EditException($"\"{element.Name}\" has no uncategorized state named \"{stateName}\".");
        return (state, null);
    }

    internal static string GetString(JsonElement operation, string field) => operation.GetProperty(field).GetString()!;

    private static string? GetOptionalString(JsonElement operation, string field) =>
        operation.TryGetProperty(field, out JsonElement value) ? value.GetString() : null;

    private static bool GetOptionalBool(JsonElement operation, string field) =>
        operation.TryGetProperty(field, out JsonElement value) && value.GetBoolean();

    #endregion
}
