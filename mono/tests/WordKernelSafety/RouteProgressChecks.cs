using System.Reflection;
using SmartInventoryArrange.Core;

public static class RouteProgressChecks
{
    public static int Run()
    {
        int checks=0;
        void Check(bool value,string name){checks++;if(!value)throw new Exception(name);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var routes=typeof(Native34Solver.SearchSession).GetField("_routes",flags)!;var unfinished=typeof(Native34Solver.SearchSession).GetField("_unfinishedRoutes",flags)!;
        var mask=new ShapeMask(new[]{new Cell(0,0)});var item=new LayoutItem{StableId="unit",ItemId="unit",PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalMask=mask,Orientations=new[]{new Orientation(0,mask,false)}};
        var p=new LayoutProblem{Width=1,Height=1,Usable=new bool[,]{{true}},Items=new[]{item}};
        foreach(bool fast in new[]{false,true})foreach(bool stopEarly in new[]{false,true})
        {
            var solver=new Native34Solver{DefaultOrientationVisuals=fast};using var session=solver.CreateSession(p);
            Check(!session.Exhausted&&session.CanContinue,"unseeded continuation semantics");
            for(int step=0;step<100;step++)
            {
                var progress=session.Advance(1,1);
                int expected=((System.Collections.IEnumerable)routes.GetValue(session)!).Cast<object>().Count(r=>!(bool)r.GetType().GetField("Done")!.GetValue(r)!);
                Check(expected==(int)unfinished.GetValue(session)!,"exact unfinished count at every boundary");
                Check(progress.Result.Complete&&Native34Solver.ValidateLayout(p,progress.Result.Placements),"one-tick route result valid");
                if(stopEarly||progress.Exhausted)break;
            }
            session.Dispose();session.Dispose();
            Check(session.Exhausted&&!session.CanContinue,"seeded Dispose still exposes original empty-route exhaustion");
            bool rejected=false;try{session.Advance();}catch(ObjectDisposedException){rejected=true;}Check(rejected,"disposed Advance rejected");
        }
        using(var empty=new Native34Solver().CreateSession(p))
        {
            empty.Dispose();Check(!empty.Exhausted&&!empty.CanContinue,"unseeded Dispose semantics retained");
        }
        Console.WriteLine($"ROUTE_PROGRESS_SAFETY PASS checks={checks} exactUnfinished=True tinyBudgets=True disposeSemantics=True exit=0");return checks;
    }
}
