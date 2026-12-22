using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp;

/// <summary>
/// Every tool call is checked against the tool's own input schema before it runs (the 2026-12-22 review), at the top and inside nested objects:
/// <list type="bullet">
/// <item>an argument the tool does not take is refused, naming the ones it does (a wrong key used to be dropped without a word: <c>query</c>
/// for <c>search</c> listed everything, <c>day</c> for <c>date</c> saved a rate on 0001-01-01);</item>
/// <item>a required argument that is missing is named;</item>
/// <item>a change called without <c>confirm</c> gets the same answer as one with <c>confirm=false</c>, instead of a bare "An error occurred".</item>
/// </list>
/// The refusal is the tool's error, which Claude reads and corrects.
/// </summary>
internal static class McpArgumentCheck
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, ct) =>
        {
            if (context.MatchedPrimitive is McpServerTool tool && Problem(tool.ProtocolTool.InputSchema, context.Params?.Arguments) is { } problem)
            {
                return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = problem }] };
            }

            return await next(context, ct).ConfigureAwait(false);
        };

    /// <summary>What is wrong with the arguments, or null when they fit the schema.</summary>
    internal static string? Problem(JsonElement schema, IDictionary<string, JsonElement>? arguments)
    {
        var given = arguments ?? new Dictionary<string, JsonElement>();
        if (Properties(schema, schema) is not { } properties)
        {
            return null;
        }

        // A change without its yes: the same words Erp.NeedsYes gives, so Claude asks the user first.
        if (properties.TryGetProperty("confirm", out _) && !given.ContainsKey("confirm") && Required(schema, schema).Contains("confirm"))
        {
            return "Not done: show the user what will change and call again with confirm=true after their explicit yes.";
        }

        var problems = new List<string>();
        CheckObject(schema, schema, given.Select(a => (a.Key, a.Value)), string.Empty, problems);
        return problems.Count == 0 ? null : string.Join(" ", problems);
    }

    private static void CheckObject(JsonElement root, JsonElement schema, IEnumerable<(string Key, JsonElement Value)> given, string path, List<string> problems)
    {
        if (Properties(root, schema) is not { } properties)
        {
            return;
        }

        var names = properties.EnumerateObject().Select(p => p.Name).ToList();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, value) in given)
        {
            keys.Add(key);
            if (!properties.TryGetProperty(key, out var property))
            {
                problems.Add($"Unknown argument '{path}{key}': {(path.Length == 0 ? "this tool" : $"'{path.TrimEnd('.')}'")} takes {string.Join(", ", names)}.");
                continue;
            }

            Check(root, property, value, $"{path}{key}", problems);
        }

        foreach (var missing in Required(root, schema).Where(r => !keys.Contains(r)))
        {
            problems.Add($"Missing argument '{path}{missing}'.");
        }
    }

    private static void Check(JsonElement root, JsonElement schema, JsonElement value, string path, List<string> problems)
    {
        schema = Resolve(root, schema);
        if (value.ValueKind == JsonValueKind.Object && Properties(root, schema) is not null)
        {
            CheckObject(root, Branch(root, schema, JsonValueKind.Object), value.EnumerateObject().Select(p => (p.Name, p.Value)), $"{path}.", problems);
        }
        else if (value.ValueKind == JsonValueKind.Array && Branch(root, schema, JsonValueKind.Array).TryGetProperty("items", out var items))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                Check(root, items, item, $"{path}[{index++}]", problems);
            }
        }
    }

    /// <summary>The object's properties, through a reference or the object branch of a nullable (anyOf) schema; null when it has none.</summary>
    private static JsonElement? Properties(JsonElement root, JsonElement schema) =>
        Branch(root, Resolve(root, schema), JsonValueKind.Object) is var branch && branch.ValueKind == JsonValueKind.Object
            && branch.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object ? properties : null;

    private static HashSet<string> Required(JsonElement root, JsonElement schema) =>
        Branch(root, Resolve(root, schema), JsonValueKind.Object) is var branch && branch.ValueKind == JsonValueKind.Object
            && branch.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array
            ? required.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.String).Select(r => r.GetString()!).ToHashSet(StringComparer.Ordinal)
            : [];

    /// <summary>The branch of an anyOf / oneOf schema that holds an object (properties) or an array (items).</summary>
    private static JsonElement Branch(JsonElement root, JsonElement schema, JsonValueKind kind)
    {
        var marker = kind == JsonValueKind.Object ? "properties" : "items";
        if (schema.ValueKind != JsonValueKind.Object || schema.TryGetProperty(marker, out _))
        {
            return schema;
        }

        foreach (var choice in new[] { "anyOf", "oneOf" })
        {
            if (schema.TryGetProperty(choice, out var options) && options.ValueKind == JsonValueKind.Array)
            {
                foreach (var option in options.EnumerateArray().Select(o => Resolve(root, o)))
                {
                    if (option.ValueKind == JsonValueKind.Object && option.TryGetProperty(marker, out _))
                    {
                        return option;
                    }
                }
            }
        }

        return schema;
    }

    /// <summary>A local reference (#/$defs/…) followed to its schema.</summary>
    private static JsonElement Resolve(JsonElement root, JsonElement schema)
    {
        for (var hops = 0; hops < 16 && schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("$ref", out var reference)
            && reference.GetString() is { } target && target.StartsWith("#/", StringComparison.Ordinal); hops++)
        {
            var node = root;
            foreach (var part in target[2..].Split('/'))
            {
                if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(part.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal), out node))
                {
                    return schema;
                }
            }

            schema = node;
        }

        return schema;
    }
}
