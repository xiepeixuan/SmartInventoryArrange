using System.Collections;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class InputRecoveryChecks
{
    private static int _checks,_id=31500;
    private static bool _skipNativeEnd;
    private static readonly Dictionary<string,(int Prefixes,int Ran,int Postfixes)> Calls=new();
    private static SlotMarker? _slot;
    private static int _slotRuns;
    private static void Check(bool condition,string label)
    {
        _checks++;
        if(!condition)throw new InvalidOperationException(label+" | "+string.Join(" | ",MelonLogger.Lines.TakeLast(8)));
        Console.WriteLine("PASS "+label);
    }
    private static T? Call<T>(Type t,string name,object? instance,params object?[] args)=>(T?)AccessTools.Method(t,name).Invoke(instance,args);
    private static void Tick(SmartSettingsDriver driver)=>Call<object>(typeof(SmartSettingsDriver),"Update",driver);
    private static void Focus(SmartSettingsDriver driver,bool value)
    {
        Application.isFocused=value;
        Call<object>(typeof(SmartSettingsDriver),"OnApplicationFocus",driver,value);
    }
    private static void Frame(KeyCode[] held,params KeyCode[] down)
    {
        Input.Frame(down);Input.Held=new(held.Concat(down));
    }
    private static void At(Rect r)=>Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);
    private static void CoPrefix(MethodBase __originalMethod,ref bool __state)
    {
        __state=true;var old=Calls.GetValueOrDefault(__originalMethod.Name);
        Calls[__originalMethod.Name]=(old.Prefixes+1,old.Ran,old.Postfixes);
    }
    private static void CoPostfix(MethodBase __originalMethod,bool __runOriginal,bool __state)
    {
        var old=Calls.GetValueOrDefault(__originalMethod.Name);
        Calls[__originalMethod.Name]=(old.Prefixes,old.Ran+(__runOriginal?1:0),old.Postfixes+1);
        if(__runOriginal&&!__state)throw new Exception("Expected the independent prefix too.");
    }
    private static void SlotResult(SlotMarker? __result,bool __runOriginal)
    {_slot=__result;if(__runOriginal)_slotRuns++;}
    private static bool SkipOwnEnd()=>!_skipNativeEnd;
    private static int Native(string name)=>Calls.GetValueOrDefault(name).Ran;
    private static void Arm(Type t,string field,object value)=>AccessTools.Field(t,field).SetValue(null,value);
    private static GameItemElement Item(string id,int x=0,int y=0)=>new()
    {identifier=id,Name=id,uniqueId=++_id,unitCount=1,modifiedShape=GridShape.Rect(1,1,x,y),itemTypes=new(){"MATERIAL"}};
    private static void Windows(params GameGridInventory[] grids)
    {WindowsHandler.current=new();foreach(var grid in grids)WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=grid});}
    private static readonly KeyCode[] None=Array.Empty<KeyCode>();

    public static int Run()
    {
        var mod=new SmartArrangeMonoMod();
        var h=new Harmony("sia.input-recovery.contract");
        var other=new Harmony("fixture.independent-card-stack");
        var skipper=new Harmony("fixture.native-user-cancel");
        try
        {
            Input.Frame();mod.Init(new());mod.OnEnable();
            var gui=SettingsRuntime.Gui!;var driver=new SmartSettingsDriver();
            SettingsRuntime.SetBatch(true);
            SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);
            gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.R),out _);
            gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.Z),out _);
            var normal=new GameGridInventory(5,5);normal.Add(Item("first",4,4));normal.Add(Item("second",3,4));Windows(normal);
            foreach(var key in new[]{KeyCode.LeftAlt,KeyCode.RightShift,KeyCode.LeftControl,KeyCode.LeftWindows,KeyCode.Mouse0})
            {
                gui.Close();OpenInventoryBatch.Clear();
                Focus(driver,false);Frame(new[]{key});gui.Update();Focus(driver,true);
                Frame(new[]{key},KeyCode.F6);gui.Update();Check(gui.Model.IsOpen,$"{key}: F6 works on first focused target key");
                Frame(new[]{key},KeyCode.F6);gui.Update();Check(!gui.Model.IsOpen,$"{key}: F6 closes without waiting for other release");
                Frame(new[]{key},KeyCode.R);gui.Update();Check(OpenInventoryBatch.PendingCount==1,$"{key}: arrange hotkey queues in same frame");
                OpenInventoryBatch.Clear();ArrangeUndo.Clear();
                SmartArrangeMod.Run(normal);MelonCoroutines.Drain(); // create actual undo journal
                Frame(new[]{key},KeyCode.Z);gui.Update();Check(ArrangeUndo.Running,$"{key}: actual undo starts");
                MelonCoroutines.Drain();Frame(None);gui.Update();
            }
            Focus(driver,false);Frame(new[]{KeyCode.LeftControl});gui.Update();Focus(driver,true);
            gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.R,true),out _);
            Frame(new[]{KeyCode.LeftControl},KeyCode.R);gui.Update();
            Check(OpenInventoryBatch.PendingCount==0,"unconfirmed Ctrl cannot trigger a configured Ctrl chord");
            Check(MelonLogger.Lines.Count(l=>l.Contains("reason=modifiers-mismatch"))==1&&
                  SmartInsertStatusGui.SelectText(SmartInsertFeedback.Now).Contains("Ctrl"),"blocked hotkey visible with prompts disabled, log includes the held modifier");
            for(int i=0;i<4;i++){Frame(new[]{KeyCode.LeftControl},KeyCode.R);gui.Update();}
            Check(MelonLogger.Lines.Count(l=>l.Contains("reason=modifiers-mismatch"))==1,"same reason limited to one log in a minute");
            Frame(None,KeyCode.LeftControl,KeyCode.R);gui.Update();
            Check(OpenInventoryBatch.PendingCount==1&&InputRecovery.Hint(SmartInsertFeedback.Now)=="","fresh real Ctrl chord works and clears stale hint");
            OpenInventoryBatch.Clear();gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.R),out _);
            Frame(None);gui.Update();Frame(new[]{KeyCode.RightShift},KeyCode.F6);gui.Update();
            Check(gui.Model.IsOpen,"an overlay can leave a raw modifier without a down edge even without a focus callback");
            gui.Close();Frame(None);
            Frame(None,KeyCode.LeftShift,KeyCode.F6);gui.Update();Check(!gui.Model.IsOpen,"intentional fresh Shift+F6 not mistaken for plain F6");
            Frame(None,KeyCode.F6);gui.Update();Check(gui.Model.IsOpen,"releasing Shift restores exact matching without reloading");
            gui.OpenFixedPage();Frame(None,KeyCode.Escape);gui.Update();Check(gui.Model.IsOpen&&!gui.FixedPage,"Escape still goes back from fixed page");
            gui.OpenFixedPage();Frame(None,KeyCode.F6);gui.Update();Check(!gui.Model.IsOpen,"fixed page also shares F6 matching");
            GUIUtility.keyboardControl=31;Frame(None,KeyCode.F6);gui.Update();
            Check(!gui.Model.IsOpen&&MelonLogger.Lines.Any(x=>x.Contains("reason=typing"))&&InputRecovery.Hint(SmartInsertFeedback.Now).Length>0,"text field suppresses shortcut with hint");
            GUIUtility.keyboardControl=0;Frame(None,KeyCode.F6);gui.Update();
            Frame(None,KeyCode.R);gui.Update();Check(gui.Model.IsOpen&&OpenInventoryBatch.PendingCount==0&&MelonLogger.Lines.Any(x=>x.Contains("reason=settings-window")),"settings does not run arrange behind the panel");
            gui.Close();

            foreach(var t in new[]{typeof(SettingsPointerGuard),typeof(FixedPlacementDrop),typeof(SmartInsertDragStart),
                typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(ContextTriggerPatch),typeof(ContextSortOpenPatch),
                typeof(PageRouteSingleDrop),typeof(PageRouteGroupDrop),typeof(PageRouteNativeSlot),typeof(PostInsertSingleGesture),typeof(PostInsertGroupGesture)})
                h.CreateClassProcessor(t).Patch();
            var start=AccessTools.Method(typeof(ItemMouseDragHandler),"StartDrag");
            var end=AccessTools.Method(typeof(ItemMouseDragHandler),"EndDrag",new[]{typeof(bool)});
            var startGroup=AccessTools.Method(typeof(ItemMultiSelectHandler),"StartGroupDrag");
            var endGroup=AccessTools.Method(typeof(ItemMultiSelectHandler),"EndGroupDrag");
            var context=AccessTools.Method(typeof(ItemContextHandler),"TriggerButton");
            var down=AccessTools.Method(typeof(TreeNodeRender),"OnPointerDown");
            var up=AccessTools.Method(typeof(TreeNodeRender),"OnPointerUp");
            var tail=AccessTools.Method(typeof(TreeNodeRender),"OnEndDrag");
            var slotLookup=AccessTools.Method(typeof(GameItem),nameof(GameItem.TryFindOneValidInventorySlot),new[]{typeof(GameItem)});
            foreach(var native in new[]{start,end,startGroup,endGroup,context,down,up,tail,slotLookup})
                other.Patch(native,prefix:new HarmonyMethod(typeof(InputRecoveryChecks),nameof(CoPrefix)){priority=Priority.Low},
                    postfix:new HarmonyMethod(typeof(InputRecoveryChecks),nameof(CoPostfix)));
            other.Patch(slotLookup,postfix:new HarmonyMethod(typeof(InputRecoveryChecks),nameof(SlotResult)));
            skipper.Patch(end,prefix:new HarmonyMethod(typeof(InputRecoveryChecks),nameof(SkipOwnEnd)){priority=Priority.Low});
            var node=new TreeNodeRender();
            Frame(None);down.Invoke(node,null);Check(Native("OnPointerDown")==1,"independent before/after patch works on a normal native click");
            gui.Model.IsOpen=true;gui.Draw();Frame(None);At(UnifiedSettingsGui.Bounds(SettingsAction.ModeSmart));
            Input.MouseDown=true;gui.Update();down.Invoke(node,null);Check(Native("OnPointerDown")==1,"active F6 control still consumes clicks in its own region");
            Frame(new[]{KeyCode.Mouse0});Input.mousePosition=new(0,0);gui.Update();down.Invoke(node,null);
            Check(Native("OnPointerDown")==2&&!gui.BlocksPointer,"lost Mouse0 release no longer suppresses other input outside the panel");
            Frame(new[]{KeyCode.Mouse0});gui.Draw();At(UnifiedSettingsGui.Panel());up.Invoke(node,null);tail.Invoke(node,null);
            Check(Native("OnPointerUp")==1&&Native("OnEndDrag")==1,"hover on settings cannot consume a native gesture's cleanup");
            Focus(driver,false);Frame(new[]{KeyCode.Mouse0});gui.Update();
            Check(!gui.BlocksPointer,"unfocused or unpainted settings panel does not consume pointer");
            Focus(driver,true);gui.Close();

            var toastClose=new Rect(730,50,23,22);
            ReleaseNotice.GameLoaded();
            foreach(var item in new[]{
                (typeof(OrientationIntro),(Action<Rect>)OrientationIntro.Painted,(Action<double>)OrientationIntro.Update,
                    (Func<bool>)(()=>OrientationIntro.BlocksPointer),(Action)OrientationIntro.ResetTransient),
                (typeof(SettingsIntro),(Action<Rect>)SettingsIntro.Painted,(Action<double>)SettingsIntro.Update,
                    (Func<bool>)(()=>SettingsIntro.BlocksPointer),(Action)SettingsIntro.ResetTransient),
                (typeof(ReleaseNotice),(Action<Rect>)(r=>ReleaseNotice.Painted(r,r)),(Action<double>)ReleaseNotice.Update,
                    (Func<bool>)(()=>ReleaseNotice.BlocksPointer),(Action)ReleaseNotice.Cancel)
            })
            {
                var (type,paint,advance,blocked,reset)=item;
                Frame(None);At(toastClose);Arm(type,"_active",true);Arm(type,"_remaining",8d);if(type==typeof(ReleaseNotice))Arm(type,"_deadline",60d);paint(toastClose);
                Input.MouseDown=true;advance(1);Check(blocked(),type.Name+": own visible close control captures its press");
                Frame(new[]{KeyCode.Mouse0});Input.mousePosition=new(0,0);advance(2);
                Check(blocked()==(type==typeof(ReleaseNotice)),type.Name+": only a release notice owns its captured gesture through release");
                for(int f=0;f<3;f++){Frame(new[]{KeyCode.Mouse0});At(toastClose);advance(2.1+f);}
                Check(blocked()==(type==typeof(ReleaseNotice)),type.Name+": no stale hover capture; owned click tail held until release");
                Focus(driver,false);Check(!blocked(),type.Name+": focus loss expires pointer ownership");
                Focus(driver,true);reset();
            }

            var src=new GameGridInventory(8,4);var dst=new GameGridInventory(4,3);var moving=Item("stack-card",6,2);
            moving.Preview=GridShape.Rect(1,1,0,0);
            var blocker=Item("block",0,0);src.Add(moving);dst.Add(blocker);Windows(src,dst);
            RenderHandler.RaycastInventory=dst;RenderHandler.RaycastItem=null;
            var drag=new ItemMouseDragHandler();ItemMouseDragHandler.current=drag;
            int drops=0;drag.NativeDropAction=()=>drops++;
            void Drop(bool useStart=true)
            {
                if(useStart)drag.StartDrag();else drag.IsDraggingItem=true;
                drag.currentItem=moving;drag.lastInventory=dst;drag.lastItem=null;drag.lastSlot=null;drag.currentRemove=1;
                drag.EndDrag();
            }
            SettingsRuntime.SetFixedPlacement(true);
            Frame(None);Drop();Check(Native("StartDrag")==1&&Native("EndDrag")==1&&drops==1&&!drag.IsDraggingItem,"normal drop runs original and independent patches");
            Focus(driver,false);Frame(new[]{KeyCode.LeftAlt});gui.Update();Focus(driver,true);
            for(int i=0;i<2;i++){Frame(new[]{KeyCode.LeftAlt});Drop();}
            Check(drops==3&&Native("EndDrag")==3&&!drag.IsDraggingItem,"stale Alt after focus does not claim consecutive drops");
            SmartArrangeMod.Busy=true;Frame(None,KeyCode.LeftAlt);Drop();
            Check(drops==4&&ReferenceEquals(drag.lastInventory,dst),"busy admission leaves the original target and original result intact");
            SmartArrangeMod.Busy=false;
            dst.OnShapeCheck=()=>throw new InvalidOperationException("injected SIA candidate read");
            for(int i=0;i<2;i++){Frame(None,KeyCode.LeftAlt);Drop();}
            dst.OnShapeCheck=null;
            Check(drops==6&&MelonLogger.Lines.Count(l=>l.Contains("SIA_INPUT_PATCH_ERROR source=fixed-placement-drop"))==1,"Alt prefix fault logs once and releases both native drops");
            Frame(None,KeyCode.LeftAlt);_skipNativeEnd=true;Drop();_skipNativeEnd=false;
            Check(drops==6&&ReferenceEquals(drag.lastInventory,dst)&&MelonCoroutines.Jobs.Count==0,"other prefix suppresses EndDrag: SIA restores shadow fields and does not enqueue");
            drag.IsDraggingItem=false;
            Frame(None,KeyCode.LeftAlt);Drop();
            Check(drops==6&&!drag.IsDraggingItem&&MelonCoroutines.Jobs.Count==1,$"fresh Alt legitimately intercepts one drop but original still clears drag state drops={drops} dragging={drag.IsDraggingItem} jobs={MelonCoroutines.Jobs.Count} notice={ArrangeFeedback.ToastText(false)} parent={ReferenceEquals(moving.parentInventory,src)}");
            MelonCoroutines.Drain();SettingsRuntime.SetFixedPlacement(false);

            var group=new ItemMultiSelectHandler();ItemMultiSelectHandler.current=group;
            group.NativeDropAction=()=>drops++;
            Frame(None);group.StartGroupDrag();group.selectedItems.Add(moving);group.EndGroupDrag();
            Check(!group.IsGroupDragging&&group.selectedItems.Count==0&&Native("StartGroupDrag")==1&&Native("EndGroupDrag")==1,"group start/end original and independent observers preserved");
            var owner=Item("route-box",3,3);owner.itemTypes=new(){"STORAGE"};src.Add(owner);
            var row=new MachineryPanelRow{searchUsingPriority=true};var tabs=new MachineryTabs{selected=0};
            var home=new GameGridInventory(3,3){Owner=owner};var alternate=new GameGridInventory(3,3){Owner=owner};
            tabs.Tabs.Add(home);tabs.Tabs.Add(alternate);row.Panels["storage"]=new MachineryPanel("storage",tabs);
            owner.contentWindow=new PixelWindow{Visible=false,childElement=row};
            var toRoute=Item("route-card",5,3);src.Add(toRoute);Windows(src);
            SettingsRuntime.SetRouteByContents(true);
            Frame(None);var stale=PageRouteGesture.Begin(owner,new[]{((GameItem)toRoute,1)});
            Check(stale!=null,"set up a synchronous slot-lookup scope for the drift injection");
            Frame(None);var reachable=owner.TryFindOneValidInventorySlot(toRoute);
            Check(reachable!=null&&ReferenceEquals(_slot,reachable)&&_slotRuns>0,"previous-frame leaked scope cannot hide today's exact native slot from independent patch");
            drag.StartDrag();Check(PageRouteGesture.Active==null,"next native drag also clears abandoned observation scope");
            drag.currentItem=toRoute;drag.lastItem=owner;drag.lastInventory=null;drag.currentRemove=1;
            drag.NativeDropAction=()=>owner.TryFindOneValidInventorySlot(toRoute);var oldSlotRuns=_slotRuns;
            drag.EndDrag();
            Check(!drag.IsDraggingItem&&PageRouteGesture.Active==null&&_slotRuns==oldSlotRuns&&_slot==null&&SmartInsertController.PendingCount==1,"genuine route claims only exact native slot, EndDrag still runs and releases its synchronous scope");
            SmartInsertController.Cancel();SettingsRuntime.SetRouteByContents(false);

            var queued=Item("queued",4,3);src.Add(queued);Windows(src,dst);
            SettingsRuntime.SetAutoInsert(true);
            foreach(var (starter,native) in new[]{(start,"StartDrag"),(startGroup,"StartGroupDrag")})
            {
                int before=Native(native);
                for(int i=0;i<2;i++)
                {
                    var request=SmartInsertController.Capture(dst,new[]{((GameItem)queued,1)});
                    Check(request!=null,native+" previous unrelated make-room request");
                    SmartInsertController.Queue(request!);
                    MelonLogger.BeforeMsg=s=>{if(s.StartsWith("SIA_INSERT_CANCEL",StringComparison.Ordinal))throw new InvalidOperationException("fixture logger");};
                    try{starter.Invoke(native=="StartDrag"?(object)drag:group,null);}
                    finally{MelonLogger.BeforeMsg=null;}
                    drag.IsDraggingItem=false;group.IsGroupDragging=false;
                }
                Check(Native(native)==before+2&&MelonLogger.Lines.Count(l=>l.Contains($"SIA_INPUT_PATCH_ERROR source={native} "))==1,
                    native+" exception does not strand original or independent patches");
            }
            SettingsRuntime.SetAutoInsert(false);
            var menu=new ItemContextHandler{currentInventory=src};ItemContextHandler.current=menu;
            Check(NativeSmartMenu.TryOpen(menu),"native menu injected on first current owner");
            gui.Model.IsOpen=true;gui.Draw();At(UnifiedSettingsGui.Panel());int mc=Native("TriggerButton");
            menu.TriggerButton(menu.buttonSortSmallEnd);
            Check(Native("TriggerButton")==mc+1,"native/other context rows not suppressed by SIA's own dispatcher");
            SceneManager.Change();
            Check(!gui.Model.IsOpen&&PageRouteGesture.Active==null&&!NativeSmartMenu.IsCurrent(menu),"scene change resets input/gesture and restores native menu");
            Check(NativeSmartMenu.TryOpen(menu),"menu re-injects for next native open after scene change");
            Frame(None,KeyCode.F6);gui.Update();Check(gui.Model.IsOpen,"F6 works after scene transition");
            gui.Close();
            ContextOrNativeErrorsStillPropagate(drag);

            Windows(normal);
            ArrangeUndo.Clear();OpenInventoryBatch.Clear();
            SmartArrangeMod.Run(normal);
            var unstarted=MelonCoroutines.Jobs.Single();MelonCoroutines.Jobs.Clear();
            for(int n=0;n<12;n++){Frame(None);Tick(driver);}
            Check(!SmartArrangeMod.Busy&&!unstarted.MoveNext(),"host discard before first yield frees manual Busy");
            SmartArrangeMod.Run(normal);
            var advanced=MelonCoroutines.Jobs.Single();advanced.MoveNext();MelonCoroutines.Jobs.Clear();
            for(int n=0;n<12;n++){Frame(None);Tick(driver);}
            Check(!SmartArrangeMod.Busy&&!advanced.MoveNext(),"host discard after capture frees Busy and leaves task uncommitted");
            int finallyCount=0;Task<int>? worker=null;
            ModHelper.InterceptBackground=_=>true; // Host accepts queued worker but never invokes it.
            IEnumerator Job()
            {
                try{worker=GameWork.Run(_=>123);while(!worker.IsCompleted)yield return null;}
                finally{finallyCount++;}
            }
            GameWork.StartCoroutine(Job());var routine=MelonCoroutines.Jobs.Single();routine.MoveNext();
            for(int n=0;n<20;n++){Frame(None);Tick(driver);Check(routine.MoveNext(),"an advancing search can wait for background work for multiple frames");}
            Check(worker!=null&&!worker.IsCompleted&&finallyCount==0,"watchdog uses progress, not solve duration");
            MelonCoroutines.Jobs.Clear();
            for(int n=0;n<12;n++){Frame(None);Tick(driver);}
            Check(worker!.IsCanceled&&finallyCount==1&&!routine.MoveNext(),"orphaned coroutine cancels only its never-started worker and disposes once");
            ModHelper.InterceptBackground=null;
            SmartArrangeMod.Run(normal);var sceneStopped=MelonCoroutines.Jobs.Single();
            SceneManager.Change();Check(!SmartArrangeMod.Busy&&!sceneStopped.MoveNext(),"scene transition disposes queued stale coroutine");
            MelonCoroutines.Jobs.Clear();
        }
        finally
        {
            ModHelper.InterceptBackground=null;MelonLogger.BeforeMsg=null;skipper.UnpatchAll(skipper.Id);other.UnpatchAll(other.Id);h.UnpatchAll(h.Id);mod.OnDisable();
        }
        Console.WriteLine($"INPUT_RECOVERY PASS checks={_checks} overlay=true appSwitch=true independentHarmony=true");
        return 0;
    }
    private static void ContextOrNativeErrorsStillPropagate(ItemMouseDragHandler drag)
    {
        drag.IsDraggingItem=true;drag.NativeDropAction=()=>throw new InvalidOperationException("foreign original failure");
        bool propagated=false;try{drag.EndDrag();}catch(InvalidOperationException ex){propagated=ex.Message=="foreign original failure";}
        Check(propagated,"SIA does not swallow failures thrown by the original native implementation");
        drag.IsDraggingItem=false;drag.NativeDropAction=null;
    }
}


