using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GaussianSplat.Unity.Compatibility;

// JSON operations used by the shared GltfLoader and signed Hub transport. Unity provides the
// Newtonsoft assembly via com.unity.nuget.newtonsoft-json. No serializer/reflection.
// This is not a general System.Text.Json replacement.
internal sealed class JsonDocument : IDisposable
{
    public JsonElement RootElement { get; }
    private JsonDocument(JToken token) => RootElement = new(token);
    public static JsonDocument Parse(byte[] utf8)
    {
        using var input = new StringReader(new UTF8Encoding(false, true).GetString(utf8));
        using var reader = new JsonTextReader(input) {
            MaxDepth = 64, DateParseHandling = DateParseHandling.None,
            FloatParseHandling = FloatParseHandling.Double
        };
        var token = JToken.ReadFrom(reader, new JsonLoadSettings {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
            CommentHandling = CommentHandling.Ignore
        });
        if (reader.Read()) throw new InvalidDataException("Trailing JSON content.");
        return new JsonDocument(token);
    }
    public void Dispose() { }
}

internal readonly struct JsonElement
{
    private readonly JToken token;
    internal JsonElement(JToken token) => this.token = token;
    public bool TryGetProperty(string name, out JsonElement value)
    {
        if (token is not JObject obj) throw new InvalidDataException("Expected JSON object.");
        if (obj.TryGetValue(name, StringComparison.Ordinal, out var child) && child != null) {
            value = new JsonElement(child); return true;
        }
        value = default; return false;
    }
    public JsonElement GetProperty(string name) => TryGetProperty(name, out var value)
        ? value : throw new InvalidDataException("Required JSON property missing: " + name);
    public IEnumerable<JsonElement> EnumerateArray() => token is JArray array
        ? array.Select(x => new JsonElement(x)) : throw new InvalidDataException("Expected JSON array.");
    public IEnumerable<JsonProperty> EnumerateObject() => token is JObject obj
        ? obj.Properties().Select(p => new JsonProperty(p.Name, new JsonElement(p.Value))) : throw new InvalidDataException("Expected JSON object.");
    public int GetArrayLength() => token is JArray a ? a.Count : throw new InvalidDataException("Expected JSON array.");
    public JsonElement Clone() => new(token.DeepClone());
    public static bool DeepEquals(JsonElement a, JsonElement b) => JToken.DeepEquals(a.token,b.token);
    public string GetRawText() => token.ToString(Formatting.None);
    public Guid GetGuid() => Guid.ParseExact(GetString() ?? "", "D");
    public long GetInt64() => token.Type == JTokenType.Integer ? token.Value<long>() : throw new InvalidDataException("Expected integer.");
    public JsonValueKind ValueKind => token.Type switch {
        JTokenType.Object => JsonValueKind.Object, JTokenType.Array => JsonValueKind.Array,
        JTokenType.String => JsonValueKind.String, JTokenType.Null => JsonValueKind.Null,
        _ => JsonValueKind.Other
    };
    public int GetInt32() => token.Type == JTokenType.Integer
        ? token.Value<int>() : throw new InvalidDataException("Expected JSON integer.");
    public float GetSingle() => token.Type is JTokenType.Integer or JTokenType.Float
        ? token.Value<float>() : throw new InvalidDataException("Expected JSON number.");
    public bool GetBoolean() => token.Type == JTokenType.Boolean
        ? token.Value<bool>() : throw new InvalidDataException("Expected JSON boolean.");
    public string? GetString() => token.Type == JTokenType.Null ? null : token.Type == JTokenType.String
        ? token.Value<string>() : throw new InvalidDataException("Expected JSON string.");
}

internal enum JsonValueKind { Object, Array, String, Null, Other }
internal readonly record struct JsonProperty(string Name, JsonElement Value);
