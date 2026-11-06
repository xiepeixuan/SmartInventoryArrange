using System.Collections;
using System.Reflection;
using Newtonsoft.Json;
using SmartInventoryArrange.Core;

public static class PrivateChildResultChecks
{
    public static int Run()
    {
        int checks=0;void Check(bool ok,string label){checks++;if(!ok)throw new Exception("private child: "+label);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;var type=typeof(Native34Solver);
        var word=type.GetField("_wordRefill",flags)!;var child=type.GetField("_resultOnlyChild",flags)!;
        var summary=type.GetField("_childSummaryOnly",flags)!;var ranks=type.GetField("_rankCache",flags)!;
        var prefix=type.GetMethod("CaptureRefillPrefix",flags)!;
        var bits=typeof(MetricRecordChecks).GetMethod("Bits",BindingFlags.Static|BindingFlags.NonPublic)!;
        string MetricBits(object value)=>JsonConvert.SerializeObject(bits.Invoke(null,new[]{value}));
        bool DoubleEqual(object? a,object? b)=>a==null||b==null?a==null&&b==null:BitConverter.DoubleToInt64Bits((double)a)==BitConverter.DoubleToInt64Bits((double)b);
        foreach(int n in new[]{201,202,207,214,221,224})
        {
            var input=GeneratedInputs.Create(n).P;
            var p=new LayoutProblem{Width=input.Width,Height=input.Height,Usable=input.Usable,Fixed=input.Fixed,CategoryOrder=input.CategoryOrder,
                Items=input.Items.Select(i=>new LayoutItem{StableId=i.StableId,ItemId=i.ItemId,PrimaryCategory=i.PrimaryCategory,Categories=i.Categories,VisualPriority=i.VisualPriority,
                    OriginalX=i.OriginalX,OriginalY=i.OriginalY,OriginalOrientation=i.OriginalOrientation,OriginalMask=i.OriginalMask,Orientations=new[]{new Orientation(0,i.Orientations[0].Mask,false)}}).ToArray()};
            var slow=new Native34Solver();var fast=new Native34Solver();word.SetValue(slow,true);word.SetValue(fast,true);child.SetValue(fast,true);
            var ids=p.Items.Select(i=>i.StableId).ToArray();using var a=slow.CreateInsertionSession(p,Array.Empty<Placement>(),ids);using var b=fast.CreateInsertionSession(p,Array.Empty<Placement>(),ids);
            Check(!(bool)summary.GetValue(slow)!&&(bool)summary.GetValue(fast)!,"only explicitly private child is lean");
            foreach(int budget in new[]{1,7,128,4096,25000})
            {
                var x=a.Advance(budget,64);var y=b.Advance(budget,64);
                Check(x.TotalNodes==y.TotalNodes&&x.NewNodes==y.NewNodes&&x.TotalCandidates==y.TotalCandidates&&x.RawSolutions==y.RawSolutions,"all progress/work prefix fields");
                Check(x.Reason==y.Reason&&x.Exhausted==y.Exhausted&&x.CanContinue==y.CanContinue&&x.Improved==y.Improved,"continuation state");
                Check(x.Result.Complete==y.Result.Complete&&x.Result.UsedFallback==y.Result.UsedFallback&&x.Result.TimedOut==y.Result.TimedOut,"result status");
                Check(JsonConvert.SerializeObject(x.Result.Placements)==JsonConvert.SerializeObject(y.Result.Placements),"all pose/mask/metadata fields");
                Check(x.Result.Holes==y.Result.Holes&&x.Result.NarrowFragments==y.Result.NarrowFragments,"independent geometry checks/space results retained");
                var left=(IDictionary)ranks.GetValue(slow)!;var right=(IDictionary)ranks.GetValue(fast)!;
                Check(left.Keys.Cast<string>().SequenceEqual(right.Keys.Cast<string>()),"every rank and its order preserved");
                foreach(string key in left.Keys)
                {
                    var old=left[key]!;var current=right[key]!;var rt=old.GetType();
                    Check(MetricBits(rt.GetField("M")!.GetValue(old)!)==MetricBits(rt.GetField("M")!.GetValue(current)!),"every metric double bit");
                    Check(DoubleEqual(rt.GetField("Value")!.GetValue(old),rt.GetField("Value")!.GetValue(current)),"every primary value bit");
                    Check(DoubleEqual(rt.GetField("Preference")!.GetValue(old),rt.GetField("Preference")!.GetValue(current)),"exact same evaluated preference set and bits");
                }
                var px=prefix.Invoke(slow,new object[]{x,32768});var py=prefix.Invoke(fast,new object[]{y,32768});
                Check((px==null)==(py==null),"prefix capacity/eligibility");
                if(px!=null)
                {
                    var pt=px.GetType();Check((int)pt.GetProperty("References")!.GetValue(px)! ==(int)pt.GetProperty("References")!.GetValue(py)!,"prefix references");
                    var aa=((IEnumerable)pt.GetProperty("Proposals")!.GetValue(px)!).Cast<object>().ToArray();var bb=((IEnumerable)pt.GetProperty("Proposals")!.GetValue(py)!).Cast<object>().ToArray();
                    Check(aa.Length==bb.Length,"prefix proposal count");
                    for(int i=0;i<aa.Length;i++)
                    {
                        var t=aa[i].GetType();
                        foreach(string field in new[]{"Key","Q","Generators"})Check(JsonConvert.SerializeObject(t.GetProperty(field)!.GetValue(aa[i]))==JsonConvert.SerializeObject(t.GetProperty(field)!.GetValue(bb[i])),"prefix full "+field);
                        Check(MetricBits(t.GetProperty("M")!.GetValue(aa[i])!)==MetricBits(t.GetProperty("M")!.GetValue(bb[i])!),"prefix metrics bit");
                        Check(DoubleEqual(t.GetProperty("Value")!.GetValue(aa[i]),t.GetProperty("Value")!.GetValue(bb[i])),"prefix primary bit");
                    }
                }
                if(y.Result.Complete)Check(y.Result.Score==default(LayoutScore),"unused private score omitted, not exposed by public sessions");
            }
        }
        var eligible=type.GetMethod("CanOmitPrivateChildScore",BindingFlags.Static|BindingFlags.NonPublic)!;
        var one=new ShapeMask(new[]{new Cell(0,0)});var item=new LayoutItem{StableId="public",ItemId="public",PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalMask=one,Orientations=new[]{new Orientation(0,one,false)}};
        var usable=new bool[2,2];for(int y=0;y<2;y++)for(int x=0;x<2;x++)usable[x,y]=true;
        var valid=new LayoutProblem{Width=2,Height=2,Usable=usable,Items=new[]{item},CategoryOrder=new Dictionary<string,int>{{"MATERIAL",0}}};
        var owner=new Native34Solver();using var publicSession=owner.CreateSession(valid);
        Check(!(bool)summary.GetValue(owner)!,"public manual session always rich");
        var result=publicSession.Advance(128,64).Result;Check(result.Score==DeterministicSolver.Evaluate(valid,result.Placements),"public score retained exactly");
        Check(!(bool)eligible.Invoke(null,new object[]{new LayoutProblem{Width=40000,Height=1,Usable=new bool[40000,1],Items=new[]{item}}})!,"large arithmetic domain keeps original");
        var nullCategory=new LayoutItem{StableId="null-category",PrimaryCategory=null!,OriginalMask=one,Orientations=new[]{new Orientation(0,one,false)}};
        Check(!(bool)eligible.Invoke(null,new object[]{new LayoutProblem{Width=2,Height=2,Usable=usable,Items=new[]{nullCategory}}})!,"null category keeps original validation behavior");
        var validate=type.GetMethod("ValidatePrivateChildProblem",BindingFlags.Static|BindingFlags.NonPublic)!;
        foreach(var invalid in new[]{new LayoutProblem{Width=0,Height=2,Usable=new bool[0,2]},new LayoutProblem{Width=2,Height=2,Usable=usable,Items=new[]{item,item}},new LayoutProblem{Width=2,Height=2,Usable=usable,Items=new[]{new LayoutItem{StableId="empty"}}}})
        {
            Exception? a=null,b=null;try{DeterministicSolver.ValidateProblem(invalid);}catch(Exception e){a=e;}
            try{validate.Invoke(null,new object[]{invalid});}catch(TargetInvocationException e){b=e.InnerException;}
            Check(a!=null&&b!=null&&a.GetType()==b.GetType()&&a.Message==b.Message,"explicit problem validation same exception");
        }
        Console.WriteLine("PRIVATE_CHILD_RESULT PASS checks="+checks+" fullModeOracle=True allPreferenceChecks=True allMetricBits=True allPrefixBits=True publicScores=True validationExceptions=True");return checks;
    }
}
