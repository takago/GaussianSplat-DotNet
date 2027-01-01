# Third-party notices

The train reference camera data in `samples/StereoKit.Viewer.Android/QuestReferenceViews.cs` and `samples/ViewCheck/train.cameras.json` is adapted from [antimatter15/splat, main.js](https://github.com/antimatter15/splat/blob/main/main.js). The upstream MIT license is reproduced below. External Gaussian scene files are not redistributed.

## antimatter15/splat

MIT License

Copyright (c) 2023 Kevin Kwok

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Quest passthrough and GaussianArt

The MIT notice for the StereoKit OpenXR passthrough example is reproduced in [QUEST-PASSTHROUGH.md](QUEST-PASSTHROUGH.md). Sample2 uses fixed rendered glyph masks from Noto Serif CJK JP Bold ([Noto CJK](https://github.com/notofonts/noto-cjk), SIL Open Font License 1.1); no font file is distributed. See [GLB samples](../samples/GLB/README.md).


## SPZ v4 decoder (v0.1.9-dev1)

Format and attribute math based on [Niantic SPZ](https://github.com/nianticlabs/spz/tree/467602e5fb483717f1b83a7cc3b63a11d1f1b6ab).

MIT License

Copyright (c) 2024 Niantic Labs
Copyright (c) 2025 Niantic Labs
Copyright (c) 2025 Adobe Inc.

Additional file-level notices: [load-spz.cc](https://github.com/nianticlabs/spz/blob/467602e5fb483717f1b83a7cc3b63a11d1f1b6ab/src/cc/load-spz.cc) and [splat-types.h](https://github.com/nianticlabs/spz/blob/467602e5fb483717f1b83a7cc3b63a11d1f1b6ab/src/cc/splat-types.h) at the referenced commit. The MIT permission notice below applies to these attributions.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## ZstdSharp.Port 0.9.1

Managed dependency from [ZstdSharp](https://github.com/oleg-st/ZstdSharp/tree/0.9.1). Verify the packaged upstream Zstandard notices before binary distribution.

MIT License

Copyright (c) 2021 Oleg Stepanischev

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

The Unity .NET Standard 2.1 compatibility build uses ZstdSharp.Port 0.9.1 and its
NuGet dependency System.Runtime.CompilerServices.Unsafe (>= 6.1.0). The installer
copies the locally restored managed DLLs into a development project, not into Git.
See the [Unsafe package license and source](https://www.nuget.org/packages/System.Runtime.CompilerServices.Unsafe/6.1.0).
Before distributing a Unity package/binary, include all applicable upstream license
and third-party notices from the restored packages, including Zstandard.

## Binary distribution (v0.2.6)

`make unity-package` copies the exact restored dependency license/notice files
and nuspecs from `project.assets.json`, and requires the version-specific full
license texts under [UPM-NOTICES](UPM-NOTICES/SOURCES.md). It refuses a different
ZstdSharp or Unsafe version until the notices are updated. The
UPM package does not embed Newtonsoft.Json; Unity resolves it separately. From v0.3.1, the UPM also omits Unsafe and all VoiceEngine binaries; the independently installed VoiceEngine v0.4.1 package supplies its own Unsafe 6.1.2 and corresponding notices. Restored Unsafe 6.1.0 notices are retained as build/source provenance. See the VoiceEngine release at https://github.com/takago/VoiceEngine-DotNet/releases/tag/v0.4.1 .

`make apk-notices` (after building the APK) collects project notices, reviewed
[StereoKit and native dependency notices](APK-NOTICES/SOURCES.md), exact restored
NuGet metadata/license files, and locally installed .NET/Android runtime-pack
notice candidates into `dist/GaussianSplat-Viewer-v0.2.6-NOTICES.zip`. The archive
includes the APK SHA-256 and an inventory; `publish.sh prepare` records its hash
and `publish --with-apk` always attaches it alongside the APK. Keep both files
together when redistributing. Runtime pack candidates are not proof of actual
linkage. Inspect `REVIEW.txt` and add any missing exact runtime/native/asset
notices before publication. No automatic script can certify legal compliance.
No dependency DLLs are committed. The project itself remains MIT.
