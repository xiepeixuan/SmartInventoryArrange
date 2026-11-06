namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private CandidateValidationWorkspace? _candidateValidation;
    private static readonly IComparer<Placement> CandidateIdOrder=Comparer<Placement>.Create(
        static (a,b)=>StringComparer.Ordinal.Compare(a.StableId,b.StableId));

    // Keep Add's owned, StableId-ordered array. Unique IDs make Array.Sort's
    // tie stability irrelevant for legal proposals; invalid duplicates still
    // reach the same identity rejection before any key/rank is accepted.
    private static Placement[] OrderedCandidate(IEnumerable<Placement> q)
    {
        var array=q.ToArray();bool ordered=true;
        for(int i=0;i<array.Length;i++)
        {
            if(array[i]==null)return array.OrderBy(a=>a.StableId,StringComparer.Ordinal).ToArray();
            if(i>0&&StringComparer.Ordinal.Compare(array[i-1].StableId,array[i].StableId)>0)ordered=false;
        }
        if(!ordered)Array.Sort(array,CandidateIdOrder);
        return array;
    }

    // This workspace owns only solve-local managed data. The session already
    // deep-copied its documents, masks, usable cells and fixed snapshot. Public
    // ValidateLayout and the final completed-layout validation remain intact.
    private sealed class CandidateValidationWorkspace
    {
        private readonly LayoutProblem _problem;
        private readonly Dictionary<string,int> _indices=new(StringComparer.Ordinal);
        private readonly int _width,_height;
        private readonly string?[] _categories=Array.Empty<string?>();
        private readonly (int Code,string Mask)[][] _legal=Array.Empty<(int,string)[]>();
        private readonly int[] _itemEpoch=Array.Empty<int>(),_cellEpoch=Array.Empty<int>();
        private readonly bool _fixedValid,_fallback;
        private int _epoch;

        internal CandidateValidationWorkspace(LayoutProblem problem)
        {
            _problem=problem;
            try
            {
                _width=problem.Width;_height=problem.Height;
                if(_width<=0||_height<=0||(long)_width*_height>int.MaxValue||
                    problem.Usable.GetLength(0)!=_width||problem.Usable.GetLength(1)!=_height)
                {_fallback=true;return;}
                _categories=new string?[problem.Items.Count];
                _legal=new (int,string)[problem.Items.Count][];
                _itemEpoch=new int[problem.Items.Count];_cellEpoch=new int[_width*_height];
                IReadOnlyList<LayoutItem> items=problem.Items;bool sorted=true;
                for(int k=1;k<items.Count;k++)if(StringComparer.Ordinal.Compare(items[k-1].StableId,items[k].StableId)>0){sorted=false;break;}
                if(!sorted)items=items.OrderBy(i=>i.StableId,StringComparer.Ordinal).ToArray();
                for(int k=0;k<items.Count;k++)
                {
                    var item=items[k];_indices.Add(item.StableId,k);_categories[k]=item.PrimaryCategory;
                    var poses=new List<(int,string)>();
                    foreach(var o in item.Orientations)poses.Add((o.GameOrientation,o.Mask.Signature));
                    // Preserve the original numeric/symmetric snapshot exception.
                    if(item.OriginalMask!=null)poses.Add((item.OriginalOrientation,item.OriginalMask.Signature));
                    _legal[k]=poses.ToArray();
                }
                var fixedIds=new HashSet<string>(StringComparer.Ordinal);
                foreach(var item in problem.Fixed)
                    if(_indices.ContainsKey(item.StableId)||!fixedIds.Add(item.StableId))return;
                foreach(var item in problem.Fixed)
                foreach(var cell in item.Mask.RawCells)
                {
                    int x=item.X+cell.X,y=item.Y+cell.Y;
                    if((uint)x>=_width||(uint)y>=_height||!problem.Usable[x,y])return;
                    int at=y*_width+x;if(_cellEpoch[at]==-1)return;_cellEpoch[at]=-1;
                }
                _fixedValid=true;
            }
            catch(Exception e)when(e is ArgumentException or IndexOutOfRangeException or NullReferenceException)
            {
                // Out-of-contract documents can short-circuit in the public
                // validator. Retain that exact behavior rather than guessing.
                _fallback=true;
            }
        }

        // This is a canonical permutation, not a weaker validator. The
        // already-required ID lookup chooses the same ordinal StableId slot.
        // The returned array is always owned; rejected proposals never enter Add.
        internal Placement[]? OrderValidated(IReadOnlyList<Placement> q)
        {
            for(int k=0;k<q.Count;k++)if(q[k]==null)
            {
                // Preserve Add's original sorting exception on a null element.
                var legacy=OrderedCandidate(q);return ValidateLayout(_problem,legacy)?legacy:null;
            }
            if(_fallback)
            {
                var legacy=OrderedCandidate(q);return ValidateLayout(_problem,legacy)?legacy:null;
            }
            if(q.Count!=_itemEpoch.Length)return null;
            var ordered=new Placement[q.Count];return ValidateCore(q,ordered)?ordered:null;
        }
        internal bool Validate(IReadOnlyList<Placement> q)=>ValidateCore(q,null);
        private bool ValidateCore(IReadOnlyList<Placement> q,Placement[]? ordered)
        {
            if(_fallback)return ValidateLayout(_problem,q);
            try
            {
                if(q.Count!=_itemEpoch.Length||!_fixedValid)return false;
                if(_epoch==int.MaxValue)
                {
                    Array.Clear(_itemEpoch,0,_itemEpoch.Length);
                    for(int i=0;i<_cellEpoch.Length;i++)if(_cellEpoch[i]!=-1)_cellEpoch[i]=0;
                    _epoch=0;
                }
                int epoch=++_epoch;
                for(int k=0;k<q.Count;k++)
                {
                    var item=q[k];
                    if(!_indices.TryGetValue(item.StableId,out int index)||_itemEpoch[index]==epoch)return false;
                    _itemEpoch[index]=epoch;if(ordered!=null)ordered[index]=item;
                    bool legal=false;string signature=item.Mask.Signature;
                    // Usually one or two poses. Compare code/signature directly
                    // rather than rehashing a potentially long mask string.
                    foreach(var pose in _legal[index])if(pose.Code==item.GameOrientation&&pose.Mask==signature){legal=true;break;}
                    if(!legal||item.Category!=_categories[index])return false;
                    // Rotated is deliberately NOT a hard gate in ValidateLayout.
                    // Inspect every actual cell, not the bounding rectangle.
                    foreach(var cell in item.Mask.RawCells)
                    {
                        int x=item.X+cell.X,y=item.Y+cell.Y;
                        if((uint)x>=_width||(uint)y>=_height||!_problem.Usable[x,y])return false;
                        int at=y*_width+x;
                        if(_cellEpoch[at]==-1||_cellEpoch[at]==epoch)return false;
                        _cellEpoch[at]=epoch;
                    }
                }
                return true;
            }
            catch(Exception e)when(e is ArgumentException or IndexOutOfRangeException or NullReferenceException){return false;}
        }
    }
}
