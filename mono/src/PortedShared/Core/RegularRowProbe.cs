namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private RegularRowProbe? _regularRowProbe;
    // Exact row-bit erosion for the complete rectangular type templates only.
    // It computes all X probes together, but returns the same first Y/X and
    // the exact number of logical probes the old nested loop would consume.
    private sealed class RegularRowProbe
    {
        private readonly int _width,_height,_levels;
        private readonly int[] _log;
        private readonly ulong[] _table;
        private readonly ulong _rowMask;
        private RegularRowProbe(int width,int height,int levels)
        {
            _width=width;_height=height;_levels=levels;_table=new ulong[(width+1)*levels*height];
            _log=new int[height+1];for(int i=2;i<=height;i++)_log[i]=_log[i>>1]+1;
            _rowMask=width==64?ulong.MaxValue:(1UL<<width)-1;
        }
        internal static RegularRowProbe? Create(int width,int height)
        {
            int levels=0;for(int n=height;n>0;n>>=1)levels++;
            return width<=64&&(long)(width+1)*levels*height<=65536?new(width,height,levels):null;
        }
        internal void Prepare(ulong[] occupied,int itemWidth,int maxPer)
        {
            for(int y=0;y<_height;y++)
            {
                int first=y*_width,at=first>>6,bits=first&63;ulong row=occupied[at]>>bits;
                if(bits!=0&&bits+_width>64)row|=occupied[at+1]<<(64-bits);
                ulong free=~row&_rowMask,starts=ulong.MaxValue;int next=itemWidth;
                for(int width=1;width<=itemWidth*maxPer;width++)
                {
                    starts&=free>>(width-1);
                    if(width!=next)continue;
                    _table[width*_levels*_height+y]=starts;next+=itemWidth;
                }
            }
            for(int per=1;per<=maxPer;per++)for(int level=1;level<_levels;level++)
            {
                int length=1<<level,half=length>>1,now=(per*itemWidth*_levels+level)*_height,prior=now-_height;
                for(int y=0;y+length<=_height;y++)_table[now+y]=_table[prior+y]&_table[prior+y+half];
            }
        }
        private ulong Range(int width,int y,int length)
        {
            if(length==0)return ulong.MaxValue;
            int level=_log[length],at=(width*_levels+level)*_height;
            return _table[at+y]&_table[at+y+length-(1<<level)];
        }
        internal bool Find(Template template,int itemWidth,int itemHeight,int itemCount,out int x,out int y,out int probes)
        {
            int per=template.Width/itemWidth,full=itemCount/per*itemHeight,tail=itemCount%per*itemWidth;
            int columns=_width-template.Width+1,rows=_height-template.Height+1;
            ulong bounds=columns==64?ulong.MaxValue:(1UL<<columns)-1;
            for(int row=0;row<rows;row++)
            {
                ulong available=Range(template.Width,row,full)&(tail==0?ulong.MaxValue:Range(tail,row+full,itemHeight))&bounds;
                if(available==0)continue;
                uint low=(uint)available;x=low!=0?SmartInventoryArrange.Migration.Compatibility.BitsCompat.TrailingZeroCount(low):32+SmartInventoryArrange.Migration.Compatibility.BitsCompat.TrailingZeroCount((uint)(available>>32));
                y=row;probes=row*columns+x+1;return true;
            }
            x=y=0;probes=rows*columns;return false;
        }
    }
}
