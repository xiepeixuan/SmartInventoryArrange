namespace SmartInventoryArrange.Migration.Compatibility;
internal static class BitsCompat
{
    internal static int PopCount(uint value)
    {
        value-= (value>>1)&0x55555555u;
        value=(value&0x33333333u)+((value>>2)&0x33333333u);
        return (int)((((value+(value>>4))&0x0f0f0f0fu)*0x01010101u)>>24);
    }
    internal static int TrailingZeroCount(uint value)
    {
        if(value==0)return 32;
        int count=0;
        while((value&1)==0){count++;value>>=1;}
        return count;
    }
}
