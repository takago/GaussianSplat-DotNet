using System.Security.Cryptography;
using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Security;
namespace GaussianSplat.Core.Remote;
// Managed ES256 verification avoids Mono/IL2CPP platform ECDsa availability differences.
// Only DER SPKI, named P-256 and uncompressed public points are accepted.
internal static class UnityRemoteCrypto {
    private static (byte[] Der,ECPublicKeyParameters Key) Parse(string pem) {
        const string begin="-----BEGIN PUBLIC KEY-----",end="-----END PUBLIC KEY-----";
        pem=pem.Trim();
        if(!pem.StartsWith(begin,StringComparison.Ordinal)||!pem.EndsWith(end,StringComparison.Ordinal))throw new InvalidDataException("Expected SPKI PUBLIC KEY PEM.");
        try {
            var der=Convert.FromBase64String(pem.Substring(begin.Length,pem.Length-begin.Length-end.Length));
            var info=SubjectPublicKeyInfo.GetInstance(Asn1Object.FromByteArray(der));
            if(info.Algorithm.Algorithm.Id!="1.2.840.10045.2.1"||DerObjectIdentifier.GetInstance(info.Algorithm.Parameters).Id!="1.2.840.10045.3.1.7"||!der.SequenceEqual(info.GetDerEncoded()))throw new InvalidDataException("Expected canonical P-256 SPKI.");
            var point=info.PublicKey.GetBytes();
            if(info.PublicKey.PadBits!=0||point.Length!=65||point[0]!=4)throw new InvalidDataException("Expected uncompressed P-256 public point.");
            return (der,(ECPublicKeyParameters)PublicKeyFactory.CreateKey(info));
        }catch(Exception e) when(e is not InvalidDataException){throw new CryptographicException("Invalid P-256 public key.",e);}
    }
    internal static string Fingerprint(string pem)=>RemoteHash.Hex(RemoteHash.Bytes(Parse(pem).Der));
    internal static bool Verify(string pem,byte[] data,byte[] signature) {
        if(signature.Length!=64)return false;
        var signer=new ECDsaSigner();signer.Init(false,Parse(pem).Key);
        return signer.VerifySignature(RemoteHash.Bytes(data),new BigInteger(1,signature[..32]),new BigInteger(1,signature[32..]));
    }
}
