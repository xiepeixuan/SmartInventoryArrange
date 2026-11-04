using System.Reflection;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;

// Uses real Assembly-CSharp GridShape/GridShapeBuilder and the built candidate
// DLL under the game's Mono VM. Synthetic masks only; never creates a Unity UI.
public static class NativeFirearmChecks
{
    public static int Run()
    {
        try
        {
            int checks=0;void Check(bool yes,string name){checks++;if(!yes)throw new Exception(name);}
            Type type=typeof(DefaultOrientationPolicy).Assembly.GetType("SmartInventoryArrange.InventoryTransaction",true)!;
            var build=type.GetMethod("BuildOrientations",BindingFlags.NonPublic|BindingFlags.Static)!;
            var read=type.GetMethod("ReadNativeMask",BindingFlags.NonPublic|BindingFlags.Static)!;
            (ShapeMask Mask,int X,int Y) Mask(GridShape shape)
            {
                object value=read.Invoke(null,new object[]{shape})!;var t=value.GetType();
                return ((ShapeMask)t.GetProperty("Mask")!.GetValue(value)!, (int)t.GetProperty("OffsetX")!.GetValue(value)!, (int)t.GetProperty("OffsetY")!.GetValue(value)!);
            }
            var masks=new[]{new[]{"#######","##.....","##....."},new[]{"####","#..."},new[]{"..######","..##....","........"}};
            foreach(var rows in masks)foreach(bool flip in new[]{false,true})foreach(int captured in new[]{0,1,2,3})
            {
                var raw=new GridShapeBuilder().SetData(rows.SelectMany(r=>r.Select(ch=>(byte)(ch=='#'?1:0))).ToArray(),rows[0].Length).Build();
                var source=new GridShapeBuilder(raw).SetOrientation(captured).SetFlipped(flip).SetPosition(0,10).Build();
                var native=(IReadOnlyList<Orientation>)build.Invoke(null,new object[]{source})!;
                var options=DefaultOrientationPolicy.Allowed(true,native,new[]{"FIREARM"});
                Check(ReferenceEquals(native,options)&&native.Count==4,"firearm exactly retains four real native options");
                Check(DefaultOrientationPolicy.Allowed(true,native,new[]{"WEAPON"}).Single().GameOrientation==0,"broad WEAPON is not firearm exception");
                Check(DefaultOrientationPolicy.Allowed(false,native,new[]{"MATERIAL"}).Count==4,"normal mode native options unchanged");
                var usable=new bool[28,20];for(int y=0;y<20;y++)for(int x=0;x<28;x++)usable[x,y]=true;
                var items=new List<LayoutItem>();var originals=new List<Placement>();
                for(int k=0;k<6;k++)
                {
                    var original=new GridShapeBuilder(source).SetPosition(k%3*9,10+k/3*9).Build();var m=Mask(original);string id="gun-"+k;
                    items.Add(new(){StableId=id,ItemId="synthetic-native-gun",Categories=new[]{"FIREARM"},PrimaryCategory="FIREARM",Orientations=options,OriginalMask=m.Mask,OriginalX=original.minX+m.X,OriginalY=original.minY+m.Y,OriginalOrientation=captured});
                    originals.Add(new(id,original.minX+m.X,original.minY+m.Y,captured,m.Mask,"FIREARM",m.Mask.Width>m.Mask.Height));
                }
                // Captured portrait sources can be taller than the lower row;
                // choose a roomier height, keeping identical complete search.
                usable=new bool[28,28];for(int y=0;y<28;y++)for(int x=0;x<28;x++)usable[x,y]=true;
                var p=new LayoutProblem{Width=28,Height=28,Usable=usable,Items=items,CategoryOrder=new Dictionary<string,int>{{"FIREARM",0}}};
                Check(Native34Solver.ValidateLayout(p,originals),"real native captured originals valid");
                var r=new Native34Solver{NodeLimit=25000}.Solve(p,originals);
                Check(r.Complete&&!r.UsedFallback&&Native34Solver.ValidateLayout(p,r.Placements),"real native options yield complete legal interlocking layout");
                DefaultOrientationPolicy.Validate(true,r.Placements,items);
                Check(r.Placements.All(a=>a.Mask.Height>a.Mask.Width),"real GridShape options select portrait packing");
                var occupied=new HashSet<(int,int)>();
                foreach(var q in r.Placements)
                {
                    var b=new GridShapeBuilder(source).SetOrientation(q.GameOrientation);var n=Mask(b.SetPosition(0,0).Build());
                    var target=b.SetPosition(q.X-n.X,q.Y-n.Y).Build();var m=Mask(target);
                    Check(target.flipped==flip&&target.orientation==q.GameOrientation&&m.Mask.Signature==q.Mask.Signature&&target.minX+m.X==q.X&&target.minY+m.Y==q.Y,"native target mask/rotation/flip/padding matches placement");
                    for(int yy=0;yy<target.globalHeight;yy++)for(int xx=0;xx<target.globalWidth;xx++)
                    {
                        int x=target.minX+xx,y=target.minY+yy;if(target.Get(x,y)==0)continue;
                        Check(x>=0&&y>=0&&x<p.Width&&y<p.Height&&occupied.Add((x,y)),"real native occupied cell in bounds and nonoverlapping");
                    }
                }
            }
            Console.WriteLine($"NATIVE_FIREARM_SHAPES checks={checks}/{checks} realGridShape=True realCandidateDll=True capturedOrientations=4 flips=2 masks=3 portraitInterlock=True offsetsAndCollisions=True syntheticMasks=True UnityGameLaunched=False exit=0");return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
