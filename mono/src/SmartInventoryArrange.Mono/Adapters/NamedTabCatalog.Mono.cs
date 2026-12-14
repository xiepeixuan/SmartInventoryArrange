using System.Globalization;
using System.Text;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

// Immutable language data. The game supplies the captions; no inventory or
// global localization objects are touched when parsing a name.
internal sealed class NamedTabCatalog
{
    internal sealed record Name(string[] Items,string[] Tags,bool Fallback)
    {
        internal static readonly Name Empty=new(Array.Empty<string>(),Array.Empty<string>(),false);
        // Exact label identity is distinct from whether the name is suitable
        // for routing. Generic UI filters must not attract unrelated items.
        internal string? DisplayCategory { get; init; }
        internal bool Useful=>Fallback||Items.Length!=0||Tags.Length!=0;
        // Some sizes share one ItemId. The optional qualifier is read from the actual
        // instance, not inferred from count, contents, translated strings or orientation.
        internal string? Variant { get; init; }
        internal int Match(string id,IReadOnlyList<string> tags,string? sprite=null)
        {
            if(Array.IndexOf(Items,id)>=0&&(Variant==null||Variant==sprite))return 2;
            // This directory entry has only the broad WEAPON type. Match its
            // specific tab category without changing native types or admission.
            if(id=="stun_gun"&&Array.IndexOf(Tags,"FIREARM")>=0)return 1;
            for(int i=0;i<Tags.Length;i++)
                for(int j=0;j<tags.Count;j++)
                    if(Tags[i]==tags[j])return 1;
            return 0;
        }
    }
    private sealed class Word
    {
        internal readonly HashSet<string> Items=new(StringComparer.Ordinal),Tags=new(StringComparer.Ordinal);
        internal bool Fallback;
    }
    // The only added spellings are the traditional forms of 类 / 库 / 柜 / 区.
    private static readonly string[] CategorySuffixes=
        {"物","品","类","類","支","械","材","具","料","用品","库","庫","柜","櫃","箱","区","區"};
    private static readonly string[] CategoryModifiers=
        {"备用","備用","备份","備份","储备","儲備","存放","库存","庫存","专用","專用"};
    private readonly Dictionary<char,(string Text,Word Entry)[]> _words;
    private readonly Dictionary<string,HashSet<string>> _exact=new(StringComparer.Ordinal);
    private readonly Dictionary<string,Name> _variants=new(StringComparer.Ordinal);
    private readonly HashSet<string> _moduleCaptions=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> _labels=new(StringComparer.Ordinal);
    internal static NamedTabCatalog Default=>Embedded.Value;
    private static readonly Lazy<NamedTabCatalog> Embedded=new(()=>
    {
        using var stream=typeof(NamedTabCatalog).Assembly.GetManifestResourceStream("SmartInventoryArrange.NamedTabVocabulary.tsv")
            ??throw new InvalidOperationException("Named tab vocabulary was not embedded.");
        using var reader=new System.IO.StreamReader(stream);
        return new NamedTabCatalog(reader);
    });

    internal NamedTabCatalog(System.IO.TextReader table)
    {
        var words=new Dictionary<string,Word>(StringComparer.Ordinal);
        void Add(string text,string kind,string id)
        {
            if(text.Length==0)return;
            if(!words.TryGetValue(text,out var word))words.Add(text,word=new Word());
            if(kind=="item")word.Items.Add(id);
            else if(kind=="category")word.Tags.Add(id);
            else word.Fallback=true;
        }
        while(table.ReadLine() is {} line)
        {
            if(line.Length==0||line[0]=='#')continue;
            var cells=line.Split('\t');
            if(cells.Length!=5||cells[0] is not ("item" or "category" or "fallback"))
                throw new FormatException("Invalid named tab vocabulary row.");
            string text=Normalize(cells[4]);
            if(cells[2].StartsWith("variant:",StringComparison.Ordinal))
            {
                _variants[text]=new(new[]{cells[1]},Array.Empty<string>(),false){Variant=cells[2].Substring(8)};
                continue;
            }
            if(cells[2] is "game-exact" or "legacy-exact")
            {
                // New full names must not introduce category matches inside unrelated captions.
                if(!_exact.TryGetValue(text,out var set))_exact.Add(text,set=new(StringComparer.Ordinal));
                set.Add(cells[1]);
                continue;
            }
            if(cells[2]=="game-category")
            {
                _labels[text]=cells[1];
                if(cells[1]=="MODULE")_moduleCaptions.Add(cells[4]);
                if(IsFilter(cells[1]))continue;
            }
            Add(text,cells[0],cells[1]);
            if(cells[3]=="en"&&EnglishPlural(text) is {} plural)Add(plural,cells[0],cells[1]);
        }
        _words=words.OrderByDescending(p=>p.Key.Length).ThenBy(p=>p.Key,StringComparer.Ordinal)
            .GroupBy(p=>p.Key[0]).ToDictionary(g=>g.Key,g=>g.Select(p=>(p.Key,p.Value)).ToArray());
    }

    internal static string Normalize(string name)
    {
        // The game's 12 UTF-16 limit can split a surrogate pair. Ignore the
        // invalid code unit rather than rejecting the drop.
        var clean=new StringBuilder(name.Length);
        for(int i=0;i<name.Length;i++)
        {
            char c=name[i];
            if(char.IsHighSurrogate(c)&&i+1<name.Length&&char.IsLowSurrogate(name[i+1])){i++;continue;}
            if(!char.IsSurrogate(c))clean.Append(c);
        }
        string folded=clean.ToString().Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        clean.Clear();
        bool boundary=false;
        foreach(char c in folded)
        {
            if(char.IsWhiteSpace(c)||c is '&' or '+' or '/' or '和' or '与' or '與' or '、' or ',')
            {boundary=true;continue;}
            var category=char.GetUnicodeCategory(c);
            if(!char.IsLetterOrDigit(c)&&category!=UnicodeCategory.NonSpacingMark)
            {
                // Emoji/ornaments do not split a name. Hyphens/apostrophes
                // in real localized names are conventional word boundaries.
                if(c is '-' or '\'' or '’' or '–' or '—')boundary=true;
                continue;
            }
            if(c is >= '\uFE00' and <= '\uFE0F'||c=='\u20E3')continue;
            if(boundary&&clean.Length!=0)clean.Append(' ');
            boundary=false;
            clean.Append(c);
        }
        return clean.ToString();
    }

    internal static bool IsDefault(string normalized)
    {
        if(normalized.Length==0)return true;
        foreach(string prefix in new[]{"标签页","標籤頁","tab","вкладка"})
        {
            if(!normalized.StartsWith(prefix,StringComparison.Ordinal))continue;
            int offset=prefix.Length;
            if(offset<normalized.Length&&normalized[offset]==' ')offset++;
            if(offset<normalized.Length&&normalized.Skip(offset).All(char.IsDigit))return true;
        }
        return false;
    }

    private static bool IsFilter(string tag)=>tag is "STORAGE" or "MODULE" or "NODE" or "MODDABLE"
        or "RESTRICTED_1" or "RESTRICTED_2" or "RESTRICTED_3" or "ALL_TYPE" or "ALL_TYPE_EXCEPT_CONTRABAND";

    internal Name Parse(string? caption)
    {
        string text=Normalize(caption??"");
        if(IsDefault(text))return Name.Empty;
        if(_variants.TryGetValue(text,out var variant))return variant;
        if(_labels.TryGetValue(text,out var label)&&IsFilter(label))
        {
            // Only the verbatim UI caption is a category; never tokenize the filter.
            if(label=="MODULE"&&caption!=null&&_moduleCaptions.Contains(caption))
                return Name.Empty with{DisplayCategory=label,Tags=new[]{label}};
            return Name.Empty with{DisplayCategory=label};
        }
        var ids=new HashSet<string>(StringComparer.Ordinal);
        if(_exact.TryGetValue(text,out var products))ids.UnionWith(products);
        var tags=new HashSet<string>(StringComparer.Ordinal);
        bool fallback=false,unknown=false;
        for(int i=0;i<text.Length;)
        {
            if(text[i]==' '){i++;continue;}
            bool found=false;
            if(_words.TryGetValue(text[i],out var candidates))
            foreach(var (key,word) in candidates)
            {
                int end=i+key.Length;
                if(end>text.Length||string.CompareOrdinal(text,i,key,0,key.Length)!=0)continue;
                bool left=i==0||text[i-1]==' ',right=end==text.Length||text[end]==' ';
                // Longer dictionary entries have already been checked. A
                // one-character category may grow only to a whole token:
                // keyword + one listed suffix + optional modifier and tab number.
                if(key.Length==1)
                {
                    if(!left)continue;
                    if(!right)
                    {
                        int tokenEnd=text.IndexOf(' ',end);
                        if(tokenEnd<0)tokenEnd=text.Length;
                        int suffixEnd=tokenEnd;
                        while(suffixEnd>end&&char.IsDigit(text[suffixEnd-1]))suffixEnd--;
                        if(suffixEnd>end&&(word.Tags.Count==0||!IsCategorySuffix(text,end,suffixEnd)))continue;
                        end=tokenEnd;
                    }
                }
                else if((!left&&IsWestern(key[0])&&IsWestern(text[i-1]))||
                    (!right&&IsWestern(key[key.Length-1])&&IsWestern(text[end])&&!OnlyTabNumber(text,end)))continue;
                // Explicit catch-all aliases (e.g. "杂物") remain F even
                // if there is a native label spelled exactly the same.
                if(word.Fallback)fallback=true;
                else{ids.UnionWith(word.Items);tags.UnionWith(word.Tags);}
                i=end;found=true;break;
            }
            if(found)continue;
            if(!char.IsDigit(text[i]))unknown=true;
            i++;
        }
        return new(ids.OrderBy(s=>s,StringComparer.Ordinal).ToArray(),tags.OrderBy(s=>s,StringComparer.Ordinal).ToArray(),
            fallback&&!unknown&&ids.Count==0&&tags.Count==0){DisplayCategory=label};
    }

    private static bool IsCategorySuffix(string text,int start,int end)
    {
        foreach(var suffix in CategorySuffixes)
        {
            int tail=start+suffix.Length;
            if(tail>end||string.CompareOrdinal(text,start,suffix,0,suffix.Length)!=0)continue;
            if(tail==end||CategoryModifiers.Any(m=>end-tail==m.Length&&string.CompareOrdinal(text,tail,m,0,m.Length)==0))
                return true;
        }
        return false;
    }

    private static bool OnlyTabNumber(string text,int at)
    {
        if(!char.IsDigit(text[at]))return false;
        while(++at<text.Length&&char.IsDigit(text[at])){}
        return at==text.Length||text[at]==' ';
    }

    // These are aliases for original English labels, not general stemming.
    // In particular an English match never accepts the middle of another word.
    private static bool IsWestern(char c)=>char.IsDigit(c)||c is >= '\u0041' and <= '\u024F'&&char.IsLetter(c)||
        c is >= '\u0400' and <= '\u052F'&&char.IsLetter(c);
    private static string? EnglishPlural(string text)
    {
        int split=text.LastIndexOf(' ')+1;
        string tail=text.Substring(split);
        if(tail.Length<2||!tail.All(c=>c is >= 'a' and <= 'z')||tail.EndsWith("s",StringComparison.Ordinal)&&!tail.EndsWith("ss",StringComparison.Ordinal))
            return null;
        string? plural=tail switch
        {
            "fish" or "deer" or "sheep" or "equipment" or "misc" or "ammo"=>null,
            "knife"=>"knives","life"=>"lives","leaf"=>"leaves","loaf"=>"loaves","mouse"=>"mice","tooth"=>"teeth",
            _ when tail.EndsWith("ch",StringComparison.Ordinal)||tail.EndsWith("sh",StringComparison.Ordinal)||
                tail.EndsWith("ss",StringComparison.Ordinal)||tail.EndsWith("x",StringComparison.Ordinal)||tail.EndsWith("z",StringComparison.Ordinal)=>tail+"es",
            _ when tail.EndsWith("y",StringComparison.Ordinal)&&!"aeiou".Contains(tail[tail.Length-2])=>tail.Substring(0,tail.Length-1)+"ies",
            _=>tail+"s"
        };
        return plural==null?null:text.Substring(0,split)+plural;
    }
}

internal static class NamedTabPreference
{
    internal enum NameTier { Other, Category, Same, Specific }
    internal static NameTier Tier(NamedTabCatalog.Name name,string id,IReadOnlyList<string> tags,bool same,string? sprite=null)
    {
        int strength=name.Fallback?0:name.Match(id,tags,sprite);
        if(strength==2)return NameTier.Specific;
        if(same)return NameTier.Same;
        return strength==1?NameTier.Category:NameTier.Other;
    }
    internal static IEnumerable<(PageContentIndex.RankedTab Tab,char Layer)> Rank(string id,IReadOnlyList<string> tags,
        IReadOnlyList<(int Tab,PageContentIndex Index)> pages,IReadOnlyDictionary<int,NamedTabCatalog.Name>? names,string? sprite=null)
    {
        var (same,similar)=PageContentIndex.Rank(id,tags,pages);
        if(names==null)
        {
            foreach(var tab in same)yield return (tab,'S');
            foreach(var tab in similar)yield return (tab,'C');
            yield break;
        }
        var named=pages.Select((p,n)=>(Rank:new PageContentIndex.RankedTab(p.Tab,n,p.Index.Count(id).Instances,p.Index.Similarity(tags)),
            Name:names[p.Tab])).ToArray();
        var titles=named.Where(x=>!x.Name.Fallback).Select(x=>(x.Rank,Strength:x.Name.Match(id,tags,sprite)))
            .Where(x=>x.Strength!=0).OrderByDescending(x=>x.Rank.Same!=0)
            .ThenByDescending(x=>x.Rank.Score.Ratio).ThenBy(x=>x.Rank.NativeRank).ToArray();
        var emitted=new HashSet<int>();

        // T1: specific names can still direct an item away from a same-ID page.
        foreach(var x in titles)
            if(x.Strength==2&&emitted.Add(x.Rank.Tab))yield return (x.Rank,'T');
        // S: every existing same-ID page precedes category titles, including
        // pages with unrelated product names, neutral labels or fallback labels.
        foreach(var tab in same)
            if(emitted.Add(tab.Tab))yield return (tab,'S');
        foreach(var x in titles)
            if(x.Strength==1&&emitted.Add(x.Rank.Tab))yield return (x.Rank,'T');
        foreach(var tab in similar)
            if(emitted.Add(tab.Tab))yield return (tab,'C');
        foreach(var tab in named)
            if(tab.Name.Fallback&&emitted.Add(tab.Rank.Tab))yield return (tab.Rank,'F');
    }
}
