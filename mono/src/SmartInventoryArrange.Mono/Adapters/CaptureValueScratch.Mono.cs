using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

// A capture-local set of detached, immutable values. Every value is looked up
// only AFTER the full fresh native read. The scope never spans a yield; no
// Unity object, permission, state observation or transaction is cached here.
internal sealed class CaptureValueScratch
{
    [ThreadStatic] private static CaptureValueScratch? _active;
    [ThreadStatic] private static CaptureValueScratch? _idle;
    internal static Lifetime Take(int itemCount)=>new(itemCount);
    internal readonly struct Lifetime:IDisposable
    {
        internal readonly CaptureValueScratch Values;
        internal Lifetime(int itemCount)
        {
            Values=_idle??new CaptureValueScratch();
            _idle=null;
            if(itemCount>=100)Values._tags.EnsureCapacity(383);
        }
        public void Dispose()
        {
            var v=Values;
            v._masks.Clear();v._orientations.Clear();v._conditions.Clear();v._features.Clear();v._tags.Clear();
            v._featureRows.Clear();v._tagRows.Clear();v._shapeRows.Clear();
            _idle??=v;
        }
    }
    internal static CaptureValueScratch? Active=>_active;
    internal Activation Enter()=>new(this);

    internal readonly struct Activation:IDisposable
    {
        private readonly CaptureValueScratch? _previous;
        internal Activation(CaptureValueScratch next){_previous=_active;_active=next;}
        public void Dispose()=>_active=_previous;
    }

    private const int MaxEntries=512;
    private readonly Dictionary<ulong,ShapeMask> _masks=new();
    private readonly Dictionary<(int,ShapeMask),Orientation> _orientations=new();
    private readonly Dictionary<int,CapturedCondition> _conditions=new();
    private readonly Dictionary<int,CapturedFeature> _features=new();
    private readonly Dictionary<int,StateTag> _tags=new();
    private readonly SequenceIntern<CapturedFeature> _featureRows=new();
    private readonly SequenceIntern<StateTag> _tagRows=new();
    private readonly SequenceIntern<Orientation> _shapeRows=new();

    internal ShapeMask Mask(List<Cell> rows,int ox,int oy)
    {
        ulong key=14695981039346656037UL;
        unchecked
        {
            for(int i=0;i<rows.Count;i++)
            {
                var c=rows[i];
                key=(key^(uint)(c.X-ox))*1099511628211UL;
                key=(key^(uint)(c.Y-oy))*1099511628211UL;
            }
        }
        if(_masks.TryGetValue(key,out var prior))
        {
            var cells=prior.RawCells;
            if(cells.Length==rows.Count)
            {
                int i=0;
                for(;i<cells.Length;i++)
                {
                    var c=rows[i];
                    if(cells[i].X!=c.X-ox||cells[i].Y!=c.Y-oy)break;
                }
                if(i==cells.Length)return prior;
            }
            // Hash collisions do not alias and need not enter the cache.
            return ShapeMask.FromScannedRows(rows,ox,oy);
        }
        var created=ShapeMask.FromScannedRows(rows,ox,oy);
        if(_masks.Count<MaxEntries)_masks.Add(key,created);
        return created;
    }

    internal Orientation Orientation(int number,ShapeMask shape)
    {
        var key=(number,shape);
        if(_orientations.TryGetValue(key,out var value))return value;
        value=new(number,shape,shape.Width>shape.Height);
        if(_orientations.Count<MaxEntries)_orientations.Add(key,value);
        return value;
    }

    internal CapturedCondition Condition(string? id,string? category,int custom,int compare,string? display)
    {
        int hash=HashCode.Combine(id,category,custom,compare,display);
        bool present=_conditions.TryGetValue(hash,out var value);
        if(present&&value!.Identifier==id&&value.Category==category&&value.CustomValue==custom&&value.CompareValue==compare&&value.Display==display)
            return value;
        value=new(id,category,custom,compare,display);
        if(!present&&_conditions.Count<MaxEntries)_conditions.Add(hash,value);
        return value;
    }

    internal readonly record struct FeatureFields(string Category,string? Id,bool Disabled,int Kind,bool UseCondition,
        bool IsExposable,bool Discovered,bool Exposed,CapturedCondition? Real,CapturedCondition? Fake)
    {
        internal bool Same(CapturedFeature x)=>x.Category==Category&&x.Id==Id&&x.Disabled==Disabled&&x.Kind==Kind&&x.UseCondition==UseCondition&&
            x.IsExposable==IsExposable&&x.Discovered==Discovered&&x.Exposed==Exposed&&x.Real==Real&&x.Fake==Fake;
        internal CapturedFeature Freeze()=>new(Category,Id,Disabled,Kind,UseCondition,IsExposable,Discovered,Exposed,Real,Fake);
    }

    internal CapturedFeature Feature(FeatureFields key)
    {
        int hash=key.GetHashCode();
        bool present=_features.TryGetValue(hash,out var value);
        if(present&&key.Same(value!))return value!;
        value=key.Freeze();
        if(!present&&_features.Count<MaxEntries)_features.Add(hash,value);
        return value;
    }

    internal readonly record struct TagFields(string Key,bool Missing,string? Identifier,bool Enabled,int Int,long Long,
        int FloatBits,long DoubleBits,bool Bool,string? Text)
    {
        internal bool Same(StateTag x)=>x.Key==Key&&x.Missing==Missing&&x.Identifier==Identifier&&x.Enabled==Enabled&&
            x.Int==Int&&x.Long==Long&&x.FloatBits==FloatBits&&x.DoubleBits==DoubleBits&&x.Bool==Bool&&x.Text==Text;
        internal StateTag Freeze()=>new(Key,Missing,Identifier,Enabled,Int,Long,FloatBits,DoubleBits,Bool,Text);
    }

    internal StateTag Tag(TagFields key)
    {
        int hash=key.GetHashCode();
        bool present=_tags.TryGetValue(hash,out var value);
        if(present&&key.Same(value!))return value!;
        value=key.Freeze();
        if(!present&&_tags.Count<MaxEntries)_tags.Add(hash,value);
        return value;
    }

    internal CapturedFeature[] Features(List<CapturedFeature> values)=>_featureRows.Freeze(values);
    internal StateTag[] Tags(List<StateTag> values)=>_tagRows.Freeze(values);
    internal Orientation[] Orientations(List<Orientation> values)=>_shapeRows.Freeze(values);

    // Not a fingerprint. The hash only selects the already detached values to
    // compare. A collision, growth limit or unequal field uses a new array.
    private sealed class SequenceIntern<T> where T:class
    {
        private readonly Dictionary<int,T[]> _rows=new();
        private static readonly EqualityComparer<T> Equality=EqualityComparer<T>.Default;
        internal void Clear()=>_rows.Clear();
        internal T[] Freeze(List<T> values)
        {
            if(values.Count==0)return Array.Empty<T>();
            int key=values.Count;
            unchecked{for(int i=0;i<values.Count;i++)key=key*31+Equality.GetHashCode(values[i]);}
            if(_rows.TryGetValue(key,out var cached))
            {
                if(cached.Length==values.Count)
                {
                    int i=0;
                    for(;i<cached.Length;i++)if(!ReferenceEquals(cached[i],values[i])&&!Equality.Equals(cached[i],values[i]))break;
                    if(i==cached.Length)return cached;
                }
                return values.ToArray();
            }
            var frozen=values.ToArray();
            if(_rows.Count<MaxEntries)_rows.Add(key,frozen);
            return frozen;
        }
    }
}

// Buffer reuse is for scratch only. Take (don't borrow) the one idle list so
// reentrant native callbacks do not observe or overwrite an in-use buffer.
// Dispose clears all elements before retention; published arrays never use it.
internal readonly struct CaptureList<T>:IDisposable
{
    [ThreadStatic] private static List<T>? _idle;
    private readonly bool _keep;
    internal readonly List<T> Values;
    internal CaptureList(bool keep)
    {
        _keep=keep;
        Values=keep&&_idle!=null?_idle:new();
        if(keep)_idle=null;
    }
    public void Dispose()
    {
        if(!_keep)return;
        Values.Clear();
        if(Values.Capacity<=512&&_idle==null)_idle=Values;
    }
}

