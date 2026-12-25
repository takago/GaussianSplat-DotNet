using System.Diagnostics;
using System.Numerics;
using GaussianSplat.Core;
foreach(int n in new[]{50_000,100_000,300_000,1_000_000}) {
    var model=GaussianModel.Demo(n); var sorter=new DepthSorter(model.Splats); var inds=new uint[n*6];
    var keys=new float[n]; var order=new int[n];
    double[] radix=new double[10], comparison=new double[10], distance=new double[10];
    for(int i=-2;i<10;i++) {
        var direction=Vector3.Normalize(new Vector3(.4f+i*.01f,.8f,-.3f));
        var t=Stopwatch.GetTimestamp();
        DepthSorter.FillIndices(sorter.Sort(direction),inds);
        double a=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        t=Stopwatch.GetTimestamp();
        for(int j=0;j<n;j++){keys[j]=-Vector3.Dot(model.Splats[j].Center,direction);order[j]=j;}
        Array.Sort(keys,order); DepthSorter.FillIndices(order,inds);
        double b=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        t=Stopwatch.GetTimestamp();
        DepthSorter.FillIndices(sorter.SortDistance(new Vector3(1+i*.01f,.8f,-.3f)),inds);
        double c=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        if(i>=0){radix[i]=a; comparison[i]=b; distance[i]=c;}
    }
    Array.Sort(radix); Array.Sort(comparison); Array.Sort(distance);
    Console.WriteLine($"N={n,9:N0} | radix median {radix[5],8:F2} ms | comparison median {comparison[5],8:F2} ms | {comparison[5]/radix[5]:F2}x | distance radix {distance[5]:F2} ms (CPU sort+index fill, no GPU)");
}
