using Gum.DataTypes.Variables;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gum.DataTypes.Behaviors;

namespace Gum.DataTypes.Serialization.Json;

/// <summary>JSON-serializable shape of an <see cref="EventSave"/>.</summary>
internal sealed class EventSaveJson
{
    public string Name { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Enabled { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? ExposedAsName { get; set; }
}

/// <summary>JSON-serializable shape of an <see cref="ElementBehaviorReference"/>.</summary>
internal sealed class ElementBehaviorReferenceJson
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? ProjectName { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? BehaviorName { get; set; }
}

/// <summary>
/// JSON-serializable shape shared by <see cref="ScreenSave"/>, <see cref="ComponentSave"/>, and
/// <see cref="StandardElementSave"/> — all three share <see cref="ElementSave"/>'s full serialized
/// surface and differ only in fixed, non-serialized metadata (subfolder, file extension).
/// </summary>
internal sealed class ElementSaveJson
{
    public string Name { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? BaseType { get; set; }
    private List<StateSaveJson> _states = new List<StateSaveJson>();
    public List<StateSaveJson> States { get => _states; set => _states = JsonNull.RequireListOfObjects(value, nameof(States)); }
    private List<StateSaveCategoryJson> _categories = new List<StateSaveCategoryJson>();
    public List<StateSaveCategoryJson> Categories { get => _categories; set => _categories = JsonNull.RequireListOfObjects(value, nameof(Categories)); }
    private List<InstanceSaveJson> _instances = new List<InstanceSaveJson>();
    public List<InstanceSaveJson> Instances { get => _instances; set => _instances = JsonNull.RequireListOfObjects(value, nameof(Instances)); }
    private List<EventSaveJson> _events = new List<EventSaveJson>();
    public List<EventSaveJson> Events { get => _events; set => _events = JsonNull.RequireListOfObjects(value, nameof(Events)); }
    private List<ElementBehaviorReferenceJson> _behaviors = new List<ElementBehaviorReferenceJson>();
    public List<ElementBehaviorReferenceJson> Behaviors { get => _behaviors; set => _behaviors = JsonNull.RequireListOfObjects(value, nameof(Behaviors)); }
    private List<string> _variablesHiddenFromInstances = new List<string>();
    public List<string> VariablesHiddenFromInstances { get => _variablesHiddenFromInstances; set => _variablesHiddenFromInstances = JsonNull.RequireList(value, nameof(VariablesHiddenFromInstances)); }
    // Null rather than empty when the element has no animation files, so the property is left out, as in XML.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? AnimationFiles { get; set; }
}

internal static class ElementSaveJsonMapper
{
    public static ElementSaveJson ToJson(ElementSave source)
    {
        return new ElementSaveJson
        {
            Name = source.Name,
            BaseType = source.BaseType,
            States = (source.States ?? new List<StateSave>()).Select(StateSaveJsonMapper.ToJson).ToList(),
            Categories = (source.Categories ?? new List<StateSaveCategory>()).Select(StateSaveJsonMapper.ToJson).ToList(),
            Instances = (source.Instances ?? new List<InstanceSave>()).Select(InstanceSaveJsonMapper.ToJson).ToList(),
            Events = (source.Events ?? new List<EventSave>()).Select(EventSaveJsonMapper.ToJson).ToList(),
            Behaviors = (source.Behaviors ?? new List<ElementBehaviorReference>()).Select(ElementBehaviorReferenceJsonMapper.ToJson).ToList(),
            VariablesHiddenFromInstances = new List<string>(source.VariablesHiddenFromInstances ?? new List<string>()),
            AnimationFiles = source.AnimationFiles?.Count > 0 ? new List<string>(source.AnimationFiles) : null,
        };
    }

    public static T FromJson<T>(ElementSaveJson dto) where T : ElementSave, new()
    {
        T result = new T
        {
            Name = dto.Name,
            BaseType = dto.BaseType,
        };
        result.States = dto.States.Select(StateSaveJsonMapper.FromJson).ToList();
        result.Categories = dto.Categories.Select(StateSaveJsonMapper.FromJson).ToList();
        result.Instances = dto.Instances.Select(InstanceSaveJsonMapper.FromJson).ToList();
        result.Events = dto.Events.Select(EventSaveJsonMapper.FromJson).ToList();
        result.Behaviors = dto.Behaviors.Select(ElementBehaviorReferenceJsonMapper.FromJson).ToList();
        result.VariablesHiddenFromInstances = new List<string>(dto.VariablesHiddenFromInstances);
        result.AnimationFiles = new List<string>(dto.AnimationFiles ?? new List<string>());
        return result;
    }
}

internal static class EventSaveJsonMapper
{
    public static EventSaveJson ToJson(EventSave source)
    {
        return new EventSaveJson
        {
            Name = source.Name,
            Enabled = source.Enabled,
            ExposedAsName = source.ExposedAsName,
        };
    }

    public static EventSave FromJson(EventSaveJson dto)
    {
        return new EventSave
        {
            Name = dto.Name,
            Enabled = dto.Enabled,
            ExposedAsName = dto.ExposedAsName,
        };
    }
}

internal static class ElementBehaviorReferenceJsonMapper
{
    public static ElementBehaviorReferenceJson ToJson(ElementBehaviorReference source)
    {
        return new ElementBehaviorReferenceJson
        {
            ProjectName = source.ProjectName,
            BehaviorName = source.BehaviorName,
        };
    }

    public static ElementBehaviorReference FromJson(ElementBehaviorReferenceJson dto)
    {
        return new ElementBehaviorReference
        {
            ProjectName = dto.ProjectName,
            BehaviorName = dto.BehaviorName,
        };
    }
}

/// <summary>
/// Refuses an explicit JSON <c>null</c> where the save classes need an object, with an error that says where it is.
/// </summary>
internal static class JsonNull
{
    /// <summary>The file's root, which is null when the whole file is <c>null</c>.</summary>
    public static T RequireObject<T>(T? root) where T : class =>
        root ?? throw new JsonException("The file holds null instead of a JSON object.");

    public static T RequireProperty<T>(T? value, string propertyName) where T : class =>
        value ?? throw new JsonException($"\"{propertyName}\" is null. Write an object ({{}}) or leave the property out.");

    /// <summary>Every list property of the JSON shapes calls this, or <see cref="RequireListOfObjects"/>, from its setter.</summary>
    public static List<T> RequireList<T>(List<T>? list, string propertyName) =>
        list ?? throw new JsonException($"\"{propertyName}\" is null. Write an empty list ([]) or leave the property out.");

    /// <summary><see cref="RequireList"/> for a list whose entries are mapped to save classes, so none may be null.</summary>
    public static List<T> RequireListOfObjects<T>(List<T>? list, string propertyName) where T : class
    {
        foreach (T? item in RequireList(list, propertyName))
        {
            if (item == null)
            {
                throw new JsonException($"\"{propertyName}\" has a null entry.");
            }
        }
        return list!;
    }
}
