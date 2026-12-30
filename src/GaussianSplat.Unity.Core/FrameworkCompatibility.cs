namespace GaussianSplat.Core;

// Only the small .NET 6+ API surface required by the shared file loaders.
// .NET 10 builds continue to use their framework PriorityQueue and ReadExactly.
internal static class StreamCompatibility
{
    public static void ReadExactly(this Stream stream, Span<byte> bytes)
    {
        while (!bytes.IsEmpty) {
            int n = stream.Read(bytes);
            if (n <= 0) throw new EndOfStreamException();
            bytes = bytes[n..];
        }
    }
}

// Minimal min-heap for shared GaussianSelection and the non-dedicated test path.
// Adaptive selection uses the existing dedicated SelectionTopK implementation.
internal sealed class PriorityQueue<T, P>
{
    private readonly List<(T Element, P Priority)> items;
    private static readonly Comparer<P> Compare = Comparer<P>.Default;
    public PriorityQueue(int capacity = 0) => items = new(capacity);
    public int Count => items.Count;
    public IEnumerable<(T Element, P Priority)> UnorderedItems => items;
    public void Clear() => items.Clear();
    public bool TryPeek(out T element, out P priority)
    {
        if (items.Count == 0) { element = default!; priority = default!; return false; }
        (element, priority) = items[0]; return true;
    }
    public void Enqueue(T element, P priority)
    {
        int i = items.Count; items.Add((element, priority));
        while (i > 0) {
            int parent = (i - 1) / 2;
            if (Compare.Compare(priority, items[parent].Priority) >= 0) break;
            items[i] = items[parent]; i = parent;
        }
        items[i] = (element, priority);
    }
    public T Dequeue()
    {
        if (items.Count == 0) throw new InvalidOperationException("Empty queue.");
        var root = items[0]; var last = items[^1]; items.RemoveAt(items.Count - 1);
        if (items.Count > 0) {
            int i = 0;
            while (2 * i + 1 < items.Count) {
                int child = 2 * i + 1;
                if (child + 1 < items.Count && Compare.Compare(items[child + 1].Priority, items[child].Priority) < 0) child++;
                if (Compare.Compare(last.Priority, items[child].Priority) <= 0) break;
                items[i] = items[child]; i = child;
            }
            items[i] = last;
        }
        return root.Element;
    }
    public T DequeueEnqueue(T element, P priority) { T root = Dequeue(); Enqueue(element, priority); return root; }
}
