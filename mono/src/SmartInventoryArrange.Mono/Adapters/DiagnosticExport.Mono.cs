using System.Diagnostics;
using System.Globalization;
using System.Text;
namespace SmartInventoryArrange;

// Only constructed when opted in. Never reads/re-writes the growing legacy log.
// Native ModHelper writes only; eight fixed pairs of files, no raw filesystem API.
internal sealed class DetailedExport
{
    internal const int SlotCount=8,MaxLogChars=64*1024,MaxInputBytes=1024*1024;
    private readonly string _stem;
    private readonly string _id=Guid.NewGuid().ToString("N");
    private string _text="";
    internal DetailedExport(int slot)=>_stem="Diagnostics/session-"+slot.ToString("D2",CultureInfo.InvariantCulture);
    internal string SessionId=>_id;
    internal string InputPath=>_stem+".json";
    internal string LogPath=>_stem+".log";
    internal string WriteInput(string json)
    {
        if(Encoding.UTF8.GetByteCount(json)>MaxInputBytes)
        {
            // Replace this slot's previous JSON with an explicit marker, never
            // leave a stale earlier input looking like the current request.
            MonoDiagnostics.Write(InputPath,"{\"diagnosticInputOmitted\":true,\"reason\":\"input-over-1MiB\",\"sessionId\":\""+_id+"\"}");
            MonoDiagnostics.Warn("Detailed input exceeds 1 MiB; this slot contains an omission marker.");
            return InputPath;
        }
        MonoDiagnostics.Write(InputPath,json);return InputPath;
    }
    internal string WriteSnapshot(string text)
    {
        _text=Bound("DiagnosticSession: "+_id+"\n"+text);
        MonoDiagnostics.Write(LogPath,_text);return LogPath;
    }
    internal void WriteResult(string text)
    {
        _text=Bound(_text+text);
        MonoDiagnostics.Write(LogPath,_text);
    }
    internal static string Bound(string text)
    {
        if(text.Length<=MaxLogChars)return text;
        const string marker="\n[diagnostic text truncated; head and final result retained]\n";
        int head=(MaxLogChars-marker.Length)/3;
        int tail=text.Length-(MaxLogChars-marker.Length-head);
        if(head>0&&char.IsHighSurrogate(text[head-1]))head--;
        if(tail<text.Length&&char.IsLowSurrogate(text[tail]))tail++;
        return text.Substring(0,head)+marker+text.Substring(tail);
    }
}

internal enum ArrangePhase { Capture,Solve,Export,Commit,CaptureWall,PrepareWall,SolveWall }
// The test build always records phase timings. Worker write / main read is atomic
// even if a coroutine is cancelled while a detached worker is still running.
internal sealed class ArrangeTiming
{
    private readonly long[] _ticks=new long[7];
    internal static ArrangeTiming Begin()=>new();
    internal PhaseScope Measure(ArrangePhase phase)=>new(this,phase);
    internal readonly struct PhaseScope:IDisposable
    {
        private readonly ArrangeTiming _owner;private readonly ArrangePhase _phase;private readonly long _start;
        internal PhaseScope(ArrangeTiming owner,ArrangePhase phase){_owner=owner;_phase=phase;_start=Stopwatch.GetTimestamp();}
        public void Dispose()=>System.Threading.Interlocked.Add(ref _owner._ticks[(int)_phase],Stopwatch.GetTimestamp()-_start);
    }
    internal double TimeMs(ArrangePhase phase)=>System.Threading.Interlocked.Read(ref _ticks[(int)phase])*1000d/Stopwatch.Frequency;
}
