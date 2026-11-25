namespace SmartInventoryArrange;

// Mirrors the read-only payload of SaveManager.EncodeNode for leaves. Calling
// EncodeNode itself would access the save heap and append to savedItemFeatureList.
internal static class WarehouseStateEquivalent
{
    internal static bool Same(GameItem a,GameItem b)
    {
        if(a.identifier!=b.identifier||a.GetType()!=b.GetType())return false;
        bool stackA=a.mayStackItemFunc!=null,stackB=b.mayStackItemFunc!=null;
        if(stackA!=stackB)return false;
        if(stackA)return a.MayStack(b)&&b.MayStack(a); // GetStackSlot/MaxNumAdd is intentionally not used.
        if(a.contentWindow!=null||b.contentWindow!=null||a.examineWindow!=null||b.examineWindow!=null||
            a.itemFeatures==null||b.itemFeatures==null||a.itemFeatures.Count!=0||b.itemFeatures.Count!=0||
            a.itemTypes==null||b.itemTypes==null||!a.itemTypes.SequenceEqual(b.itemTypes)||
            a.name!=b.name||a.shortDescription!=b.shortDescription||a.flavorText!=b.flavorText||
            a.unitBaseValue!=b.unitBaseValue||a.unitValue!=b.unitValue||a.lateUnitValue!=b.lateUnitValue||
            a.backupUnitValue!=b.backupUnitValue||a.spritePath!=b.spritePath||a.spriteAtlasPath!=b.spriteAtlasPath||
            !SameShape(a.shape,b.shape)||!SameShape(a.modifiedShape,b.modifiedShape))return false;
        var x=a.state?.dict;var y=b.state?.dict;
        if(x==null||y==null||x.Count!=y.Count)return false;
        foreach(var p in x)
        {
            var u=p.Value;
            if(u==null||!y.TryGetValue(p.Key,out var v)||v==null||
                u.identifier!=v.identifier||u.identifierName!=v.identifierName||u.valueEnabled!=v.valueEnabled||u.valueString!=v.valueString||
                u.valueInt!=v.valueInt||u.valueLong!=v.valueLong||u.valueBool!=v.valueBool||
                BitConverter.SingleToInt32Bits(u.valueFloat)!=BitConverter.SingleToInt32Bits(v.valueFloat)||
                BitConverter.DoubleToInt64Bits(u.valueDouble)!=BitConverter.DoubleToInt64Bits(v.valueDouble))return false;
        }
        return true;
    }

    private static bool SameShape(GridShape? a,GridShape? b)
    {
        if(a==null||b==null||a.globalWidth!=b.globalWidth||a.globalHeight!=b.globalHeight||
            a.orientation!=b.orientation||a.flipped!=b.flipped||
            a.Get(a.minX-1,a.minY)!=b.Get(b.minX-1,b.minY))return false;
        for(int y=0;y<a.globalHeight;y++)
            for(int x=0;x<a.globalWidth;x++)
                if(a.Get(x+a.minX,y+a.minY)!=b.Get(x+b.minX,y+b.minY))return false;
        return true;
    }
}
