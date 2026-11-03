using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SmartInventoryArrange.Core;
using J=SmartInventoryArrange.Serialization.GameJson;
public static class StateSerializationChecks
{
 public static int Run(){try{
  int checks=0;void Check(bool v,string label){if(!v)throw new Exception(label);checks++;}
  string Legacy(StateTag t)=>t.Missing?J.Serialize(new{key=t.Key,missing=true}):J.Serialize(new{key=t.Key,identifier=t.Identifier,valueEnabled=t.Enabled,valueInt=t.Int,valueLong=t.Long,floatBits=t.FloatBits,doubleBits=t.DoubleBits,valueBool=t.Bool,internalValueString=t.Text});
  string Hash(IEnumerable<StateTag> tags){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(J.SerializeToUtf8Bytes(tags.Select(Legacy).OrderBy(x=>x,StringComparer.Ordinal)))).Replace("-","");}
  var texts=new string?[]{null,"","null","\"\\\b\t\n\f\r<>&+'`","中文😀é\u2028\u2029","\ud800","\udfff","x\ud800y","\ud83d\ude00",new string(Enumerable.Range(0,65536).Select(i=>(char)i).ToArray()),new string('中',30000)};
  var tags=new List<StateTag>();ulong seed=0x12345678abcdef01;
  ulong Next(){seed^=seed<<13;seed^=seed>>7;seed^=seed<<17;return seed;}
  string RandomText(){var chars=new char[(int)(Next()%48)];for(int i=0;i<chars.Length;i++)chars[i]=(char)Next();return new string(chars);}
  foreach(var text in texts)foreach(bool missing in new[]{false,true})foreach(int n in new[]{0,1,int.MinValue,int.MaxValue}){
   var t=new StateTag(text!,missing,text,n%2==0,n,n==0?long.MinValue:long.MaxValue,n,unchecked((long)Next()),n%2!=0,text);Check(t.Row()==Legacy(t),"edge-row");tags.Add(t);
  }
  for(int i=0;i<2048;i++){
   var t=new StateTag(RandomText(),i%7==0,i%5==0?null:RandomText(),i%2==0,unchecked((int)Next()),unchecked((long)Next()),unchecked((int)Next()),unchecked((long)Next()),i%3==0,i%11==0?null:RandomText());Check(t.Row()==Legacy(t),"fuzz-row-"+i);tags.Add(t);
  }
  var oldCulture=Thread.CurrentThread.CurrentCulture;
  try{foreach(string locale in new[]{"en-US","fr-FR","tr-TR","ar-SA"}){Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo(locale);foreach(var t in tags.Take(88))Check(t.Row()==Legacy(t),"culture-"+locale);}}
  finally{Thread.CurrentThread.CurrentCulture=oldCulture;}
  for(int n=0;n<32;n++){
   var sample=tags.Skip(n*7).Take(17).Concat(new[]{new StateTag("CONTAINER_TEMP_TAG",false,"CONTAINER_TEMP_TAG",true,0,0,0,BitConverter.DoubleToInt64Bits(n+.25),false,null)}).OrderBy(t=>t.Key,StringComparer.Ordinal).ToArray();
   var snapshot=new ItemStateSnapshot("item|stack","{\"name\":\"中文\"}",sample);string integrity=Hash(sample);
   Check(snapshot.Integrity==integrity,"strict-hash");Check(snapshot.Fingerprint==snapshot.Prefix+"|instance-order={\"order\":"+snapshot.OrderJson+",\"stateIntegrity\":\""+integrity+"\"}","fingerprint");
   Check(snapshot.SessionToken==snapshot.Prefix+"|order="+snapshot.OrderJson+"|state="+Hash(sample.Select(t=>TemperatureDriftGuard.Thermal(t)?t with{DoubleBits=0}:t)),"session-token");
  }
  var pool=typeof(J).GetField("_stateTagBuffer",BindingFlags.Static|BindingFlags.NonPublic);
  if(pool!=null){var huge=new StateTag("huge",false,"id",false,0,0,0,0,false,texts.Last());_ = huge.Row();Check(pool.GetValue(null)==null,"oversize-buffer-not-retained");}
  Parallel.For(0,128,i=>{var t=tags[i*13%tags.Count];if(t.Row()!=Legacy(t))throw new Exception("parallel-row");if(pool?.GetValue(null) is StringBuilder b&&b.Capacity>16384)throw new Exception("unbounded-pool");});checks+=128;
  Check(J.Serialize(new{a="中文",b=1,c=-0.0}).Contains("\\u4E2D"),"generic-serializer-retained");
  Console.WriteLine($"STATE_SERIALIZATION checks={checks}/{checks} canonicalBytes=True hashAndSession=True utf16AndCulture=True concurrent=128 poolBounded=True exit=0");return 0;
 }catch(Exception ex){Console.WriteLine(ex);return 1;}}
}
