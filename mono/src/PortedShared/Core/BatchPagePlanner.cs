namespace SmartInventoryArrange.Core.BatchRouting;

// Imported from the frozen P3-2+3 planner. This layer never queries game
// inventory APIs: callers own native admission, receipts and atomic commit.
internal readonly record struct TabFit(char Layer,int NameStrength=0,decimal Ratio=0,int SimilarityOrder=0)
{
    internal const string Order="BTSsCFN";
    internal bool ExplicitTitle=>NameStrength>0&&Layer is 'B' or 'T';
}
internal readonly record struct Rank(long Units,long Same,long Name,long Similar,int Split=0,
    long Both=0,long OtherSame=0,long Fallback=0,long ExactBoth=0,long ExactName=0,long BothSimilarity=0,long NameSimilarity=0):IComparable<Rank>
{
    internal Rank Add(int units,char layer,int extra=0)=>Add(units,new TabFit(layer),extra);
    internal Rank Add(int units,TabFit f,int extra=0)=>new(
        Units+units,Same+(f.Layer=='S'?units:0),Name+(f.Layer=='T'?units:0),Similar+(f.Layer=='C'?units:0),Split+extra,
        Both+(f.Layer=='B'?units:0),OtherSame+(f.Layer=='s'?units:0),Fallback+(f.Layer=='F'?units:0),
        ExactBoth+(f.Layer=='B'&&f.NameStrength==2?units:0),ExactName+(f.Layer=='T'&&f.NameStrength==2?units:0),
        BothSimilarity+(f.Layer=='B'?(long)units*f.SimilarityOrder:0),NameSimilarity+(f.Layer=='T'?(long)units*f.SimilarityOrder:0));
    internal Rank Plus(in Rank a)=>new(Units+a.Units,Same+a.Same,Name+a.Name,Similar+a.Similar,Split+a.Split,
        Both+a.Both,OtherSame+a.OtherSame,Fallback+a.Fallback,ExactBoth+a.ExactBoth,ExactName+a.ExactName,
        BothSimilarity+a.BothSimilarity,NameSimilarity+a.NameSimilarity);
    public int CompareTo(Rank a)
    {
        int c=Units.CompareTo(a.Units);if(c!=0)return c;
        c=(ExactBoth+ExactName).CompareTo(a.ExactBoth+a.ExactName);if(c!=0)return c;
        c=Both.CompareTo(a.Both);if(c!=0)return c;
        c=Same.CompareTo(a.Same);if(c!=0)return c;
        c=Name.CompareTo(a.Name);if(c!=0)return c;
        c=ExactBoth.CompareTo(a.ExactBoth);if(c!=0)return c;
        c=ExactName.CompareTo(a.ExactName);if(c!=0)return c;
        c=BothSimilarity.CompareTo(a.BothSimilarity);if(c!=0)return c;
        c=NameSimilarity.CompareTo(a.NameSimilarity);if(c!=0)return c;
        c=OtherSame.CompareTo(a.OtherSame);if(c!=0)return c;
        c=Similar.CompareTo(a.Similar);if(c!=0)return c;
        c=Fallback.CompareTo(a.Fallback);if(c!=0)return c;
        return a.Split.CompareTo(Split);
    }
}
internal sealed class Work
{
    internal enum Stage { Input, Rank, NativeProbes, Record, Init, Node, Claims, Retain, Verify, OldSolve, PageRoom }
    internal const long Limit=50_000_000;
    internal readonly long[] Paid=new long[11];
    internal long Used {get;private set;}
    internal long Remaining=>Limit-Used;
    internal bool Stopped {get;private set;}
    internal bool Try(Stage s,long amount,long reserve=0)
    {
        if(amount<0||reserve<0)throw new ArgumentOutOfRangeException(nameof(amount));
        if(amount>Remaining-reserve){Stopped=true;return false;}
        Used+=amount;Paid[(int)s]+=amount;return true;
    }
    internal void Reset(){Array.Clear(Paid,0,Paid.Length);Used=0;Stopped=false;}
}
internal readonly record struct Offer(int Atom,int Page,TabFit Fit,int X,int Y,int Turn,int Receiver,int Start,int Size)
{
    internal char Layer=>Fit.Layer;
}
internal delegate bool VerifySuffix(BatchPlanner planner,int[] choices,in Rank direct,Work work,out Rank result);
internal sealed class BatchPlanner
{
    internal const int MaxAtoms=32,MaxOffers=2048,MaxClaims=32_768,MaxResources=24_576;
    private const long VerificationReserve=15_000_000;
    internal readonly Work Work=new();
    internal readonly Offer[] Offers=new Offer[MaxOffers];
    private readonly int[] _claims=new int[MaxClaims],_capacity=new int[MaxResources],
        _counts=new int[MaxAtoms],_starts=new int[MaxAtoms],_units=new int[MaxAtoms],
        _order=new int[MaxAtoms],_choices=new int[MaxAtoms],_partial=new int[MaxAtoms],
        _best=new int[MaxAtoms],_neutralPages=new int[MaxAtoms];
    private readonly long[] _remainingUnits=new long[MaxAtoms+1];
    private readonly Rank[] _upper=new Rank[MaxAtoms+1];
    private readonly int[] _groups=new int[MaxAtoms];
    private readonly ulong[] _pageMask=new ulong[MaxAtoms],_pairedMask=new ulong[MaxAtoms],_untitledMask=new ulong[MaxAtoms];
    private readonly int[] _pairedLimit=new int[MaxAtoms],_pairedCount=new int[MaxAtoms];
    private readonly bool[] _isPaired=new bool[MaxAtoms];
    private bool _guardSplit;
    private bool _keepNewGroupTogether;
    private readonly ulong[] _residentGroupPages=new ulong[MaxAtoms];

    internal void KeepIncomingGroupTogether(ReadOnlySpan<ulong> residentPages)
    {
        if(residentPages.Length!=_groupCount)throw new ArgumentException("resident group count");
        residentPages.CopyTo(_residentGroupPages);
        _keepNewGroupTogether=true;
    }
    internal int SplitPruned{get;private set;}
    private int _groupCount;
    private int _atoms,_offers,_usedClaims,_resources,_active=-1;
    private Rank _bestRank,_partialRank;
    private bool _retained,_hasPartial,_halt,_overflow,_completeOnly,_allowNativeTie,_requireProof;
    private long _reserve;
    private int[]? _basePages;
    private Func<bool>? _cancelled;
    internal int Nodes{get;private set;}
    internal int OfferCount=>_offers;
    internal bool Truncated=>_overflow;
    internal bool Exhausted=>_halt;
    internal int VerificationCalls{get;private set;}
    internal bool ValidationPassed{get;private set;}
    internal bool Retained=>_retained;
    internal Rank Current=>_bestRank;
    internal int[] BestActions=>_best;
    internal int Atoms=>_atoms;
    internal bool Reset(int[] units,int resources)
    {
        Work.Reset();_atoms=units.Length;_offers=_usedClaims=0;_resources=resources;_active=-1;
        _retained=_hasPartial=_halt=_overflow=ValidationPassed=false;Nodes=VerificationCalls=0;
        _cancelled=null;_basePages=null;_groupCount=0;_guardSplit=_keepNewGroupTogether=false;SplitPruned=0;
        if(_atoms>MaxAtoms||resources>MaxResources||_atoms==0||resources<0){_overflow=true;return false;}
        if(!Work.Try(Work.Stage.Input,15_000L+resources*30L+_atoms*250L))return false;
        Array.Clear(_counts,0,_atoms);Array.Fill(_starts,0,0,_atoms);
        Array.Fill(_capacity,1,0,resources);Array.Fill(_choices,-1,0,_atoms);
        Array.Fill(_best,-1,0,_atoms);Array.Fill(_partial,-1,0,_atoms);Array.Fill(_neutralPages,int.MaxValue,0,_atoms);
        for(int i=0;i<_atoms;i++){if(units[i]<1)throw new ArgumentException("unit count");_units[i]=units[i];_order[i]=i;}
        return true;
    }
    internal void ReleaseReferences(){_basePages=null;_cancelled=null;}
    internal void ReceiverCapacity(int resource,int free)
    {
        if((uint)resource>=(uint)_resources||free<0)throw new ArgumentException("receiver capacity");
        _capacity[resource]=free;
    }
    internal void SetGroups(int[] atomGroups)
    {
        if(atomGroups.Length!=_atoms)throw new ArgumentException("group size");
        _groupCount=0;
        for(int i=0;i<_atoms;i++)
        {
            int x=atomGroups[i];if((uint)x>=(uint)_atoms)throw new ArgumentException("group index");
            _groups[i]=x;_groupCount=Math.Max(_groupCount,x+1);
        }
        Array.Clear(_pageMask,0,_groupCount);
        Array.Clear(_untitledMask,0,_groupCount);
    }
    internal void GuardPairedSplit(ReadOnlySpan<ulong> referenceMasks,ReadOnlySpan<bool> comparedAtoms)
    {
        if(referenceMasks.Length<_groupCount||comparedAtoms.Length!=_atoms)throw new ArgumentException("split guard size");
        _guardSplit=true;
        comparedAtoms.CopyTo(_isPaired);
        for(int i=0;i<_groupCount;i++)
        {
            int x=0;
            for(ulong mask=referenceMasks[i];mask!=0;mask&=mask-1)x++;
            _pairedLimit[i]=x;_pairedCount[i]=0;_pairedMask[i]=0;
        }
    }
    internal int GroupOf(int atom)=>_groups[atom];
    internal void BeginAtom(int index)
    {
        if(index!=_active+1)throw new InvalidOperationException("Canonical atom order required");
        _active=index;_starts[index]=_offers;
    }
    internal bool AddOffer(int page,char layer,int x,int y,int turn,int receiver,ReadOnlySpan<int> claims,long reserve)
        =>AddOffer(page,new TabFit(layer),x,y,turn,receiver,claims,reserve);
    internal bool AddOffer(int page,TabFit fit,int x,int y,int turn,int receiver,ReadOnlySpan<int> claims,long reserve)
    {
        if((uint)page>=64||claims.Length==0||_active<0||_active>=_atoms)throw new InvalidOperationException("empty offer");
        if(_offers==_capacityOffers||claims.Length>_claims.Length-_usedClaims){_overflow=true;return false;}
        if(!Work.Try(Work.Stage.Record,900L+60L*claims.Length,reserve))return false;
        for(int i=0;i<claims.Length;i++)
        {
            int value=claims[i];if((uint)value>=(uint)_resources)throw new ArgumentOutOfRangeException(nameof(claims));
            _claims[_usedClaims+i]=value;
        }
        Offers[_offers++]=new(_active,page,fit,x,y,turn,receiver,_usedClaims,claims.Length);
        _counts[_active]++;_usedClaims+=claims.Length;
        return true;
    }
    private int _capacityOffers=>Offers.Length;
    private int BetterOrder(int a,int b)
    {
        int c=_counts[a].CompareTo(_counts[b]); if(c!=0)return c;
        c=_units[b].CompareTo(_units[a]);return c!=0?c:a.CompareTo(b);
    }
    private bool Spend(Work.Stage s,long amount)
    {if(Work.Try(s,amount,_reserve))return true;_halt=true;return false;}
    internal Rank Search(in Rank baseline,int[]? baselinePages,VerifySuffix? verify=null,Func<bool>? cancelled=null,bool completeOnly=false,bool allowNativeTie=true,bool requireProofForPartial=false)
    {
        _bestRank=baseline;_basePages=baselinePages;_reserve=verify==null?(completeOnly?500_000:0):Math.Min(VerificationReserve,Work.Remaining/2);
        _cancelled=cancelled;_completeOnly=completeOnly;_allowNativeTie=allowNativeTie;_requireProof=requireProofForPartial;
        if(!Spend(Work.Stage.Init,4_000L+130L*_atoms*_atoms))return baseline;
        // Stable insertion sort on small scratch: fewest alternatives first.
        for(int i=1;i<_atoms;i++)
        {
            int a=_order[i],j=i;
            while(j>0&&BetterOrder(a,_order[j-1])<0){_order[j]=_order[j-1];j--;}
            _order[j]=a;
        }
        if(!Spend(Work.Stage.Init,210L*_offers+115L*_atoms))return baseline;
        _remainingUnits[_atoms]=0;_upper[_atoms]=default;
        for(int i=_atoms-1;i>=0;i--)
        {
            int a=_order[i]; Rank best=default;
            _remainingUnits[i]=_remainingUnits[i+1]+_units[a];
            for(int j=_starts[a];j<_starts[a]+_counts[a];j++)
            {
                var q=default(Rank).Add(_units[a],Offers[j].Fit);if(q.CompareTo(best)>0)best=q;
            }
            _upper[i]=_upper[i+1].Plus(best);
        }
        Visit(0,default,verify!=null);
        if(verify!=null&&_hasPartial&&(_cancelled==null||!_cancelled())&&_partialRank.Units<_remainingUnits[0]
            &&(!_retained||_bestRank.Units<_remainingUnits[0])&&Work.Try(Work.Stage.Verify,9_000+_atoms*250L))
        {
            VerificationCalls++;
            if(verify(this,_partial,_partialRank,Work,out var final)&&final.Units>=baseline.Units&&final.CompareTo(_bestRank)>0)
            {
                if(Work.Try(Work.Stage.Retain,2_000+_atoms*90L))
                {ValidationPassed=true;_retained=true;_bestRank=final;Array.Copy(_partial,_best,_atoms);}
            }
        }
        // An invalidated request discards the whole hypothesis, even if a
        // feasible copy was retained earlier. Caller owns final fingerprint.
        if(_cancelled?.Invoke()==true){_retained=false;_bestRank=baseline;Array.Fill(_best,-1,0,_atoms);}
        return _bestRank;
    }
    private bool PreferPages()
    {
        var previous=_retained?_best:_basePages;
        for(int i=0;i<_atoms;i++)
        {
            int p=_choices[i]<0?int.MaxValue:Offers[_choices[i]].Page;
            int q=previous==null?_neutralPages[i]:_retained?(previous[i]<0?int.MaxValue:Offers[previous[i]].Page):previous[i];
            if(p!=q)return p<q;
        }
        return false; // earlier option wins within identical native pages
    }
    private void Visit(int depth,Rank rank,bool wantProof)
    {
        if(_halt||_cancelled?.Invoke()==true||!Spend(Work.Stage.Node,1_650))return;
        Nodes++;
        if(_completeOnly&&rank.Units+_upper[depth].Units<_remainingUnits[0])return;
        if((!wantProof||_retained&&_bestRank.Units==_remainingUnits[0])&&rank.Plus(_upper[depth]).CompareTo(_bestRank)<0)return;
        if(depth==_atoms)
        {
            if(!Spend(Work.Stage.Retain,600+_atoms*32L))return;
            if((!_requireProof||rank.Units==_remainingUnits[0])&&(rank.CompareTo(_bestRank)>0||rank.CompareTo(_bestRank)==0&&_allowNativeTie&&rank.Units==_remainingUnits[0]&&PreferPages()))
            {
                _retained=true;_bestRank=rank;Array.Copy(_choices,_best,_atoms);
            }
            if(wantProof&&rank.Units>0&&rank.Units<_remainingUnits[0]&&(!_hasPartial||rank.CompareTo(_partialRank)>0))
            {_hasPartial=true;_partialRank=rank;Array.Copy(_choices,_partial,_atoms);}
            return;
        }
        int index=_order[depth],end=_starts[index]+_counts[index];
        for(int i=_starts[index];i<end&&!_halt;i++)
        {
            ref readonly var o=ref Offers[i];
            if(!Spend(Work.Stage.Claims,300+o.Size*32L))break;
            int g=_groupCount==0?-1:_groups[index];ulong paired=0,bit=1UL<<o.Page;bool newPaired=false;
            bool untitled=_keepNewGroupTogether&&g>=0&&!o.Fit.ExplicitTitle;
            if(untitled&&
                ((_untitledMask[g]!=0&&(_untitledMask[g]&bit)==0)||
                 (_residentGroupPages[g]!=0&&(_residentGroupPages[g]&bit)==0)))
            {SplitPruned++;continue;}
            if(_guardSplit&&_isPaired[index])
            {
                paired=_pairedMask[g];newPaired=(paired&bit)==0;
                if(newPaired&&_pairedCount[g]>=_pairedLimit[g]){SplitPruned++;continue;}
            }
            int n=o.Receiver>=0?_units[index]:1;
            int j=0;
            for(;j<o.Size;j++)if(_capacity[_claims[o.Start+j]]<n)break;
            if(j!=o.Size)continue;
            for(j=0;j<o.Size;j++)_capacity[_claims[o.Start+j]]-=n;
            int extra=0;ulong old=0,oldUntitled=0;
            if(untitled){oldUntitled=_untitledMask[g];_untitledMask[g]=oldUntitled|bit;}
            if(newPaired){_pairedMask[g]=paired|bit;_pairedCount[g]++;}
            if(g>=0)
            {
                old=_pageMask[g];
                if(old!=0&&(old&bit)==0)extra=1;
                _pageMask[g]=old|bit;
            }
            _choices[index]=i; Visit(depth+1,rank.Add(_units[index],o.Fit,extra),wantProof);
            _choices[index]=-1;if(g>=0)_pageMask[g]=old;
            if(untitled)_untitledMask[g]=oldUntitled;
            if(newPaired){_pairedMask[g]=paired;_pairedCount[g]--;}
            for(j=0;j<o.Size;j++)_capacity[_claims[o.Start+j]]+=n;
        }
        if(!_halt)Visit(depth+1,rank,wantProof);
    }
}
