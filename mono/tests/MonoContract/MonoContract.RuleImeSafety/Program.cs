using SmartInventoryArrange;
using Il2Cpp;
using UnityEngine;
using System.Reflection;
int checks=0;void Check(bool b,string m){checks++;if(!b)throw new Exception(m);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;
Screen.width=1920;Screen.height=1080;LocHelper.Code="zh-Hans";GameLanguage.Reset();GameLanguage.Refresh();
gui.Model.IsOpen=true;gui.OpenFixedPage();
void GuiEvent(EventType type,KeyCode key=KeyCode.None,Vector2 point=default){Event.current=new(){type=type,keyCode=key,mousePosition=point};gui.Draw();}
Rect Hit(string key)=>((List<(string Key,Rect Rect,Action Click)>)typeof(UnifiedSettingsGui).GetField("_ruleHits",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(gui)!).Single(h=>h.Key==key).Rect;
Vector2 Center(string key){var r=Hit(key);return new(r.x+r.width/2,r.y+r.height/2);}
void Click(string key)
{
    GuiEvent(EventType.Repaint);var point=Center(key);Input.mousePosition=new(point.x,Screen.height-point.y,0);
    Input.Frame();Input.MouseDown=true;gui.Update();GuiEvent(EventType.MouseDown,point:point);
    Input.Frame();Input.MouseUp=true;gui.Update();GuiEvent(EventType.MouseUp,point:point);
}
var grid=new GameGridInventory(8,2);
GameItem Bag(int x,bool pinned,bool removable=true){var item=new GameItem{identifier="backpack_large",Name="背包（大）",modifiedShape=new GridShapeBuilder(GridShape.Rect(1,1)).SetPosition(x,0).Build(),Pinned=pinned,Removable=removable};grid.Add(item);return item;}
var pinned=Bag(0,true);var free1=Bag(2,false);var free2=Bag(4,false);
FixedRules.Observe(free1);FixedRules.Observe(free2);FixedRules.Observe(pinned);
GuiEvent(EventType.Repaint);Check(gui.RuleRows().Any(i=>i.Id==pinned.identifier),"preset listed");
Click("move:"+pinned.identifier);
Check(FixedRules.Overrides.TryGetValue(pinned.identifier,out bool explicitMovable)&&!explicitMovable,"last observed pinned instance does not block editing the type rule");
var tx=InventoryTransaction.Capture(grid,keepContainers:true);
Check(tx.FixedCount==1&&tx.MovableCount==2,"one instance pinned, two same-type movable");
Check(tx.Problem.Fixed.Single().X==0,"the pinned instance is the fixed one");
tx.Apply(tx.OriginalPlacements.Select(p=>p with{X=p.X+1}).ToArray());
Check(pinned.modifiedShape.minX==0&&free1.modifiedShape.minX==3&&free2.modifiedShape.minX==5,"commit moves only the two free copies");
free2.Removable=false;FixedRules.Observe(free2);
Check(!FixedRules.Effective(FixedRules.Items[pinned.identifier]),"native MayRemove is not a type rule");
Check(InventoryTransaction.Capture(grid,keepContainers:true).FixedCount==2,"native non-removable still protected in capture");
Click("fix:"+pinned.identifier);Check(FixedRules.Overrides[pinned.identifier],"type can also be kept while a sibling is native-locked");
Check(FixedRules.Items.Values.Where(i=>i.SystemProtected).All(i=>!gui.RuleRows().Contains(i)),"system records stay hidden");
Input.imeCompositionMode=IMECompositionMode.Off;
Click("search");Check(GUI.GetNameOfFocusedControl()=="SIA.ItemSearch"&&Input.imeCompositionMode==IMECompositionMode.On,"item search takes keyboard and enables IME");
int calls=GUI.TextFieldCalls;GuiEvent(EventType.Layout);Check(GUI.TextFieldCalls==calls+1,"field participates in layout event");
Input.compositionString="beibao";GuiEvent(EventType.Repaint);Check(gui.Search=="","pre-edit is not applied to query");
Input.compositionString="";Input.Frame(KeyCode.Escape);gui.Update();GuiEvent(EventType.KeyDown,KeyCode.Escape);
Check(gui.FixedPage&&Event.current!.type==EventType.Used,"first Escape after IME clears does not navigate");
GuiEvent(EventType.KeyDown,KeyCode.Escape);Check(gui.FixedPage,"IME Escape repeat cannot navigate before release");
Input.Frame();gui.Update();
GUI.NextCommittedText="背包";GuiEvent(EventType.KeyDown);
Check(gui.Search=="背包"&&gui.RuleRows().Any(i=>i.Id==pinned.identifier),"committed Chinese item query matches");
GUI.NextCommittedText="腰包";GuiEvent(EventType.ExecuteCommand);Check(gui.Search=="腰包","native paste event reaches field");
Click("add");GuiEvent(EventType.Repaint);
Check(GUI.GetNameOfFocusedControl()=="SIA.CategorySearch","category picker has distinct native focus");
GUI.NextCommittedText="食物";GuiEvent(EventType.KeyDown);Click("type:FOOD");
Check(FixedRules.Categories.Contains("FOOD"),"committed Chinese category query selects native category");
Check(GUIUtility.keyboardControl==0&&Input.imeCompositionMode==IMECompositionMode.Off,"closing picker restores previous input mode");
Click("search");typeof(SmartSettingsDriver).GetMethod("OnApplicationFocus",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(new SmartSettingsDriver(),new object[]{false});
Check(GUIUtility.keyboardControl==0&&Input.imeCompositionMode==IMECompositionMode.Off,"focus loss releases owned keyboard and IME");
Click("search");Input.Frame(KeyCode.Escape);gui.Update();GuiEvent(EventType.KeyDown,KeyCode.Escape);
Check(!gui.FixedPage&&gui.Model.IsOpen,"ordinary focused Escape returns to settings");
Check(GUIUtility.keyboardControl==0&&Input.imeCompositionMode==IMECompositionMode.Off,"leaving page releases keyboard and IME");
gui.OpenFixedPage();Click("search");Input.Frame(KeyCode.F6);gui.Update();Check(!gui.Model.IsOpen&&Input.imeCompositionMode==IMECompositionMode.Off,"F6 closes and restores IME");
mod.OnDisable();Console.WriteLine($"RULE_IME PASS checks={checks}/{checks} pinned=1 movable=2 imeEvents=synthetic exit=0");
