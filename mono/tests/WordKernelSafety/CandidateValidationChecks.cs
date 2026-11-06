using System.Reflection;
using SmartInventoryArrange.Core;

public static class CandidateValidationChecks
{
    public static int Run()
    {
        int checks=0,oracleCases=0;
        void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var type=typeof(Native34Solver).GetNestedType("CandidateValidationWorkspace",BindingFlags.NonPublic)!;
        var ctor=type.GetConstructor(flags,null,new[]{typeof(LayoutProblem)},null)!;
        var method=type.GetMethod("Validate",flags)!;
        var orderMethod=type.GetMethod("OrderValidated",flags)!;
        var orderers=new Dictionary<object,Func<IReadOnlyList<Placement>,Placement[]?>>();
        var epoch=type.GetField("_epoch",flags)!;
        (bool? Result,Type? Error) Outcome(Func<bool> action)
        {
            try{return(action(),null);}catch(Exception e){return(null,e.GetType());}
        }
        (object Work,Func<IReadOnlyList<Placement>,bool> Validate) Make(LayoutProblem p)
        {
            var work=ctor.Invoke(new object[]{p});
            orderers.Add(work,(Func<IReadOnlyList<Placement>,Placement[]?>)Delegate.CreateDelegate(typeof(Func<IReadOnlyList<Placement>,Placement[]?>),work,orderMethod));
            return(work,(Func<IReadOnlyList<Placement>,bool>)Delegate.CreateDelegate(typeof(Func<IReadOnlyList<Placement>,bool>),work,method));
        }
        void Oracle(LayoutProblem p,IReadOnlyList<Placement> q,Func<IReadOnlyList<Placement>,bool> validate,string label)
        {
            oracleCases++;
            Check(Outcome(()=>Native34Solver.ValidateLayout(p,q))==Outcome(()=>validate(q)),"validation oracle: "+label);
            if(q==null)return; // Add materializes a null enumerable before this internal boundary.
            Placement[]? expected=null,actual=null;
            var original=Outcome(()=>{
                expected=q.OrderBy(x=>x.StableId,StringComparer.Ordinal).ToArray();
                if(!Native34Solver.ValidateLayout(p,expected))expected=null;return expected!=null;
            });
            var current=Outcome(()=>{actual=orderers[validate.Target!](q);return actual!=null;});
            Check(original==current,"canonical order acceptance/exception matches original sort+validate: "+label);
            if(original.Result==true)
            {
                Check(expected!.SequenceEqual(actual!),"canonical permutation equals original ordinal sort");
                Check(q.Count==0||!ReferenceEquals(q,actual),"canonical output array stays owned");
            }
        }
        var unit=new ShapeMask(new[]{new Cell(0,0)});
        var wrong=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0),new Cell(0,1),new Cell(1,1)});
        foreach(int number in Enumerable.Range(201,96))
        {
            var input=GeneratedInputs.Create(number);var p=input.P;var q=input.Q;var fast=Make(p);
            Check(Native34Solver.ValidateLayout(p,q),"generated source legal");
            Oracle(p,q,fast.Validate,"valid");
            Oracle(p,q.Reverse().ToArray(),fast.Validate,"reverse");
            Oracle(p,q.Select(x=>x with{Rotated=!x.Rotated,Mask=new ShapeMask(x.Mask.Cells)}).ToArray(),fast.Validate,"equivalent mask/Rotated not hard gate");
            Oracle(p,q.Take(q.Length-1).ToArray(),fast.Validate,"missing");
            Oracle(p,q.Append(q[0]).ToArray(),fast.Validate,"extra");
            Oracle(p,null!,fast.Validate,"null placements");
            for(int k=0;k<q.Length;k++)
            {
                var source=q[k];
                var mutations=new[]{
                    source with{StableId="unknown"},source with{StableId=null!},
                    source with{StableId=p.Fixed[0].StableId},
                    source with{Category=source.Category+"-bad"},source with{Category=null!},
                    source with{GameOrientation=int.MinValue},source with{GameOrientation=int.MaxValue},
                    source with{GameOrientation=source.GameOrientation+1},
                    source with{Mask=wrong},source with{Mask=null!},
                    source with{X=-1},source with{Y=-1},
                    source with{X=int.MaxValue},source with{Y=int.MinValue},
                    source with{X=p.Width},source with{Y=p.Height},
                    source with{X=source.X+1},source with{Y=source.Y+1},
                    source with{X=p.Fixed[0].X,Y=p.Fixed[0].Y},
                    source with{X=p.Width-1,Y=p.Height-1},
                    source with{X=q[(k+1)%q.Length].X,Y=q[(k+1)%q.Length].Y},
                    source with{StableId=q[(k+1)%q.Length].StableId},
                    null!
                };
                foreach(var mutation in mutations)
                {
                    var a=(Placement[])q.Clone();a[k]=mutation;
                    Oracle(p,a,fast.Validate,"mutated");
                    Oracle(p,q,fast.Validate,"valid after rejection");
                }
            }
            epoch.SetValue(fast.Work,int.MaxValue);
            Oracle(p,q,fast.Validate,"epoch reset keeps fixed blocks");
            Oracle(p,q.Select((x,k)=>k==0?x with{X=p.Fixed[0].X,Y=p.Fixed[0].Y}:x).ToArray(),fast.Validate,"fixed collision after epoch reset");
            var duplicateFixed=new LayoutProblem{Width=p.Width,Height=p.Height,Usable=p.Usable,Items=p.Items,Fixed=p.Fixed.Concat(p.Fixed).ToArray()};
            Oracle(duplicateFixed,q,Make(duplicateFixed).Validate,"duplicate fixed IDs");
            var overlappingFixed=new LayoutProblem{Width=p.Width,Height=p.Height,Usable=p.Usable,Items=p.Items,Fixed=p.Fixed.Append(p.Fixed[0] with{StableId="other-fixed"}).ToArray()};
            Oracle(overlappingFixed,q,Make(overlappingFixed).Validate,"overlapping fixed cells");
            var sharedId=new LayoutProblem{Width=p.Width,Height=p.Height,Usable=p.Usable,Items=p.Items,Fixed=new[]{p.Fixed[0] with{StableId=q[0].StableId}}};
            Oracle(sharedId,q,Make(sharedId).Validate,"fixed/moving ID overlap");
            var badFixed=new LayoutProblem{Width=p.Width,Height=p.Height,Usable=p.Usable,Items=p.Items,Fixed=new[]{p.Fixed[0] with{X=-1}}};
            Oracle(badFixed,q,Make(badFixed).Validate,"out of bounds fixed");
        }
        // Original numeric pose is legal even when its symmetric mask/code was
        // deduplicated out of the fresh orientation list.
        var usable=new bool[5,3];for(int y=0;y<3;y++)for(int x=0;x<5;x++)usable[x,y]=true;
        var document=new LayoutItem{StableId="item",ItemId="item",OriginalMask=unit,OriginalOrientation=7,OriginalX=0,OriginalY=0,Orientations=new[]{new Orientation(0,unit,false)},PrimaryCategory="MATERIAL"};
        var original=new[]{new Placement("item",0,0,7,unit,"MATERIAL",true)};
        var problem=new LayoutProblem{Width=5,Height=3,Usable=usable,Items=new[]{document}};
        var workspace=Make(problem);
        Check(workspace.Validate(original)&&Native34Solver.ValidateLayout(problem,original),"original symmetric numeric pose remains legal");
        Oracle(problem,original.Select(x=>x with{GameOrientation=6}).ToArray(),workspace.Validate,"other numeric pose rejected");
        string[] ids={"中","A","a","~empty","\ud83d\ude00","\ud800",""};
        var unicodeItems=ids.Select((id,k)=>new LayoutItem{StableId=id,ItemId=id,OriginalX=k,OriginalY=0,OriginalMask=unit,Orientations=new[]{new Orientation(0,unit,false)},PrimaryCategory="MATERIAL"}).Reverse().ToArray();
        var unicodeUsable=new bool[ids.Length,1];for(int k=0;k<ids.Length;k++)unicodeUsable[k,0]=true;
        var unicodeProblem=new LayoutProblem{Width=ids.Length,Height=1,Usable=unicodeUsable,Items=unicodeItems};
        var unicodeQ=unicodeItems.Select(x=>new Placement(x.StableId,x.OriginalX,0,0,unit,x.PrimaryCategory,false)).ToArray();
        var unicode=Make(unicodeProblem);
        Oracle(unicodeProblem,unicodeQ,unicode.Validate,"ordinal Unicode/surrogate/empty StableIds");
        epoch.SetValue(unicode.Work,int.MaxValue);
        var resetOrder=orderers[unicode.Work](unicodeQ)!;
        Check(resetOrder.Select(x=>x.StableId).SequenceEqual(ids.OrderBy(x=>x,StringComparer.Ordinal)),"canonical order epoch reset and exact Unicode order");
        var nullablePose=new LayoutItem{StableId="item",ItemId="item",OriginalMask=unit,Orientations=new Orientation[]{new(0,unit,false),null!},PrimaryCategory="MATERIAL"};
        var outOfContract=new LayoutProblem{Width=5,Height=3,Usable=usable,Items=new[]{nullablePose}};
        var normal=original.Select(x=>x with{GameOrientation=0}).ToArray();
        Oracle(outOfContract,normal,Make(outOfContract).Validate,"original Any short-circuit before null pose");
        foreach(var malformed in new[]{
            new LayoutProblem{Width=0,Height=0,Usable=new bool[0,0]},
            new LayoutProblem{Width=-1,Height=3,Usable=usable},
            new LayoutProblem{Width=5,Height=3,Usable=new bool[1,1]},
            new LayoutProblem{Width=5,Height=3,Usable=usable,Items=new[]{document,document}},
            new LayoutProblem{Width=5,Height=3,Usable=usable,Items=new LayoutItem[]{null!}},
            new LayoutProblem{Width=5,Height=3,Usable=usable,Fixed=new Placement[]{null!}},
            new LayoutProblem{Width=5,Height=3,Usable=usable,Fixed=new[]{new Placement("f",0,0,0,null!,"fixed",false)}}
        })
        {
            var a=Make(malformed);
            Oracle(malformed,Array.Empty<Placement>(),a.Validate,"malformed empty fallback");
            Oracle(malformed,normal,a.Validate,"malformed nonempty fallback");
        }
        var sortedMethod=typeof(Native34Solver).GetMethod("OrderedCandidate",BindingFlags.NonPublic|BindingFlags.Static)!;
        var sorted=(Func<IEnumerable<Placement>,Placement[]>)Delegate.CreateDelegate(typeof(Func<IEnumerable<Placement>,Placement[]>),sortedMethod);
        foreach(int number in Enumerable.Range(201,96))
        {
            var q=GeneratedInputs.Create(number).Q;
            foreach(IEnumerable<Placement> source in new IEnumerable<Placement>[]{q,q.Reverse(),q.OrderBy(x=>x.X).ThenBy(x=>x.Y)})
            {
                var expected=source.OrderBy(x=>x.StableId,StringComparer.Ordinal).ToArray();
                var actual=sorted(source);
                Check(expected.SequenceEqual(actual),"owned candidate order matches original ordinal sort");
                Check(!ReferenceEquals(actual,q),"candidate array stays owned");
            }
        }
        // Resetting a solver for another immutable problem must reset its stamps.
        var owner=new Native34Solver{DefaultOrientationVisuals=true};
        var add=typeof(Native34Solver).GetMethod("Add",flags)!;
        using(var session=owner.CreateSession(problem,original))add.Invoke(owner,new object?[]{normal,"validation-fixture",null});
        var cache=typeof(Native34Solver).GetField("_candidateValidation",flags)!;
        Check(cache.GetValue(owner)!=null,"V7 Add initializes solve-owned workspace");
        using(var session=owner.CreateSession(problem,original))
        {
            Check(cache.GetValue(owner)==null,"new session clears workspace");
            add.Invoke(owner,new object?[]{original,"validation-original-fixture",null});
        }
        var v1=new Native34Solver();using(var session=v1.CreateSession(problem,original))add.Invoke(v1,new object?[]{normal,"v1-fixture",null});
        Check(cache.GetValue(v1)==null,"V1 Add retains original validation path");
        Console.WriteLine($"CANDIDATE_VALIDATION_SAFETY PASS checks={checks} oracleCases={oracleCases} originalValidator=True perCellChecks=True originalPose=True stampReset=True exactSort=True exit=0");
        return checks;
    }
}
