using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
// Pure fixture strings originate from the installed game's language assets and SmartFormat.
// No game factory or test translation convention is used.
public static class NativeNameFixture
{
    public static bool TablesReady=true,FailTables;
    public static readonly List<string> Queries=new();
    private static readonly JObject Oracle=Read();
    public static JObject ExpectedNames=>(JObject?)Oracle["Names"]??new();
    private static JObject Read()
    {
        using var stream=typeof(NativeNameFixture).Assembly.GetManifestResourceStream("NativeGameItemNames");
        if(stream==null)return new();
        using var reader=new StreamReader(stream);
        return JObject.Parse(reader.ReadToEnd());
    }
    public static string Localize(string table,string key,string fallback,object[] args)
    {
        if(!TablesReady)throw new Exception("language table read before readiness");
        string lang=LocHelper.Code.StartsWith("zh",StringComparison.OrdinalIgnoreCase)?"zh":LocHelper.Code.StartsWith("ru",StringComparison.OrdinalIgnoreCase)?"ru":"en";
        string query=lang+"|"+table+"|"+key+"|"+JsonConvert.SerializeObject(args);
        Queries.Add(query);
        return (string?)Oracle["Calls"]?[query]??fallback;
    }
}
namespace UnityEngine.Localization.Settings
{
    public sealed class NativeNameTableDatabase
    {
        public NativeNameTableHandle GetTableAsync(string table,object? locale)
        {
            if(NativeNameFixture.FailTables)throw new Exception("fixture table unavailable");
            return new();
        }
    }
    public sealed class NativeNameTableHandle
    {
        public bool IsValid()=>true;
        public bool IsDone=>NativeNameFixture.TablesReady;
        public UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus Status=>UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded;
    }
}

public static partial class LocHelper
{
    public static string GetLocalizedItem(string key,params object[] args)=>GetLocalizedOrDefault("Item",key,"",args);
    public static string GetLocalizedMechanic(string key,params object[] args)=>GetLocalizedOrDefault("Mechanic",key,"",args);
    public static string GetLocalizedUI(string key,params object[] args)=>GetLocalizedOrDefault("UI",key,"",args);
    public static string GetLocalizedMainMenu(string key,params object[] args)=>GetLocalizedOrDefault("MainMenu",key,"",args);
    public static string GetLocalizedPerkTable(string key,params object[] args)=>GetLocalizedOrDefault("PerkTable",key,"",args);
}
