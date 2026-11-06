using System.Reflection;
using SmartInventoryArrange.Core;

public static class TemplateIndexChecks
{
    public static int Run()
    {
        int checks=0,queries=0;
        void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var wrapper=typeof(Native34Solver).GetMethod("Templates",flags)!;
        var original=typeof(Native34Solver).GetMethod("TemplatesOriginal",flags)!;
        var problem=typeof(Native34Solver).GetField("_p",flags)!;
        var word=typeof(Native34Solver).GetField("_wordRefill",flags)!;
        var cache=typeof(Native34Solver).GetField("_templates",flags)!;
        var index=typeof(Native34Solver).GetField("_templateLookup",flags)!;
        var reuse=typeof(Native34Solver).GetMethod("ReuseRefillTemplates",flags)!;
        var unit=new ShapeMask(new[]{new Cell(0,0)});var square=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0),new Cell(0,1),new Cell(1,1)});
        var ids=new[]{"a/b","c","a","b/c","中文","Карточка","x:y","item|@"}.Concat(Enumerable.Range(0,32).Select(n=>"id"+n.ToString("D3"))).ToArray();
        var items=ids.Select((id,n)=>new LayoutItem{StableId=id,ItemId="type",PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalX=n,OriginalY=0,OriginalMask=unit,Orientations=new[]{new Orientation(0,unit,false)}}).ToArray();
        var usable=new bool[48,32];for(int y=0;y<32;y++)for(int x=0;x<48;x++)usable[x,y]=true;
        LayoutProblem P(bool changed=false)=>new(){Width=48,Height=32,Usable=usable,Items=changed?items.Select(i=>new LayoutItem{StableId=i.StableId,ItemId=i.ItemId,PrimaryCategory="MATERIAL",Categories=i.Categories,OriginalMask=square,Orientations=new[]{new Orientation(0,square,false)}}).ToArray():items};
        Native34Solver Owner(){var o=new Native34Solver();word.SetValue(o,true);return o;}
        var slow=Owner();var fast=Owner();
        using var a=slow.CreateInsertionSession(P(),Array.Empty<Placement>(),ids);
        using var b=fast.CreateInsertionSession(P(),Array.Empty<Placement>(),ids);
        object Call(Native34Solver owner,MethodInfo method,string[] names,string? style,bool foreign=false)
        {
            var p=(LayoutProblem)problem.GetValue(owner)!;
            var members=names.Select(n=>foreign?items.Single(i=>i.StableId==n):p.Items.Single(i=>i.StableId==n)).ToArray();
            return method.Invoke(owner,new object?[]{members,style})!;
        }
        string[] Snapshot(object result)=>((System.Collections.IEnumerable)result).Cast<object>().Select(t=>{
            var type=t.GetType();var q=(Placement[])type.GetProperty("Items")!.GetValue(t)!;
            return Native34Solver.Key(q)+":"+type.GetProperty("Width")!.GetValue(t)+":"+type.GetProperty("Height")!.GetValue(t)+":"+type.GetProperty("Rows")!.GetValue(t)+":"+type.GetProperty("Landscape")!.GetValue(t);
        }).ToArray();
        var requests=new List<string[]>{new[]{"a/b","c"},new[]{"a","b/c"},new[]{"c","a/b"},new[]{"中文","Карточка"}};
        requests.AddRange(Enumerable.Range(1,32).Select(n=>ids.Skip(8).Take(n).ToArray()));
        foreach(var names in requests.Concat(requests.AsEnumerable().Reverse()).Concat(requests))
        foreach(string? style in new string?[]{"portrait","landscape","",null,"a:b/c"})
        {
            var expected=Call(slow,original,names,style);var actual=Call(fast,wrapper,names,style);queries++;
            Check(Snapshot(expected).SequenceEqual(Snapshot(actual)),"template content/order and text aliases exact");
            Check(((System.Collections.IDictionary)cache.GetValue(slow)!).Count==((System.Collections.IDictionary)cache.GetValue(fast)!).Count,"original text cache contents retained");
        }
        foreach(var names in requests)
        {
            Check(Snapshot(Call(slow,original,names,"portrait",true)).SequenceEqual(Snapshot(Call(fast,wrapper,names,"portrait",true))),"foreign item objects retain original path");
        }
        var populated=index.GetValue(fast);Check(populated!=null,"index was exercised, not only fallback");
        reuse.Invoke(fast,new object[]{slow});Check(index.GetValue(fast)==null,"reusing authoritative text cache invalidates index");
        foreach(var names in requests)Check(Snapshot(Call(slow,original,names,"portrait")).SequenceEqual(Snapshot(Call(fast,wrapper,names,"portrait"))),"cache reuse preserves original values");
        using var c=fast.CreateInsertionSession(P(true),Array.Empty<Placement>(),ids);Check(index.GetValue(fast)==null,"new snapshot clears member domain");
        var fresh=Owner();using var d=fresh.CreateInsertionSession(P(true),Array.Empty<Placement>(),ids);
        foreach(var names in requests)Check(Snapshot(Call(fresh,original,names,"portrait")).SequenceEqual(Snapshot(Call(fast,wrapper,names,"portrait"))),"rebuilt masks never reuse old snapshot templates");
        var keyType=typeof(Native34Solver).GetNestedType("TemplateLookupKey",BindingFlags.NonPublic)!;
        var ctor=keyType.GetConstructor(flags,null,new[]{typeof(int[]),typeof(int),typeof(string),typeof(int)},null)!;
        object Key(int[] codes,int length,string style)=>ctor.Invoke(new object[]{codes,length,style,0});
        var probeKey=Key(new[]{1,2},2,"portrait");Check(probeKey.Equals(Key(new[]{1,2,99},2,"portrait")),"same complete member prefix under forced hash collision");
        Check(!probeKey.Equals(Key(new[]{1,3},2,"portrait")),"forced hash collision compares every member");
        Check(!probeKey.Equals(Key(new[]{1,2},1,"portrait")),"member count exact");Check(!probeKey.Equals(Key(new[]{1,2},2,"Portrait")),"style remains ordinal case-sensitive");
        Console.WriteLine($"TEMPLATE_INDEX_SAFETY PASS checks={checks} queries={queries} originalTemplateOracle=True originalCacheAliases=True foreignFallback=True forcedCollisions=True reuseReset=True snapshotReset=True exit=0");
        return checks;
    }
}
