namespace GaussianSplat.StereoKit;

// Capture camera list navigation, independent of the active render session.
internal static class ViewerCameraNavigation
{
    public static int Offset(int index,int count,int direction) {
        if(count<=0||index<0||index>=count||direction is not (-1 or 1))
            throw new ArgumentOutOfRangeException(nameof(index),"Invalid camera navigation.");
        return direction<0?(index==0?count-1:index-1):(index==count-1?0:index+1);
    }
}
