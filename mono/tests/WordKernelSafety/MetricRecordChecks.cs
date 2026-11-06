using System.Reflection;
using System.Globalization;
using Newtonsoft.Json;
using SmartInventoryArrange.Core;

public static class MetricRecordChecks
{
    private static object Bits(object value)
    {
        if(value is double number)return BitConverter.DoubleToInt64Bits(number).ToString("X16",CultureInfo.InvariantCulture);
        if(value is string||value is int||value is bool)return value;
        if(value is System.Collections.IEnumerable array)return array.Cast<object>().Select(Bits).ToArray();
        return value.GetType().GetProperties(BindingFlags.Public|BindingFlags.Instance).OrderBy(p=>p.Name,StringComparer.Ordinal).ToDictionary(p=>p.Name,p=>Bits(p.GetValue(value)!));
    }
    public static bool Equal(Native34Solver slow,Native34Solver fast,IReadOnlyList<Placement> q)
    {
        var measure=typeof(Native34Solver).GetMethod("Measure",BindingFlags.NonPublic|BindingFlags.Instance)!;
        var a=measure.Invoke(slow,new object?[]{q,null})!;var b=measure.Invoke(fast,new object?[]{q,null})!;
        return JsonConvert.SerializeObject(Bits(a))==JsonConvert.SerializeObject(Bits(b));
    }
}
