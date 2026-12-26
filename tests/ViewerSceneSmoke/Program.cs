using GaussianSplat.StereoKit;

static void Check(bool ok,string name) { if(!ok)throw new Exception(name); }
static void Reject(Action action) {
    try { action(); } catch(ArgumentException) { return; }
    throw new Exception("Invalid budget accepted");
}
int total=ViewerSceneBudget.Total(50_000);
Check(total==75_000,"Quest default total");
Check(ViewerSceneBudget.Total(100_000)==100_000,"large startup override");
Check(ViewerSceneBudget.Remaining(total,0,50_000,true)==25_000,"add to train");
Check(ViewerSceneBudget.LoadBudget(50_000,25_000)==25_000,"cap additional allocation");
Check(ViewerSceneBudget.Remaining(total,50_000,16_400,true)==8_600,"sample2 fits beside train");
Check(ViewerSceneBudget.Remaining(total,50_000,16_400,false)==25_000,"replace only selected object");
Check(ViewerSceneBudget.Remaining(total,16_400,50_000,false)==58_600,"replace only selected train");
Check(ViewerSceneBudget.Remaining(total,0,75_000,true)==0,"full scene cannot add");
Check(ViewerSceneBudget.LoadBudget(50_000,0)==0,"no empty allocation");
Check(ViewerSceneBudget.Remaining(total,50_000,0,true)==25_000,"remove object releases reservation");
Check(ViewerSceneBudget.AdjustTotal(total,66_400,1)==100_000,"raise total without resizing train");
Check(ViewerSceneBudget.AdjustTotal(total,66_400,-1)==75_000,"do not reduce below reserved capacity");
Check(ViewerSceneBudget.AdjustTotal(100_000,66_400,-1)==75_000,"reduce when reservations fit");
Check(ViewerSceneBudget.AdjustTotal(300_000,50_000,1)==300_000,"maximum cap");
Check(ViewerSceneBudget.MaxModels==4,"development model limit");
Reject(()=>ViewerSceneBudget.Total(0));Reject(()=>ViewerSceneBudget.Total(300_001));
Reject(()=>ViewerSceneBudget.Remaining(total,50_000,26_000,false));
Reject(()=>ViewerSceneBudget.Remaining(total,-1,0,true));
Reject(()=>ViewerSceneBudget.LoadBudget(0,25_000));
Console.WriteLine("ViewerSceneSmoke PASS: aggregate capacity, add/replace/remove and invalid budgets.");
