namespace GaussianSplat.StereoKit;

// Viewer-side reservation policy, independent of StereoKit/GPU state.
// Dynamic reserves its allocated capacity, fixed/animated their loaded count.
internal static class ViewerSceneBudget
{
    public const int MaxModels=4;
    public const int DefaultTotal=75_000;
    public const int MaxTotal=300_000;
    public const int BudgetStep=25_000;
    public static int AdjustTotal(int total,int reserved,int direction) {
        if(total is <1 or >MaxTotal||reserved<0||reserved>total||direction is not (-1 or 1))throw new ArgumentException("Invalid scene budget adjustment.");
        int next=Math.Clamp(total+direction*BudgetStep,BudgetStep,MaxTotal);
        return next<reserved?total:next;
    }
    public static int Total(int startupBudget) {
        if(startupBudget is <1 or >MaxTotal)throw new ArgumentOutOfRangeException(nameof(startupBudget));
        return Math.Max(DefaultTotal,startupBudget);
    }
    public static int Remaining(int total,int parked,int active,bool add) {
        if(total is <1 or >MaxTotal||parked<0||active<0||(long)parked+active>total)
            throw new ArgumentException("Invalid scene budget reservations.");
        return total-parked-(add?active:0);
    }
    public static int LoadBudget(int requested,int remaining) {
        if(requested is <1 or >MaxTotal||remaining is <0 or >MaxTotal)throw new ArgumentOutOfRangeException();
        return Math.Min(requested,remaining);
    }
}
