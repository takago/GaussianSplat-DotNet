using System.Security.Cryptography;
namespace GaussianSplat.Core.Remote;
internal static class RemoteHash {
    internal static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    internal static byte[] Bytes(byte[] data) {using var sha=SHA256.Create();return sha.ComputeHash(data);}
    internal static async Task<byte[]> FileBytes(Stream stream,CancellationToken ct) {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=new byte[65536];int n;
        while((n=await stream.ReadAsync(buffer,0,buffer.Length,ct).ConfigureAwait(false))!=0)hash.AppendData(buffer,0,n);
        ct.ThrowIfCancellationRequested();return hash.GetHashAndReset();
    }
}
