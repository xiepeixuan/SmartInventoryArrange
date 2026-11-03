using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace SmartInventoryArrange.Serialization;

// Adapter for this mod's immutable DTOs, not a general System.Text.Json replacement.
// Do not change JsonConvert.DefaultSettings or the game's serializer configuration.
public static class GameJson
{
    private static readonly DefaultContractResolver Contracts = new ReadablePropertiesOnly();
    // The state-tag schema is fixed. Bypass reflection/anonymous DTOs, not the
    // canonical format. Other DTOs continue to use the unchanged serializer.
    // A rented buffer is private to this thread AND call; large strings are not retained.
    private const int StateTagBufferLimit=16*1024;
    [ThreadStatic] private static StringBuilder? _stateTagBuffer;
    internal static string StateTagRow(SmartInventoryArrange.Core.StateTag tag)
    {
        var output=_stateTagBuffer??new StringBuilder(256);_stateTagBuffer=null;
        try
        {
            output.Append("{\"key\":");AppendJsonString(output,tag.Key);
            if(tag.Missing)output.Append(",\"missing\":true}");
            else
            {
                output.Append(",\"identifier\":");AppendJsonString(output,tag.Identifier);
                output.Append(",\"valueEnabled\":").Append(tag.Enabled?"true":"false");
                output.Append(",\"valueInt\":").Append(tag.Int.ToString(CultureInfo.InvariantCulture));
                output.Append(",\"valueLong\":").Append(tag.Long.ToString(CultureInfo.InvariantCulture));
                output.Append(",\"floatBits\":").Append(tag.FloatBits.ToString(CultureInfo.InvariantCulture));
                output.Append(",\"doubleBits\":").Append(tag.DoubleBits.ToString(CultureInfo.InvariantCulture));
                output.Append(",\"valueBool\":").Append(tag.Bool?"true":"false");
                output.Append(",\"internalValueString\":");AppendJsonString(output,tag.Text);output.Append('}');
            }
            return output.ToString();
        }
        finally
        {
            if(output.Capacity<=StateTagBufferLimit&&_stateTagBuffer==null){output.Clear();_stateTagBuffer=output;}
        }
    }
    private static void AppendJsonString(StringBuilder output,string? value)
    {
        if(value==null){output.Append("null");return;}
        output.Append('"');AppendEscaped(output,value);output.Append('"');
    }

    public static string Serialize<T>(T value)
    {
        var serializer = Newtonsoft.Json.JsonSerializer.Create(new JsonSerializerSettings {
            ContractResolver = Contracts, Culture = CultureInfo.InvariantCulture,
            NullValueHandling = NullValueHandling.Include, DefaultValueHandling = DefaultValueHandling.Include,
            TypeNameHandling = TypeNameHandling.None, ReferenceLoopHandling = ReferenceLoopHandling.Error,
            DateParseHandling = DateParseHandling.None, DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind,
            MaxDepth = 64
        });
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        using var writer = new FingerprintWriter(text) { Formatting = Formatting.None, Culture = CultureInfo.InvariantCulture };
        serializer.Serialize(writer, value, typeof(T)); writer.Flush(); return text.ToString();
    }
    public static byte[] SerializeToUtf8Bytes<T>(T value) => Encoding.UTF8.GetBytes(Serialize(value));

    private sealed class ReadablePropertiesOnly : DefaultContractResolver
    {
        protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
        {
            // Newtonsoft supplies the member metadata for the DTO being handled.
            // Do not dynamically look up a property on an arbitrary runtime type.
            var property=base.CreateProperty(member,memberSerialization);
            var info=member as PropertyInfo;
            var getter=info?.GetGetMethod(false);
            if(info==null||info.GetIndexParameters().Length!=0||getter==null||getter.IsStatic)
                property.Ignored=true;
            return property;
        }
    }
    private sealed class FingerprintWriter : JsonTextWriter
    {
        internal FingerprintWriter(TextWriter output) : base(output) { CloseOutput = false; }
        public override void WriteValue(string? value) { if (value == null) WriteNull(); else WriteRawValue(Quote(value)); }
        public override void WriteValue(char value) => WriteValue(value.ToString());
        public override void WritePropertyName(string name) => base.WritePropertyName(Escape(name), false);
        public override void WritePropertyName(string name, bool escape) => base.WritePropertyName(Escape(name), false);
        public override void WriteValue(double value)
        {
            if (!double.IsFinite(value)) throw new JsonSerializationException("Non-finite DTO number.");
            // Match the former netstandard serializer's G17 numeric representation
            // on each runtime, including that runtime's signed-zero formatting.
            WriteRawValue(value.ToString("G17", CultureInfo.InvariantCulture));
        }
        public override void WriteValue(float value)
        {
            if (!float.IsFinite(value)) throw new JsonSerializationException("Non-finite DTO number.");
            WriteRawValue(value.ToString("G9", CultureInfo.InvariantCulture));
        }
        public override void WriteValue(double? value) { if (value.HasValue) WriteValue(value.Value); else WriteNull(); }
        public override void WriteValue(float? value) { if (value.HasValue) WriteValue(value.Value); else WriteNull(); }
    }
    private static string Quote(string value) => "\"" + Escape(value) + "\"";
    private static string Escape(string value)
    {
        var result = new StringBuilder(value.Length);
        AppendEscaped(result,value);
        return result.ToString();
    }
    private static void AppendEscaped(StringBuilder result,string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '\\': result.Append("\\\\"); continue;
                case '\b': result.Append("\\b"); continue;
                case '\t': result.Append("\\t"); continue;
                case '\n': result.Append("\\n"); continue;
                case '\f': result.Append("\\f"); continue;
                case '\r': result.Append("\\r"); continue;
            }
            if (c >= 0x20 && c < 0x7f && c != '"' && c != '&' && c != '\'' && c != '+' && c != '<' && c != '>' && c != '`')
            { result.Append(c); continue; }
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                { Hex(result, c); Hex(result, value[++i]); continue; }
                c = '\ufffd';
            }
            else if (char.IsLowSurrogate(c)) c = '\ufffd';
            Hex(result, c);
        }
    }
    private static void Hex(StringBuilder output, char c) => output.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
}
