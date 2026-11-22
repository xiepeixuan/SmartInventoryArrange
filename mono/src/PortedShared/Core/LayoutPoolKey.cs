namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private readonly record struct KeyAtom(string Id,int X,int Y,int Orientation,string Mask);

    // Canonical identity for candidate tables. Delimiter-bearing names and
    // nonstandard numbers keep the exact old text path. Mixed-key equality
    // still compares text, with a hash compatible with any canonical spelling.
    private sealed class LayoutPoolKey : IEquatable<LayoutPoolKey>
    {
        private readonly KeyAtom[]? _atoms;
        private readonly int _hash,_length;
        private string? _text;
        internal static readonly IComparer<LayoutPoolKey> Ordinal=Comparer<LayoutPoolKey>.Create(
            (a,b)=>StringComparer.Ordinal.Compare(a.Text,b.Text));

        internal LayoutPoolKey(string text){_text=text;_hash=HashText(text);}
        internal LayoutPoolKey(KeyAtom[] atoms)
        {
            _atoms=atoms;int h=17,len=Math.Max(0,atoms.Length-1);
            foreach(var a in atoms)
            {
                h=Mix(h,a.Id.Length,a.X,a.Y,a.Orientation,a.Mask.Length);
                len=checked(len+a.Id.Length+a.Mask.Length+4+Digits(a.X)+Digits(a.Y)+Digits(a.Orientation));
            }
            _length=len;_hash=h;
        }
        private static int Digits(int x)
        {
            int n=1;while(x>=10){x/=10;n++;}return n;
        }
        private static int Mix(int h,int idLength,int x,int y,int o,int maskLength)
        {
            unchecked
            {
                h=(h*16777619)^idLength;h=(h*16777619)^x;h=(h*16777619)^y;
                h=(h*16777619)^o;return (h*16777619)^maskLength;
            }
        }
        private static int HashText(string text)
        {
            // Only fallback textual layouts pay the parse. Every serialized
            // packed layout parses to the same hash. Unparseable strings
            // cannot equal any packed layout's canonical ASCII fields.
            var tail=text.AsSpan();int h=17;
            while(!tail.IsEmpty)
            {
                int cut=tail.IndexOf('|');
                var record=cut<0?tail:tail[..cut];
                int id=record.IndexOf('@');
                if(id<0)return StringComparer.Ordinal.GetHashCode(text);
                var numbers=record[(id+1)..];int a=numbers.IndexOf(',');
                if(a<0||!Number(numbers[..a],out int x))return StringComparer.Ordinal.GetHashCode(text);
                numbers=numbers[(a+1)..];a=numbers.IndexOf(',');
                if(a<0||!Number(numbers[..a],out int y))return StringComparer.Ordinal.GetHashCode(text);
                numbers=numbers[(a+1)..];a=numbers.IndexOf(':');
                if(a<0||!Number(numbers[..a],out int o))return StringComparer.Ordinal.GetHashCode(text);
                h=Mix(h,id,x,y,o,numbers.Length-a-1);
                if(cut<0)break;
                tail=tail[(cut+1)..];
            }
            return h;
        }
        private static bool Number(ReadOnlySpan<char> s,out int value)
        {
            value=0;
            if(s.IsEmpty)return false;
            foreach(char ch in s)
            {
                int k=ch-'0';
                if((uint)k>9||value>(int.MaxValue-k)/10)return false;
                value=value*10+k;
            }
            return true;
        }
        internal string Text=>_text??=string.Create(_length,_atoms!,static (span,atoms)=>
        {
            int at=0;
            for(int i=0;i<atoms.Length;i++)
            {
                if(i!=0)span[at++]='|';
                var a=atoms[i];a.Id.AsSpan().CopyTo(span[at..]);at+=a.Id.Length;span[at++]='@';
                PutNumber(span,ref at,a.X);span[at++]=',';
                PutNumber(span,ref at,a.Y);span[at++]=',';
                PutNumber(span,ref at,a.Orientation);span[at++]=':';
                a.Mask.AsSpan().CopyTo(span[at..]);at+=a.Mask.Length;
            }
        });
        private static void PutNumber(Span<char> span,ref int at,int value)
        {
            // Packed inputs are non-negative, exactly matching Append(int)'s
            // decimal characters with no locale-sensitive sign or whitespace.
            int count=Digits(value);
            int i=at+count;
            do{span[--i]=(char)('0'+value%10);value/=10;}while(i>at);
            at+=count;
        }
        public bool Equals(LayoutPoolKey? other)
        {
            if(ReferenceEquals(this,other))return true;
            if(other==null||_hash!=other._hash)return false;
            if(_atoms==null||other._atoms==null)return StringComparer.Ordinal.Equals(Text,other.Text);
            if(_atoms.Length!=other._atoms.Length)return false;
            for(int i=0;i<_atoms.Length;i++)if(_atoms[i]!=other._atoms[i])return false;
            return true;
        }
        public override bool Equals(object? o)=>o is LayoutPoolKey k&&Equals(k);
        public override int GetHashCode()=>_hash;
    }

    private bool UsePackedLayoutKeys=>_wordRefill||_defaultVisualActive;
    private LayoutPoolKey MakeLayoutKey(IEnumerable<Placement> q)
    {
        if(!UsePackedLayoutKeys)return new(PoolKey(q));
        var list=q as IReadOnlyList<Placement>??q.ToArray();
        bool sorted=true;
        for(int i=0;i<list.Count;i++)
        {
            var a=list[i];
            if(a.X<0||a.Y<0||a.GameOrientation<0||a.StableId.IndexOf('|')>=0||a.StableId.IndexOf('@')>=0||a.Mask.Signature.IndexOf('|')>=0)
                return new(PoolKey(list));
            if(i!=0&&StringComparer.Ordinal.Compare(list[i-1].StableId,a.StableId)>0)sorted=false;
        }
        if(!sorted)list=list.OrderBy(a=>a.StableId,StringComparer.Ordinal).ToArray();
        var atoms=new KeyAtom[list.Count];
        for(int i=0;i<atoms.Length;i++)
        {
            var a=list[i];atoms[i]=new(a.StableId,a.X,a.Y,a.GameOrientation,a.Mask.Signature);
        }
        return new(atoms);
    }
}

