namespace Il2Cpp;
// Deliberately narrow fake API. The SAME production reader source is compiled
// against this API and the real game separately. No game-native test is claimed.
public sealed class TagState {public string identifier="",identifierName="";public float valueFloat;public long valueLong;public bool valueBool;public bool valueEnabled=true;public int valueInt;public double valueDouble;public string internalValueString=""; public string valueString=>internalValueString;}
public sealed class TagSystem {public Dictionary<string,TagState> dict=new(StringComparer.Ordinal);public TagState GetTag(string key)=>throw new Exception("MUTATION GetTag");}
public partial class GameItem { public bool Pinned;
 public string identifier="";public string Name="";public string name=>Name;public string shortDescription="", flavorText="", spritePath="", spriteAtlasPath="";public long unitBaseValue,unitValue,lateUnitValue,backupUnitValue;public GridShape shape=>modifiedShape;public TagSystem state=new();public List<ItemFeature> itemFeatures=new();public List<string> itemTypes=new();
 public string? CustomDisplayName;
 public static int DisplayNameReads;
 public string GetDisplayName(bool preferCustomName){if(Environment.CurrentManagedThreadId!=NativeThread)throw new Exception("Native display/state read from worker");DisplayNameReads++;return preferCustomName&&CustomDisplayName!=null?CustomDisplayName:Name;}
 public TagState GetTagReadonly(string key)=>throw new Exception("FORBIDDEN initializer-through-readonly");
}
public sealed class ItemCondition {public string identifier="";public string category="";public int customValue;public int compareValue;public string display="";}
public sealed class ItemFeature {
 public string category="",identifier="";public bool isDisabled;public int featureType;public bool useCondition=true,isExposable;public ItemCondition? realCondition,fakeCondition;
 public int valueStage,parentItemUniqueId;
 public string publicDisplay="",actualDisplay="";
 public bool FeatureMatch;
 public int PreExposePrice{get;set;}
 public bool Discovered,Exposed,InitiallyShown,PublicHidden;
 public bool IsInitiallyShown()=>InitiallyShown;public bool GetPublicHidden()=>PublicHidden;
 public bool IsFeatureDiscovered()=>Discovered;public bool IsExposed()=>Exposed;
 public void SetExposed(bool b)=>throw new Exception("MUTATION appraisal");
}
public sealed class Liquid {public static List<Liquid> Liquids=new();public string currentPart="";}
public static class WaterFeatureHelper {
 // Native method's read-only loop and factory grade boundaries reproduced for
 // headless testing. Production calls actual original GetPurityArrayIndex(int).
 public static int GetPurityArrayIndex(int n){int[] thresholds={9990,9900,9800,9600,9000,3500};for(int k=0;k<thresholds.Length;k++)if(n>=thresholds[k])return k;return 5;}
}

// Native ancestry and factory doubles used by the linked transfer contracts.
public partial class GameItem
{
 public bool IsTag(string key)=>modifiedState.dict.TryGetValue(key,out var tag)&&tag.valueEnabled;
 public bool IsRootedInBackInv()=>FindParentWithIdentifier(parentInventory,"backInv")!=null;
 public static GameInventory? FindParentWithIdentifier(GraphNodeStorage? node,string identifier)
 {
  while(node is GameInventory grid)
  {
   if(grid.identifier==identifier)return grid;
   node=grid.Owner?.parentInventory;
  }
  return null;
 }
}
public static class ItemFeatureList
{
 public static ItemFeature RetailMarkUp()=>Sale("retailMarkUp");
 public static ItemFeature NeuroActivePerfumeSelling()=>Sale("neuroActivePerfumeSelling");
 public static ItemFeature PheromonePerfumeSelling()=>Sale("pheromonePerfumeSelling");
 public static ItemFeature AddictionSellPenalty()=>Sale("addictionSellPenalty");
 public static ItemFeature AwfulNegotiatorSellPenalty()=>Sale("awfulNegotiatorSellPenalty");
 public static ItemFeature Pourboire()=>Sale("tips");
 private static ItemFeature Sale(string id)=>new()
 {identifier=id,category=id,featureType=5,valueStage=1,FeatureMatch=true,PreExposePrice=12,useCondition=false};
 public static ItemFeature ContrabandLowMarkUp()=>Markup("Low",11);
 public static ItemFeature ContrabandMidMarkUp()=>Markup("Mid",22);
 public static ItemFeature ContrabandHighMarkUp()=>Markup("High",33);
 public static ItemFeature ContrabandCriticalMarkUp()=>Markup("Critical",44);
 private static ItemFeature Markup(string level,int price)=>new()
 { identifier="contraband"+level+"MarkUp",category="contrabandMarkUp",featureType=2,isExposable=true, useCondition=false,
   valueStage=1,publicDisplay=level,actualDisplay=level,FeatureMatch=true,PreExposePrice=price };
}

// Already-loaded scene state. The real getters would allocate a store or sort events.
public sealed class PlayerStore
{
 private static readonly PlayerStore instance=new();
 public static PlayerStore Fixture=>instance;
 public StoreClientInstance? currentClientInstance;
 public bool isClientArrived;
}
public sealed class StoreClientInstance
{
 public readonly StoreClient Blueprint=new();
 public StoreClient GetClientBlueprint()=>Blueprint;
}
public sealed class StoreClient
{
 public int clientIntent=1;
 public List<string> clientItemFeatureBuying=new();
 public Action<GameItem>? onItemAddedToWeighted,onItemRemovedToWeighted,onItemAddedToCounters,onItemRemovedToCounters;
}
public sealed class StoreStation
{
 private static readonly StoreStation instance=new();
 public static StoreStation Fixture=>instance;
 public readonly StoreEventManager storeEventManager=new();
}
public sealed class StoreEventManager
{
 private readonly List<StoreEvent> activeEvents=new();
 public List<StoreEvent> FixtureEvents=>activeEvents;
}
public sealed class StoreEvent
{
 public bool IsItemAffectedByThisEvent(GameItem item)=>true;
}
