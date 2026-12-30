using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using ZstdSharp;
using ZstdSharp.Unsafe;

namespace GaussianSplat.Core;

/// <summary>Output coordinates for an extension-free, RUB-encoded SPZ.</summary>
public enum SpzCoordinates { Rdf, Rub }

/// <summary>Header metadata for the supported subset of SPZ v4.</summary>
public readonly record struct SpzInfo(int Version, int SourceCount, int ShDegree,
    int FractionalBits, bool Antialiased);

/// <summary>CPU-only SPZ v4 decoder. SH0 rendering data, no native runtime or GPU dependency.</summary>
public static class SpzLoader
{
    public const int MaxRecords = 2_097_152;
    public const int MaxFileBytes = 256 * 1024 * 1024;
    private const int MaxWindowBytes = 256 * 1024 * 1024;
    private const uint Magic = 0x5053474e;
    private const float Sh0 = .28209479177387814f;
    private const float ColorScale = .15f;
    private readonly record struct Entry(long Offset, int Compressed, int Raw);

    // Offsets are relative to the beginning of the SPZ (current stream position).
    // On success Read advances to the end of the stream; Inspect preserves position.
    // The caller retains ownership of the stream. A stream must contain exactly one SPZ.
    public static SpzInfo Inspect(Stream stream)
    {
        RequireStream(stream);
        long origin = stream.Position;
        try { return ReadLayout(stream).Info; }
        finally { stream.Position = origin; }
    }

    public static GaussianModel Read(Stream stream, int maxSplats = 100_000,
        GaussianSampling sampling = GaussianSampling.Uniform,
        CancellationToken cancellationToken = default, bool requireFull = false,
        SpzCoordinates coordinates = SpzCoordinates.Rdf)
    {
        RequireStream(stream);
        if (maxSplats <= 0) throw new ArgumentOutOfRangeException(nameof(maxSplats));
        if (!Enum.IsDefined(typeof(GaussianSampling), sampling)) throw new ArgumentOutOfRangeException(nameof(sampling));
        if (!Enum.IsDefined(typeof(SpzCoordinates), coordinates)) throw new ArgumentOutOfRangeException(nameof(coordinates));
        cancellationToken.ThrowIfCancellationRequested();
        var (info, entries) = ReadLayout(stream);
        int count = info.SourceCount;
        if (requireFull && count > maxSplats) throw new InvalidDataException("SPZ exceeds dynamic source limit.");
        int limit = Math.Min(count, maxSplats);
        // Validate and discard higher SH before allocating the retained attributes/model.
        // This intentionally checks the actual compressed data, not only TOC metadata.
        using var decoder = new Decompressor();
        decoder.SetParameter(ZSTD_dParameter.ZSTD_d_windowLogMax, 28);
        if (entries.Length == 6) _ = Expand(stream, entries[5], decoder, cancellationToken, discard: true);
        byte[] position = Expand(stream, entries[0], decoder, cancellationToken);
        byte[] alpha = Expand(stream, entries[1], decoder, cancellationToken);
        byte[] color = Expand(stream, entries[2], decoder, cancellationToken);
        byte[] scale = Expand(stream, entries[3], decoder, cancellationToken);
        byte[] rotation = Expand(stream, entries[4], decoder, cancellationToken);
        // FractionalBits is 0..30; an exact power of two in binary32.
        float factor = 1f / (1u << info.FractionalBits);
        bool rdf = coordinates == SpzCoordinates.Rdf;
        // Full source reads do not need a selection list followed by a second full-size copy.
        Gaussian[]? full = null;
        int written = 0;
        if (limit == count)
        {
            int eligible = 0;
            for (int i = 0; i < count; ++i)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (alpha[i] != 0) ++eligible;
            }
            full = new Gaussian[eligible];
        }
        var result = full == null ? new GaussianSelection(limit, sampling, true) : null;
        for (int i = 0; i < count; ++i)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            // Even skipped records must have a valid quaternion.
            Quaternion q = DecodeRotation(rotation.AsSpan(i * 4, 4));
            bool keep = sampling switch
            {
                GaussianSampling.Opacity or GaussianSampling.Importance => true,
                GaussianSampling.Prefix => i < limit,
                _ => (long)(i + 1) * limit / count != (long)i * limit / count
            };
            if (!keep || alpha[i] == 0) continue;
            int p = i * 9, c = i * 3;
            var center = new Vector3(ReadInt24(position.AsSpan(p, 3)) * factor,
                ReadInt24(position.AsSpan(p + 3, 3)) * factor,
                ReadInt24(position.AsSpan(p + 6, 3)) * factor);
            // Coordinate basis conversion R' = M R M^-1 for M = diag(1,-1,-1).
            // Axis signs can differ from M*A, but covariance is identical.
            if (rdf) { center.Y = -center.Y; center.Z = -center.Z; q.Y = -q.Y; q.Z = -q.Z; }
            var sigma = new Vector3(DecodeScale(scale[c]), DecodeScale(scale[c + 1]), DecodeScale(scale[c + 2]));
            var rgba = new Vector4(DecodeColor(color[c]), DecodeColor(color[c + 1]),
                DecodeColor(color[c + 2]), alpha[i] / 255f);
            var g = Gaussian.Create(center, sigma, q, rgba);
            if (full != null) full[written++] = g;
            else result!.Add(i, g);
        }
        cancellationToken.ThrowIfCancellationRequested();
        stream.Position = stream.Length;
        return new GaussianModel(full ?? result!.Finish(), count);
    }

    private static void RequireStream(Stream stream)
    {
        if (stream == null) throw new ArgumentNullException(nameof(stream));
        if (!stream.CanRead || !stream.CanSeek) throw new NotSupportedException("SPZ needs a readable, seekable stream.");
    }

    private static (SpzInfo Info, Entry[] Entries) ReadLayout(Stream s)
    {
        long origin = s.Position, length = s.Length - origin;
        if (length < 32 || length > MaxFileBytes) throw new InvalidDataException("Invalid SPZ file size.");
        Span<byte> h = stackalloc byte[32];
        s.ReadExactly(h);
        if (h[0] == 0x1f && h[1] == 0x8b) throw new NotSupportedException("Legacy gzip SPZ (v1-v3) is not supported in this candidate.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(h) != Magic) throw new InvalidDataException("Not an NGSP file.");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(h[4..]);
        if (version != 4) throw new NotSupportedException($"SPZ version {version} is not supported.");
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(h[8..]);
        if (n == 0 || n > MaxRecords) throw new InvalidDataException("SPZ record count exceeds the supported range.");
        int degree = h[12], fractional = h[13], flags = h[14], streams = h[15];
        uint toc = BinaryPrimitives.ReadUInt32LittleEndian(h[16..]);
        if (degree > 4 || fractional > 30) throw new InvalidDataException("Invalid SPZ SH degree or fractional bits.");
        if ((flags & ~1) != 0 || toc != 32) throw new NotSupportedException("SPZ extensions or unknown flags are not supported in this candidate.");
        for (int i = 20; i < 32; ++i) if (h[i] != 0) throw new NotSupportedException("Unknown SPZ header fields.");
        int expectedStreams = degree == 0 ? 5 : 6;
        if (streams != expectedStreams) throw new InvalidDataException("SPZ stream count mismatch.");
        long next = 32L + streams * 16L;
        if (next > length) throw new InvalidDataException("Truncated SPZ TOC.");
        int[] strides = [9, 1, 3, 3, 4, 3 * ((degree + 1) * (degree + 1) - 1)];
        var entries = new Entry[streams];
        Span<byte> row = stackalloc byte[16];
        for (int i = 0; i < streams; ++i)
        {
            s.ReadExactly(row);
            ulong compressed = BinaryPrimitives.ReadUInt64LittleEndian(row);
            ulong raw = BinaryPrimitives.ReadUInt64LittleEndian(row[8..]);
            int expected = checked((int)n * strides[i]);
            if (raw != (ulong)expected || compressed == 0 || compressed > (ulong)(length - next))
                throw new InvalidDataException($"Invalid SPZ TOC entry {i}.");
            entries[i] = new(checked(origin + next), checked((int)compressed), expected);
            next += (long)compressed;
        }
        if (next != length) throw new InvalidDataException("Unexpected trailing SPZ bytes.");
        return (new(4, (int)n, degree, fractional, (flags & 1) != 0), entries);
    }

    private static byte[] Expand(Stream stream, Entry entry, Decompressor decoder,
        CancellationToken token, bool discard = false)
    {
        token.ThrowIfCancellationRequested();
        bool pooled = entry.Compressed <= 8 * 1024 * 1024;
        byte[] compressed = pooled ? ArrayPool<byte>.Shared.Rent(entry.Compressed) : new byte[entry.Compressed];
        // Large discarded SH buffers are not retained by ArrayPool.
        try
        {
            stream.Position = entry.Offset;
            int read = 0;
            while (read < entry.Compressed)
            {
                token.ThrowIfCancellationRequested();
                int size = Math.Min(1 << 20, entry.Compressed - read);
                stream.ReadExactly(compressed.AsSpan(read, size));
                read += size;
            }
            var src = compressed.AsSpan(0, entry.Compressed);
            ValidateFrame(src, entry.Raw, token);
            var raw = new byte[entry.Raw];
            try
            {
                if (decoder.Unwrap(src, raw.AsSpan()) != entry.Raw)
                    throw new InvalidDataException("SPZ decompressed length mismatch.");
            }
            catch (ZstdException e) { throw new InvalidDataException("Invalid SPZ Zstandard frame.", e); }
            token.ThrowIfCancellationRequested();
            return discard ? Array.Empty<byte>() : raw;
        }
        finally { if (pooled) ArrayPool<byte>.Shared.Return(compressed); }
    }

    // RFC 8878 frame structure: ensure exactly one ordinary frame, bounded window,
    // no dictionaries, no concatenated or skippable frames. ZstdSharp checks payload/checksum.
    private static void ValidateFrame(ReadOnlySpan<byte> src, int expected, CancellationToken token)
    {
        if (src.Length < 6 || BinaryPrimitives.ReadUInt32LittleEndian(src) != 0xfd2fb528u)
            throw new InvalidDataException("Expected a Zstandard frame.");
        byte d = src[4]; int p = 5;
        if ((d & 0x18) != 0) throw new InvalidDataException("Unsupported Zstandard frame descriptor.");
        bool single = (d & 0x20) != 0, checksum = (d & 4) != 0;
        ulong window = 0;
        if (!single)
        {
            byte wd = src[p++];
            ulong basis = 1UL << (10 + (wd >> 3));
            window = basis + (basis >> 3) * (uint)(wd & 7);
        }
        int dictLen = (d & 3) switch { 0 => 0, 1 => 1, 2 => 2, _ => 4 };
        if (p + dictLen > src.Length) throw new InvalidDataException("Truncated Zstandard dictionary ID.");
        for (int i = 0; i < dictLen; ++i) if (src[p + i] != 0) throw new NotSupportedException("Zstandard dictionaries are not supported.");
        p += dictLen;
        int sizeLen = (d >> 6) switch { 0 => single ? 1 : 0, 1 => 2, 2 => 4, _ => 8 };
        if (p + sizeLen > src.Length) throw new InvalidDataException("Truncated Zstandard content size.");
        if (sizeLen != 0)
        {
            ulong declared = 0;
            for (int i = 0; i < sizeLen; ++i) declared |= (ulong)src[p + i] << (8 * i);
            if (sizeLen == 2) declared += 256;
            if (declared != (ulong)expected) throw new InvalidDataException("Zstandard content size disagrees with SPZ TOC.");
            if (single) window = declared;
        }
        if (window > MaxWindowBytes) throw new InvalidDataException("SPZ Zstandard window exceeds safety limit.");
        p += sizeLen;
        bool last;
        do
        {
            token.ThrowIfCancellationRequested();
            if (src.Length - p < 3) throw new InvalidDataException("Truncated Zstandard block header.");
            int block = src[p] | src[p + 1] << 8 | src[p + 2] << 16;
            p += 3; last = (block & 1) != 0;
            int type = (block >> 1) & 3, size = block >> 3;
            if (type == 3 || size > 128 * 1024) throw new InvalidDataException("Invalid Zstandard block.");
            int stored = type == 1 ? 1 : size;
            if (stored > src.Length - p) throw new InvalidDataException("Truncated Zstandard block.");
            p += stored;
        } while (!last);
        if (src.Length - p != (checksum ? 4 : 0)) throw new InvalidDataException("SPZ stream must contain exactly one Zstandard frame.");
    }

    private static int ReadInt24(ReadOnlySpan<byte> p)
    {
        int value = p[0] | p[1] << 8 | p[2] << 16;
        return (value << 8) >> 8;
    }
    private static float DecodeScale(byte b) => MathF.Exp(b / 16f - 10f);
    private static float DecodeColor(byte b) => .5f + Sh0 * ((b / 255f - .5f) / ColorScale);

    private static Quaternion DecodeRotation(ReadOnlySpan<byte> p)
    {
        uint packed = BinaryPrimitives.ReadUInt32LittleEndian(p);
        int largest = (int)(packed >> 30);
        Span<float> q = stackalloc float[4];
        float sum = 0;
        for (int i = 3; i >= 0; --i)
        {
            if (i == largest) continue;
            uint bits = packed & 1023;
            packed >>= 10;
            float v = .7071067811865475244f * (bits & 511) / 511f;
            if ((bits & 512) != 0) v = -v;
            q[i] = v; sum += v * v;
        }
        if (sum > 1f) throw new InvalidDataException("Invalid SPZ smallest-three quaternion.");
        q[largest] = MathF.Sqrt(1f - sum);
        return new(q[0], q[1], q[2], q[3]);
    }
}
