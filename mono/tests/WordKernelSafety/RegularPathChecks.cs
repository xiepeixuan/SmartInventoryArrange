using System.Reflection;
using SmartInventoryArrange.Core;

public static class RegularPathChecks
{
    public static int Run()
    {
        int checks=0,layouts=0;
        void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var owner=typeof(Native34Solver);var template=owner.GetNestedType("Template",BindingFlags.NonPublic)!;
        var path=owner.GetNestedType("RegularPath",BindingFlags.NonPublic)!;
        var tc=template.GetConstructor(flags,null,new[]{typeof(Placement[]),typeof(int),typeof(int),typeof(int),typeof(int)},null)!;
        var pc=path.GetConstructor(flags,null,new[]{path,template,typeof(int),typeof(int)},null)!;
        var materialize=owner.GetMethod("MaterializeRegular",BindingFlags.NonPublic|BindingFlags.Static)!;
        var unit=new ShapeMask(new[]{new Cell(0,0)});
        foreach(int sample in Enumerable.Range(0,128))
        {
            object? chain=null;var expected=new List<Placement>();
            foreach(int block in Enumerable.Range(0,sample%9))
            {
                int count=1+(sample+block)%7,x=sample%13-block,y=block*3-sample%5;
                var items=Enumerable.Range(0,count).Select(k=>new Placement("block"+block+"-"+k,k%3,k/3,k%8,unit,k%2==0?"MODULE":"FOOD",k%2==0)).ToArray();
                var t=tc.Invoke(new object[]{items,3,3,1,0});
                chain=pc.Invoke(new object?[]{chain,t,x,y});
                expected.AddRange(items.Select(q=>q with{X=q.X+x,Y=q.Y+y}));
                var actual=(Placement[])materialize.Invoke(null,new[]{chain,(object)expected.Count})!;
                Check(expected.SequenceEqual(actual),"deferred path equals original repeated Move/Concat including block order");
                Check(actual.All(q=>q.Mask==unit),"original mask identities preserved");
                Check(actual.Select(q=>q.StableId).SequenceEqual(expected.Select(q=>q.StableId)),"all original stable identities retained");
                layouts++;
            }
            if(expected.Count==0)
            {
                var actual=(Placement[])materialize.Invoke(null,new object?[]{null,0})!;
                Check(actual.Length==0,"empty deferred chain");
            }
        }
        Console.WriteLine($"REGULAR_PATH_SAFETY PASS checks={checks} layouts={layouts} exactMoveConcat=True originalOrder=True identityAndMasks=True exit=0");
        return checks;
    }
}
