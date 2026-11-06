using System.Globalization;
using System.Reflection;
using System.Text;
using SmartInventoryArrange.Core;

public static class KeyWorkspaceChecks
{
    public static int Run()
    {
        int checks=0,keys=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var method=typeof(Native34Solver).GetMethod("PoolKey",flags)!;
        var word=typeof(Native34Solver).GetField("_wordRefill",flags)!;
        var buffer=typeof(Native34Solver).GetField("_keyText",flags)!;
        var owner=new Native34Solver();word.SetValue(owner,true);
        var key=(Func<IEnumerable<Placement>,string>)Delegate.CreateDelegate(typeof(Func<IEnumerable<Placement>,string>),owner,method);
        var unit=new ShapeMask(new[]{new Cell(0,0)});
        void Compare(IEnumerable<Placement> q)
        {
            string expected=Native34Solver.Key(q),actual=key(q);keys++;
            Check(StringComparer.Ordinal.Equals(expected,actual),"pooled key equals original public serialization");
            if(buffer.GetValue(owner) is StringBuilder b)Check(b.Length==0&&b.Capacity<=32768,"leased buffer clean and bounded");
        }
        var previous=CultureInfo.CurrentCulture;
        try
        {
            var cultures=new List<CultureInfo>{CultureInfo.InvariantCulture,new("zh-CN"),new("en-US"),new("ru-RU")};
            foreach(string sign in new[]{",",":|","负号",new string('x',80)}){var c=(CultureInfo)CultureInfo.InvariantCulture.Clone();c.NumberFormat.NegativeSign=sign;cultures.Add(c);}
            foreach(var culture in cultures)
            {
                CultureInfo.CurrentCulture=culture;
                foreach(int n in Enumerable.Range(201,96))
                {
                    var q=GeneratedInputs.Create(n).Q;
                    Compare(q);Compare(q.Reverse());Compare(q.OrderBy(x=>x.X));Compare(q.ToList());
                }
                int[] numbers={0,1,-1,9,10,99,100,int.MinValue,int.MaxValue};
                string[] ids={"A","a","中","Карточка","|:@","", "\ud800","\ud83d\ude00"};
                foreach(int x in numbers)foreach(int y in numbers)
                {
                    var q=ids.Select((id,k)=>new Placement(id,x,y,numbers[k%numbers.Length],unit,"MATERIAL",false)).ToArray();
                    Compare(q);Compare(q.Reverse());
                }
                var nested=new[]{new Placement("nested",int.MinValue,23,-1,unit,"MATERIAL",false)};
                IEnumerable<Placement> Reentrant()
                {
                    Check(key(nested)==Native34Solver.Key(nested),"nested lease has independent in-progress buffer");
                    foreach(var p in nested)yield return p;
                }
                Compare(Reentrant());Compare(nested);
                var large=Enumerable.Range(0,600).Select(k=>new Placement(new string('a',80)+k.ToString("D4"),k%33,k/33,0,unit,"MATERIAL",false)).ToArray();
                Compare(large);Compare(nested);
            }
        }
        finally{CultureInfo.CurrentCulture=previous;}
        IEnumerable<Placement> Failing(){yield return new("a",0,0,0,unit,"MATERIAL",false);throw new InvalidOperationException("key producer failure");}
        string Error(Func<string> f){try{f();return "none";}catch(Exception e){return e.GetType().FullName+":"+e.Message;}}
        Check(Error(()=>Native34Solver.Key(Failing()))==Error(()=>key(Failing())),"producer exception type/message preserved");
        Compare(new[]{new Placement("after-failure",0,0,0,unit,"MATERIAL",false)});
        var v1=new Native34Solver();var old=(Func<IEnumerable<Placement>,string>)Delegate.CreateDelegate(typeof(Func<IEnumerable<Placement>,string>),v1,method);
        Check(old(Array.Empty<Placement>())==Native34Solver.Key(Array.Empty<Placement>())&&buffer.GetValue(v1)==null,"normal V1 uses original public key and no buffer");
        var usable=new bool[1,1];usable[0,0]=true;var doc=new LayoutItem{StableId="reset",ItemId="reset",OriginalMask=unit,Orientations=new[]{new Orientation(0,unit,false)}};
        using(var session=owner.CreateSession(new(){Width=1,Height=1,Usable=usable,Items=new[]{doc}}))
            Check(buffer.GetValue(owner)==null,"new immutable session clears old key buffer");
        Console.WriteLine($"KEY_WORKSPACE_SAFETY PASS checks={checks} keys={keys} cultures=8 originalKey=True reentrant=True exceptions=True capacityChars=32768 V1Unchanged=True exit=0");
        return checks;
    }
}
