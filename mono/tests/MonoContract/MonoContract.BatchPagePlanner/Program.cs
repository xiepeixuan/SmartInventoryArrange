using SmartInventoryArrange.Core.BatchRouting;

int checks=0;
void Check(bool ok,string message){checks++;if(!ok)throw new InvalidOperationException(message);}
var p=new BatchPlanner();
Check(p.Reset(new[]{1,1},2),"prepare a legal batch");
p.SetGroups(new[]{0,1});
p.BeginAtom(0);
p.AddOffer(0,'B',0,0,0,-1,new[]{0},0);
p.AddOffer(1,'C',0,0,0,-1,new[]{1},0);
p.BeginAtom(1);
p.AddOffer(0,'T',0,0,0,-1,new[]{0},0);
var result=p.Search(default,null,completeOnly:true);
Check(result.Units==2&&result.Name==1&&result.Similar==1,"full batch precedes locally better colliding member");
Check(p.BestActions[0]==1&&p.BestActions[1]==2,"two placements cannot claim the same cell");
Check(p.Work.Used>0&&p.Work.Used<=Work.Limit,"deterministic work is debited");
Check(p.Reset(new[]{2,2},1),"prepare capacity test");
p.ReceiverCapacity(0,3);
for(int i=0;i<2;i++){p.BeginAtom(i);p.AddOffer(0,'S',0,0,0,0,new[]{0},0);}
result=p.Search(default,null);
Check(result.Units==2,"combined claims cannot overfill a stack");
Check(p.Reset(new[]{1},1),"prepare fallback test");
p.BeginAtom(0);p.AddOffer(0,'N',0,0,0,-1,new[]{0},0);p.AddOffer(1,'F',0,0,0,-1,new[]{0},0);
result=p.Search(default,null);
Check(result.Units==1&&result.Fallback==1&&p.BestActions[0]==1,"fallback tag outranks earlier native page");
var baseline=default(Rank).Add(2,'S');
result=p.Search(baseline,null,cancelled:()=>true);
Check(result.Equals(baseline)&&!p.Retained&&p.BestActions[0]==-1,"cancellation discards candidate");
Check(!p.Reset(Enumerable.Repeat(1,BatchPlanner.MaxAtoms+1).ToArray(),1)&&p.Truncated,"oversized batch rejected");
Check(p.Reset(new[]{1,1},4),"prepare same kind isolation test");
p.SetGroups(new[]{0,0});p.KeepIncomingGroupTogether(new[]{1UL});
for(int i=0;i<2;i++)
{
    p.BeginAtom(i);
    p.AddOffer(0,'S',0,0,0,-1,new[]{i},0);
    p.AddOffer(1,'B',0,0,0,-1,new[]{2+i},0);
}
result=p.Search(default,null,completeOnly:true);
Check(result.Units==2&&result.Same==2&&p.SplitPruned>0,"higher title preference cannot open a new same ItemId page");
Check(p.Reset(new[]{1,1},3),"prepare split-only solution");
p.SetGroups(new[]{0,0});p.KeepIncomingGroupTogether(new[]{0UL});
p.BeginAtom(0);p.AddOffer(0,'T',0,0,0,-1,new[]{0},0);
p.BeginAtom(1);p.AddOffer(1,'T',0,0,0,-1,new[]{2},0);
result=p.Search(default,null,completeOnly:true);
Check(!p.Retained&&result.Units==0,"leave split-only batch to unmodified fallback");
Console.WriteLine($"BATCH_PAGE_PLANNER_CORE PASS checks={checks}/{checks} testOffersOnly=True nativeAdmissionNotTested=True");
