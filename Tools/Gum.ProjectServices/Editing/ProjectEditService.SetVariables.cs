using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;

namespace Gum.ProjectServices.Editing;

// setVariables, and the values that addInstance gives its new instance.
public partial class ProjectEditService
{
    private static readonly EditField Values = new EditField("values", EditFieldType.Object);
    private static readonly EditField Add = new EditField("add", EditFieldType.Object);
    private static readonly EditField Anchor = new EditField("anchor", EditFieldType.String);
    private static readonly EditField Dock = new EditField("dock", EditFieldType.String);
    private static readonly EditField Margin = new EditField("margin", EditFieldType.Number);
    private static readonly EditField Instances = new EditField("instance", EditFieldType.StringOrArray);

    private void SetVariables(GumProjectSave project, JsonElement operation)
    {
        ElementSave element = GetElement(project, operation);
        (StateSave state, StateSaveCategory? category) = GetState(element, operation);
        EditField[] changes = { Values, Add, Anchor, Dock };
        if (!changes.Any(field => operation.TryGetProperty(field.Name, out _)))
        {
            throw new EditException($"nothing to set. Give it {string.Join(", ", changes.Select(field => $"\"{field.Name}\""))} or several of them.");
        }

        if (!operation.TryGetProperty(Instances.Name, out JsonElement instances))
        {
            SetValues(project, element, state, category, instanceName: null, operation);
            return;
        }
        IEnumerable<JsonElement> names = instances.ValueKind == JsonValueKind.Array ? instances.EnumerateArray() : new[] { instances };
        foreach (string name in names.Select(item => item.GetString()!).ToList())
        {
            if (element.GetInstance(name) == null)
            {
                throw new EditException($"\"{element.Name}\" has no instance named \"{name}\".");
            }
            SetValues(project, element, state, category, name, operation);
        }
    }

    // The anchor and dock go first, so a value of the same operation can change what they set. For the same reason
    // SourceFile and TextureAddress go before the other values.
    private void SetValues(GumProjectSave project, ElementSave element, StateSave state, StateSaveCategory? category,
        string? instanceName, JsonElement operation)
    {
        string prefix = instanceName == null ? "" : instanceName + ".";
        bool allowHidden = GetOptionalBool(operation, AllowHidden.Name);
        bool isText = instanceName != null && element.GetInstance(instanceName) is { } instance
            && ObjectFinder.Self.GetRootStandardElementSave(instance)?.Name == "Text";

        foreach (AlignmentValue aligned in GetAlignment(operation).Where(item => isText || !item.IsTextOnly))
        {
            SetVariable(project, element, state, category, prefix + aligned.Name, (_, _) => aligned.Value, allowHidden, EditedValueNote.None);
        }
        foreach (JsonProperty value in GetProperties(operation, Values).OrderBy(value => GetSetOrder(element, prefix + value.Name)))
        {
            string name = prefix + value.Name;
            SetVariable(project, element, state, category, name,
                (variableName, type) => _values.ConvertVariableValue(value.Value, element, variableName, type, name), allowHidden, EditedValueNote.Units);
        }
        foreach (JsonProperty amount in GetProperties(operation, Add))
        {
            string name = prefix + amount.Name;
            SetVariable(project, element, state, category, name,
                (variableName, type) => AddTo(state.GetValueRecursive(variableName), amount.Value, type, name), allowHidden, EditedValueNote.Change);
        }
    }

    private object AddTo(object? current, JsonElement amount, string type, string displayName) =>
        (current, current == null ? null : _values.ConvertValue(amount, type, displayName)) switch
        {
            // Without the cast every result would become a double, the type the three have in common.
            (float number, float added) when float.IsFinite(number + added) => (object)(number + added),
            (int number, int added) => (object)(number + added),
            (double number, double added) => (object)(number + added),
            (float, float) => throw new EditException($"\"{displayName}\" gets too large when {amount.GetRawText()} is added."),
            (null, _) => throw new EditException($"\"{displayName}\" has no value to add to. Set it in \"values\"."),
            _ => throw new EditException($"\"{displayName}\" is not a number, so nothing can be added to it.")
        };

    private static IReadOnlyList<AlignmentValue> GetAlignment(JsonElement operation)
    {
        Anchor? anchor = GetOptionalEnum<Anchor>(operation, Anchor);
        Dock? dock = GetOptionalEnum<Dock>(operation, Dock);
        float margin = 0;
        if (operation.TryGetProperty(Margin.Name, out JsonElement marginValue))
        {
            if (anchor == null && dock == null)
            {
                throw new EditException($"\"{Margin.Name}\" needs \"{Anchor.Name}\" or \"{Dock.Name}\".");
            }
            if (!VariableValueConverter.TryGetSingle(marginValue, out margin))
            {
                throw new EditException($"{marginValue.GetRawText()} is not a valid float value for \"{Margin.Name}\".");
            }
        }

        IReadOnlyList<AlignmentValue> anchored = anchor == null ? Array.Empty<AlignmentValue>() : AlignmentValues.For(anchor.Value, margin);
        IReadOnlyList<AlignmentValue> docked = dock == null ? Array.Empty<AlignmentValue>() : AlignmentValues.For(dock.Value, margin);
        if (anchored.FirstOrDefault(item => docked.Any(other => other.Name == item.Name)) is { } both)
        {
            throw new EditException($"anchor \"{anchor}\" and dock \"{dock}\" both set {both.Name}. Use one of them.");
        }
        return anchored.Concat(docked).ToList();
    }

    private static T? GetOptionalEnum<T>(JsonElement operation, EditField field) where T : struct, Enum
    {
        if (GetOptionalString(operation, field.Name) is not { } name)
        {
            return null;
        }
        return Enum.GetNames<T>().Contains(name)
            ? Enum.Parse<T>(name)
            : throw new EditException($"\"{name}\" is not a value of \"{field.Name}\". Use one of: {string.Join(", ", Enum.GetNames<T>())}.");
    }

    private static IReadOnlyList<JsonProperty> GetProperties(JsonElement operation, EditField field) =>
        operation.TryGetProperty(field.Name, out JsonElement value) ? value.EnumerateObject().ToList() : Array.Empty<JsonProperty>();

    // What the notes say about a value.
    private enum EditedValueNote
    {
        // Nothing: an anchor or dock names what its sizes mean.
        None,
        // The units, when it is a size that is not in pixels.
        Units,
        // The value before and after.
        Change
    }
}
