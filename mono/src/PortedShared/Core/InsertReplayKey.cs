using System.Globalization;
using System.Text;
using SmartInventoryArrange.Migration.Compatibility;
namespace SmartInventoryArrange.Core;

internal static class InsertReplayKey
{
    // No output contains names, item IDs, coordinates or state. An opaque key
    // matches a timing sample only to the identical detached search input.
    internal static string Of(LayoutProblem problem,IReadOnlyList<Placement> before,IReadOnlyList<LayoutItem> incoming,Cell? anchor,
        InsertPlanner.Pass pass,int better,int nodes,long available,bool proof)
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
        S("sia-insert-test2");N((int)pass);N(better);N(nodes);N(available);N(proof?1:0);N(anchor?.X??-1);N(anchor?.Y??-1);
        N(problem.Width);N(problem.Height);foreach(bool u in problem.Usable)text.Append(u?'1':'0');
        N(problem.CategoryOrder.Count);foreach(var p in problem.CategoryOrder.OrderBy(p=>p.Key,StringComparer.Ordinal)){S(p.Key);N(p.Value);}
        N(problem.Fixed.Count);foreach(var q in problem.Fixed)P(q);
        N(before.Count);foreach(var q in before)P(q);
        N(problem.Items.Count);foreach(var i in problem.Items)I(i);
        N(incoming.Count);foreach(var i in incoming)I(i);
        return FingerprintHashCompat.UpperHex(FingerprintHashCompat.Sha256(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
