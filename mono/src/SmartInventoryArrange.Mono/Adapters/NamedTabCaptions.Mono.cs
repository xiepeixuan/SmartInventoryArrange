using System.Runtime.CompilerServices;

namespace SmartInventoryArrange;

// Weakly keyed by the warehouse, with exact captions as revision keys. Only
// data captured from the existing validated storage window is retained.
internal static class NamedTabCaptions
{
    private sealed class Cache
    {
        internal readonly Dictionary<int,(string Caption,NamedTabCatalog.Name Name)> Pages=new();
    }
    internal sealed record Snapshot(string[] Captions,Dictionary<int,NamedTabCatalog.Name> Names)
    {
        internal bool Current(ClosedInsertScope scope)
        {
            var tabs=Tabs(scope);
            if(tabs==null)return false;
            for(int i=0;i<Captions.Length;i++)
                if(!string.Equals(tabs.GetCaption(i)??"",Captions[i],StringComparison.Ordinal))return false;
            return true;
        }
    }
    private static readonly ConditionalWeakTable<GameItem,Cache> WarehouseNames=new();
    private static MachineryTabs? Tabs(ClosedInsertScope scope)
        =>!scope.Specified&&scope.Window.childElement is MachineryPanelRow row&&
            row.GetPanel("storage")?.content is MachineryTabs tabs&&tabs.count==scope.Pages.Length?tabs:null;
    internal static Snapshot? Read(ClosedInsertScope scope,bool includeDefaults=false)
    {
        NativeIdentity.AssertMainThread();
        var tabs=Tabs(scope);
        if(tabs==null)return null;
        var cache=WarehouseNames.GetValue(scope.Owner,_=>new Cache());
        if(cache.Pages.Count>tabs.count)cache.Pages.Clear();
        var captions=new string[tabs.count];
        var names=new Dictionary<int,NamedTabCatalog.Name>(tabs.count);
        bool useful=false;
        for(int i=0;i<tabs.count;i++)
        {
            string raw=captions[i]=tabs.GetCaption(i)??"";
            int page=i+1;
            if(!cache.Pages.TryGetValue(page,out var entry)||!string.Equals(entry.Caption,raw,StringComparison.Ordinal))
            {
                var name=NamedTabCatalog.IsDefault(NamedTabCatalog.Normalize(raw))?NamedTabCatalog.Name.Empty:NamedTabCatalog.Default.Parse(raw);
                cache.Pages[page]=entry=(raw,name);
            }
            names.Add(page,entry.Name);
            useful|=entry.Name.Useful;
        }
        return useful||includeDefaults?new(captions,names):null;
    }
}
