using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using System.Globalization;
using System.Text.Json;
using UnityEngine;
using UnityEngine.EventSystems;
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
var gui=SettingsRuntime.Gui!;
if(args.Length==1)ModHelper.DataRoot=Path.GetFullPath(args[0]);
WindowsHandler.current=new();EventSystem.current=new();
var gunGrid=new GameGridInventory(8,6);var fixedGrid=new GameGridInventory(7,6);var blockedGrid=new GameGridInventory(6,5){CanSort=false};
var gun=new GameItem{identifier="test_gun",Name="Fixture gun",uniqueId=400,itemTypes=new(){"FIREARM"},modifiedShape=new(){BaseWidth=4,BaseHeight=3,DefaultCells=new[]{(1,0),(2,0),(3,0),(1,1)},orientation=1,flipped=true,minX=3,minY=1}};
var pinned=new GameItem{identifier="test_pinned",Name="Fixture pin",uniqueId=401,Pinned=true,modifiedShape=GridShape.Rect(2,1,2,2)};
gunGrid.Add(gun);fixedGrid.Add(pinned);fixedGrid.Add(new GameItem{identifier="fixture-movable",modifiedShape=GridShape.Rect(1,1,4,3)});
blockedGrid.inventoryShape.Disabled.Add((0,4));blockedGrid.inventoryShape.Disabled.Add((5,1));
void Window(GameGridInventory grid,string title){var w=new PixelWindow{Visible=true,childElement=grid,titleString=title};w.handler.window=w;grid.handler.parent=w.handler;grid.handler.gameObject.parent=w.handler.gameObject;WindowsHandler.current!.visibleWindows.Add(w);}
Window(gunGrid,"Fixture gun grid");Window(fixedGrid,"Fixture pinned grid");Window(blockedGrid,"Fixture blocked grid");
const string prefix=MonoDiagnostics.ModId+"/SavedInventories/";
KeyValuePair<string,string>[] Files()=>ModHelper.Data.Where(k=>k.Key.StartsWith(prefix,StringComparison.Ordinal)).ToArray();
JsonElement Sample(string title)=>Files().Select(x=>JsonDocument.Parse(x.Value).RootElement.Clone()).Last(x=>x.GetProperty("containerName").GetString()==title);
void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
void PressDefault(){Input.Frame(KeyCode.LeftControl,KeyCode.LeftShift,KeyCode.F8);gui.Update();Input.Frame();}
Check(gui.Model.SaveInventory==SettingsHotkey.DefaultSaveInventory,"default binding");
Input.Frame((KeyCode)120);gui.Update();Check(Files().Length==0,"X conflicts and is not the default");
EventSystem.current.Hits.Add(new(){gameObject=gunGrid.handler.gameObject});
PressDefault();
Check(Files().Length==1&&Files()[0].Key.Contains("Fixture_gun_grid"),"hover only + filename title");
var i=Sample("Fixture gun grid").GetProperty("items")[0];
Check(Sample("Fixture gun grid").GetProperty("version").GetString()=="3.17.64-test.2","export uses test version with unchanged schema");
Check(i.GetProperty("defaultCells").GetRawText()=="[[0,0],[1,0],[2,0],[0,1]]","true unflipped gun mask with padding removed");
Check(i.GetProperty("defaultOffsetX").GetInt32()==1&&i.GetProperty("width").GetInt32()==3&&i.GetProperty("height").GetInt32()==2,"default width and height");
Check(i.GetProperty("flipped").GetBoolean()&&i.GetProperty("orientation").GetInt32()==1&&i.GetProperty("stableId").GetString()!.StartsWith("test_gun"),"current pose and stable identity");
Check(SmartInsertStatusGui.SelectText(SmartInsertFeedback.Now).Contains("Fixture gun grid")&&SavedInventoryHotkey.Text(SmartInsertFeedback.Now+2.1)=="","two-second feedback independent of arrange notifications");
EventSystem.current.Hits.Clear();PressDefault();
Check(Files().Length==4&&Files().Select(f=>f.Key).Distinct().Count()==4,"fallback all visible, no replacement on repeat");
var fixedItem=Sample("Fixture pinned grid").GetProperty("fixedPlacements")[0];
Check(fixedItem.GetProperty("fixed").GetBoolean()&&fixedItem.GetProperty("itemId").GetString()=="test_pinned"&&fixedItem.GetProperty("x").GetInt32()==2,"fixed resident stays in fixedPlacements");
Check(Sample("Fixture blocked grid").GetProperty("disabled").GetRawText()=="[[5,1],[0,4]]","disabled cells exact even for non-sortable grid");
Check(gun.modifiedShape.minX==3&&gun.modifiedShape.orientation==1&&gun.modifiedShape.flipped&&pinned.modifiedShape.minX==2&&gunGrid.Validations==0&&fixedGrid.Validations==0,"no mutation or validation transaction");
ModHelper.BeforeWrite=(path,_)=>{if(path.StartsWith("SavedInventories/"))throw new IOException("fixture write failure");};
PressDefault();Check(Files().Length==4&&SavedInventoryHotkey.Text(SmartInsertFeedback.Now).Contains("fixture write failure"),"write failure reaches toast");
ModHelper.BeforeWrite=null;
SettingsRuntime.SetDefaultOrientation(true); // This synthetic profile starts with the old toggle off.
SmartArrangeMod.Run(fixedGrid);MelonCoroutines.Drain();Check(Files().Length==4,"manual sorting does not trigger export");
Check(!gui.Model.TrySet(SettingsBinding.Arrange,SettingsHotkey.DefaultSaveInventory,out _),"reject same-mod key collision");
gui.Activate(SettingsAction.SaveInventoryClear);Check(!gui.Model.SaveInventory.Bound&&SettingsRuntime.Config!.Saved["SaveCurrentInventoryHotkey"]=="None","clear persists");
if(ModHelper.DataRoot is { } disk)foreach(var pair in Files())Check(File.ReadAllText(Path.Combine(disk,pair.Key))==pair.Value,"JSON persisted to disk");
Console.WriteLine("SAVED_INVENTORY PASS 3 fixtures gunMask=True fixed=True disabledCells=True hoverFirst=True fallbackAll=True noMutation=True noAutoExport=True toast=True failure=True keyConflict=True");

Check(PlayerTestBuild.UseBlockSegment(true,false,0)&&!PlayerTestBuild.UseBlockSegment(true,false,1)
    &&!PlayerTestBuild.UseBlockSegment(false,false,0)&&!PlayerTestBuild.UseBlockSegment(true,true,0)
    &&PlayerTestBuild.UseBlockSegment(true,false,1,hasGun:true)&&!PlayerTestBuild.UseBlockSegment(true,false,0,hasGun:true,native:true),"fixture verifies dispatch boundaries");
Check(StartupPrewarm.Start().GetAwaiter().GetResult().Error=="","startup prewarm completed without an engine error");
GameGridInventory SortableFixture(int width,int height,string itemId)
{
    var g=new GameGridInventory(width,height);
    for(int x=0;x<4;x++)g.Add(new GameItem{identifier=itemId,Name="not in timing",uniqueId=500+x,modifiedShape=GridShape.Rect(1,1,x+2,1)});
    Window(g,"not in timing");return g;
}
var small=SortableFixture(20,15,"small-private-fixture-id");
for(int repeat=0;repeat<3;repeat++){SmartArrangeMod.Run(small);MelonCoroutines.Drain();}
var large=SortableFixture(20,16,"large-private-fixture-id");
SmartArrangeMod.Run(large);MelonCoroutines.Drain();
const string timingPrefix=MonoDiagnostics.ModId+"/Timing/clicks-";
var csv=ModHelper.Data.Where(k=>k.Key.StartsWith(timingPrefix,StringComparison.Ordinal)).ToArray();
Check(csv.Length==1,"clicks share a per-process ModData CSV shard");
var rows=csv[0].Value.TrimEnd().Split('\n');
Check(rows.Length==6&&rows[0]==ClickTimingCsv.Header,"one header and one row per completed click");
var data=rows.Skip(1).Select(x=>x.Split(',')).ToArray();
var columns=rows[0].Split(',');
string Col(string[] row,string name)=>row[Array.IndexOf(columns,name)];
Check(data.All(x=>x.Length==columns.Length&&x.All(y=>double.TryParse(y,NumberStyles.Float,CultureInfo.InvariantCulture,out _))),"all data columns numeric");
Check(data[0][2]=="1"&&data[0][3]=="7"&&data[0][4]=="6"&&data[0][6]=="5"&&data[0][8]=="-1","fixed inventory uses original manual route even with default orientation enabled");
Check(data.Skip(1).Take(3).All(x=>x[5]=="300"&&x[6]=="1"&&x[9]=="1")&&data[1][8]=="0"&&data[2][8]=="1"&&data[3][8]=="1","300 uses .63 only, then hits twice");
Check(data[4][5]=="320"&&(data[4][6] is "2" or "3" or "4")&&data[4][8]=="0","320 enters the R2 path or its fallback");
Check(data.All(a=>new[]{"phase_capture_ms","phase_solve_ms","phase_export_ms","phase_commit_ms"}.All(f=>double.Parse(Col(a,f),CultureInfo.InvariantCulture)>=0)),"four phases recorded without opt-in");
Check(double.Parse(Col(data[1],"phase_capture_ms"),CultureInfo.InvariantCulture)>0&&double.Parse(Col(data[1],"phase_commit_ms"),CultureInfo.InvariantCulture)>0,"capture and commit actually timed");
Check(Col(data[0],"has_fixed")=="1"&&Col(data[1],"item_count")=="4"&&Col(data[1],"group_count")=="1","fixture counts are from movable items and reported obstacles");
Check(!csv[0].Value.Contains("fixture")&&!csv[0].Value.Contains("SavedInventories"),"no payload in timing");
Check(!MelonLogger.Lines.Any(line=>line.Contains("SIA_LAYERED_CLICK")||line.Contains("SIA_LAYERED_PREWARM")||line.Contains("Smart arrange timings:")||line.Contains("elapsed=")||line.Contains("activeMs=")),"no click timing in the game log sink");
if(ModHelper.DataRoot is { } modData)Check(File.ReadAllText(Path.Combine(modData,csv[0].Key))==csv[0].Value,"numeric ModData file persisted");

GameGridInventory gunLarge=SortableFixture(20,16,"ordinary-on-gun-board");
gunLarge.inventoryShape.Disabled.Add((19,15));
gunLarge.Add(new GameItem{identifier="movable-gun",uniqueId=999,itemTypes=new(){"FIREARM"},modifiedShape=new(){BaseWidth=4,BaseHeight=3,DefaultCells=new[]{(0,0),(1,0),(2,0),(0,1)},minX=2,minY=4}});
gunLarge.Add(new GameItem{identifier="fixed-resident",uniqueId=998,Pinned=true,modifiedShape=GridShape.Rect(1,1,13,4)});
string[] LastRow()=>ModHelper.Data.Single(k=>k.Key.StartsWith(timingPrefix,StringComparison.Ordinal)).Value.TrimEnd().Split('\n').Last().Split(',');
SmartArrangeMod.Run(gunLarge);MelonCoroutines.Drain();
var gunRow=LastRow();
Check(Col(gunRow,"usable")=="319"&&Col(gunRow,"has_gun")=="1"&&Col(gunRow,"has_fixed")=="1"&&Col(gunRow,"has_disabled")=="1"&&Col(gunRow,"item_count")=="5"&&Col(gunRow,"group_count")=="2","large fixed/disabled gun board metadata");
Check(Col(gunRow,"generation_ms")=="0.000"&&Col(gunRow,"path")=="1"&&Col(gunRow,"engine")=="0","large gun bypass uses canonical 3.17.63 without generation");

void FlipEngine()
{
    Input.Frame();gui.Update(); // Let the preceding key-binding action release its latch.
    Input.Frame(KeyCode.LeftControl,KeyCode.LeftAlt,KeyCode.LeftShift,KeyCode.F10);gui.Update();
    Input.Frame();gui.Update();
}
Check(!SettingsRuntime.CompareNative63,"default comparison selection is test");
FlipEngine();Check(SettingsRuntime.CompareNative63&&SettingsRuntime.Config!.Saved["CompareNative63"]=="True","hidden chord selects and persists native engine");
SmartArrangeMod.Run(small);MelonCoroutines.Drain();
var nativeRow=LastRow();
Check(Col(nativeRow,"engine")=="1"&&Col(nativeRow,"engine_setting")=="1"&&Col(nativeRow,"cache")=="-1"&&Col(nativeRow,"path")=="5","native comparison has no test result cache");
FlipEngine();Check(!SettingsRuntime.CompareNative63,"switch back to test engine");

var fallbackGrid=SortableFixture(20,16,"pre-fallback-fixture");
InventoryTransaction? tx=null;
foreach(var _ in InventoryTransaction.CaptureSteps(fallbackGrid,false,v=>tx=v,null)){}
var fixtureTx=tx??throw new Exception("fallback fixture capture");
fixtureTx.PrepareManaged();
using(var c=new BlockSegmentArrangeController())
{
    var pick=c.Arrange(fixtureTx.Problem,fixtureTx.OriginalPlacements,"snapshot-contract",true,BudgetPlan.Zero,cache:false,routeGunsToCanonical63:true);
    Check(pick.Path=="fallback-31763"&&pick.Applicable,"synthetic zero-budget eligible fallback");
    var click=new PlayerClickTiming(true,false,false){Pick=pick};
    click.ReadDimensions(fixtureTx.Problem);
    var timer=ArrangeTiming.Begin();
    int earlier=ModHelper.Data.Count(k=>k.Key.StartsWith(prefix+"fallback/",StringComparison.Ordinal));
    click.SnapshotFallback(fixtureTx,timer);
    click.Finish(ArrangeOutcome.Applied,timer);
    var fallbackRow=LastRow();
    string run=csv[0].Key.Split('/').Last().Split('-')[1];
    string exact=prefix+$"fallback/{run}-seq-{long.Parse(fallbackRow[0],CultureInfo.InvariantCulture):D6}.json";
    Check(ModHelper.Data.ContainsKey(exact)&&Col(fallbackRow,"fallback_snapshot")=="1","export file identifies the exact timing row");
    fixtureTx.Apply(pick.Placements);
    var exported=JsonDocument.Parse(ModHelper.Data[exact]).RootElement;
    Check(exported.GetProperty("schemaVersion").GetInt32()==1&&!exported.GetProperty("provenance").GetProperty("manualSnapshot").GetBoolean(),"fallback uses inventory schema, not a log");
    Check(exported.GetProperty("items").EnumerateArray().Select(x=>x.GetProperty("y").GetInt32()).All(y=>y==1),"export saved pre-sort poses");
    var cached=new PlayerClickTiming(true,false,false){Pick=pick with{ResultCacheHit=true}};
    cached.ReadDimensions(fixtureTx.Problem);cached.SnapshotFallback(fixtureTx,ArrangeTiming.Begin());
    Check(ModHelper.Data.Count(k=>k.Key.StartsWith(prefix+"fallback/",StringComparison.Ordinal))==earlier+1,"fallback cache hit does not duplicate inventory export");
}

var rolling=new ClickTimingCsv();var files=new Dictionary<string,string>();
var prev=CultureInfo.CurrentCulture;CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
for(int j=1;j<=33;j++)rolling.Append(new(j,0,1,20,16,320,ClickPath.Fallback63,0,0,1,1,1.25,2,8,8,12,13,-1,-1,-1,-1),(p,t)=>files[p]=t);
CultureInfo.CurrentCulture=prev;
Check(files.Count==2&&files.Values.Select(x=>x.TrimEnd().Split('\n').Length).OrderBy(x=>x).SequenceEqual(new[]{2,33})
    &&files.Values.All(x=>x.Contains("1.250,2.000,8.000,8.000,12.000,13.000")),"bounded shards, invariant decimals, explicit fallback phase");
Console.WriteLine("PLAYER_TEST2 PASS boundary300=True largeGunCanonical=True hasGunFixedDisabled=True noGunUnchangedRoute=True alwaysPhases=True nativeToggle=True cacheMissHitHit=True numericOnly=True noGameTimingLog=True fallbackBeforeApply=True fallbackSeq=True cacheNoDuplicateExport=True shard32=True noUnityPlayer=True");
mod.OnDisable();
