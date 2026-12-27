using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Gum.ProjectServices.Editing;

// The children of addInstance. Each one becomes the addInstance it stands for, so it applies like a separate operation.
public partial class ProjectEditService
{
    private static readonly EditField Children = new EditField("children", EditFieldType.ObjectArray);

    // Validates the operation and its children, and adds them in the order they apply. Path is where the operation is in
    // the file, such as operations[3].children[0].
    private string? ReadOperation(string path, JsonElement operation, List<(string Path, string Op, JsonElement Operation)> operations)
    {
        if (ValidateOperation(operation, out string op) is { } error)
        {
            return $"{Describe(path, op, operation, variableName: null)}: {error}";
        }
        operations.Add((path, op, operation.Clone()));

        if (!operation.TryGetProperty(Children.Name, out JsonElement children))
        {
            return null;
        }
        int index = 0;
        foreach (JsonElement child in children.EnumerateArray())
        {
            string childPath = $"{path}.{Children.Name}[{index}]";
            if (ReadChild(childPath, child, op, operation, operations) is { } childError)
            {
                return childError;
            }
            index++;
        }
        return null;
    }

    private string? ReadChild(string path, JsonElement child, string op, JsonElement parent,
        List<(string Path, string Op, JsonElement Operation)> operations)
    {
        Dictionary<string, string> fromParent = new Dictionary<string, string>
        {
            ["op"] = op,
            ["element"] = GetString(parent, "element"),
            ["parent"] = GetString(parent, "name"),
        };
        // The values keep their text, because messages quote it.
        IEnumerable<string> fields = fromParent.Select(field => $"\"{field.Key}\":{JsonSerializer.Serialize(field.Value)}")
            .Concat(child.EnumerateObject().Where(field => !fromParent.ContainsKey(field.Name))
                .Select(field => $"{JsonSerializer.Serialize(field.Name)}:{field.Value.GetRawText()}"));
        JsonElement operation = JsonSerializer.Deserialize<JsonElement>($"{{{string.Join(",", fields)}}}");

        if (fromParent.Keys.FirstOrDefault(name => child.TryGetProperty(name, out _)) is { } refused)
        {
            return $"{Describe(path, op, operation, variableName: null)}: a child takes no \"{refused}\". "
                + $"It is added to \"{fromParent["parent"]}\" in \"{fromParent["element"]}\".";
        }
        return ReadOperation(path, operation, operations);
    }
}
