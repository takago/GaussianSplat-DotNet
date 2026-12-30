# Supplemental binary distribution notices

The project itself remains MIT. These texts accompany the corresponding third-party code; they do not relicense it.

- ZstdSharp.Port 0.9.1: [LICENSE](https://github.com/oleg-st/ZstdSharp/blob/0.9.1/LICENSE). The [tagged README](https://github.com/oleg-st/ZstdSharp/blob/0.9.1/README.md) identifies Zstandard 1.6.0. We choose the BSD option of [Zstandard's dual BSD/GPL licensing](https://github.com/meta/zstd/blob/v1.6.0/LICENSE). This includes the Zstandard-local xxHash code, copyright Yann Collet – Meta Platforms, Inc., under the same BSD option ([header notice](https://github.com/meta/zstd/blob/v1.6.0/lib/common/xxhash.h)).
- System.Runtime.CompilerServices.Unsafe 6.1.0: [exact package](https://www.nuget.org/packages/System.Runtime.CompilerServices.Unsafe/6.1.0), [upstream LICENSE](https://github.com/dotnet/maintenance-packages/blob/d0c2a5a83211e271826172a6b0510c25a52dbd53/LICENSE).
- BouncyCastle.Cryptography 2.7.0: [LICENSE](https://github.com/bcgit/bc-csharp/blob/release-2.7.0/LICENSE.md), [package README and Apache BZip2 disclosure](https://www.nuget.org/packages/BouncyCastle.Cryptography/2.7.0), [Apache-licensed C# port](https://github.com/bcgit/bc-csharp/blob/release-2.7.0/crypto/src/util/bzip2/CBZip2InputStream.cs). Include Apache-2.0 and the BZip2 attribution.
- Newtonsoft.Json is resolved separately by Unity via its own UPM package, not embedded in our tgz. Do not redistribute Unity's packages as though they were our code.
- See the project notices and the original restored package metadata/notice files, also included. Review any changed dependency version and its transitive notices before distribution.
