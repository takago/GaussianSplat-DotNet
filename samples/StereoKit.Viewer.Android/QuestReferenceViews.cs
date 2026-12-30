using StereoKit;
namespace GaussianSplat.Quest;

internal static class QuestReferenceViews {
    // Camera positions and forward/up vectors from antimatter15/splat main.js,
    // MIT licensed, https://github.com/antimatter15/splat/blob/main/main.js
    // The camera basis in the source is OpenCV (+Z forward, +Y down).
    internal static readonly (Vec3 P,Vec3 F,Vec3 U)[] TrainViews = {
        (new(-3.008989f,-.110865f,-3.752764f),new(.477066f,-.057587f,.876979f),new(-.069260f,-.997211f,-.027805f)),
        (new(-2.519978f,-.097047f,-3.624773f),new(-.057519f,-.093555f,.993951f),new(.011929f,-.995593f,-.093020f)),
        (new(-.773753f,-.336427f,-2.935897f),new(-.006961f,-.082209f,.996591f),new(-.013742f,-.996513f,-.082299f)),
        (new(1.219822f,-.219669f,-2.318316f),new(.389880f,.145717f,.909264f),new(-.001201f,-.987320f,.158741f)),
        (new(1.742388f,-.138482f,-2.056637f),new(-.965471f,-.057008f,.254198f),new(.083702f,-.991908f,.095457f)),
        (new(3.656731f,-.164710f,-1.345809f),new(-.971752f,-.005638f,.235936f),new(.029683f,-.994696f,.098487f)),
        (new(3.901355f,-.259750f,-.810615f),new(-.740635f,.029271f,.671270f),new(.015718f,-.998022f,.060862f)),
        (new(4.742995f,-.055917f,.950037f),new(-.985296f,-.007985f,-.170667f),new(-.012071f,-.993158f,.116157f)),
        (new(4.346763f,.081682f,1.087622f),new(-.998990f,-.044917f,.001273f),new(.044793f,-.993168f,.107753f)),
        (new(3.264984f,.078975f,1.011720f),new(-.987297f,-.158332f,-.013260f),new(.156589f,-.983768f,.087635f)),
    };
}
