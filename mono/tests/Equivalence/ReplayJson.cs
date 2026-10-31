using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
internal sealed class ReplayJsonDocument : IDisposable
{
 internal ReplayElement RootElement{get;}
 private ReplayJsonDocument(JToken t){RootElement=new(t);}
 internal static ReplayJsonDocument Parse(string text){using var r=new JsonTextReader(new StringReader(text)){DateParseHandling=DateParseHandling.None};return new(JToken.ReadFrom(r));}
 public void Dispose(){}
}
internal readonly struct ReplayElement
{
 private readonly JToken t;internal ReplayElement(JToken value){t=value;}
 internal ReplayElement this[int i]=>new(t[i]!);
 internal ReplayElement GetProperty(string key)=>new(t[key]??throw new Exception("Missing replay field "+key));
 internal bool TryGetProperty(string key,out ReplayElement value){var c=t[key];value=new(c!);return c!=null;}
 internal IEnumerable<ReplayElement> EnumerateArray()=>((JArray)t).Select(x=>new ReplayElement(x));
 internal string? GetString()=>t.Value<string>();internal int GetInt32()=>t.Value<int>();internal bool GetBoolean()=>t.Value<bool>();
 internal string GetRawText()=>t.ToString(Formatting.None);
}
internal static class ReplayJson
{
 internal static T? Deserialize<T>(string text)=>JsonConvert.DeserializeObject<T>(text,new JsonSerializerSettings{DateParseHandling=DateParseHandling.None,TypeNameHandling=TypeNameHandling.None});
}
