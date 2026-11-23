using System.Numerics;

namespace SiaCanon63.Core;

public sealed partial class Native34Solver
{
    // The optimizations are scoped to this default/no-fixed session and
    // its explicitly owned children, never to public insertion.
    private bool _runtimeTarget;
    private bool _gameTelemetryOff;
    private bool UseMonoFastPaths=>_runtimeTarget&&_defaultVisualActive&&_p.Fixed.Count==0;
    private bool UseBoundedCopyFastPaths=>_runtimeTarget&&(_defaultVisualActive||_wordRefill);

    private bool CompactLayoutValid(Placement[] q)
        =>_runtimeTarget&&_p.Fixed.Count==0
            ? (_candidateValidation??=new CandidateValidationWorkspace(_p)).Validate(q)
            : ValidateLayout(_p,q);

    // D: the old public exact text comparison remains the fallback.
    private static bool UnsignedRankText(LayoutProblem p)
    {
        foreach(var item in p.Items)
        {
            if(item.OriginalMask!=null&&item.OriginalOrientation<0)return false;
            foreach(var pose in item.Orientations)if(pose.GameOrientation<0)return false;
        }
        return true;
    }
    private static int ExistingRankText(Placement[] q,List<Ranked> ranks,bool exactPoolText)
    {
        if(exactPoolText&&ranks.Count!=0)
        {
            string query=Key(q);
            for(int i=0;i<ranks.Count;i++)
                if(StringComparer.Ordinal.Equals(query,ranks[i].Key))return i+1;
        }
        else
        {
            for(int i=0;i<ranks.Count;i++)
                if(SameLayout(q,ranks[i].Q))return i+1;
        }
        return int.MaxValue;
    }

    // E: owned snapshot metadata, membership only. Never enumerate this set.
    private HashSet<string>? _monoGunIds;
    private Placement[] FilterKnownGuns(Placement[] q)
    {
        if(!UseMonoFastPaths||q.Length!=_p.Items.Count)return Original();
        var ids=_monoGunIds;
        if(ids==null)
        {
            ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var i in _p.Items)
                if(i.Categories.Contains("FIREARM",StringComparer.Ordinal))ids.Add(i.StableId);
            _monoGunIds=ids;
        }
        if(ids.Count==0)return Array.Empty<Placement>();
        var ordered=new Placement[ids.Count];int at=0;
        for(int i=0;i<q.Length;i++)if(ids.Contains(q[i].StableId))
        {
            if(at==ordered.Length)return Original();
            ordered[at++]=q[i];
        }
        return at==ordered.Length?ordered:Original();
        Placement[] Original()=>q.Where(a=>_docs[a.StableId].Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
    }

    // F: yield exactly the same Cell sequence to the same ToHashSet.
    private static IEnumerable<Cell> OrderedCells(IReadOnlyList<Placement> q)
    {
        for(int i=0;i<q.Count;i++)
        {
            var a=q[i];
            var raw=a.Mask.RawCells;
            for(int j=0;j<raw.Length;j++)yield return new Cell(a.X+raw[j].X,a.Y+raw[j].Y);
        }
    }
    private HashSet<Cell> Cells(IEnumerable<Placement> q)
    {
        if(q is IReadOnlyList<Placement> list)
        {
            int size=0;
            for(int i=0;i<list.Count;i++)size+=list[i].Mask.Area;
            var result=new HashSet<Cell>(size);
            for(int i=0;i<list.Count;i++)
            {
                var a=list[i];
                foreach(var c in a.Mask.RawCells)result.Add(new(a.X+c.X,a.Y+c.Y));
            }
            return result;
        }
        return CellsOriginal(q);
    }
    private HashSet<Cell> CellsIncludingFixed(Placement[] q)
        =>UseMonoFastPaths?Cells(q):CellsOriginal(_p.Fixed.Concat(q));

    // The key type, contents, ordinal comparer, and slot operations do not
    // change. Fast for already sorted, ordinary nonnegative two-digit coordinates.
    // The exact old writer handles every other enumerable, order and number.
    private static bool TryExactArrayKey(Placement[] q,out string key)
    {
        key="";
        if(q.Length==0)return true;
        if(q.Length>2048)return false;
        long length=q.Length-1L;
        string? previous=null;
        for(int i=0;i<q.Length;i++)
        {
            var a=q[i];
            if(a.StableId==null||a.Mask==null||(uint)a.X>=100||(uint)a.Y>=100||(uint)a.GameOrientation>=100||
                (previous!=null&&StringComparer.Ordinal.Compare(previous,a.StableId)>0))return false;
            previous=a.StableId;
            length+=(long)a.StableId.Length+a.Mask.Signature.Length+7+
                (a.X>=10?1:0)+(a.Y>=10?1:0)+(a.GameOrientation>=10?1:0);
            if(length>131072)return false;
        }
        key=string.Create((int)length,q,static (chars,items)=>
        {
            int p=0;
            for(int i=0;i<items.Length;i++)
            {
                var a=items[i];
                if(i!=0)chars[p++]='|';
                a.StableId.AsSpan().CopyTo(chars[p..]);p+=a.StableId.Length;
                chars[p++]='@';WriteSmallNumber(chars,ref p,a.X);
                chars[p++]=',';WriteSmallNumber(chars,ref p,a.Y);
                chars[p++]=',';WriteSmallNumber(chars,ref p,a.GameOrientation);
                chars[p++]=':';var signature=a.Mask.Signature;signature.AsSpan().CopyTo(chars[p..]);p+=signature.Length;
            }
        });
        return true;
    }
    private static void WriteSmallNumber(Span<char> chars,ref int offset,int n)
    {
        if(n>=10)chars[offset++]=(char)('0'+n/10);
        chars[offset++]=(char)('0'+n%10);
    }

    // Equivalent to OR of 1 << (y*width+x) over the exact union of cells.
    // No hash iteration reaches the caller: only the minimum (y,x) and Bits.
    private static bool TryBoundedPack(Placement[] q,int width,int height,out BigInteger bits,out Cell first)
    {
        bits=default;first=default;
        if(width<1||height<1||(long)width*height>1024)return false;
        Span<byte> bytes=stackalloc byte[(width*height+7)/8];
        bytes.Clear();
        int min=int.MaxValue,max=0;
        foreach(var a in q)
        foreach(var c in a.Mask.RawCells)
        {
            int x=a.X+c.X,y=a.Y+c.Y;
            if((uint)x>=(uint)width||(uint)y>=(uint)height)return false;
            int i=y*width+x;
            bytes[i>>3]|=(byte)(1<<(i&7));
            if(i<min){min=i;first=new Cell(x,y);}
            if(i>max)max=i;
        }
        if(min==int.MaxValue)return false;
        bits=new BigInteger(bytes[..((max>>3)+1)],isUnsigned:true,isBigEndian:false);
        return true;
    }

}
