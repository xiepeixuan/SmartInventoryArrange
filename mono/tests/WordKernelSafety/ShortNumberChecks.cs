using System.Globalization;
using System.Reflection;
using System.Text;
using SmartInventoryArrange.Core;

public static class ShortNumberChecks
{
    public static int Run()
    {
        int checks=0,cultures=0;
        var method=typeof(Native34Solver).GetMethod("AppendPoolNumber",BindingFlags.NonPublic|BindingFlags.Static)!;
        var append=(Action<StringBuilder,int>)method.CreateDelegate(typeof(Action<StringBuilder,int>));
        var saved=CultureInfo.CurrentCulture;var text=new StringBuilder();
        var all=CultureInfo.GetCultures(CultureTypes.AllCultures).ToList();
        var custom=(CultureInfo)CultureInfo.InvariantCulture.Clone();custom.NumberFormat.NegativeSign="|@:,";custom.NumberFormat.PositiveSign="++";
        custom.NumberFormat.NativeDigits=new[]{"٠","١","٢","٣","٤","٥","٦","٧","٨","٩"};all.Add(custom);
        try
        {
            foreach(var culture in all)
            {
                CultureInfo.CurrentCulture=culture;cultures++;
                foreach(int n in Enumerable.Range(0,256).Concat(new[]{-1,-9,-10,-99,-100,int.MinValue,1000,65535,int.MaxValue}))
                {
                    text.Clear();text.Append("prefix:");append(text,n);text.Append(":suffix");checks++;
                    if(text.ToString()!="prefix:"+n.ToString(culture)+":suffix")throw new Exception("integer text differs for "+culture.Name+" / "+n);
                }
            }
        }
        finally{CultureInfo.CurrentCulture=saved;}
        Console.WriteLine($"SHORT_NUMBER_SAFETY PASS checks={checks} cultures={cultures} all0to255=True negativeAndLargeOriginal=True customDigitsAndSign=True exit=0");
        return checks;
    }
}
