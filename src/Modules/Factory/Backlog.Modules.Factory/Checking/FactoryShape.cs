using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// Whether a configuration has the shape <c>factory.schema.json</c> gives it — the refusal
/// <c>shape</c>. It evaluates the schema itself, over the subset of JSON Schema 2020-12 the
/// schema uses (<c>$ref</c>, <c>type</c>, <c>const</c>, <c>enum</c>, <c>pattern</c>,
/// <c>minLength</c>, <c>minimum</c>, <c>maximum</c>, <c>minItems</c>, <c>uniqueItems</c>,
/// <c>items</c>, <c>required</c>, <c>minProperties</c>, <c>propertyNames</c>,
/// <c>properties</c>, <c>additionalProperties</c>, <c>allOf</c>, <c>anyOf</c>, <c>oneOf</c>,
/// <c>not</c>, <c>if</c>/<c>then</c>/<c>else</c>), so a devbook release that changes the
/// schema is a new file here and no new code. It agrees with devbook's own reference checker,
/// <c>plugins/delivery-backlog/dev/conformance.test.mjs</c>, keyword for keyword.
/// </summary>
internal static class FactoryShape
{
    private static readonly Lazy<JsonObject> Schema = new(() =>
        JsonNode.Parse(FactoryContractResources.Schema)!.AsObject());

    private static readonly ConcurrentDictionary<string, Regex> Patterns = new(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="configuration"/> has the schema's shape.</summary>
    public static bool IsValid(JsonNode? configuration) => Valid(configuration, Schema.Value);

    private static bool Valid(JsonNode? value, JsonNode? schemaNode)
    {
        if (schemaNode is not JsonObject schema) return true;

        if (schema["$ref"]?.GetValue<string>() is { } reference)
        {
            return Valid(value, Resolve(reference));
        }

        if (schema["type"] is { } type)
        {
            var types = type is JsonArray many
                ? many.Select(t => t!.GetValue<string>()).ToList()
                : [type.GetValue<string>()];
            var actual = TypeOf(value);
            if (!types.Contains(actual) && !(types.Contains("number") && actual == "integer")) return false;
        }

        if (schema.ContainsKey("const") && !JsonNode.DeepEquals(value, schema["const"])) return false;

        if (schema["enum"] is JsonArray options && !options.Any(option => JsonNode.DeepEquals(option, value))) return false;

        if (value is JsonValue text && text.GetValueKind() == System.Text.Json.JsonValueKind.String)
        {
            var s = text.GetValue<string>();
            if (schema["pattern"]?.GetValue<string>() is { } pattern && !PatternOf(pattern).IsMatch(s)) return false;
            if (schema["minLength"] is { } minLength && s.Length < minLength.GetValue<int>()) return false;
        }

        if (value is JsonValue number && number.GetValueKind() == System.Text.Json.JsonValueKind.Number)
        {
            var n = number.GetValue<double>();
            if (schema["minimum"] is { } minimum && n < minimum.GetValue<double>()) return false;
            if (schema["maximum"] is { } maximum && n > maximum.GetValue<double>()) return false;
        }

        if (value is JsonArray array)
        {
            if (schema["minItems"] is { } minItems && array.Count < minItems.GetValue<int>()) return false;
            if (schema["uniqueItems"]?.GetValue<bool>() == true
                && array.Select(item => item?.ToJsonString() ?? "null").Distinct(StringComparer.Ordinal).Count() != array.Count)
            {
                return false;
            }

            if (schema["items"] is { } items && !array.All(item => Valid(item, items))) return false;
        }

        if (value is JsonObject obj)
        {
            if (schema["required"] is JsonArray required && !required.All(key => obj.ContainsKey(key!.GetValue<string>()))) return false;
            if (schema["minProperties"] is { } minProperties && obj.Count < minProperties.GetValue<int>()) return false;
            if (schema["propertyNames"] is { } names && !obj.All(pair => Valid(JsonValue.Create(pair.Key), names))) return false;

            var properties = schema["properties"] as JsonObject;
            var additional = schema["additionalProperties"];
            foreach (var (key, child) in obj)
            {
                if (properties is not null && properties.ContainsKey(key))
                {
                    if (!Valid(child, properties[key])) return false;
                }
                else if (additional is JsonValue closed && closed.GetValueKind() == System.Text.Json.JsonValueKind.False)
                {
                    return false;
                }
                else if (additional is JsonObject && !Valid(child, additional))
                {
                    return false;
                }
            }
        }

        if (schema["allOf"] is JsonArray allOf && !allOf.All(sub => Valid(value, sub))) return false;
        if (schema["anyOf"] is JsonArray anyOf && !anyOf.Any(sub => Valid(value, sub))) return false;
        if (schema["oneOf"] is JsonArray oneOf && oneOf.Count(sub => Valid(value, sub)) != 1) return false;
        if (schema["not"] is { } not && Valid(value, not)) return false;

        if (schema["if"] is { } condition)
        {
            if (Valid(value, condition))
            {
                if (schema["then"] is { } then && !Valid(value, then)) return false;
            }
            else if (schema["else"] is { } otherwise && !Valid(value, otherwise))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A local <c>#/…</c> reference, walked from the schema's root.</summary>
    private static JsonNode? Resolve(string reference)
    {
        JsonNode? node = Schema.Value;
        foreach (var key in reference.Split('/').Skip(1))
        {
            node = node?[key];
        }

        return node;
    }

    /// <summary>The JSON type name, with a whole number as <c>integer</c>, as JavaScript's
    /// <c>Number.isInteger</c> reads it.</summary>
    private static string TypeOf(JsonNode? value) => value switch
    {
        null => "null",
        JsonArray => "array",
        JsonObject => "object",
        JsonValue v => v.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.String => "string",
            System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => "boolean",
            System.Text.Json.JsonValueKind.Number => double.IsInteger(v.GetValue<double>()) ? "integer" : "number",
            System.Text.Json.JsonValueKind.Null => "null",
            _ => "unknown",
        },
        _ => "unknown",
    };

    private static Regex PatternOf(string pattern) =>
        Patterns.GetOrAdd(pattern, p => new Regex(AsEcmaScript(p), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));

    /// <summary>
    /// A schema pattern rewritten so .NET reads it as JavaScript does (flag <c>u</c>, no
    /// <c>m</c>): <c>$</c> outside a class is the end of the input, never before a final line
    /// break, and <c>\d</c> is an ASCII digit, never another script's.
    /// </summary>
    internal static string AsEcmaScript(string pattern)
    {
        var result = new System.Text.StringBuilder(pattern.Length + 8);
        var inClass = false;
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length)
            {
                var next = pattern[++i];
                result.Append(next switch
                {
                    'd' => inClass ? "0-9" : "[0-9]",
                    'D' => inClass ? "\\x00-/:-\\uFFFF" : "[^0-9]",
                    _ => string.Concat("\\", next.ToString()),
                });
                continue;
            }

            if (c == '[') inClass = true;
            else if (c == ']') inClass = false;

            result.Append(!inClass && c == '$' ? "\\z" : c.ToString());
        }

        return result.ToString();
    }
}
