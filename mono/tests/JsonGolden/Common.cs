using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
#if CANDIDATE
using J = SmartInventoryArrange.Serialization.GameJson;
#else
using J = System.Text.Json.JsonSerializer;
#endif
public static class JsonGolden
{
    public static int Run()
    {
        try
        {
            var rows = new SortedDictionary<string,string>(StringComparer.Ordinal);
            void Add<T>(string key,T value) { rows.Add(key,J.Serialize(value)); }
            Add("ascii",Enumerable.Range(0,128).Select(v=>((char)v).ToString()).ToArray());
            Add("bmp",Enumerable.Range(0,65536).Select(v=>((char)v).ToString()).ToArray());
            Add("surrogates",new[]{"😀","\ud800","\udfff","\ud800A","A\udfff","\ud83d\ude00","基础水\u2028é"});
            Add("keys",new Dictionary<string,string?>{{"\"+<&>\u001f基础水",null},{"null","null"},{"empty",""},{"date","2026-10-28T00:00:00Z"}});
            Add("null-default",new{empty="",missing=(string?)null,n=0,b=false,enabled=true,x=(double?)null});
            Add("record",new InstanceOrderInfo("wine\u001f0","wine_bottle","陈酿 <酒>"){WineState=2,AgeDays=99,VolumeUl=500000,Purity=98.35,IsEmpty=false,QualityRank=0});
            Add("numeric",new{a=98.35,b=double.Epsilon,c=-0.0,d=long.MaxValue,e=float.Epsilon,f=-0f,g=uint.MaxValue});
            ulong seed=0x12345678abcdef01;
            for(int i=0;i<4096;i++)
            {
                seed^=seed<<13;seed^=seed>>7;seed^=seed<<17;
                double d=BitConverter.Int64BitsToDouble((long)seed);float f=BitConverter.Int32BitsToSingle((int)seed);
                if(double.IsFinite(d))Add("double-"+i,d);
                if(float.IsFinite(f))Add("float-"+i,f);
            }
            Add("dates",new{at=new DateTimeOffset(2026,10,28,9,10,11,TimeSpan.FromHours(8)).AddTicks(1234567),utc=new DateTime(2026,10,28,1,10,11,DateTimeKind.Utc),id=Guid.Parse("12345678-1234-1234-1234-123456789abc")});
            Add("fields",new Fields{Field="field ignored",Value="property retained"});
            Add("field-order",new{z=1,A=2,child=new{value="item",isMissing=false},array=new[]{1,2,3}});
            var tag=new StateTag("OTHER",false,"OTHER",true,0,long.MinValue,unchecked((int)0x80000000),unchecked((long)0x8000000000000000),false,"基础水\0");
            var state=new ItemStateSnapshot("water|0","{}",Array.AsReadOnly(new[]{tag}));Add("state",new{row=tag.Row(),state.Fingerprint,state.SessionToken});
            var modelType=typeof(Native34Solver).Assembly.GetType("SmartInventoryArrange.Core.FrozenPreferenceModel",true)!;
            var model=modelType.GetMethod("LoadEmbedded",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static)!.Invoke(null,null)!;
            var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            Add("model-bits",new{names=(string[])modelType.GetField("_names",flags)!.GetValue(model)!,scale=((double[])modelType.GetField("_scale",flags)!.GetValue(model)!).Select(BitConverter.DoubleToInt64Bits).ToArray(),weights=((double[])modelType.GetField("_weights",flags)!.GetValue(model)!).Select(BitConverter.DoubleToInt64Bits).ToArray()});
            for(int n=0;n<16;n++)
            {
                var tags=Enumerable.Range(0,12).Select(i=>new StateTag("TAG"+i,i==0,i==1?null:"原始状态"+i,i%2==0,i==2?int.MinValue:i,i==3?long.MaxValue:i,unchecked((int)(0x80000000u+(uint)(i*101+n))),unchecked((long)(0x8000000000000000UL+(ulong)(i*101+n))),i%3==0,i==4?null:i==5?"":"基础水\0")).ToArray();
                var raw=new ItemStateSnapshot("same-id|0","{}",Array.AsReadOnly(tags));Add("raw-state-"+n,new{raw.Fingerprint,raw.SessionToken,rows=tags.Select(t=>t.Row()).ToArray()});
            }
#if CANDIDATE
            var previous=Newtonsoft.Json.JsonConvert.DefaultSettings;
            Func<Newtonsoft.Json.JsonSerializerSettings> injected=()=>new Newtonsoft.Json.JsonSerializerSettings{NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore,ContractResolver=new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver()};
            try{Newtonsoft.Json.JsonConvert.DefaultSettings=injected;Add("global-defaults-isolated",new{NamedValue="基础水",Missing=(string?)null});if(!ReferenceEquals(Newtonsoft.Json.JsonConvert.DefaultSettings,injected))throw new Exception("Global game JSON settings modified");}
            finally{Newtonsoft.Json.JsonConvert.DefaultSettings=previous;}
#else
            Add("global-defaults-isolated",new{NamedValue="基础水",Missing=(string?)null});
#endif
            var culture=CultureInfo.CurrentCulture;
            foreach(string code in new[]{"en-US","fr-FR","tr-TR","zh-CN"})
            {CultureInfo.CurrentCulture=new CultureInfo(code);Add("culture-"+code,new{water=98.35,text="基础水",i=1234});}
            CultureInfo.CurrentCulture=culture;
            bool rejectsNaN=false,rejectsInfinity=false;try{J.Serialize(double.NaN);}catch{rejectsNaN=true;}try{J.Serialize(float.PositiveInfinity);}catch{rejectsInfinity=true;}Add("non-finite",new{rejectsNaN,rejectsInfinity});
            string expected=J.Serialize(new{v=98.35,name="基础水"});var checks=new bool[128];Parallel.For(0,128,i=>checks[i]=J.Serialize(new{v=98.35,name="基础水"})==expected);Add("threaded",checks.All(x=>x));
            var output=Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!;File.WriteAllText(output,J.Serialize(rows),new UTF8Encoding(false));
            Console.WriteLine("JSON_GOLDEN rows="+rows.Count+" bmp=65536 concurrent=128 exit=0");return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
    public sealed class Fields {public string Field="";public string Value{get;set;}="";}
}
