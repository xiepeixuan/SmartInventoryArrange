using System.Globalization;
using System.Reflection;
using System.Text;
namespace SmartInventoryArrange;

// Error path only: no file APIs, inventory exports or per-frame work. One native
// log call per block keeps original and recovery exceptions together.
internal sealed class SortErrorRecord
{
    private static readonly Assembly ModAssembly=typeof(SortErrorRecord).Assembly;
    internal static string BuildVersion {get;}=ModAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ??ModAssembly.GetName().Version?.ToString()??"unknown";
    internal const string SearchToken="SIA_SORT_ERROR";
    private static readonly string Session=Guid.NewGuid().ToString("N").Substring(0,8);
    private static long _serial;
    internal readonly string Id=Session+"-"+(++_serial).ToString(CultureInfo.InvariantCulture);
    internal string Stage="capture";
    private readonly string _mode,_source;
    private readonly int _index,_total;
    internal SortErrorRecord(bool preserve=false,int index=0,int total=0,string source="direct")
    {_mode=preserve?"preserve-containers":"smart";_index=index;_total=total;_source=source;}
    internal void Write(Exception primary,InventoryTransaction? tx=null,Exception? recovery=null,bool warning=false,string category="failure")
    {
        if(primary is GameWork.HostRejected||GameWork.LoaderStopped)return;
        try
        {
            RuntimeConflictEvidence.ScanError(Stage,primary,tx?.RollbackException,recovery);
            var b=new StringBuilder();
            b.Append(SearchToken).Append(" BEGIN id=").AppendLine(Id);
            b.Append("version=").AppendLine(BuildVersion);
            b.AppendLine("defaultOrientation="+SettingsRuntime.DefaultOrientation);
            b.Append("category=").Append(category).Append(" stage=").AppendLine(Stage);
            b.Append("source=").Append(_source).Append(" mode=").Append(_mode).Append(" batch=").Append(_index).Append('/').AppendLine(_total.ToString(CultureInfo.InvariantCulture));
            if(tx!=null)b.Append("grid=").Append(tx.Width).Append('x').Append(tx.Height).Append(" movable=").Append(tx.MovableCount).Append(" fixed=").AppendLine(tx.FixedCount.ToString(CultureInfo.InvariantCulture));
            b.Append("rollback=").AppendLine(tx?.RollbackStatus??"not-started");
            b.AppendLine("PRIMARY EXCEPTION (complete):").AppendLine(primary.ToString());
            var rollback=tx?.RollbackException;
            if(rollback!=null)b.AppendLine("ROLLBACK EXCEPTION (complete):").AppendLine(rollback.ToString());
            if(recovery!=null&&!ReferenceEquals(recovery,rollback))b.AppendLine("RECOVERY EXCEPTION (complete):").AppendLine(recovery.ToString());
            b.Append(SearchToken).Append(" END id=").Append(Id);
            if(warning)MonoLog.Warning(b.ToString());else MonoLog.Error(b.ToString());
        }
        catch{/* Error reporting must not throw into transaction/coroutine cleanup. */}
    }
    internal static void External(string stage,Exception exception,bool warning=false)
    {var r=new SortErrorRecord(source:"ui-or-batch"){Stage=stage};r.Write(exception,warning:warning,category:warning?"recoverable":"failure");}
}
