using System.Security.Cryptography;
#if GAUSSIANSPLAT_UNITY_GLB
using Org.BouncyCastle.Crypto.Digests;
#endif
namespace GaussianSplat.Core.Remote;
internal static class RemoteHash {
    internal static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    internal static byte[] Bytes(byte[] data) {using var hash=new Hasher();hash.AppendData(data,0,data.Length);return hash.GetHashAndReset();}
    internal static async Task<byte[]> FileBytes(Stream stream,CancellationToken ct) {
        using var hash=new Hasher();
        var buffer=new byte[65536];int n;
        while((n=await stream.ReadAsync(buffer,0,buffer.Length,ct).ConfigureAwait(false))!=0)hash.AppendData(buffer,0,n);
        ct.ThrowIfCancellationRequested();return hash.GetHashAndReset();
    }
    internal sealed class Hasher : IDisposable {
#if GAUSSIANSPLAT_UNITY_GLB
        private readonly Sha256Digest hash=new();
        public void AppendData(byte[] bytes,int offset,int count)=>hash.BlockUpdate(bytes,offset,count);
        public byte[] GetHashAndReset(){var output=new byte[32];hash.DoFinal(output,0);return output;}
        public void Dispose()=>hash.Reset();
#else
        private readonly IncrementalHash hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public void AppendData(byte[] bytes,int offset,int count)=>hash.AppendData(bytes,offset,count);
        public byte[] GetHashAndReset()=>hash.GetHashAndReset();
        public void Dispose()=>hash.Dispose();
#endif
    }
}
