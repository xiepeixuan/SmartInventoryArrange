using System.Text;
namespace SmartInventoryArrange.Core;
public sealed partial class Native34Solver
{
    private StringBuilder? _keyText;
    // One bounded buffer per detached solver session, never a global/thread
    // pool. The returned string is owned. Lease removal also keeps nested
    // enumerables from writing into an in-progress key.
    private string PoolKey(IEnumerable<Placement> q)
    {
        if(!_wordRefill&&!_defaultVisualActive)return Key(q);
        if(UseBoundedCopyFastPaths&&q is Placement[] array&&TryExactArrayKey(array,out var exact))return exact;
        var text=_keyText??new StringBuilder();_keyText=null;
        try
        {
        IEnumerable<Placement> ordered=q;
        if(q is IReadOnlyList<Placement> list)
        {
            bool sorted=true;
            for(int i=1;i<list.Count;i++)
                if(StringComparer.Ordinal.Compare(list[i-1].StableId,list[i].StableId)>0){sorted=false;break;}
            if(!sorted)ordered=q.OrderBy(a=>a.StableId,StringComparer.Ordinal);
        }
        else ordered=q.OrderBy(a=>a.StableId,StringComparer.Ordinal);
        bool first=true;
        foreach(var a in ordered)
        {
            if(!first)text.Append('|');first=false;
            AppendPoolKey(text,a.StableId,a.X,a.Y,a.GameOrientation,a.Mask.Signature);
        }
        return text.ToString();

        }
        finally
        {
            if(text.Capacity<=32768&&_keyText==null){text.Clear();_keyText=text;}
        }
    }
    private static void AppendPoolNumber(StringBuilder text,int number)
    {
        // Default integer formatting emits ASCII decimal for nonnegative
        // values; sign/culture-sensitive and larger values retain Append(int).
        if((uint)number<10){text.Append((char)('0'+number));return;}
        if((uint)number<100){text.Append((char)('0'+number/10)).Append((char)('0'+number%10));return;}
        text.Append(number);
    }
    private static void AppendPoolKey(StringBuilder text,string id,int x,int y,int orientation,string mask)
    {
        text.Append(id).Append('@');AppendPoolNumber(text,x);text.Append(',');AppendPoolNumber(text,y);
        text.Append(',');AppendPoolNumber(text,orientation);text.Append(':').Append(mask);
    }

}
