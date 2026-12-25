using System.Buffers.Binary;
using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Offline SPLAT source with stable original record IDs, including transparent rows.
/// Optionally retains raw bytes for lossless subset export; decoded Gaussians support repeated selection.
/// The general viewer's loader and sampling behaviour are unchanged.</summary>
public sealed class SplatSelectionSource
{
    public const int RecordSize = 32;
    public const int MaxRecords = 2_097_152; // same limit as the Python experiment
    private readonly byte[]? records;
    private readonly Gaussian[] splats;
    public int Count => splats.Length;
    public ReadOnlySpan<Gaussian> Splats => splats;

    private SplatSelectionSource(byte[]? records, Gaussian[] splats)
    { this.records = records; this.splats = splats; }

    public static SplatSelectionSource Load(string path, bool keepRecords = true, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(Path.GetExtension(path), ".splat", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Screen Area offline selection supports 32-byte .splat only.");
        using var stream = File.OpenRead(path);
        long length = stream.Length;
        if (length == 0 || length % RecordSize != 0 || length / RecordSize > MaxRecords)
            throw new InvalidDataException("Expected nonempty 32-byte SPLAT within the experiment record limit.");
        byte[] raw = new byte[checked((int)length)];
        stream.ReadExactly(raw);
        if (stream.ReadByte() != -1) throw new InvalidDataException("SPLAT changed during read.");
        var decoded = new Gaussian[raw.Length / RecordSize];
        for (int i = 0; i < decoded.Length; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> r = raw.AsSpan(i * RecordSize, RecordSize);
            var center = new Vector3(F(r, 0), F(r, 4), F(r, 8));
            var sigma = new Vector3(F(r, 12), F(r, 16), F(r, 20));
            var rgba = new Vector4(r[24] / 255f, r[25] / 255f, r[26] / 255f, r[27] / 255f);
            var q = new Quaternion(Q(r[29]), Q(r[30]), Q(r[31]), Q(r[28]));
            // Validate even transparent records, as Python does; alpha zero retains its ID.
            try { decoded[i] = Gaussian.Create(center, sigma, q, rgba); }
            catch (InvalidDataException e) { throw new InvalidDataException($"Invalid SPLAT record {i}.", e); }
        }
        return new(keepRecords ? raw : null, decoded);
    }

    private static float F(ReadOnlySpan<byte> r, int offset) => BinaryPrimitives.ReadSingleLittleEndian(r[offset..]);
    private static float Q(byte b) => (b - 128) / 128f;

    public void WriteSubset(Stream destination, ReadOnlySpan<int> sourceIds)
    {
        ValidateIds(sourceIds);
        if (records == null) throw new InvalidOperationException("Raw records were not retained.");
        foreach (int id in sourceIds) destination.Write(records.AsSpan(id * RecordSize, RecordSize));
    }

    public GaussianModel CreateModel(ReadOnlySpan<int> sourceIds, Vector3 origin = default)
    {
        ValidateIds(sourceIds);
        var result = new Gaussian[sourceIds.Length];
        for (int i = 0; i < result.Length; i++) result[i] = splats[sourceIds[i]] with { Center = splats[sourceIds[i]].Center - origin };
        return new(result, Count);
    }

    private void ValidateIds(ReadOnlySpan<int> ids)
    {
        if (ids.IsEmpty) throw new InvalidDataException("No selected splats.");
        int previous = -1;
        foreach (int id in ids)
        {
            if (id <= previous || id >= Count) throw new ArgumentException("IDs must be unique, ascending and in range.");
            previous = id;
        }
    }
}
