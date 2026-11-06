using Il2Cpp;using MelonLoader;using SmartInventoryArrange;using UnityEngine;using System.Reflection;
NativeIdentity.Initialize();MonoLog.Logger=new ModLog();SmartArrangeMod.KeepContainers=new ConfigEntry<bool>(true);SmartArrangeMod.Lifecycle.Enable();int checks=0;
void Check(bool v,string s){checks++;if(!v)throw new Exception(s);}
foreach(var language in new[]{SystemLanguage.English,SystemLanguage.Chinese,SystemLanguage.ChineseSimplified,SystemLanguage.ChineseTraditional})
{
 Application.systemLanguage=language;var owner=new ItemContextHandler();var old=owner.sortWindow.childElement;int height=owner.sortWindow.heightPixels;
 var buttons=new[]{owner.buttonSortBigStart,owner.buttonSortSmallStart,owner.buttonSortBigEnd,owner.buttonSortSmallEnd,owner.buttonSortUndo};
 NativeSmartMenu.Open(owner);var grid=(GridPixelElement)owner.sortWindow.childElement!;Check(grid.gridHeight==7&&grid.Children.Count==7,"five native + two new rows");
 for(int i=0;i<5;i++)Check(ReferenceEquals(grid.GetElement(0,i),buttons[i]),"native/undo reference retained");
 Check(ReferenceEquals(grid.GetElement(0,5),NativeSmartMenu.Button)&&ReferenceEquals(grid.GetElement(0,6),NativeSmartMenu.PreserveButton),"new rows appended");
 Check(NativeSmartMenu.Button!.Text==(language==SystemLanguage.English?"Smart Arrange":"智能排列"),"smart UTF8 text");Check(NativeSmartMenu.PreserveButton!.Text==(language==SystemLanguage.English?"Keep Containers & Machines":"保留容器和机器排列"),"preserve UTF8 text");
 NativeSmartMenu.Open(owner);Check(ReferenceEquals(owner.sortWindow.childElement,grid)&&grid.Children.Count==7,"menu idempotent");
 var trigger=typeof(ContextTriggerPatch).GetMethod("Prefix",BindingFlags.NonPublic|BindingFlags.Static)!;
 foreach(var b in buttons)Check((bool)trigger.Invoke(null,new object[]{owner,b})!,"native clicks pass through");
 NativeSmartMenu.Restore();Check(ReferenceEquals(owner.sortWindow.childElement,old)&&owner.sortWindow.heightPixels==height,"disable restores menu");Check(((GridPixelElement)old!).Children.Count==5,"undo restored");
}
foreach(int row in new[]{0,3,5,6})
{
 var owner=new ItemContextHandler();var old=owner.sortWindow.childElement;GridPixelElement.FailRow=row;bool rejected=false;try{NativeSmartMenu.Open(owner);}catch(InvalidOperationException){rejected=true;}
 Check(rejected,"injected UI failure detected");Check(ReferenceEquals(owner.sortWindow.childElement,old)&&((GridPixelElement)old!).Children.Count==5,"partial UI failure restores every native row");
}
GameGridInventory Inventory(){var inv=new GameGridInventory();inv.Add(new GameItem{identifier="x",Name="x",modifiedShape=GridShape.Rect(1,2,8,5)});return inv;}
var f=Inventory();SmartArrangeMod.Run(f);MelonCoroutines.Jobs.Single().MoveNext();SmartArrangeMod.Lifecycle.Disable();SmartArrangeMod.Invalidate();MelonCoroutines.Drain();Check(f.Validations==0&&!SmartArrangeMod.Busy,"disabled pending candidate never commits");
SmartArrangeMod.Lifecycle.Enable();SmartArrangeMod.Run(f);MelonCoroutines.Drain();Check(f.Validations==1&&!SmartArrangeMod.Busy,"reenabled new request works");
var pinned=Inventory();pinned.childItems[0].Pinned=true;var tx=InventoryTransaction.Capture(pinned);Check(tx.MovableCount==0&&tx.FixedCount==1,"new native pin eligibility retained");pinned.childItems[0].Pinned=false;bool caught=false;try{tx.AssertSnapshotCurrent();}catch(InvalidOperationException){caught=true;}Check(caught,"pin change invalidates snapshot");
var dup=Inventory();dup.childItems[0].uniqueId=0;dup.Add(new GameItem{identifier="x",Name="x",uniqueId=0,modifiedShape=GridShape.Rect(1,2,7,5)});var dtx=InventoryTransaction.Capture(dup);Check(dtx.MovableCount==2&&dtx.Problem.Items.Select(x=>x.StableId).Distinct().Count()==2,"zero/duplicate unique IDs remain distinct");
Console.WriteLine($"MONO_MENU_LIFECYCLE checks={checks}/{checks} nativeRows=5 smartRows=2 undoPreserved=True partialMenuRestore=True staleCommitRejected=True uniqueIds=True syntheticOnly=True exit=0");
