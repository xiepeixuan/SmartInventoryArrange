namespace SmartInventoryArrange.Core;

// Per-operation profile. Units are useful for merging, but the first-stage
// resident count (one inventory instance, including one stack) breaks S ties.
internal sealed class PageContentIndex
{
    private const long CellMass=1_000_000;
    internal const int ThresholdPercent=25;
    internal const int BroadWeight=55,HouseholdWeight=30,SpecificWeight=100;
    private const int Exact=2,Related=1;
    private static readonly HashSet<string> Broad=new(StringComparer.Ordinal)
        {"FOOD","MEDICAL","MATERIAL","SUBSTANCE","WEAPON","TOOL","MODULE"};
    private static readonly HashSet<string> Detail=new(StringComparer.Ordinal)
    {
        "SUPPLY_CRATE","SECURITY_SUPPLY","MEDICAL_TOOL","ART","WATER","WATER_RATION","FARMING_SUPPLIES","CHEMICAL_SUPPLIES",
        "FRESH_FOOD","PROCESSED_FOOD","TREAT","BREVAGE","DOCUMENT","ACCESS_CARD","SEED","MODIFIED_SEED",
        "BASIC_MATERIAL","REFINED_MATERIAL","ENERGY_CELL","NARCOTIC","POISON","STORAGE","WATER_PURIFICATION_SUPPLY",
        "OXYGEN_SUPPLY","ALCOHOL","MELEE_WEAPON","FIREARM","AMMUNITION","MUNITION","GUN_MOD",
        "NODE","HYDROPONIC_MODULE","ALARM_MODULE","PRINTER_MODULE","EVAPORATOR_MODULE","MACHINE","ORGAN","ARMOR","FILTER","LOTTERY","JUNK"
    };
    // Design policy, not a claim about the native type system. Exact matches
    // have priority; a profile bin contributes at most once per request.
    private static readonly (string Left,string Right)[] RelatedTags=
    {
        ("AMMUNITION","FIREARM"),("AMMUNITION","GUN_MOD"),("AMMUNITION","MUNITION"),("WATER_RATION","WATER")
    };
    internal readonly record struct Quantity(int Instances,long Units);
    private readonly Dictionary<string,Quantity> _items=new(StringComparer.Ordinal);
    private readonly Dictionary<string,long> _mass=new(StringComparer.Ordinal);
    private long _occupied;
    private readonly List<string> _canonical=new(8);
    internal void Clear(){_items.Clear();_mass.Clear();_canonical.Clear();_occupied=0;}
    internal Quantity Count(string itemId)=>_items.GetValueOrDefault(itemId);
    internal static int Weight(string tag)=>tag=="HOUSEHOLD_GOOD"?HouseholdWeight:
        Broad.Contains(tag)?BroadWeight:Detail.Contains(tag)?SpecificWeight:0;

    internal void Add(string itemId,int units,int cells,IReadOnlyList<string>? tags)
    {
        if(cells<=0)return; // a system host is not physically in this page
        var quantity=Count(itemId);
        _items[itemId]=new(quantity.Instances+1,quantity.Units+Math.Max(units,0));
        long area=cells*CellMass;
        _occupied+=area;
        if(tags==null||tags.Count==0)return;
        if(tags.Count==1)
        {
            string tag=tags[0];
            if(Weight(tag)>0)_mass[tag]=_mass.GetValueOrDefault(tag)+area;
            return;
        }
        if(tags.Count==2)
        {
            string a=tags[0],b=tags[1];
            if(string.CompareOrdinal(a,b)>0)(a,b)=(b,a);
            int wa=Weight(a),wb=Weight(b);
            if(a==b||wb==0)
            {if(wa>0)_mass[a]=_mass.GetValueOrDefault(a)+area;}
            else if(wa==0)_mass[b]=_mass.GetValueOrDefault(b)+area;
            else
            {
                long take=area*wa/(wa+wb);
                _mass[a]=_mass.GetValueOrDefault(a)+take;
                _mass[b]=_mass.GetValueOrDefault(b)+area-take;
            }
            return;
        }
        var chosen=_canonical;chosen.Clear();
        for(int i=0;i<tags.Count;i++)
        {
            var tag=tags[i];
            if(Weight(tag)>0&&!chosen.Contains(tag))chosen.Add(tag);
        }
        chosen.Sort(StringComparer.Ordinal);
        int weights=0;
        foreach(var tag in chosen)weights+=Weight(tag);
        long remaining=area;
        for(int i=0;i<chosen.Count;i++)
        {
            string tag=chosen[i];
            long take=i==chosen.Count-1?remaining:area*Weight(tag)/weights;
            _mass[tag]=_mass.GetValueOrDefault(tag)+take;
            remaining-=take;
        }
        chosen.Clear();
    }

    internal readonly record struct Match(long Matched,long Total)
    {
        internal bool Suitable=>Total>0&&Matched*100>=Total*ThresholdPercent;
        internal decimal Ratio=>Total==0?0:(decimal)Matched/Total;
    }
    internal Match Similarity(IReadOnlyList<string>? incomingTags)
    {
        if(_occupied==0||incomingTags==null||incomingTags.Count==0)return default;
        long match=0;
        foreach(var entry in _mass)
        {
            int level=0;
            for(int index=0;index<incomingTags.Count;index++)
            {
                var incoming=incomingTags[index];
                if(incoming==entry.Key){level=Exact;break;}
                if(level!=0)continue;
                foreach(var pair in RelatedTags)
                    if(incoming==pair.Left&&entry.Key==pair.Right||incoming==pair.Right&&entry.Key==pair.Left)
                    {level=Related;break;}
            }
            match+=entry.Value*level;
        }
        return new(match,_occupied*Exact);
    }

    internal readonly record struct RankedTab(int Tab,int NativeRank,int Same,Match Score);
    internal static (RankedTab[] Same,RankedTab[] Similar) Rank(string itemId,IReadOnlyList<string> tags,
        IReadOnlyList<(int Tab,PageContentIndex Index)> pagesInNativeOrder)
    {
        var ranked=pagesInNativeOrder.Select((p,n)=>new RankedTab(p.Tab,n,p.Index.Count(itemId).Instances,p.Index.Similarity(tags))).ToArray();
        return (ranked.Where(p=>p.Same>0).OrderByDescending(p=>p.Same).ThenBy(p=>p.NativeRank).ToArray(),
                ranked.Where(p=>p.Same==0&&p.Score.Suitable).OrderByDescending(p=>p.Score.Ratio).ThenBy(p=>p.NativeRank).ToArray());
    }
}
