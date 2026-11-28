using SmartInventoryArrange;
using Il2Cpp;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
public static class PostInsertRangesChecks
{
 public static int Run()
 {
  var h=new Harmony("codex.sia.post-insert-ranges");
  try
  {
   h.CreateClassProcessor(typeof(PostInsertNativeAccept)).Patch();
   var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();int checks=0,id=100000;double clock=0;
   void Check(bool v,string name){checks++;if(!v)throw new Exception(name);}
   GameItem Item(string name,int x=0,int y=0)=>new(){identifier=name,Name=name,uniqueId=++id,modifiedShape=GridShape.Rect(1,1,x,y),itemTypes=new(){"MATERIAL"}};
   void Reset()
   {
    PostInsertArrange.Clear();ArrangeUndo.Clear();SmartInsertController.Cancel();SettingsRuntime.Gui!.Close();
    SmartArrangeMod.Busy=false;Application.isFocused=true;ItemMouseDragHandler.current=null;ItemMultiSelectHandler.current=null;
    EmporiumEntry.Instance=new();WindowsHandler.current=new();clock=SmartInsertFeedback.Now;MelonLogger.Lines.Clear();
   }
   (GameGridInventory Source,GameGridInventory Target,GameItem Incoming) Scenario(string key,bool open=false)
   {
    var source=new GameGridInventory(9,6);var target=new GameGridInventory(9,6);var incoming=Item("material",3,2);source.Add(incoming);target.Add(Item("material",8,5));target.Add(Item("tool",7,4));
    var e=EmporiumEntry.Instance!;
    switch(key)
    {
     case "inventory":e.invElement=target;break;
     case "counter":e.frontInvinvElement=target;break;
     case "showcase":e.showcaseElement=target;break;
     case "trash":e.trashcanInvElement=target;target.Owner=Item("trashcan");break;
     case "ground":e.afterhourInventory=target;break;
     case "storage":target.Owner=Item("storage_bay");break;
     case "machine-bay":target.Owner=Item("machine_bay_ext");target.Owner.itemTypes=new(){"STORAGE","MACHINE"};break;
     case "backpack":target.Owner=Item("backpack_large");break;
     case "crate":target.Owner=Item("sec_box");break;
     case "toolbox":target.Owner=Item("toolbox");break;
     case "dossier":target.Owner=Item("dossier");break;
     case "fridge":target.Owner=Item("fridge");break;
     case "machine":target.Owner=Item("recharger");target.Owner.itemTypes=new(){"MACHINE"};break;
     case "other-container":target.Owner=Item("fixture_mod_container");break;
    }
    var window=new PixelWindow{Visible=open,childElement=target};target.handler.window=window;
    if(target.Owner!=null)target.Owner.contentWindow=window;
    if(open)WindowsHandler.current!.visibleWindows.Add(window);
    return(source,target,incoming);
   }
   void Drop((GameGridInventory Source,GameGridInventory Target,GameItem Incoming) s)
   {
    var g=PostInsertArrange.Begin(s.Incoming);var slot=s.Target.TryInventorySlot(s.Incoming,1,GridShape.Rect(1,1,5,3),s.Incoming.state);
    Check(slot.TryAcceptOnce(1)==1,"native drop succeeds");PostInsertArrange.Finish(g,true);
   }
   void Step(double seconds=.5){clock+=seconds;PostInsertArrange.Tick(clock);MelonCoroutines.Drain();}
   void Pump(){for(int n=0;n<18&&(PostInsertArrange.PendingCount>0||PostInsertArrange.Active);n++)Step();Check(PostInsertArrange.PendingCount==0&&!PostInsertArrange.Active,"queue drained");}
   int Requests()=>MelonLogger.Lines.Count(x=>x.StartsWith("Smart arrange request:",StringComparison.Ordinal));
   string Pose(GameGridInventory grid)=>string.Join(";",grid.childItems.Select(x=>x.uniqueId+":"+UndoInventory.Geometry(x.modifiedShape)));
   Check(PostInsertScopes.Definitions.Length==15,"exact fifteen definitions");
   Check(PostInsertScopes.Definitions.Count(x=>!x.Container)==6&&PostInsertScopes.Definitions.Count(x=>x.Container)==9,"six places/nine containers");
   Check(Array.FindIndex(PostInsertScopes.Definitions,d=>d.Key=="machine-bay")==Array.FindIndex(PostInsertScopes.Definitions,d=>d.Key=="storage")+1,"machine-bay follows storage");
   const string scopeVersion="ArrangeAfterInsertScopesVersion",storage="ArrangeAfterInsertScope_storage",bays="ArrangeAfterInsertScope_machine-bay";
   foreach(bool setting in new[]{false,true})
   {
    var v1=new ModConfig("v1");v1.Saved[scopeVersion]="1";v1.Saved[storage]=setting.ToString();
    v1.Saved["ArrangeAfterInsertScope_machine"]="False";v1.Saved["ArrangeAfterInsertWaitForClose"]="True";
    v1.Saved["StoragePageRoutingByContents"]="True";
    SettingsRuntime.Initialize(v1);
    Check(PostInsertScopes.Enabled("machine-bay")==setting&&v1.Saved[bays]==setting.ToString()&&v1.Saved[scopeVersion]=="2","missing key inherits effective v1 storage and is saved");
    Check(!PostInsertScopes.Enabled("machine")&&PostInsertScopes.WaitForClose&&SettingsRuntime.RouteByContents,"migration preserves adjacent and later config keys");
    PostInsertScopes.Set("storage",!setting);v1.Save();SettingsRuntime.Initialize(v1);
    Check(PostInsertScopes.Enabled("machine-bay")==setting&&PostInsertScopes.Enabled("storage")==!setting,"unrelated storage changes never replace persisted bay");
    PostInsertScopes.Set("machine-bay",!setting);v1.Save();SettingsRuntime.Initialize(v1);
    Check(PostInsertScopes.Enabled("machine-bay")==!setting,"explicit machine-bay value survives re-registration");
    var already=new ModConfig("v1-existing");already.Saved[scopeVersion]="1";already.Saved[storage]=setting.ToString();already.Saved[bays]=(!setting).ToString();
    SettingsRuntime.Initialize(already);
    Check(PostInsertScopes.Enabled("machine-bay")==!setting,"an existing setting beats migration seed");
    PostInsertScopes.SetLegacyContainers(false);Check(!PostInsertScopes.Enabled("machine-bay"),"legacy setter disables machine-bay");
    PostInsertScopes.SetLegacyContainers(true);Check(PostInsertScopes.Enabled("machine-bay"),"legacy setter enables machine-bay");
    PostInsertScopes.Set("machine-bay",false);PostInsertScopes.Reset();Check(PostInsertScopes.Enabled("machine-bay")==PostInsertScopes.Enabled("storage"),"reset restores shared defaults");
   }
   foreach(bool master in new[]{false,true})foreach(bool oldContainers in new[]{false,true})foreach(bool oldInventory in new[]{false,true})
   {
    var config=new ModConfig("migration");config.Saved["ArrangeAfterSuccessfulInsert"]=master.ToString();config.Saved["ArrangeAfterInsertContainers"]=oldContainers.ToString();config.Saved["ArrangeAfterInsertInventory"]=oldInventory.ToString();
    config.Saved["ExperimentalDefaultOrientation"]="True";config.Saved["ArrangeOpenContainersHotkey"]="Alt+Z";
    SettingsRuntime.Initialize(config);
    Check(SettingsRuntime.ArrangeAfterInsert==master,"migration keeps master");Check(!PostInsertScopes.WaitForClose&&!PostInsertScopes.Enabled("showcase"),"migration wait/showcase off");
    Check(config.Saved["ArrangeAfterInsertContainers"]==oldContainers.ToString()&&config.Saved["ArrangeAfterInsertInventory"]==oldInventory.ToString(),"legacy saved choices untouched");
    Check(config.Saved["ExperimentalDefaultOrientation"]=="True"&&config.Saved["ArrangeOpenContainersHotkey"]=="Alt+Z","unrelated saved choices unchanged");SettingsRuntime.SetDefaultOrientation(false);
    foreach(var def in PostInsertScopes.Definitions)
    {
     Reset();var s=Scenario(def.Key);Check(PostInsertScopes.Classify(s.Target).Definition.Key==def.Key,"each physical target classified exactly once "+def.Key);
     bool expected=master&&(def.Key=="inventory"?oldInventory:def.Key=="showcase"?false:oldContainers);
     Drop(s);Pump();Check(Requests()==(expected?1:0),$"legacy actual behavior unchanged master={master} containers={oldContainers} inventory={oldInventory} scope={def.Key}");
     Check(ReferenceEquals(s.Incoming.parentInventory,s.Target),"migration never undoes native deposit");
    }
    PostInsertScopes.Set("showcase",true);PostInsertScopes.Set("inventory",!oldInventory);PostInsertScopes.SetWait(true);
    config.Saved["ArrangeAfterInsertContainers"]=(!oldContainers).ToString();config.Saved["ArrangeAfterInsertInventory"]=(!oldInventory).ToString();SettingsRuntime.Initialize(config);
    Check(PostInsertScopes.Enabled("showcase")&&PostInsertScopes.Enabled("inventory")==!oldInventory&&PostInsertScopes.WaitForClose,"migration once: later choices survive changed legacy keys");
    PostInsertScopes.Reset();SettingsRuntime.Initialize(config);Check(!PostInsertScopes.Enabled("showcase")&&!PostInsertScopes.WaitForClose&&PostInsertScopes.Definitions.Where(d=>d.DefaultOn).All(d=>PostInsertScopes.Enabled(d.Key)),"reset does not rerun legacy migration");
   }
   SettingsRuntime.SetDefaultOrientation(false);SettingsRuntime.SetArrangeAfterInsert(true);
   // Every switch allows only its own actual target, then rejects that target when off.
   foreach(var selected in PostInsertScopes.Definitions)
   {
    foreach(var d in PostInsertScopes.Definitions)PostInsertScopes.Set(d.Key,d.Key==selected.Key);
    foreach(var target in PostInsertScopes.Definitions)
    {
     Reset();var s=Scenario(target.Key);Drop(s);Pump();Check(Requests()==(selected.Key==target.Key?1:0),"individual scope isolation "+selected.Key+" / "+target.Key);
    }
    PostInsertScopes.Set(selected.Key,false);Reset();var disabled=Scenario(selected.Key);Drop(disabled);Pump();Check(Requests()==0,"individual scope off "+selected.Key);
   }
   var merges=new Dictionary<string,string>{["fanny_pack"]="backpack",["satchel"]="backpack",["kids_backpack_large"]="backpack",["wine_rack"]="machine",["animal_cage"]="machine",["ras"]="machine",["livestock_feed_dispenser"]="machine",["vacuum_robot"]="machine",["water_tablet_container"]="other-container",["water_test_container"]="other-container",["nutrient_tablet_container"]="other-container",["nutrifruit_seed_packet"]="other-container",["beerCase"]="other-container",["tutorial_book"]="other-container",["wine_bottle"]="other-container",["hidden_mod_host"]="other-container"};
   foreach(var pair in merges){Reset();var s=Scenario("other-container");s.Target.Owner=Item(pair.Key);Check(PostInsertScopes.Classify(s.Target).Definition.Key==pair.Value,"preserved leaf grouping "+pair.Key);}
   foreach(string owner in new[]{"machine_bay","machine_bay_ext","makeshift_storage_bay","storage_bay","storage_bay_large","storage_bay_gun","storage_bay_chem","hypertech_bay","smuggler_bay","smuggler_bay_mod","smuggler_bay_mini","recharger"})
   {
    string expected=owner.StartsWith("machine_bay")?"machine-bay":owner=="recharger"?"machine":"storage";
    PostInsertScopes.Reset();PostInsertScopes.Set("machine-bay",false);
    Reset();var split=Scenario("storage");split.Target.Owner=Item(owner);split.Target.Owner.itemTypes=new(){"STORAGE","MACHINE"};
    var match=PostInsertScopes.Classify(split.Target);
    Check(match.Definition.Key==expected&&(expected=="machine-bay"?match.Leaf=="native-machine-bay":expected=="machine"||match.Leaf=="native-storage"),"specific leaf wins before generic tags: "+owner);
    Drop(split);Pump();
    Check(Requests()==(expected=="machine-bay"?0:1)&&ReferenceEquals(split.Incoming.parentInventory,split.Target),"disabled bay affects only bay: "+owner);
   }
   Reset();var hidden=Scenario("other-place");EmporiumEntry.Instance!.hiddenElement=hidden.Target;Check(PostInsertScopes.Classify(hidden.Target).Definition.Key=="other-place","hidden place uses fallback");
   // Deferral is only for container scopes, never places.
   PostInsertScopes.Reset();PostInsertScopes.SetWait(true);SettingsRuntime.SetArrangeAfterInsert(true);
   foreach(string key in new[]{"storage","machine-bay","backpack","fridge","machine","other-container"})
   {
    Reset();var s=Scenario(key,true);Drop(s);DropAgain(s); // two deposits collapse to one pending target
    string accepted=Pose(s.Target);Step(120);Step(120);Check(Requests()==0&&PostInsertArrange.PendingCount==1&&Pose(s.Target)==accepted,"open container waits beyond ordinary fifteen-second expiration "+key);
    s.Target.Owner!.contentWindow!.Visible=false;Step();Pump();Check(Requests()==1,"closed container sorts once "+key);
    Check(ReferenceEquals(s.Incoming.parentInventory,s.Target),"deferral never moves the received item back");
    Check(ArrangeUndo.Start(s.Target),"deferred sort supports existing undo");MelonCoroutines.Drain();Check(Pose(s.Target)==accepted,"deferred undo restores post-deposit layout");
    Reset();var closed=Scenario(key,false);Drop(closed);Pump();Check(Requests()==1,"already closed container arranges normally "+key);
   }
   void DropAgain((GameGridInventory Source,GameGridInventory Target,GameItem Incoming) s)
   {var other=Item("tool",2,1);s.Source.Add(other);var g=PostInsertArrange.Begin(other);Check(s.Target.TryInventorySlot(other,1,GridShape.Rect(1,1,4,3),other.state).TryAcceptOnce(1)==1,"second native deposit");PostInsertArrange.Finish(g,true);}
   foreach(string key in new[]{"inventory","counter","trash","ground","other-place"}){Reset();var s=Scenario(key,true);Drop(s);Pump();Check(Requests()==1,"place is not deferred "+key);}
   PostInsertScopes.Set("showcase",true);Reset();var showcase=Scenario("showcase",true);Drop(showcase);Pump();Check(Requests()==1&&showcase.Target.Validations>0,"showcase option really runs native arrangement");Check(!BatchInventoryPolicy.Allows(showcase.Target),"all-open hotkey still skips showcase");
   PostInsertScopes.SetWait(false);Reset();var immediate=Scenario("fridge",true);Drop(immediate);Pump();Check(Requests()==1,"wait off: open container unchanged behavior");
   PostInsertScopes.SetWait(true);Reset();var release=Scenario("backpack",true);Drop(release);Step(60);PostInsertScopes.SetWait(false);Pump();Check(Requests()==1,"turning wait off releases queued deposit");
   PostInsertScopes.SetWait(true);Reset();var cancel=Scenario("backpack",true);Drop(cancel);Step(60);PostInsertScopes.Set("backpack",false);Step();Check(PostInsertArrange.PendingCount==0&&Requests()==0,"disabling scope cancels deferred deposit without sorting");PostInsertScopes.Set("backpack",true);
   Reset();var module=Scenario("machine");module.Target.Owner!.ModuleGrid=module.Target;Drop(module);Pump();Check(Requests()==0,"module grid always excluded");
   Reset();var pages=Scenario("storage",true);var secondPage=new GameGridInventory(9,6){Owner=pages.Target.Owner};secondPage.Add(Item("tool",8,5));var secondIncoming=Item("material",1,2);pages.Source.Add(secondIncoming);string firstPageBefore=Pose(pages.Target);var g2=PostInsertArrange.Begin(secondIncoming);Check(secondPage.TryInventorySlot(secondIncoming,1,GridShape.Rect(1,1,5,3),secondIncoming.state).TryAcceptOnce(1)==1,"hidden page receives item");PostInsertArrange.Finish(g2,true);string secondAccepted=Pose(secondPage);Step(60);Check(Requests()==0,"open owner defers hidden page");pages.Target.Owner!.contentWindow!.Visible=false;Step();Pump();Check(Requests()==1&&Pose(pages.Target)==firstPageBefore&&Pose(secondPage)!=secondAccepted,"only receiving page arranged after whole container closes");
   Reset();var reopen=Scenario("fridge",false);Drop(reopen);string reopenAccepted=Pose(reopen.Target);bool reopened=false;
   reopen.Target.childItems[0].MayRemoveCallback=()=>{if(!reopened){reopened=true;reopen.Target.Owner!.contentWindow!.Visible=true;}};
   Step();Step();Check(reopened&&reopen.Target.Validations==0&&Pose(reopen.Target)==reopenAccepted&&PostInsertArrange.PendingCount==1,"opening during capture cancels stale plan and keeps deferred deposit");
   reopen.Target.Owner!.contentWindow!.Visible=false;Pump();Check(reopen.Target.Validations==1,"fresh capture after reopened container closes");
   Reset();var changedOwner=Scenario("fridge",true);Drop(changedOwner);changedOwner.Target.Owner=Item("replacement");Step();Check(PostInsertArrange.PendingCount==0&&Requests()==0,"owner rebind cancels deferred job");
   Reset();var masterOff=Scenario("backpack",true);Drop(masterOff);SettingsRuntime.SetArrangeAfterInsert(false);Step();Check(PostInsertArrange.PendingCount==0&&Requests()==0&&ReferenceEquals(masterOff.Incoming.parentInventory,masterOff.Target),"master off cancels deferred work but preserves deposit");SettingsRuntime.SetArrangeAfterInsert(true);
   Reset();var lifecycle=Scenario("fridge",true);Drop(lifecycle);SettingsRuntime.SceneChanged();Step();Check(PostInsertArrange.PendingCount==0&&Requests()==0,"scene change clears deferred jobs");
   var output=Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!;System.IO.File.WriteAllText(output,"{\"checks\":"+checks+",\"migrationCombinations\":8,\"scopeCount\":15}");
   mod.OnDisable();Console.WriteLine($"POST_INSERT_RANGES PASS checks={checks}/{checks} migration=8 scopes=15 realScopeIsolation=True defer=True showcase=True batchSkipUnchanged=True nativeMonoApiDoubles=True UnityGameLaunched=False exit=0");return 0;
  }
  catch(Exception ex){Console.WriteLine(ex);return 1;}
  finally{h.UnpatchAll(h.Id);}
 }
}
