using System.Numerics;
using System.Reflection;
using SmartInventoryArrange.Core;

public static class WordMemoChecks
{
    public static int Run()
    {
        int checks=0;
        void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
        var flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var type=typeof(Native34Solver).GetNestedType("WordRefillMemo",BindingFlags.NonPublic)!;
        var ctor=type.GetConstructor(flags,null,new[]{typeof(int),typeof(bool),typeof(bool)},null)!;
        var add=type.GetMethod("Add",flags)!;var contains=type.GetMethod("Contains",flags)!;var count=type.GetProperty("Count",flags)!;
        foreach(int words in new[]{1,2,8,13,33})foreach(bool small in new[]{true,false})foreach(bool rent in new[]{true,false})
        {
            using var table=(IDisposable)ctor.Invoke(new object[]{words,small,rent});
            object[] Args(ulong[] board,int n,int hash)=>new object[]{board,(ulong)n,(BigInteger.One<<100)+n,hash};
            bool Has(ulong[] board,int n,int hash)=>(bool)contains.Invoke(table,Args(board,n,hash))!;
            var boards=new List<ulong[]>();
            for(int n=0;n<257;n++)
            {
                var board=Enumerable.Range(0,words).Select(k=>unchecked((ulong)(n+1)*0x9E3779B97F4A7C15UL+(ulong)k*0xC2B2AE3D27D4EB4FUL)).ToArray();
                int hash=n<65?0:unchecked(n*16777619);
                Check(!Has(board,n,hash),"unknown exact state");
                add.Invoke(table,Args(board,n,hash));boards.Add((ulong[])board.Clone());
                Check(Has(board,n,hash),"stored exact state");
                add.Invoke(table,Args(board,n,hash));
                Check((int)count.GetValue(table)! == n+1,"duplicate does not consume capacity");
                Check(!Has(board,n+10000,hash),"same hash and board but different count");
                board[words-1]^=1;
                Check(!Has(board,n,hash),"same hash and count but changed last word");
                Check(Has(boards[n],n,hash),"stored board owns immutable copy");
            }
            for(int n=0;n<boards.Count;n++)Check(Has(boards[n],n,n<65?0:unchecked(n*16777619)),"rehash preserves collisions and every stored word");
        }
        foreach(bool small in new[]{true,false})foreach(bool rent in new[]{true,false})
        {
            using var table=(IDisposable)ctor.Invoke(new object[]{2,small,rent});var board=new ulong[]{0,ulong.MaxValue};
            object[] Args(int n)=>new object[]{board,(ulong)n,(BigInteger.One<<128)+n,unchecked(n*16777619)};
            for(int n=0;n<60005;n++)add.Invoke(table,Args(n));
            Check((int)count.GetValue(table)! == 60000,"original unique state cap exact");
            foreach(int n in new[]{0,31,32,63,64,1023,16383,32768,59999})Check((bool)contains.Invoke(table,Args(n))!,"retained state across slabs and growth");
            foreach(int n in new[]{60000,60001,60004})Check(!(bool)contains.Invoke(table,Args(n))!,"no insertion after original cap");
            add.Invoke(table,Args(0));Check((int)count.GetValue(table)! == 60000,"no eviction or count change at cap");
        }
        Console.WriteLine($"WORD_MEMO_SAFETY PASS checks={checks} forcedCollisions=True allWords=True immutableCopies=True smallAndBigCounts=True growth=True exact60000Cap=True exit=0");
        return checks;
    }
}
