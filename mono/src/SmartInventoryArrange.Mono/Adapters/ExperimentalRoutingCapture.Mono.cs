using SmartInventoryArrange.Core;
using SmartInventoryArrange.Core.BatchRouting;

namespace SmartInventoryArrange;

internal sealed partial class ClosedInsertOperation
{
    // An idle workspace retains only capacities (and cleared native-reference
    // collections). The iterator lease, not a warehouse or Scene, owns contents.
    private sealed class ExperimentalCapture : IDisposable
    {
        private static readonly ExperimentalCapture?[] Idle=new ExperimentalCapture[4];
        internal readonly Page[] Pages;
        internal readonly ContentTab[] Tabs;
        internal readonly bool[,]?[] OpenCells;
        private readonly bool[,]?[] _free;
        internal readonly Incoming?[] Arrivals;
        internal readonly string[]?[] Tags;
        internal readonly List<Landing> Offers=new();
        internal readonly List<CrossActor> Actors=new();
        internal readonly Dictionary<GameItem,int> ActorIds=new(),Receivers=new(),ReceiverAmounts=new();
        internal readonly Dictionary<string,int> Groups=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,ulong> Spread=new(StringComparer.Ordinal);
        internal readonly HashSet<string> ChangedIds=new(StringComparer.Ordinal);
        internal readonly HashSet<int> Taken=new();
        private readonly bool[] _filled;
        private readonly InsertWork _viewWork=new(0);

        private ExperimentalCapture(int pages,int arrivals)
        {
            Pages=new Page[pages];Tabs=new ContentTab[pages];OpenCells=new bool[,]?[pages];_free=new bool[,]?[pages];_filled=new bool[pages];
            Arrivals=new Incoming?[arrivals];Tags=new string[]?[arrivals];
        }

        internal static ExperimentalCapture Rent(int pages,int arrivals)
        {
            int slot=Slot(pages,arrivals);
            var last=Interlocked.Exchange(ref Idle[slot],null);
            return last!=null&&last.Pages.Length==pages&&last.Arrivals.Length==arrivals?last:new(pages,arrivals);
        }
        public void Dispose()
        {
            foreach(var tab in Tabs)tab?.ClearBorrowed();
            Array.Clear(Pages,0,Pages.Length);Array.Clear(_filled,0,_filled.Length);
            Array.Clear(Arrivals,0,Arrivals.Length);Array.Clear(Tags,0,Tags.Length);
            Offers.Clear();Actors.Clear();ActorIds.Clear();Receivers.Clear();ReceiverAmounts.Clear();
            Groups.Clear();Spread.Clear();ChangedIds.Clear();Taken.Clear();
            Interlocked.CompareExchange(ref Idle[Slot(Pages.Length,Arrivals.Length)],this,null);
        }

        internal IEnumerable<int> Read(int index,ClosedInsertScope.Page target,bool boardMask)
        {
            if(_filled[index])yield break;
            var shape=target.Grid.inventoryShape;
            int w=shape.width,h=shape.height;
            var free=Resize(ref _free[index],w,h);
            var page=new Page(target,_viewWork,Arrivals.Length,free);
            var tab=Tabs[index]??=new ContentTab(target);
            tab.ClearBorrowed();
            tab.Rebind(target);
            if(boardMask)
                Array.Copy(free,Resize(ref OpenCells[index],w,h),free.Length);
            foreach(var step in tab.Read(false))yield return step;
            foreach(var step in page.ReadRoutingGeometry())yield return step;
            Pages[index]=page;_filled[index]=true;
        }
        private static int Slot(int pages,int requests)=>(pages*3+requests)&(Idle.Length-1);
        private static bool[,] Resize(ref bool[,]? old,int w,int h)
        {
            if(old==null||old.GetLength(0)!=w||old.GetLength(1)!=h)old=new bool[w,h];
            return old;
        }
    }
}
