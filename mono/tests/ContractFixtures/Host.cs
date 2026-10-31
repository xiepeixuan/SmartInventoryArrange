global using Il2Cpp;
using System.Collections;
using MelonLoader;
public sealed class Handler { public FakeGameObject gameObject=new(); }
public sealed class FakeGameObject:UnityEngine.GameObject { public string tag=""; }
public static class RenderHandler { public enum ColorPalette { White } }
public sealed class ModLog { public ModLog(){}public ModLog(ModManifest m){} public void Log(object o)=>MelonLogger.Msg(o.ToString()!); public void Warning(object o)=>MelonLogger.Warning(o.ToString()!);public void Error(object o)=>MelonLogger.Error(o.ToString()!); }
public sealed class ConfigEntry<T> { public T Value;private readonly ModConfig? c;public ConfigEntry(T v,ModConfig? config=null){Value=v;c=config;}public void Set(T v){Value=v;c?.Save();} }
public sealed class ModLoader { public static ModLoader Instance=new();public object StartCoroutine(IEnumerator job)=>MelonCoroutines.Start(job); }
public static class ModHelper
{
 public static Dictionary<string,ModConfig> Configs=new();public static ModConfig GetConfig(string id){if(!Configs.TryGetValue(id,out var c))Configs[id]=c=new ModConfig(id);return c;}
 public static Dictionary<string,string> Data=new();
 public static int DataReads,DataWrites,DataExistsChecks;public static Action<string,string>? BeforeWrite;
 public static void WriteModDataFileText(string id,string path,string text){DataWrites++;BeforeWrite?.Invoke(path,text);Data[id+"/"+path]=text;}
 public static bool ModDataFileExists(string id,string path){DataExistsChecks++;return Data.ContainsKey(id+"/"+path);}
 public static string ReadModDataFileText(string id,string path){DataReads++;return Data[id+"/"+path];}
}
