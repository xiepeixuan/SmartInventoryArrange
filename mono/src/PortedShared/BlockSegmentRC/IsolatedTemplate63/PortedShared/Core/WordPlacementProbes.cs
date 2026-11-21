namespace SiaTemplate63.Core;

public sealed partial class Native34Solver
{
    private ulong[] PlacementProbeBoard(IEnumerable<Placement> items)
    {
        var board=new ulong[(_p.Width*_p.Height+63)/64];
        for(int y=0;y<_p.Height;y++)for(int x=0;x<_p.Width;x++)if(!_p.Usable[x,y]){int at=y*_p.Width+x;board[at>>6]|=1UL<<(at&63);}
        MarkProbeItems(board,items);return board;
    }
    private void MarkProbeItems(ulong[] board,IEnumerable<Placement> items)
    {
        foreach(var item in items)foreach(var cell in item.Mask.RawCells){int at=(item.Y+cell.Y)*_p.Width+item.X+cell.X;board[at>>6]|=1UL<<(at&63);}
    }
    private RefillWordMask PlacementProbeMask(Template template)
    {
        var packed=Pack(template);var cache=_wordMaskCache??=new(SiaTemplate63.Migration.Compatibility.ManagedReferenceComparer<PackedTemplate>.Instance);
        if(!cache.TryGetValue(packed,out var mask))cache.Add(packed,mask=new(RefillWords(packed.Bits)));
        return mask;
    }
    // Callers retain their original template bounds and y/x traversal. Bitwise
    // collision replaces only per-cell membership; no placement is skipped.
    private bool PlacementProbeFits(ulong[] board,RefillWordMask mask,int x,int y)
    {
        TemplateAccounting.Step(75+8L*mask.Words.Length);
        if(_wordVisited<128)_wordVisited++;
        int shift=y*_p.Width+x;var aligned=AlignedRefillMask(mask,shift);
        return aligned!=null?!AlignedWordCollision(board,aligned,shift>>6):!WordCollides(board,mask.Words,shift);
    }
}
