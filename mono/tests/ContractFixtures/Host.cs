global using Il2Cpp;
using System.Collections;
using MelonLoader;
public sealed class Handler:Il2Cpp.TreeNodeRender { }
public sealed class FakeGameObject:UnityEngine.GameObject { }
public partial class RenderHandler:UnityEngine.Object
{ public static RenderHandler? current; public UnityEngine.Canvas? windowUICanvas; public enum ColorPalette { White } }
public sealed class ModLog { public ModLog(){}public ModLog(ModManifest m){} public void Log(object o)=>MelonLogger.Msg(o.ToString()!); public void Warning(object o)=>MelonLogger.Warning(o.ToString()!);public void Error(object o)=>MelonLogger.Error(o.ToString()!); }
public sealed class ConfigEntry<T> { public T Value;public readonly T Default;private readonly ModConfig? c;public ConfigEntry(T v,ModConfig? config=null){Value=Default=v;c=config;}public void Set(T v){Value=v;c?.Save();} }
public sealed class ModLoader : UnityEngine.Object {public static string? HarmonyOwner;private static readonly List<LoadedMod> mods=new(){new()};public static List<LoadedMod> LoadedMods=>mods;
public static string? ModIdOfAssembly(System.Reflection.Assembly assembly)=>assembly==typeof(HarmonyLib.AccessTools).Assembly?HarmonyOwner:null;
public static bool IsGameAssemblyName(string name)=>name==typeof(ModLoader).Assembly.GetName().Name;
public static List<LoadedMod> Mods=>new(mods); public static ModLoader Instance {get;set;}=new();public object StartCoroutine(IEnumerator job)=>MelonCoroutines.Start(job); }
public sealed class ModHelper
{
 // Existing contract suites exercise saved legacy profiles. The first-profile
 // suite explicitly opts out, including fresh-process native-format disk cases.
 public static Func<IEnumerator,object?>? InterceptCoroutine;
 public static object? StartCoroutine(string modId,IEnumerator job)=>InterceptCoroutine==null?MelonCoroutines.Start(job):InterceptCoroutine(job);
 public static Func<Action<System.Threading.CancellationToken>,bool>? InterceptBackground;
 public static bool RunInBackground(string modId,Action<System.Threading.CancellationToken> work,Action? onFinished)
 {
  if(onFinished!=null)throw new NotSupportedException("Fixture manually advances main-thread coroutines.");
  if(InterceptBackground!=null)return InterceptBackground(work);
  _=System.Threading.Tasks.Task.Run(()=>work(System.Threading.CancellationToken.None));
  return true;
 }
 public static bool LegacyProfileFixture=true;public static string? ConfigRoot;
 public static Dictionary<string,ModConfig> Configs=new();public static ModConfig GetConfig(string id){if(!Configs.TryGetValue(id,out var c)){Configs[id]=c=new ModConfig(id);if(LegacyProfileFixture&&ConfigRoot==null)c.Saved["ExperimentalDefaultOrientation"]="False";}return c;}
 public static Dictionary<string,string> Data=new();
 public static int DataReads,DataWrites,DataExistsChecks;public static Action<string,string>? BeforeWrite;public static Action<string>? BeforeExists,BeforeRead;public static string? DataRoot;
 public static void WriteModDataFileText(string id,string path,string text){DataWrites++;BeforeWrite?.Invoke(path,text);Data[id+"/"+path]=text;if(DataRoot!=null){string file=Path.Combine(DataRoot,id,path);Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,text);}}
 public static bool ModDataFileExists(string id,string path){DataExistsChecks++;BeforeExists?.Invoke(path);return DataRoot==null?Data.ContainsKey(id+"/"+path):File.Exists(Path.Combine(DataRoot,id,path));}
 public static string ReadModDataFileText(string id,string path){DataReads++;BeforeRead?.Invoke(path);return DataRoot==null?Data[id+"/"+path]:File.ReadAllText(Path.Combine(DataRoot,id,path));}
}
