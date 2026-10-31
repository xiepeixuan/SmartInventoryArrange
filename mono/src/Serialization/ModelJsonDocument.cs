using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SmartInventoryArrange.Serialization;

// Strict model-only DOM seam. No type-name deserialization or state creation.
internal sealed class ModelJsonDocument : IDisposable
{
    internal ModelJsonElement RootElement { get; }
    private ModelJsonDocument(JToken root) { RootElement = new ModelJsonElement(root); }
    internal static ModelJsonDocument Parse(Stream stream)
    {
        using var text = new StreamReader(stream, new UTF8Encoding(false, true), true, 1024, true);
        using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double, MaxDepth = 64, CloseInput = false };
        var root = JToken.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error, CommentHandling = CommentHandling.Ignore });
        if (reader.Read()) throw new JsonReaderException("Trailing model data.");
        return new ModelJsonDocument(root);
    }
    public void Dispose() { }
}
internal readonly struct ModelJsonElement
{
    private readonly JToken _value;
    internal ModelJsonElement(JToken value) { _value = value; }
    internal ModelJsonElement GetProperty(string name)
    {
        if (!(_value is JObject obj) || !obj.TryGetValue(name, StringComparison.Ordinal, out var token)) throw new JsonReaderException("Missing model property: " + name);
        return new ModelJsonElement(token);
    }
    internal IEnumerable<ModelJsonElement> EnumerateArray()
    {
        if (!(_value is JArray array)) throw new JsonReaderException("Model array expected.");
        return array.Select(value => new ModelJsonElement(value));
    }
    internal string? GetString()
    {
        if (_value.Type == JTokenType.Null) return null;
        if (_value.Type != JTokenType.String) throw new JsonReaderException("Model string expected.");
        return _value.Value<string>();
    }
    internal double GetDouble()
    {
        if (_value.Type != JTokenType.Float && _value.Type != JTokenType.Integer) throw new JsonReaderException("Model number expected.");
        return _value.Value<double>();
    }
}
