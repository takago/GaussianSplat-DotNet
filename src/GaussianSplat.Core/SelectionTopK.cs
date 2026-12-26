using System.Runtime.CompilerServices;

namespace GaussianSplat.Core;

/// <summary>Bounded top-K selection, one instance per request and candidate pool.
/// Standard is the dev6 control; Fixed uses an array of compact score/ID nodes.
/// Both keep the worst candidate at the root (small score, then large ID).</summary>
internal sealed class SelectionTopK
{
    private readonly int capacity;
    private readonly PriorityQueue<int,(double Score,int NegativeId)>? standard;
    private readonly Entry[]? fixedNodes;
    private int used;
    private readonly struct Entry
    {
        public readonly double Score;
        public readonly int Id;
        public Entry(double score,int id){Score=score;Id=id;}
    }
    public SelectionTopK(int capacity,bool dedicated)
    {
        if(capacity<0)throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity=capacity;
        if(dedicated)fixedNodes=new Entry[capacity];
        else standard=new PriorityQueue<int,(double Score,int NegativeId)>(capacity);
    }
    public int Count=>standard?.Count??used;

    // Match ValueTuple<double,int> comparison (score,-id), including ties,
    // signed zero and Double.CompareTo's NaN ordering. IDs are nonnegative.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Worse(in Entry a,in Entry b)
    {
        if(a.Score<b.Score)return true;
        if(a.Score>b.Score)return false;
        if(a.Score==b.Score)return a.Id>b.Id;
        int cmp=a.Score.CompareTo(b.Score);
        return cmp<0||(cmp==0&&a.Id>b.Id);
    }

    /// <returns>0 ignored, 1 inserted, 2 replaced the worst candidate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Offer(int id,double score)
    {
        if(capacity==0)return 0;
        if(standard!=null)
        {
            var p=(score,-id);
            if(standard.Count<capacity){standard.Enqueue(id,p);return 1;}
            if(standard.TryPeek(out _,out var worst)&&p.CompareTo(worst)>0)
            {standard.DequeueEnqueue(id,p);return 2;}
            return 0;
        }
        var nodes=fixedNodes!;
        var item=new Entry(score,id);
        if(used<capacity)
        {
            int pos=used++;
            while(pos>0)
            {
                int parent=(pos-1)>>2;
                if(!Worse(item,nodes[parent]))break;
                nodes[pos]=nodes[parent];pos=parent;
            }
            nodes[pos]=item;return 1;
        }
        // Most candidates fail here; no generic comparer or queue call.
        if(!Worse(nodes[0],item))return 0;
        SiftDown(nodes,used,item);return 2;
    }

    private static void SiftDown(Entry[] nodes,int length,Entry item)
    {
        int pos=0;
        while(true)
        {
            int first=4*pos+1;
            if(first>=length)break;
            int last=Math.Min(first+4,length),worst=first;
            for(int child=first+1;child<last;child++)
                if(Worse(nodes[child],nodes[worst]))worst=child;
            if(!Worse(nodes[worst],item))break;
            nodes[pos]=nodes[worst];pos=worst;
        }
        nodes[pos]=item;
    }
    public void RemoveWorst()
    {
        if(standard!=null){standard.Dequeue();return;}
        if(used==0)throw new InvalidOperationException("Empty selection heap.");
        var nodes=fixedNodes!;
        Entry last=nodes[--used];
        if(used>0)SiftDown(nodes,used,last);
    }
    public void Clear(){if(standard!=null)standard.Clear();else used=0;}
    // Caller sorts by ID once, after merging the two disjoint candidate pools.
    public int CopyIds(int[] destination,int offset)
    {
        if(standard!=null)
            foreach(var item in standard.UnorderedItems)destination[offset++]=item.Element;
        else
            for(int i=0;i<used;i++)destination[offset++]=fixedNodes![i].Id;
        return offset;
    }
}
