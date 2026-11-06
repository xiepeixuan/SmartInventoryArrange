using System.Reflection;
using SmartInventoryArrange.Core;

public static class RegularRowChecks
{
    public static int Run()
    {
        int checks=0,probes=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        var type=typeof(Native34Solver).GetNestedType("RegularRowProbe",BindingFlags.NonPublic)!;
        var flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
        var create=type.GetMethod("Create",BindingFlags.NonPublic|BindingFlags.Static)!;var prepare=type.GetMethod("Prepare",flags)!;var find=type.GetMethod("Find",flags)!;
        var templateMethod=typeof(Native34Solver).GetMethod("Templates",flags)!;var fits=typeof(Native34Solver).GetMethod("DefaultFits",flags)!;
        var random=new Random(43528);
        foreach(int width in new[]{3,8,13,17,31,32,33,63,64})
        foreach(int height in new[]{5,11})
        {
            var helper=create.Invoke(null,new object[]{width,height})!;int itemWidth=random.Next(1,Math.Min(width,4)+1),itemHeight=random.Next(1,Math.Min(height,4)+1);
            int maxCount=Math.Max(1,width/itemWidth*(height/itemHeight)),count=random.Next(1,Math.Min(maxCount,20)+1);
            var mask=new ShapeMask(Enumerable.Range(0,itemHeight).SelectMany(y=>Enumerable.Range(0,itemWidth).Select(x=>new Cell(x,y))));
            var usable=new bool[width,height];for(int y=0;y<height;y++)for(int x=0;x<width;x++)usable[x,y]=true;
            var items=Enumerable.Range(0,count).Select(k=>new LayoutItem{StableId="rect"+k,ItemId="rect",PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalMask=mask,Orientations=new[]{new Orientation(0,mask,false)}}).ToArray();
            var solver=new Native34Solver();using var session=solver.CreateInsertionSession(new(){Width=width,Height=height,Usable=usable,Items=items},Array.Empty<Placement>(),items.Select(i=>i.StableId).ToArray());
            var templates=((System.Collections.IEnumerable)templateMethod.Invoke(solver,new object[]{items,"portrait"})!).Cast<object>().ToArray();
            for(int pass=0;pass<5;pass++)
            {
                var occupied=new ulong[(width*height+63)/64];var blocked=new HashSet<Cell>();
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)if(pass==0||pass>1&&random.Next(7)==0){int at=y*width+x;occupied[at>>6]|=1UL<<(at&63);blocked.Add(new(x,y));}
                prepare.Invoke(helper,new object[]{occupied,itemWidth,Math.Min(count,width/itemWidth)});
                foreach(var template in templates)
                {
                    var t=template.GetType();int w=(int)t.GetProperty("Width")!.GetValue(template)!,h=(int)t.GetProperty("Height")!.GetValue(template)!;var q=(Placement[])t.GetProperty("Items")!.GetValue(template)!;
                    int expectedX=0,expectedY=0,expectedProbes=0;bool expected=false;
                    for(int y=0;y+h<=height&&!expected;y++)for(int x=0;x+w<=width;x++)
                    {
                        expectedProbes++;if(!(bool)fits.Invoke(solver,new object[]{q,x,y,blocked})!)continue;expected=true;expectedX=x;expectedY=y;break;
                    }
                    object[] args={template,itemWidth,itemHeight,count,0,0,0};bool actual=(bool)find.Invoke(helper,args)!;probes+=expectedProbes;
                    Check(expected==actual&&(!actual||expectedX==(int)args[4]&&expectedY==(int)args[5]),"parallel row erosion exact first y/x");
                    Check(expectedProbes==(int)args[6],"parallel row erosion exact logical probe count");
                }
            }
        }
        Check(create.Invoke(null,new object[]{65,10})==null,"wide container retains general exact fallback");
        Console.WriteLine($"REGULAR_ROWS_SAFETY PASS checks={checks} cellProbeComparisons={probes} exactFirstPosition=True logicalCountExact=True reusedWorkspace=True exit=0");return checks;
    }
}
