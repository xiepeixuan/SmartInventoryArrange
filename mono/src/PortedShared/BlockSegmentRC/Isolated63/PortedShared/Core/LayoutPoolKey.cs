namespace SiaCanon63.Core;

public sealed partial class Native34Solver
{
    // Canonical identity for candidate tables. Delimiter-bearing names and
    // nonstandard numbers keep the exact old text path. Mixed-key equality
    // still compares text, with a hash compatible with any canonical spelling.
    private sealed class LayoutPoolKey : IEquatable<LayoutPoolKey>
    {
        private readonly Placement[]? _poses;
        private readonly int _hash,_length;
        private string? _text;
        internal static readonly IComparer<LayoutPoolKey> Ordinal=Comparer<LayoutPoolKey>.Create(
            (a,b)=>StringComparer.Ordinal.Compare(a.Text,b.Text));

        internal LayoutPoolKey(string text){_text=text;_hash=HashText(text);}
        internal LayoutPoolKey(Placement[] atoms)
        {
            _poses=atoms;int h=17,len=Math.Max(0,atoms.Length-1);
            foreach(var a in atoms)
            {
                h=Mix(h,a.StableId.Length,a.X,a.Y,a.GameOrientation,a.Mask.Signature.Length);
                len=checked(len+a.StableId.Length+a.Mask.Signature.Length+4+Digits(a.X)+Digits(a.Y)+Digits(a.GameOrientation));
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
        internal string Text=>_text??=string.Create(_length,_poses!,static (span,atoms)=>
        {
            int at=0;
            for(int i=0;i<atoms.Length;i++)
            {
                if(i!=0)span[at++]='|';
                var a=atoms[i];a.StableId.AsSpan().CopyTo(span[at..]);at+=a.StableId.Length;span[at++]='@';
                PutNumber(span,ref at,a.X);span[at++]=',';
                PutNumber(span,ref at,a.Y);span[at++]=',';
                PutNumber(span,ref at,a.GameOrientation);span[at++]=':';
                a.Mask.Signature.AsSpan().CopyTo(span[at..]);at+=a.Mask.Signature.Length;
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
            if(_poses==null||other._poses==null)return StringComparer.Ordinal.Equals(Text,other.Text);
            if(_poses.Length!=other._poses.Length)return false;
            for(int i=0;i<_poses.Length;i++)
            {
                var a=_poses[i];var b=other._poses[i];
                if(a.StableId!=b.StableId||a.X!=b.X||a.Y!=b.Y||a.GameOrientation!=b.GameOrientation||a.Mask.Signature!=b.Mask.Signature)return false;
            }
            return true;
        }
        public override bool Equals(object? o)=>o is LayoutPoolKey k&&Equals(k);
        public override int GetHashCode()=>_hash;
    }

    private static readonly IComparer<Placement> ByStableId=Comparer<Placement>.Create(static (a,b)=>StringComparer.Ordinal.Compare(a.StableId,b.StableId));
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
        // Retain an owned order of immutable placements, not a second
        // 32-byte atom for each one. Equal IDs keep the legacy stable sort.
        var poses=new Placement[list.Count];
        for(int i=0;i<poses.Length;i++)poses[i]=list[i];
        if(!sorted)
        {
            Array.Sort(poses,ByStableId);
            for(int i=1;i<poses.Length;i++)if(poses[i-1].StableId==poses[i].StableId)return new(PoolKey(list));
        }
        return new(poses);
    }
}

