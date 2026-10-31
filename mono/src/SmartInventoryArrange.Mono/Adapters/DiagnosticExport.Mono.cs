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

internal enum ArrangePhase { Capture,Solve,Export,Commit }
// Opt-in only. No GUI/history, no file export; disabled path allocates no timer.
internal sealed class ArrangeTiming
{
    private readonly double[] _milliseconds=new double[4];
    internal static ArrangeTiming? Begin()=>MonoDiagnostics.TimingsEnabled?new ArrangeTiming():null;
    internal PhaseScope Measure(ArrangePhase phase)=>new(this,phase);
    internal readonly struct PhaseScope:IDisposable
    {
        private readonly ArrangeTiming _owner;private readonly ArrangePhase _phase;private readonly long _start;
        internal PhaseScope(ArrangeTiming owner,ArrangePhase phase){_owner=owner;_phase=phase;_start=Stopwatch.GetTimestamp();}
        public void Dispose()=>_owner._milliseconds[(int)_phase]+=(Stopwatch.GetTimestamp()-_start)*1000d/Stopwatch.Frequency;
    }
    internal void Finish(ArrangeOutcome outcome)
    {
        try{MonoLog.Msg(string.Format(CultureInfo.InvariantCulture,
            "Smart arrange timings: capture={0:F3}ms solve={1:F3}ms export={2:F3}ms commit={3:F3}ms outcome={4}; solve is background wall-time, not main-thread time",
            _milliseconds[0],_milliseconds[1],_milliseconds[2],_milliseconds[3],outcome));}
        catch{/* Optional measurement output cannot affect arrangement. */}
    }
}
