namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private TemplateLookupWorkspace? _templateLookup;
    private readonly struct TemplateLookupKey : IEquatable<TemplateLookupKey>
    {
        internal readonly int[] Codes;
        internal readonly int Count,Hash;
        internal readonly string Style;
        internal TemplateLookupKey(int[] codes,int count,string style,int hash){Codes=codes;Count=count;Style=style;Hash=hash;}
        public bool Equals(TemplateLookupKey other)
        {
            if(Count!=other.Count||!StringComparer.Ordinal.Equals(Style,other.Style))return false;
            for(int i=0;i<Count;i++)if(Codes[i]!=other.Codes[i])return false;
            return true;
        }
        public override bool Equals(object? other)=>other is TemplateLookupKey key&&Equals(key);
        public override int GetHashCode()=>Hash;
    }
    private sealed class TemplateLookupWorkspace
    {
        private readonly Dictionary<LayoutItem,int> _items=new(SmartInventoryArrange.Migration.Compatibility.ManagedReferenceComparer<LayoutItem>.Instance);
        private readonly int[] _scratch;
        internal readonly Dictionary<TemplateLookupKey,List<Template>> Cache=new();
        internal TemplateLookupWorkspace(IReadOnlyList<LayoutItem> items)
        {
            _scratch=new int[items.Count];for(int i=0;i<items.Count;i++)_items.Add(items[i],i);
        }
        internal bool TryKey(LayoutItem[] members,string style,out TemplateLookupKey key)
        {
            key=default;if(style==null||members.Length>_scratch.Length)return false;
            int hash=StringComparer.Ordinal.GetHashCode(style);
            for(int i=0;i<members.Length;i++)
            {
                if(!_items.TryGetValue(members[i],out int code))return false;
                _scratch[i]=code;hash=unchecked(hash*16777619^code);
            }
            key=new(_scratch,members.Length,style,hash);return true;
        }
        internal void Remember(TemplateLookupKey borrowed,List<Template> templates)
        {
            var owned=new int[borrowed.Count];Array.Copy(borrowed.Codes,owned,owned.Length);
            Cache.Add(new(owned,owned.Length,borrowed.Style,borrowed.Hash),templates);
        }
    }
    private List<Template> Templates(LayoutItem[] members,string style)
    {
        if(!_wordRefill&&!_defaultVisualActive)return TemplatesOriginal(members,style);
        var workspace=_templateLookup??=new(_p.Items);
        if(!workspace.TryKey(members,style,out var key))return TemplatesOriginal(members,style);
        if(workspace.Cache.TryGetValue(key,out var cached))return cached;
        // The original text cache remains authoritative on EVERY first use,
        // including its delimiter aliases. Internal integer tuples only avoid
        // rebuilding that same long string on a subsequent identical lookup.
        // TemplatesOriginal never recurses into Templates, so the borrowed
        // scratch key is consumed before another lookup can overwrite it.
        var result=TemplatesOriginal(members,style);workspace.Remember(key,result);return result;
    }
}
