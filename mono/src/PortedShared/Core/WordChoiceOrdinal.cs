using System.Globalization;

namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    // Exact original serialization retained as the oracle and rare fallback.
    private string WordChoiceKey(SearchChoice choice,Family[] groups)
    {
        var text=new System.Text.StringBuilder();var qs=choice.Pattern.T.Items;
        for(int i=0;i<qs.Length;i++)
        {
            if(i!=0)text.Append('|');
            var item=groups[choice.Gi].Items[choice.Offset+i];
            var direction=_legalOrientations[item.StableId][qs[i].Mask.Signature];
            if(UseBoundedCopyFastPaths)AppendPoolKey(text,item.StableId,qs[i].X+choice.X,qs[i].Y+choice.Y,direction.GameOrientation,direction.Mask.Signature);
            else AppendKey(text,item.StableId,qs[i].X+choice.X,qs[i].Y+choice.Y,direction.GameOrientation,direction.Mask.Signature);
        }
        return text.ToString();
    }
    private static bool TryOrdinalPart(ReadOnlySpan<char> a,ReadOnlySpan<char> b,char delimiter,bool terminated,out int comparison)
    {
        int length=Math.Min(a.Length,b.Length);
        for(int i=0;i<length;i++)if(a[i]!=b[i]){comparison=a[i]-b[i];return true;}
        if(a.Length==b.Length){comparison=0;return true;}
        if(!terminated){comparison=a.Length<b.Length?-1:1;return true;}
        comparison=a.Length<b.Length?delimiter-b[length]:a[length]-delimiter;
        // An unusual culture may put our delimiter into a numeric token. In
        // that ambiguous prefix case, compare the complete original strings.
        return comparison!=0;
    }
    private static bool TryOrdinalNumber(int a,int b,char delimiter,out int comparison)
    {
        if(a==b){comparison=0;return true;}
        Span<char> left=stackalloc char[32];Span<char> right=stackalloc char[32];
        var culture=CultureInfo.CurrentCulture;
        if(a.TryFormat(left,out int ac,provider:culture)&&b.TryFormat(right,out int bc,provider:culture))
            return TryOrdinalPart(left[..ac],right[..bc],delimiter,true,out comparison);
        return TryOrdinalPart(a.ToString(culture).AsSpan(),b.ToString(culture).AsSpan(),delimiter,true,out comparison);
    }
    private int CompareWordChoiceKeys(SearchChoice a,SearchChoice b,Family[] groups)
    {
        var left=a.Pattern.T.Items;var right=b.Pattern.T.Items;
        // Compare's earlier fields guarantee the same family/count/offset in
        // normal search. Keep the full serializer for any other caller.
        if(a.Gi!=b.Gi||a.Count!=b.Count||a.Offset!=b.Offset||left.Length!=right.Length)goto Original;
        for(int i=0;i<left.Length;i++)
        {
            // Assigned stable IDs are identical here, so their text cancels.
            if(!TryOrdinalNumber(left[i].X+a.X,right[i].X+b.X,',',out int c))goto Original;if(c!=0)return c;
            if(!TryOrdinalNumber(left[i].Y+a.Y,right[i].Y+b.Y,',',out c))goto Original;if(c!=0)return c;
            string am=left[i].Mask.Signature,bm=right[i].Mask.Signature;
            if(am==bm)continue;
            var item=groups[a.Gi].Items[a.Offset+i];var orientations=_legalOrientations[item.StableId];
            if(!TryOrdinalNumber(orientations[am].GameOrientation,orientations[bm].GameOrientation,':',out c))goto Original;if(c!=0)return c;
            if(!TryOrdinalPart(am.AsSpan(),bm.AsSpan(),'|',i+1<left.Length,out c))goto Original;if(c!=0)return c;
        }
        return 0;
        Original:
        return StringComparer.Ordinal.Compare(a.TieKey??=WordChoiceKey(a,groups),b.TieKey??=WordChoiceKey(b,groups));
    }
}
