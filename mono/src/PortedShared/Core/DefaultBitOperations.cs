namespace SmartInventoryArrange.Core;

internal static class DefaultBitOperations
{
    internal static int PopCount(ulong n)
    {
#if NETSTANDARD2_1
        n-=n>>1&0x5555555555555555UL;
        n=(n&0x3333333333333333UL)+(n>>2&0x3333333333333333UL);
        n=(n+(n>>4))&0x0f0f0f0f0f0f0f0fUL;
        return (int)(unchecked(n*0x0101010101010101UL)>>56);
#else
        return System.Numerics.BitOperations.PopCount(n);
#endif
    }
    internal static int LeadingZeroCount(ulong n)
    {
#if NETSTANDARD2_1
        if(n==0)return 64;
        int c=0;
        if((n>>32)==0){c+=32;n<<=32;}
        if((n>>48)==0){c+=16;n<<=16;}
        if((n>>56)==0){c+=8;n<<=8;}
        if((n>>60)==0){c+=4;n<<=4;}
        if((n>>62)==0){c+=2;n<<=2;}
        return c+(int)((n>>63)^1UL);
#else
        return System.Numerics.BitOperations.LeadingZeroCount(n);
#endif
    }
    internal static int TrailingZeroCount(ulong n)
    {
#if NETSTANDARD2_1
        return n==0?64:63-LeadingZeroCount(n&unchecked(0UL-n));
#else
        return System.Numerics.BitOperations.TrailingZeroCount(n);
#endif
    }
    internal static int Log2(ulong n)
    {
#if NETSTANDARD2_1
        return n==0?0:63-LeadingZeroCount(n);
#else
        return System.Numerics.BitOperations.Log2(n);
#endif
    }
}
