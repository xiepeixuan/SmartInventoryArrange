using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace SmartInventoryArrange.Core;

internal enum WorkStage
{
    Setup, Proof, Library, Template, Slab, SlabResidual, Columns, Graph, CoverPrep, Cover, Witness, Admission
}

/// <summary>One monotonic allowance; tariffs are estimated nanoseconds of work, not an elapsed-time test.</summary>
public sealed class GenerationWork
{
    internal const long AllowanceNs = 350_000_000;
    private readonly int[] _scale;
    private readonly int[] _activation;
    private long _sliceEnd=AllowanceNs;
    private readonly long[] _charged=new long[12], _elapsed=new long[12];
    private readonly long[] _raw=new long[12];
    private readonly int[] _operations=new int[12];
    private int _stage=-1;
    private long _start;
    internal long Used {get;private set;}
    internal string ExhaustedAt {get;private set;}="";
    internal long Denied {get;private set;}
    internal bool Exhausted=>ExhaustedAt.Length!=0;
    internal long Remaining=>AllowanceNs-Used;
    internal long SliceRemaining=>_sliceEnd-Used;
    internal GenerationWork(int physicalCells)
    {
        // SlabTraversal.Board uses a different representation beyond eight words.
        bool wide=physicalCells>512;
        _scale=wide?WorkTariff.Wide:WorkTariff.Narrow;
        _activation=WorkTariff.Activation;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Debit(WorkStage stage,long ns)
    {
        int i=(int)stage;
        if(i!=_stage) Begin(i);
        Spend(stage,i,ns,ns*_scale[i]/100);
    }
    // An exact cold tariff is replayed on a completed template cache hit.
    internal void DebitCalibrated(WorkStage stage,long ns,long rawNs)
    {
        int i=(int)stage;
        if(i!=_stage)Begin(i);
        Spend(stage,i,rawNs,ns);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Spend(WorkStage stage,int i,long raw,long ns)
    {
        if(_operations[i]==0)ns+=_activation[i];
        if(ns>_sliceEnd-Used)
        {
            if(_sliceEnd<AllowanceNs)throw new SliceYield();
            Deny(stage,ns);
        }
        Used+=ns;
        _charged[i]+=ns;
        _raw[i]+=raw;
        _operations[i]++;
    }
    private void Begin(int i)
    {
        long now=Stopwatch.GetTimestamp();
        if(_stage>=0)_elapsed[_stage]+=now-_start;
        _stage=i;_start=now;
    }
    private void Deny(WorkStage stage,long ns)
    {
        ExhaustedAt=stage.ToString();Denied=ns;
        throw new Exhaustion();
    }
    internal void Pause()=>Begin(-1);
    internal void Mark(WorkStage stage){if(_stage!=(int)stage)Begin((int)stage);}
    internal long SetSlice(long allowance)
    {
        long previous=_sliceEnd;
        _sliceEnd=Math.Min(_sliceEnd,Used+allowance);
        return previous;
    }
    internal void RestoreSlice(long previous)=>_sliceEnd=previous;
    internal long RawFor(WorkStage stage)=>_raw[(int)stage];
    internal sealed class Exhaustion:Exception {}
    internal sealed class SliceYield:Exception {}
    public sealed record Phase(string Stage,long ChargedNs,int Operations,double Ms,long RawNs);
    public sealed record Trace(long AllowanceNs,long ChargedNs,string ExhaustedAt,long DeniedNs,Phase[] Phases);
    internal Trace GetTrace()
    {
        Pause();double scale=1000.0/Stopwatch.Frequency;
        return new(AllowanceNs,Used,ExhaustedAt,Denied,Enumerable.Range(0,_charged.Length)
            .Select(i=>new Phase(((WorkStage)i).ToString(),_charged[i],_operations[i],_elapsed[i]*scale,_raw[i])).ToArray());
    }
}
