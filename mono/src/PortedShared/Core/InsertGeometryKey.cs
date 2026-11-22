using System.Globalization;
using System.Text;
using SmartInventoryArrange.Migration.Compatibility;
namespace SmartInventoryArrange.Core;

internal static class InsertGeometryKey
{
    // The selected expanded page must match the subsequently verified native model.
    internal static string Of(LayoutProblem problem,IReadOnlyList<Placement> before)
    {
        var text=new StringBuilder(512+problem.Items.Count*100);
        void S(string value){N(value.Length);text.Append(value);}
        void N(long value)=>text.Append(value.ToString(CultureInfo.InvariantCulture)).Append(':');
        void P(Placement q){S(q.StableId);N(q.X);N(q.Y);N(q.GameOrientation);S(q.Mask.Signature);S(q.Category);N(q.Rotated?1:0);}
        void I(LayoutItem item)
        {
            S(item.StableId);S(item.ItemId);S(item.PrimaryCategory);N(item.VisualPriority);N(item.OriginalX);N(item.OriginalY);
            N(item.OriginalOrientation);S(item.OriginalMask?.Signature??"");
            N(item.Categories.Count);foreach(var s in item.Categories)S(s);
            N(item.Orientations.Count);foreach(var o in item.Orientations){N(o.GameOrientation);S(o.Mask.Signature);N(o.Rotated?1:0);}
        }
        N(problem.Width);N(problem.Height);foreach(bool u in problem.Usable)text.Append(u?'1':'0');
        N(problem.CategoryOrder.Count);foreach(var p in problem.CategoryOrder.OrderBy(p=>p.Key,StringComparer.Ordinal)){S(p.Key);N(p.Value);}
        N(problem.Fixed.Count);foreach(var q in problem.Fixed)P(q);
        N(before.Count);foreach(var q in before)P(q);
        N(problem.Items.Count);foreach(var i in problem.Items)I(i);
        return FingerprintHashCompat.UpperHex(FingerprintHashCompat.Sha256(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
