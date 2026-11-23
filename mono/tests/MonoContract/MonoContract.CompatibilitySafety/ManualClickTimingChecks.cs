#if SIA_TEST_MANUAL_TIMING
using HarmonyLib;
using MelonLoader;
using SmartInventoryArrange;
using System.Globalization;
using UnityEngine;

public static class ManualClickTimingChecks
{
    public static int Run()
    {
        int checks=0;
        void Check(bool yes,string why){checks++;if(!yes)throw new Exception(why);}
        var mod=new SmartArrangeMonoMod();
        var harmony=new Harmony("fixture.sia.manual-timing");
        try
        {
            foreach(var patch in new[]{typeof(PostInsertNativeAccept),typeof(PostInsertSingleGesture)})harmony.CreateClassProcessor(patch).Patch();
            mod.Init(new());mod.OnEnable();
            SettingsRuntime.SetDefaultOrientation(false);SettingsRuntime.SetAutoInsert(false);
            SettingsRuntime.SetArrangeAfterInsert(true);PostInsertScopes.Reset();
            var grid=new GameGridInventory(9,6);
            var src=new GameGridInventory(9,6);
            GameItem Item(string id,int unique,int x,int y)=>new(){identifier=id,Name=id,uniqueId=unique,unitCount=1,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(1,1,x,y)};
            grid.Add(Item("private-test-marker",9101,7,5));grid.Add(Item("fruit",9102,6,5));
            var incoming=Item("fruit",9103,1,1);src.Add(incoming);
            WindowsHandler.current=new(){visibleWindows={new PixelWindow{Visible=true,childElement=grid},new PixelWindow{Visible=true,childElement=src}}};
            string[] Timing()=>ModHelper.Data.Where(row=>row.Key.Contains("/Timing/clicks-")).Select(row=>row.Value).ToArray();
            Check(Timing().Length==0,"no boot writes");
            int reads=ModHelper.DataReads;
            SmartArrangeMod.Run(grid);MelonCoroutines.Drain();
            var manual=Timing().Single().Split('\n',StringSplitOptions.RemoveEmptyEntries);
            Check(manual.Length==2&&!manual[1].Contains("private-test-marker")&&manual[1].Contains(",context-menu,"),"one manual row and no item names");
            string[] heading=manual[0].Split(','),values=manual[1].Split(',');
            Check(heading.Length==values.Length&&Array.IndexOf(heading,"end_to_end_ms")>=0,"stable CSV fields");
            double Time(string name)=>double.Parse(values[Array.IndexOf(heading,name)],CultureInfo.InvariantCulture);
            Check(Time("end_to_end_ms")>=Time("phase_capture_ms")&&Time("phase_capture_ms")>=0&&Time("phase_solve_ms")>=0,"phases measured");
            SmartArrangeMod.Run(grid,batchIndex:1,batchTotal:2);MelonCoroutines.Drain();
            string original=Timing().Single();
            Check(original.Contains(",shortcut,1,2,")&&original.Split('\n',StringSplitOptions.RemoveEmptyEntries).Length==3,"shortcut row as well");
            ItemMouseDragHandler.current=new(){currentItem=incoming,IsDraggingItem=true,NativeDropAction=()=>
            {
                Check(grid.TryInventorySlot(incoming,1,GridShape.Rect(1,1,7,3),incoming.state).TryAcceptOnce(1)==1,"transfer occurs");
            }};
            ItemMouseDragHandler.current.EndDrag();ItemMouseDragHandler.current=null;
            Check(PostInsertArrange.PendingCount==1,"native receiver tracked");
            for(int i=0;i<4&&(PostInsertArrange.PendingCount!=0||PostInsertArrange.Active);i++){PostInsertArrange.Tick(SmartInsertFeedback.Now+2);MelonCoroutines.Drain();}
            Check(ReferenceEquals(incoming.parentInventory,grid)&&PostInsertArrange.PendingCount==0&&!PostInsertArrange.Active,"real automatic job drained");
            Check(Timing().Single()==original&&ModHelper.DataReads==reads,"automatic run writes no timing and test reads no saved telemetry");
            Console.WriteLine($"MANUAL_CLICK_TIMING PASS checks={checks}/{checks} manualRows=2 automaticRows=0");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{mod.OnDisable();harmony.UnpatchAll(harmony.Id);}
    }
}
#endif
