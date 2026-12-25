using System.Security.Cryptography;

namespace GaussianSplat.Core;

public sealed record OnlineSample(string Name,string FileName,string Author,string License,string SourceUrl,string ModelUrl,string Sha256);

/// <summary>Small audited catalogue. Download from original host, never redistribute assets with the viewer.</summary>
public static class OnlineSamples
{
    public static readonly OnlineSample ChristmasTree=new("Christmas Tree","ChristmasTree.splat","keijiro-tk","Unlicense",
        "https://huggingface.co/keijiro-tk/splat-data","https://huggingface.co/keijiro-tk/splat-data/resolve/main/ChristmasTree.splat",
        "b302f4caf087b9a382783fb7a34709ef275e42c939c6a8023fdae0480de1c6c1");
    private static readonly HttpClient Client=new(){Timeout=TimeSpan.FromMinutes(10)};
    public static async Task<string> DownloadAsync(OnlineSample sample,string directory,Action<long,long?> progress,CancellationToken token) {
        if(sample!=ChristmasTree)throw new ArgumentException("Sample not in audited catalogue.");
        Directory.CreateDirectory(directory);var path=Path.Combine(directory,sample.FileName);
        if(File.Exists(path))throw new IOException("File already exists; select it from Models.");
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".part";
        long limit=32L*DynamicGaussianSource.MaxRecords;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromMinutes(10));token=timeout.Token;
        try{
            using var response=await Client.GetAsync(sample.ModelUrl,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();if(response.RequestMessage?.RequestUri?.Scheme!=Uri.UriSchemeHttps)throw new InvalidDataException("HTTPS required.");
            long? expected=response.Content.Headers.ContentLength;if(expected.HasValue&&(expected.Value<=0||expected.Value>limit))throw new InvalidDataException("Sample exceeds record limit.");
            long total=0;using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using(var input=await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                var buffer=new byte[65536];int n;while((n=await input.ReadAsync(buffer.AsMemory(),token).ConfigureAwait(false))>0){total+=n;if(total>limit)throw new InvalidDataException("Sample exceeds record limit.");hash.AppendData(buffer,0,n);await output.WriteAsync(buffer.AsMemory(0,n),token).ConfigureAwait(false);progress(total,expected);}
            }
            if(total==0||total%32!=0||(expected.HasValue&&total!=expected.Value)||!Convert.ToHexString(hash.GetHashAndReset()).Equals(sample.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Sample size or SHA-256 mismatch.");
            token.ThrowIfCancellationRequested();File.Move(tmp,path,false);return path;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
