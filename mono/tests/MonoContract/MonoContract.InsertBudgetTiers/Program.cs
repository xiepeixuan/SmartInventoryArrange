using Il2Cpp;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;

public static class InsertBudgetTiersChecks
{
    public static int Run()
    {
        try
        {
            int assertions=0,packable=0;
            void Check(bool ok,string label){assertions++;if(!ok)throw new InvalidOperationException(label);}
            Check(InsertBudgetTable.Tier(100)==0&&InsertBudgetTable.Tier(101)==1&&InsertBudgetTable.Tier(300)==1&&InsertBudgetTable.Tier(301)==2,"inclusive usable thresholds");
            foreach((int tier,int ms) in new[]{(0,150),(1,300),(2,600)})
            {
                Check(InsertBudgetTable.TargetMs(tier,1)==ms&&InsertBudgetTable.TargetMs(tier,2)==ms+50&&InsertBudgetTable.TargetMs(tier,50)==800,"target and saturation");
                for(int pages=1;pages<=9;pages++)
                {
                    var row=InsertBudgetTable.Get(tier==0?100:tier==1?300:301,pages);
                    Check(row.EquivalentMs>=InsertBudgetTable.MinimumEquivalentMs&&row.LocalPages>=1&&row.LocalPages<=Math.Min(pages,5)&&(!row.Extra||pages>1),"compiled table row legal");
                }
            }
            ShapeMask M(params (int X,int Y)[] cells)=>new(cells.Select(p=>new Cell(p.X,p.Y)));
            var shape1=M((0,0));
            var shape2=M((0,0),(1,0));
            var shape3=M((0,0),(0,2),(2,2));
            var shape4=M((0,0),(1,0),(0,1),(1,1));
            var sets=new[]{new[]{shape1},new[]{shape2,shape2.Rotate90()},new[]{shape3,shape3.Rotate90()},new[]{shape4}};
            LayoutItem Item(int id,ShapeMask[] masks)=>new(){StableId="probe:"+id,ItemId="probe",Orientations=masks.Select((m,i)=>new Orientation(i,m,m.Width>m.Height)).ToArray()};
            foreach(int n in Enumerable.Range(0,1<<9))
            {
                var usable=new bool[3,3];
                var fixedPoses=new List<Placement>();
                for(int y=0;y<3;y++)for(int x=0;x<3;x++)
                {
                    usable[x,y]=true;
                    if((n&(1<<(x+y*3)))==0)continue;
                    if((x+y)%2==0)usable[x,y]=false;
                    else fixedPoses.Add(new($"fixed/{x}/{y}",x,y,0,shape1,"~fixed",false));
                }
                var p=new LayoutProblem{Width=3,Height=3,Usable=usable,Fixed=fixedPoses};
                bool[,] free=(bool[,])usable.Clone();
                foreach(var cell in fixedPoses)free[cell.X,cell.Y]=false;
                IEnumerable<(int X,int Y,ShapeMask Mask)> Positions(LayoutItem item,bool[,] grid)
                {
                    foreach(var o in item.Orientations)
                    foreach(int x in Enumerable.Range(0,3))
                    foreach(int y in Enumerable.Range(0,3))
                    {
                        if(o.Mask.Cells.All(c=>x+c.X<3&&y+c.Y<3&&grid[x+c.X,y+c.Y]))yield return (x,y,o.Mask);
                    }
                }
                bool CanFitAll(LayoutItem[] items,int at,bool[,] grid)
                {
                    if(at==items.Length)return true;
                    foreach(var (x,y,mask) in Positions(items[at],grid))
                    {
                        var available=(bool[,])grid.Clone();
                        foreach(var c in mask.Cells)available[x+c.X,y+c.Y]=false;
                        if(CanFitAll(items,at+1,available))return true;
                    }
                    return false;
                }
                var proof=new InsertFeasibility(p,Array.Empty<Placement>());
                foreach(int i in Enumerable.Range(0,sets.Length))
                foreach(int k in Enumerable.Range(0,sets.Length))
                {
                    var req=new[]{Item(1,sets[i]),Item(2,sets[k]),Item(3,sets[i])};
                    if(CanFitAll(req,0,free)){packable++;Check(proof.CouldPlace(req),"relaxed board cannot exclude a legal batch");}
                    var a=req[0];
                    Check(proof.AnyIncoming(new[]{a})==Positions(a,free).Any(),"exact singleton witness");
                }
            }
            foreach(int width in new[]{64,65,81})
            {
                var row=new bool[width,2];row[width-2,1]=row[width-1,1]=true;
                var proof=new InsertFeasibility(new(){Width=width,Height=2,Usable=row},Array.Empty<Placement>());
                Check(proof.AnyIncoming(new[]{Item(1,new[]{shape2})})&&!proof.CouldPlace(new[]{Item(1,new[]{shape2}),Item(2,new[]{shape2})}),"right edge and slow width fallback");
            }
            var ledger=new InsertWork(100);
            var prelude=ledger.For(240,24);
            Check(prelude.Try(InsertWork.Stage.PagePrelude,5)&&prelude.Try(InsertWork.Stage.LandingProbe,8),"first budget covers prelude");
            long used=ledger.Used;
            ledger.ExtendTo(150);
            Check(ledger.Used==used&&ledger.Remaining==150_000_000-used,"tier selection never discards prelude");
            Check(ledger.Debits.Sum()==ledger.Used,"all charged work is recorded in existing timing column");
            var board=new bool[4,4];for(int y=0;y<4;y++)for(int x=0;x<4;x++)board[x,y]=true;
            var residents=Enumerable.Range(1,4).Select(k=>Item(k,sets[0])).ToArray();
            var before=residents.Select((item,k)=>new Placement(item.StableId,1+k%2,1+k/2,0,shape1,"~unknown",false)).ToArray();
            var problem=new LayoutProblem{Width=4,Height=4,Usable=board,Items=residents};
            var incoming=new[]{Item(5,new[]{M((0,0),(1,0),(2,0),(0,1),(1,1),(2,1),(0,2),(1,2),(2,2))})};
            var result=InsertPlanner.Plan(problem,before,incoming,()=>false,250000,null,InsertPlanner.Pass.GlobalOnly,ledger.For(problem,1));
            Check(result.Complete&&Native34Solver.ValidateLayout(result.Problem,result.Placements),"paid search retains a fully validated candidate");
            foreach(var stage in new[]{InsertWork.Stage.Input,InsertWork.Stage.Subsets,InsertWork.Stage.Feasibility,InsertWork.Stage.GlobalSetup,
                                       InsertWork.Stage.Template,InsertWork.Stage.ShelfProbe,InsertWork.Stage.RankCandidate,InsertWork.Stage.Output})
                Check(ledger.Debits[(int)stage]>0,"prep, search and final stage all paid: "+stage);
            var penniless=new InsertWork(1L,true);
            var no=InsertPlanner.Plan(problem,before,incoming,()=>false,250000,null,InsertPlanner.Pass.LocalOnly,penniless.For(problem,1));
            Check(!no.Complete&&penniless.Used<=penniless.Limit&&no.SearchStop=="input-budget","an unpaid prepare step returns no layout without overdraft");
            NativeIdentity.Initialize();var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            foreach(bool flip in new[]{false,true})foreach(int rotation in new[]{0,1,2,3})foreach(bool original in new[]{false,true})
            {
                SettingsRuntime.SetDefaultOrientation(original);
                var page=new GameGridInventory(12,8);
                var item=new GameItem{identifier="shape-gun",Name="gun",uniqueId=11,modifiedShape=GridShape.Rect(5,4,1,1,rotation),itemTypes=new(){"FIREARM"}};
                item.modifiedShape.flipped=flip;item.modifiedShape.DefaultCells=new[]{(1,1),(2,1),(3,1),(3,2)};
                var bar=new GameItem{identifier="bar",Name="bar",uniqueId=21,modifiedShape=GridShape.Rect(2,1,9,4,rotation),itemTypes=new(){"MATERIAL"}};
                page.Add(item);page.Add(bar);
                var full=InventoryTransaction.Capture(page,false);InventoryTransaction.LightInsertPage? light=null;
                foreach(var _ in InventoryTransaction.LightInsertPage.Steps(page,false,x=>light=x)){}
                LayoutProblem? model=null;Placement[]? poses=null;
                foreach(var _ in light!.Expand(original,(p,q)=>{model=p;poses=q;})){}
                string Key(LayoutProblem p,IReadOnlyList<Placement> q)=>InsertReplayKey.Of(p,q,Array.Empty<LayoutItem>(),null,InsertPlanner.Pass.GlobalOnly,0,0,0,true);
                Check(Key(full.Problem,full.OriginalPlacements)==Key(model!,poses!),"pure geometry key equals complete native model with padded irregular flipped shape");
            }
            mod.OnDisable();
            Console.WriteLine($"INSERT_TIER_PROOF PASS checks={assertions}/{assertions} legalBatches={packable} sameExpandedShape=True widthFallback=True");
            return 0;
        }
        catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
