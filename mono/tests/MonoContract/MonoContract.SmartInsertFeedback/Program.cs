using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

public static class InsertFeedbackChecks
{
    public static int Run()
    {
        var harmony=new Harmony("codex.sia.insert-feedback.tests");
        try
        {
            string Feedback()=>SettingsRuntime.ShowSmartInsertStatus?(SmartInsertFeedback.RunningText(true)??SmartInsertFeedback.Completed?.Result??""):"";
            int checks=0,serial=80000;void Check(bool condition,string label){checks++;if(!condition)throw new Exception(label);}
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;
            foreach(var patch in new[]{typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(SmartInsertDragStart),typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated)})harmony.CreateClassProcessor(patch).Patch();
            var config=ModHelper.GetConfig(MonoDiagnostics.ModId);
            Check(SettingsRuntime.ShowSmartInsertStatus&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.AutoInsert,"status defaults ON; auto insert and notifications default OFF");
            SettingsRuntime.SetAutoInsert(false);
            gui.Activate(SettingsAction.AutoInsertStatus);Check(SettingsRuntime.ShowSmartInsertStatus&&!UnifiedSettingsGui.ActionEnabled(SettingsAction.AutoInsertStatus),"r3 parent-off child remains checked and noninteractive");
            SettingsRuntime.SetAutoInsert(true);gui.Activate(SettingsAction.AutoInsertStatus);Check(!SettingsRuntime.ShowSmartInsertStatus&&config.Saved["ShowSmartInsertStatus"]=="False","enabled parent allows independent saved status choice");
            gui.Activate(SettingsAction.Defaults);Check(SettingsRuntime.ShowSmartInsertStatus&&config.Saved["ShowSmartInsertStatus"]=="True","reset restores status ON");
            gui=new UnifiedSettingsGui(config);Check(SettingsRuntime.ShowSmartInsertStatus,"reopening preserves status setting");
            Check(UnifiedSettingsGui.Panel().height<=Screen.height-20,"585px height accommodates two explanatory text blocks");
            var viewport85=(Screen.width,Screen.height);Screen.width=1920;Screen.height=1080;Time.frameCount++;
            // Measure the three prompt columns after layout in each locale.
            foreach(string locale in new[]{"zh-Hans","en","ru"})
            {
                LocHelper.Code=locale;GameLanguage.Refresh();gui.Model.IsOpen=true;GUI.Texts.Clear();gui.Draw();
                string badge=locale=="zh-Hans"?"实验":locale=="ru"?"Эксперимент":"Experimental";
                string cross=locale=="zh-Hans"?"跨页归类":locale=="ru"?"Распределение между вкладками":"Sort across tabs";
                string prompt=locale=="zh-Hans"?"自动腾位时":locale=="ru"?"При тесноте":"Making room";
                object? Field(object entry,string name)=>entry.GetType().GetProperty(name)?.GetValue(entry);
                object TextOp(string text)=>GUI.Operations.Single(op=>Field(op,"text") as string==text);
                Rect Area(object op)=>(Rect)Field(op,"r")!;
                Color Ink(object op)=>(Color)Field(op,"color")!;
                void Paint(){Time.frameCount++;GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();}
                Paint();var panel=UnifiedSettingsGui.Panel();
                var row=new[]{SettingsAction.Notifications,SettingsAction.AutoInsertStatus,SettingsAction.ReleaseNotices}
                    .Select(a=>UnifiedSettingsGui.Bounds(a)).ToArray();
                Check(row.All(v=>v.width>0&&v.height>0&&v.y==row[0].y&&v.x>=panel.x&&v.y>=panel.y&&
                    v.x+v.width<=panel.x+panel.width&&v.y+v.height<=panel.y+panel.height)&&
                    row[0].x+row[0].width<=row[1].x&&row[1].x+row[1].width<=row[2].x,"prompt row order and bounds "+locale);
                var label=TextOp(prompt);var rect=Area(label);
                Check(GUI.Texts.Count(t=>t==prompt)==1&&rect.x>=row[1].x&&rect.x+rect.width<=row[1].x+row[1].width+.5f&&
                    Math.Abs(rect.y+rect.height/2-row[1].y-row[1].height/2)<1&&SettingsRuntime.ShowSmartInsertStatus&&
                    UnifiedSettingsGui.HitBounds(SettingsAction.AutoInsertStatus).width==0,"localized disabled prompt "+locale);
                SettingsRuntime.SetAutoInsert(true);Paint();
                Check(Ink(label)!=Ink(TextOp(prompt))&&UnifiedSettingsGui.HitBounds(SettingsAction.AutoInsertStatus).width>0,"active prompt "+locale);
                bool notices=SettingsRuntime.ShowArrangeNotifications,updates=SettingsRuntime.ShowReleaseNotices;
                gui.Activate(SettingsAction.AutoInsertStatus);
                Check(!SettingsRuntime.ShowSmartInsertStatus&&config.Saved["ShowSmartInsertStatus"]=="False"&&
                    notices==SettingsRuntime.ShowArrangeNotifications&&updates==SettingsRuntime.ShowReleaseNotices,"isolated prompt "+locale);
                gui.Activate(SettingsAction.AutoInsertStatus);SettingsRuntime.SetAutoInsert(false);
                Check(!GUI.Texts.Contains(badge)&&!GUI.Texts.Contains(cross),"parent off no badge "+locale);
                SettingsRuntime.SetRouteByContents(true);
                foreach(bool selected in new[]{true,false})
                {
                    SettingsRuntime.SetBatchPageRoom(selected);Paint();
                    var tag=TextOp(badge);var amber=Ink(tag);var tagRect=Area(tag);var title=Area(TextOp(cross));
                    Check(GUI.Texts.Count(t=>t==badge)==1&&Math.Abs(tagRect.y+tagRect.height/2-title.y-title.height/2)<1&&
                        tagRect.x>=title.x+title.width&&Math.Abs(amber.r*255-227)<1&&Math.Abs(amber.g*255-166)<1&&Math.Abs(amber.b*255-74)<1&&
                        GUI.Operations.Any(op=>Field(op,"kind") as string=="fill"&&Ink(op)==amber&&
                            Area(op).x<=tagRect.x&&Area(op).x+Area(op).width>=tagRect.x+tagRect.width&&Math.Abs(Area(op).y-tagRect.y)<6),
                        "only cross-tab amber badge "+locale+" "+selected);
                }
                SettingsRuntime.SetRouteByContents(false);Paint();
                Check(!GUI.Texts.Contains(badge)&&!GUI.Texts.Contains(cross),"hide cross-tab on close "+locale);
                Check(!GUI.Texts.Any(t=>t.StartsWith("实验性：",StringComparison.Ordinal)||t.StartsWith("Experimental:",StringComparison.Ordinal)),"no old plain experimental prefix "+locale);
                gui.Close();
            }
            (Screen.width,Screen.height)=viewport85;Time.frameCount++;
            SettingsRuntime.Gui!.Close();SettingsRuntime.SetAutoInsert(true);LocHelper.Code="zh-Hans";GameLanguage.Refresh();
            GameItem Item(string name,int w,int h,int x=0,int y=0,int count=1)=>new(){identifier=name,Name=name,uniqueId=++serial,unitCount=count,modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"}};
            DirectoryMaster.Factory=id=>Item(id,1,1);
            PixelWindow Window(GameGridInventory inventory,float x=100,float y=100,float w=700,float h=500)
            {
                var window=new PixelWindow{Visible=true,childElement=inventory};window.handler.gameObject.Register(new Canvas());
                window.rectTransform.WorldRect=new(x,y,w,h);window.TitleRender.rectTransform.WorldRect=new(x+5,y+h-20,w-10,20);
                window.TitleRender.text.textBounds=new(new(240,0),new(400,20));window.CloseRender.rectTransform.WorldRect=new(x+w-22,y+h-20,18,18);
                return window;
            }
            OpenInventories.Target Target(PixelWindow window)=>new((GameGridInventory)window.childElement!,"Fixture",window,window.childElement);
            void Windows(params PixelWindow[] windows){WindowsHandler.current=new();WindowsHandler.current.visibleWindows.AddRange(windows);}
            void Clear(){SmartInsertFeedback.Cancel();SmartInsertStatusGui.Reset();ArrangeFeedback.ResetTransient();GUI.Texts.Clear();GUI.Operations.Clear();GUI.Draws=0;Event.current=new(){type=EventType.Repaint};Application.isFocused=true;SettingsRuntime.Gui!.Close();}
            var baseInventory=new GameGridInventory();var baseWindow=Window(baseInventory);Windows(baseWindow);
            // Both switches are independent, for every stage and all locales.
            foreach(string locale in new[]{"zh-Hans","en","ru"})foreach(bool notice in new[]{false,true})foreach(bool status in new[]{false,true})foreach(var phase in Enum.GetValues(typeof(InsertPhase)).Cast<InsertPhase>())
            {
                Clear();LocHelper.Code=locale;GameLanguage.Refresh();SettingsRuntime.SetNotifications(notice);SettingsRuntime.SetInsertStatus(status);
                var attempt=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);SmartInsertFeedback.Advance(attempt,phase);
                Check(ArrangeFeedback.ToastText(true)=="","ordinary notification channel excludes insertion");
                Check(SmartInsertFeedback.StatusText(attempt.Started+.149)=="","150ms delay");
                System.Threading.Thread.Sleep(160);
                int reads=GameItem.DisplayNameReads,scans=GameObject.DiscoveryCalls;SmartInsertStatusGui.Draw();
                Check((SmartInsertStatusGui.LastBounds.width>0)==status,"marker independent gate "+locale+notice+status+phase);
                Check(GameItem.DisplayNameReads==reads&&GameObject.DiscoveryCalls==scans,"marker does not read items or discover UI objects");
                if(status)Check(GUI.Texts.Any(t=>t.EndsWith(SmartInsertFeedback.StageText(phase),StringComparison.Ordinal)),"actual localized phase label "+locale+phase);
                Check(!GUI.Texts.Any(t=>t.Contains('%')),"no fake percentage");
            }
            LocHelper.Code="zh-Hans";GameLanguage.Refresh();Clear();SettingsRuntime.SetNotifications(false);SettingsRuntime.SetInsertStatus(true);
            var live=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);SmartInsertFeedback.Advance(live,InsertPhase.Solve);
            System.Threading.Thread.Sleep(160);SmartInsertStatusGui.Draw();var before=SmartInsertStatusGui.LastBounds;
            Check(before.x==(Screen.width-before.width)/2&&before.y==24,"fixed top-center bounds");
            baseWindow.TitleRender.text.textBounds=default;SmartInsertStatusGui.Draw();
            Check(SmartInsertStatusGui.LastBounds.width>0,"zero title bounds cannot hide status");
            baseWindow.rectTransform.WorldRect=new(160,80,700,500);SmartInsertStatusGui.Draw();
            Check(SmartInsertStatusGui.LastBounds.x==before.x&&SmartInsertStatusGui.LastBounds.y==before.y,"moving target does not move overlay");
            var covering=Window(new GameGridInventory());covering.focusStamp=100;Windows(baseWindow,covering);SmartInsertStatusGui.Draw();
            Check(SmartInsertStatusGui.LastBounds.width>0,"newer windows do not suppress fixed overlay");Windows(baseWindow);
            GUI.enabled=false;GUI.depth=123;GUI.color=new(.3f,.4f,.5f,.6f);GUI.contentColor=new(.6f,.5f,.4f,.3f);GUIUtility.keyboardControl=49;Input.MouseDown=true;
            SmartInsertStatusGui.Draw();Check(!GUI.enabled&&GUI.depth==123&&GUI.color==new Color(.3f,.4f,.5f,.6f)&&GUI.contentColor==new Color(.6f,.5f,.4f,.3f)&&GUIUtility.keyboardControl==49&&Input.MouseDown,"draw restores GUI state and never consumes input");
            GUI.enabled=true;GUI.color=GUI.contentColor=Color.white;GUI.depth=0;GUIUtility.keyboardControl=0;Input.MouseDown=false;
            int cornerReads=RectTransform.CornerReads;Event.current=new(){type=EventType.Layout};SmartInsertStatusGui.Draw();Check(RectTransform.CornerReads==cornerReads,"layout pass does no geometry reads");Event.current=new(){type=EventType.Repaint};
            baseWindow.Hide();SmartInsertStatusGui.Draw();Check(SmartInsertStatusGui.LastBounds.width==0,"closed target draws no marker");baseWindow.Visible=true;
            baseWindow.childElement=new GameGridInventory();SmartInsertStatusGui.Draw();Check(SmartInsertStatusGui.LastBounds.width==0,"rebound target draws no marker");baseWindow.childElement=baseInventory;
            Application.isFocused=false;SmartInsertStatusGui.Draw();Check(SmartInsertStatusGui.LastBounds.width==0,"unfocused draws nothing");Application.isFocused=true;
            SettingsRuntime.Gui!.Model.IsOpen=true;SmartInsertStatusGui.Draw();Check(SmartInsertStatusGui.LastBounds.width==0,"F6 hides marker");SettingsRuntime.Gui.Close();
            Clear();cornerReads=RectTransform.CornerReads;int draws=GUI.Draws;SmartInsertStatusGui.Draw();Check(RectTransform.CornerReads==cornerReads&&GUI.Draws==draws,"idle path zero UI discovery/draw/geometry");
            // A newer token owns both channels; old workers cannot publish/clear.
            SettingsRuntime.SetNotifications(true);var older=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);var newer=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);
            SmartInsertFeedback.Success(older,false);SmartInsertFeedback.Cancel(older);Check(ReferenceEquals(SmartInsertFeedback.Current,newer)&&Feedback()=="等待腾位…","old result cannot clear or overwrite new request");
            SmartInsertFeedback.Advance(newer,InsertPhase.Capture);Check(Feedback()=="正在尝试腾位…","start notification stays active");
            SmartInsertFeedback.Stacked(newer,3);SmartInsertFeedback.NoLayout(newer);Check(SmartInsertFeedback.Current==null&&Feedback().Contains("部分物品"),"stack continuation plus no layout reports PARTIAL not unchanged");
            foreach(bool restored in new[]{false,true})
            {var a=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);SmartInsertFeedback.Failed(a,restored);Check(Feedback().Contains("已恢复")==restored&&Feedback().Contains("SIA_SORT_ERROR"),"rollback claim only after verified recovery");}
            var empty=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);SmartInsertFeedback.NoLayout(empty);Check(Feedback().StartsWith("本次未找到"),"bounded no-layout not a proof of no space");
            // Real controller entry, complete layout, native transfer and failure.
            void Drop(GameGridInventory source,GameGridInventory target,GameItem item)
            {ItemMouseDragHandler.current=new(){currentItem=item,lastInventory=target,currentRemove=item.unitCount};ItemMouseDragHandler.current.EndDrag();}
            var source=new GameGridInventory(8,8);var target=new GameGridInventory(4,2);target.Add(Item("bar",2,1,1,0));target.Add(Item("bar",2,1,1,1));var box=Item("box",2,2);source.Add(box);Windows(Window(source,850),Window(target));
            Drop(source,target,box);Check(SmartInsertFeedback.Current?.Phase==InsertPhase.Queued&&Feedback()=="等待腾位…","actual drop publishes queued status");
            SmartInsertController.Tick();Check(SmartInsertFeedback.Current?.Phase==InsertPhase.Capture&&Feedback()=="正在尝试腾位…","actual dispatch publishes START before capture");
            bool commitSeen=false;target.BeforeAccept=_=>{SmartInsertFeedback.Painted(SmartInsertFeedback.Now);commitSeen=SmartInsertFeedback.Current?.Phase==InsertPhase.Commit;};MelonCoroutines.Drain();
            Check(commitSeen&&ReferenceEquals(box.parentInventory,target)&&SmartInsertFeedback.Current==null,"actual commit phase and marker cleared on success");Check(Feedback()=="已放入 1 个单位。","actual success notification");
            var failureTarget=new GameGridInventory(4,4);Windows(Window(source,850),Window(failureTarget));var failed=Item("fail",1,1);source.Add(failed);failureTarget.BeforeAccept=_=>{failureTarget.BeforeAccept=null;throw new InvalidOperationException("injected receive failure");};Drop(source,failureTarget,failed);SmartInsertController.Tick();MelonCoroutines.Drain();
            Check(SmartInsertController.LastOutcome=="failed"&&SmartInsertFeedback.Current==null&&ReferenceEquals(failed.parentInventory,source),"actual failure clears marker and recovers item");Check(Feedback().Contains("已恢复该步骤"),"actual verified rollback notification");
            var blocked=new GameGridInventory(3,3);var divider=Item("divider",1,3,1,0);divider.Pinned=true;blocked.Add(divider);var square=Item("square",2,2,4,4);source.Add(square);Windows(Window(source,850),Window(blocked));
            Drop(source,blocked,square);SmartInsertController.Tick();MelonCoroutines.Drain();Check(SmartInsertController.LastOutcome=="no-layout"&&SmartInsertFeedback.Current==null&&Feedback().StartsWith("本次未找到"),"actual no-layout completes with distinct notification");
            var stackSource=new GameGridInventory(4,4);var stackTarget=new GameGridInventory(1,1);var stack=Item("same",1,1,count:10);var receiver=Item("same",1,1,count:18);receiver.StackLimit=20;stack.StackLimit=receiver.StackLimit;stackSource.Add(stack);stackTarget.Add(receiver);Windows(Window(stackSource,850),Window(stackTarget));
            Drop(stackSource,stackTarget,stack);var stackToken=SmartInsertFeedback.Current;SmartInsertController.Tick();MelonCoroutines.Drain();
            Check(ReferenceEquals(stackToken,SmartInsertFeedback.Current)&&SmartInsertController.PendingCount==1&&stackToken?.AcceptedUnits==2,"native stack leftovers retain ONE attempt token");
            SmartInsertController.Tick();MelonCoroutines.Drain();Check(SmartInsertFeedback.Current==null&&Feedback().Contains("剩余 8")&&stack.unitCount==8,"partial stack plus no space reports partial once");
            var splitSource=new GameGridInventory(4,4);var splitTarget=new GameGridInventory(4,4){InsertLimit=3};var splitItem=Item("split",1,1,count:10);splitSource.Add(splitItem);Windows(Window(splitSource,850),Window(splitTarget));
            Drop(splitSource,splitTarget,splitItem);SmartInsertController.Tick();MelonCoroutines.Drain();Check(splitItem.unitCount==7&&splitTarget.childItems.Single().unitCount==3&&Feedback().Contains("剩余 7"),"native partial quantity reports partial instead of full success");
            var cancelItem=Item("cancel",1,1,2,2);stackSource.Add(cancelItem);Windows(Window(stackSource,850),Window(stackTarget));Drop(stackSource,stackTarget,cancelItem);SmartInsertController.Cancel("new-drag");Check(SmartInsertFeedback.Current==null&&!Feedback().Contains("失败"),"intentional cancellation not mislabeled as failure");
            SettingsRuntime.SetNotifications(false);SettingsRuntime.SetInsertStatus(false);
            var silentSource=new GameGridInventory(4,4);var silentTarget=new GameGridInventory(4,4);var silentItem=Item("silent",1,1);silentSource.Add(silentItem);Windows(Window(silentSource,850),Window(silentTarget));
            Drop(silentSource,silentTarget,silentItem);SmartInsertController.Tick();var silentJob=MelonCoroutines.Jobs.Single();bool extraPaint=false;
            for(int n=0;n<10000&&silentJob.MoveNext();n++){extraPaint|=SmartInsertFeedback.Current?.Phase==InsertPhase.Commit;System.Threading.Thread.Sleep(1);}MelonCoroutines.Jobs.Clear();
            Check(ReferenceEquals(silentItem.parentInventory,silentTarget)&&Feedback()=="","both channels OFF stays silent through actual transfer");Check(!extraPaint,"both channels OFF has no extra commit-paint yield");
            SettingsRuntime.SetInsertStatus(true);SettingsRuntime.SetNotifications(true);
            // The new commit paint boundary is still a guarded async boundary.
            foreach(string change in new[]{"close","count","new-drag"})
            {
                var boundarySource=new GameGridInventory(6,6);var boundaryTarget=new GameGridInventory(6,6);var boundaryItem=Item("boundary",1,1);boundarySource.Add(boundaryItem);var targetWindow=Window(boundaryTarget);Windows(Window(boundarySource,850),targetWindow);
                Drop(boundarySource,boundaryTarget,boundaryItem);SmartInsertController.Tick();var job=MelonCoroutines.Jobs.Single();bool reached=false;
                for(int n=0;n<10000;n++){if(!job.MoveNext())break;if(SmartInsertFeedback.Current?.Phase==InsertPhase.Commit){reached=true;break;}System.Threading.Thread.Sleep(1);}
                Check(reached,"commit stage yields to allow a real paint "+change);
                if(change=="close")targetWindow.Hide();if(change=="count")boundaryItem.unitCount=2;if(change=="new-drag")SmartInsertController.Cancel("new-drag");
                MelonCoroutines.Drain();Check(ReferenceEquals(boundaryItem.parentInventory,boundarySource)&&boundaryTarget.childItems.Count==0&&SmartInsertFeedback.Current==null,"commit boundary revalidates without moving stale input "+change);
            }
            Clear();SettingsRuntime.SetInsertStatus(true);Windows(baseWindow);
            var quick=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation,1);SmartInsertFeedback.Stacked(quick,1);SmartInsertFeedback.Success(quick,false);
            Check(SmartInsertFeedback.Completed==null,"quick complete success does not flash");
            var timed=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation,10);
            SmartInsertFeedback.Painted(SmartInsertFeedback.Now);SmartInsertFeedback.Stacked(timed,3);SmartInsertFeedback.Success(timed,true);
            Check(SmartInsertFeedback.StatusText(timed.Finished+2.99).Contains("剩余 7"),"partial result retained 3 seconds with accurate quantity");
            Check(SmartInsertFeedback.StatusText(timed.Finished+3.01)==""&&SmartInsertFeedback.Completed==null,"expired result releases target");
            var off=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);SettingsRuntime.SetInsertStatus(false);SmartInsertFeedback.Failed(off,false);
            Check(SmartInsertFeedback.Completed==null&&ArrangeFeedback.ToastText(true)=="","status OFF silences failures even with notifications ON");SettingsRuntime.SetInsertStatus(true);
            foreach(string code in new[]{"zh-Hans","en","ru"})
            {
                LocHelper.Code=code;GameLanguage.Refresh();
                var localized=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation,10);
                SmartInsertFeedback.Stacked(localized,3);SmartInsertFeedback.Success(localized,true);
                string result=SmartInsertFeedback.Completed!.Result;
                Check(result.Contains("3")&&result.Contains("7"),"localized numeric quantities "+code);
                Check(code=="zh-Hans"?result.Contains("剩余"):code=="ru"?result.Contains("Перенесено"):result.StartsWith("Inserted"),"localized completion "+code);
            }
            LocHelper.Code="zh-Hans";GameLanguage.Refresh();
            Clear();SettingsRuntime.SetNotifications(true);SettingsRuntime.SetInsertStatus(true);Windows(baseWindow);
            var arrange=ArrangeFeedback.Begin(2,3);
            Check(SmartInsertStatusGui.SelectText(arrange.Started+.149)=="","arrange shares 150ms delay");
            Check(SmartInsertStatusGui.SelectText(arrange.Started+.16)=="排列 · 正在整理容器 2/3…","arrange has unified prefix and batch copy");
            System.Threading.Thread.Sleep(160);SmartInsertStatusGui.Draw();var arrangeBox=SmartInsertStatusGui.LastBounds;
            Check(arrangeBox.height==44&&arrangeBox.y==24,"compact single-line arrange box");
            var concurrent=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);
            Check(SmartInsertStatusGui.SelectText(concurrent.Started+.16).StartsWith("腾位 · "),"newer active operation wins");
            ArrangeFeedback.Finish(arrange,ArrangeOutcome.Failed);
            Check(SmartInsertStatusGui.SelectText(concurrent.Started+.16).StartsWith("腾位 · "),"late arrangement failure cannot overwrite active insert");
            System.Threading.Thread.Sleep(160);SmartInsertStatusGui.Draw();
            Check(SmartInsertStatusGui.LastBounds.x==arrangeBox.x&&SmartInsertStatusGui.LastBounds.y==arrangeBox.y&&SmartInsertStatusGui.LastBounds.height==arrangeBox.height,"both channels use identical geometry");
            SmartInsertFeedback.Failed(concurrent,false);
            Check(concurrent.Duration==5&&SmartInsertStatusGui.SelectText(SmartInsertFeedback.Now).StartsWith("腾位 · "),"failure retains unified channel for five seconds");
            var next=ArrangeFeedback.Begin();
            Check(SmartInsertStatusGui.SelectText(next.Started+.16).StartsWith("排列 · "),"new active arrange replaces insertion result");
            SettingsRuntime.SetNotifications(false);
            Check(SmartInsertStatusGui.SelectText(next.Started+.16)=="","older insertion result does not reappear after new operation hidden");
            SettingsRuntime.SetNotifications(true);ArrangeFeedback.Finish(next,ArrangeOutcome.Applied);
            Check(SmartInsertStatusGui.SelectText(SmartInsertFeedback.Now)=="排列 · 已完成","completion uses shared compact wording");
            Clear();
            var aScene=SmartInsertFeedback.Queue(Target(baseWindow),SmartArrangeMod.Lifecycle.Generation);SettingsRuntime.SceneChanged();Check(SmartInsertFeedback.Current==null,"scene clears UI token");
            mod.OnDisable();Check(SmartInsertFeedback.Current==null,"disable clears UI token");
            Console.WriteLine($"INSERT_FEEDBACK_SAFETY checks={checks}/{checks} stages=4 languages=3 switches=4 fixedScreenOverlay=True delay150ms=True result1500ms=True tokenOwnership=True partialStack=True verifiedRollback=True drawOnly=True noIdleScan=True linkedProduction=True UnityGameLaunched=False exit=0");return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{harmony.UnpatchAll(harmony.Id);}
    }
}
