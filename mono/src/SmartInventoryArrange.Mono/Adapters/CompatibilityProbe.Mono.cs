using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using HarmonyLib;

namespace SmartInventoryArrange;

internal enum CompatCause { OlderGame, NewerGame, SameVersion, HarmonyLibrary, Unknown }
internal enum CompatProbeSource { GameMetadata, Harmony, Unknown }
internal sealed class CompatProbeFailure:Exception
{
    internal string Member {get;}
    internal CompatProbeSource SourceOfFailure {get;}
    internal CompatProbeFailure(string member,CompatProbeSource source,Exception error):base(error.Message,error)
    {Member=member;SourceOfFailure=source;}
}

internal sealed record CompatDiagnostic(CompatFeature Feature,CompatCause Cause,string GameVersion,string Member,
    string ExceptionType,string Detail,string Target,string Owners,string? HarmonyProvider);

internal static partial class StartupCompatibility
{
    // Verified against the release manifest and the actual assembly fingerprints.
    internal const string TestedGameVersion="0.46D";
    private const BindingFlags AnyDeclared=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;

    internal static string CurrentGameVersion()
    {
        try{return Clean(Application.version??"").Trim();}
        catch{return "";}
    }

    private static (Version Number,char Revision)? ParseGameVersion(string value)
    {
        if(value.Length==0)return null;
        char last=value[value.Length-1],rev=last is >= 'A' and <= 'Z'?last:last is >= 'a' and <= 'z'?char.ToUpperInvariant(last):'\0';
        string numbers=rev=='\0'?value:value.Substring(0,value.Length-1);
        if(numbers.Any(c=>c!='.'&&(c<'0'||c>'9'))||!Version.TryParse(numbers,out var version))return null;
        return (new Version(version.Major,version.Minor,Math.Max(0,version.Build),Math.Max(0,version.Revision)),rev);
    }

    internal static CompatCause Classify(CompatProbeSource source,string version)
    {
        if(source==CompatProbeSource.Harmony)return CompatCause.HarmonyLibrary;
        if(source!=CompatProbeSource.GameMetadata||ParseGameVersion(version) is not {} live||ParseGameVersion(TestedGameVersion) is not {} tested)
            return CompatCause.Unknown;
        int order=live.Number.CompareTo(tested.Number);
        if(order==0)order=live.Revision.CompareTo(tested.Revision);
        return order<0?CompatCause.OlderGame:order>0?CompatCause.NewerGame:CompatCause.SameVersion;
    }

    // Independent CLR lookup means a tool-library failure cannot masquerade
    // as absent game metadata. Called only during compatibility checks.
    internal static MemberInfo VerifyLookup(string member,Func<MemberInfo?> metadata,Func<MemberInfo?> harmony,Type? expectedField=null,bool fieldLookup=false)
    {
        MemberInfo? native;
        try{native=metadata();}
        catch(AmbiguousMatchException ex){throw new CompatProbeFailure(member,CompatProbeSource.GameMetadata,ex);}
        catch(Exception ex){throw new CompatProbeFailure(member,CompatProbeSource.Unknown,ex);}
        if(native==null)
        {
            Exception error=fieldLookup||expectedField!=null?new MissingFieldException(member):new MissingMethodException(member);
            throw new CompatProbeFailure(member,CompatProbeSource.GameMetadata,error);
        }
        if(expectedField!=null&&native is FieldInfo field&&field.FieldType!=expectedField)
            throw new CompatProbeFailure(member,CompatProbeSource.GameMetadata,
                new MissingFieldException($"Field type changed: {member}; expected {expectedField}, found {field.FieldType}."));
        try
        {
            var resolved=harmony();
            if(!Equals(native,resolved))throw new InvalidOperationException("AccessTools returned a different or missing member while CLR metadata matched.");
            return resolved!;
        }
        catch(Exception ex){throw new CompatProbeFailure(member,CompatProbeSource.Harmony,ex);}
    }

    private static MethodInfo LookupMethod<T>(string name,Type[]? args)
        =>(MethodInfo)VerifyLookup(typeof(T).Name+"."+name,
            ()=>args==null?typeof(T).GetMethod(name,AnyDeclared):typeof(T).GetMethod(name,AnyDeclared,null,args,null),
            ()=>HarmonyMethod<T>(name,args));

    internal static FieldInfo LookupField<T>(string name,Type? expected=null)
        =>(FieldInfo)VerifyLookup(typeof(T).Name+"."+name,()=>typeof(T).GetField(name,AnyDeclared),()=>HarmonyField<T>(name),expected,true);

    private static void VerifySortMethod(string name,Type[]? args)
        =>VerifyLookup("InventorySortHelper."+name,
            ()=>args==null?typeof(InventorySortHelper).GetMethod(name,AnyDeclared):typeof(InventorySortHelper).GetMethod(name,AnyDeclared,null,args,null),
            ()=>HarmonySortMethod(name,args));

    private static void VerifySortStore()
        =>VerifyLookup("InventorySortHelper.undoSnapshots",()=>typeof(InventorySortHelper).GetField("undoSnapshots",AnyDeclared),
            HarmonySortStore,typeof(Dictionary<GameGridInventory,List<(GameItem item,GridShape shape)>>),true);

    private static void VerifyOptionGetter()
        =>VerifyLookup("EmporiumOption.SortMenuDisabled",
            ()=>typeof(EmporiumOption).GetProperty(nameof(EmporiumOption.SortMenuDisabled),AnyDeclared)?.GetGetMethod(true),HarmonyGetter);

    // Each probe is restricted to the game type declared by its caller.
    // Bind Harmony calls inside these frames so that an incompatible DLL
    // cannot fail JIT before the surrounding catch runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MethodInfo? HarmonyMethod<T>(string name,Type[]? args)=>AccessTools.DeclaredMethod(typeof(T),name,args);
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FieldInfo? HarmonyField<T>(string name)=>AccessTools.Field(typeof(T),name);
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MethodInfo? HarmonySortMethod(string name,Type[]? args)=>AccessTools.DeclaredMethod(typeof(InventorySortHelper),name,args);
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FieldInfo? HarmonySortStore()=>AccessTools.Field(typeof(InventorySortHelper),"undoSnapshots");
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MethodInfo? HarmonyGetter()=>AccessTools.PropertyGetter(typeof(EmporiumOption),nameof(EmporiumOption.SortMenuDisabled));
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string? HarmonyProvider()
    {
        var id=ModLoader.ModIdOfAssembly(typeof(AccessTools).Assembly);
        if(string.IsNullOrEmpty(id))return null;
        // An assembly owner is not inferred from other patches on a method.
        var name=ModLoader.Mods.FirstOrDefault(mod=>mod.Manifest.ID==id)?.Manifest.Name;
        return string.IsNullOrWhiteSpace(name)?null:Clean(name);
    }

    private static string? KnownHarmonyProvider()
    {
        try{return HarmonyProvider();}
        catch{return null;}
    }
}

