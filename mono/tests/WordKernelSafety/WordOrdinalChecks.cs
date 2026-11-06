using System.Globalization;
using System.Numerics;
using System.Reflection;
using SmartInventoryArrange.Core;

public static class WordOrdinalChecks
{
    public static int Run()
    {
        int checks=0,comparisons=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var choiceType=typeof(Native34Solver).GetNestedType("SearchChoice",BindingFlags.NonPublic)!;
        var templateType=typeof(Native34Solver).GetNestedType("Template",BindingFlags.NonPublic)!;
        var packedType=typeof(Native34Solver).GetNestedType("PackedTemplate",BindingFlags.NonPublic)!;
        var old=typeof(Native34Solver).GetMethod("WordChoiceKey",flags)!;var compare=typeof(Native34Solver).GetMethod("CompareWordChoiceKeys",flags)!;
        var masks=new[]{new ShapeMask(new[]{new Cell(0,0),new Cell(1,1)}),new ShapeMask(new[]{new Cell(0,0),new Cell(1,10)}),new ShapeMask(new[]{new Cell(0,0),new Cell(10,1)}),new ShapeMask(new[]{new Cell(0,0)})};
        var items=Enumerable.Range(0,12).Select(k=>new LayoutItem{StableId="g@|,\u001f😀"+k.ToString("D3"),ItemId="g",PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalMask=masks[0],Orientations=masks.Select((m,j)=>new Orientation(j==0?1:j==1?10:j==2?-10:101+k,m,j!=0)).ToArray()}).ToArray();
        var usable=new bool[64,64];for(int y=0;y<64;y++)for(int x=0;x<64;x++)usable[x,y]=true;
        var solver=new Native34Solver();using var session=solver.CreateInsertionSession(new(){Width=64,Height=64,Usable=usable,Items=items},Array.Empty<Placement>(),items.Select(i=>i.StableId).ToArray());
        var groups=typeof(Native34Solver).GetMethod("OrderedFamilies",flags)!.Invoke(solver,new object[]{"item-area",false})!;
        var random=new Random(398503);
        int[] edges={int.MinValue,int.MaxValue,-101,-100,-10,-1,0,1,2,9,10,11,99,100,101,127,128,1000};
        object Choice(int count,int offset,int mode)
        {
            var q=Enumerable.Range(0,count).Select(k=>new Placement("unused",mode==0?0:mode==1?k:edges[random.Next(edges.Length)],mode<=1?0:edges[random.Next(edges.Length)],0,masks[mode<=1?k%masks.Length:random.Next(masks.Length)],"MATERIAL",false)).ToArray();
            var template=Activator.CreateInstance(templateType,flags,null,new object[]{q,20,20,1,0},CultureInfo.InvariantCulture)!;
            var packed=Activator.CreateInstance(packedType,flags,null,new object[]{template,BigInteger.Zero,new Cell(0,0)},CultureInfo.InvariantCulture)!;
            var choice=Activator.CreateInstance(choiceType,true)!;
            void Set(string name,object value)=>choiceType.GetField(name)!.SetValue(choice,value);
            Set("Count",count);Set("Offset",offset);Set("Gi",0);Set("Pattern",packed);Set("X",mode<=1?0:edges[random.Next(edges.Length)]);Set("Y",mode<=1?0:edges[random.Next(edges.Length)]);
            return choice;
        }
        var previous=CultureInfo.CurrentCulture;
        try
        {
            var cultures=new List<CultureInfo>{CultureInfo.InvariantCulture,new("en-US"),new("ru-RU")};
            foreach(string sign in new[]{"−",",",":","|",new string(':',80)}){var c=(CultureInfo)CultureInfo.InvariantCulture.Clone();c.NumberFormat.NegativeSign=sign;cultures.Add(c);}
            foreach(var culture in cultures)
            {
                CultureInfo.CurrentCulture=culture;
                for(int iteration=0;iteration<3500;iteration++)
                {
                    int count=random.Next(1,7),offset=random.Next(0,items.Length-count+1);
                    var a=Choice(count,offset,iteration%3);var b=Choice(count,offset,iteration%5==0?0:iteration%3);
                    if(iteration%17==0)choiceType.GetField("Offset")!.SetValue(b,random.Next(0,items.Length-count+1));
                    string ak=(string)old.Invoke(solver,new[]{a,groups})!,bk=(string)old.Invoke(solver,new[]{b,groups})!;
                    int expected=Math.Sign(StringComparer.Ordinal.Compare(ak,bk));int actual=Math.Sign((int)compare.Invoke(solver,new[]{a,b,groups})!);comparisons++;
                    Check(expected==actual,"full original serialized ordering, including delimiters/culture/prefix/overflow");
                    int reverse=Math.Sign((int)compare.Invoke(solver,new[]{b,a,groups})!);Check(actual==-reverse,"ordinal antisymmetry");
                }
            }
        }
        finally{CultureInfo.CurrentCulture=previous;}
        Console.WriteLine($"WORD_ORDINAL_SAFETY PASS checks={checks} comparisons={comparisons} cultureCases=8 integerEdges=True delimiterPrefixes=True fullKeyOracle=True exit=0");return checks;
    }
}
