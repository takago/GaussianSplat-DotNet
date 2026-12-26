# Quest passthrough development candidate (dev3)

The unified `quest-dynamic` viewer adds an optional VR/MR toggle. Start in VR;
press **Passthrough: OFF** in the main panel to enable the camera underlay and
press **Passthrough: ON** to return to VR. There is no camera capture or network
transfer. The OpenXR runtime owns the camera reconstruction. Quest 2 generally
provides monochrome passthrough; virtual content remains colored.

The host requests `XR_FB_passthrough` before SK initialization, checks the
extension and function pointers afterwards, creates native handles only when
requested, submits the layer at order -1, restores the VR clear color/sky and
releases handles when disabled or before SK.Shutdown. Android feature is
optional; no new native binaries or NuGet dependencies. Legacy `quest-start`
and `quest-live` paths and GPU shaders are unchanged. Settings deliberately do
not persist MR; each launch defaults to VR. No real-world depth occlusion,
floor detection, spatial anchors or simultaneous model rendering in this patch.

## Build and device test

```sh
make test && make dynamic-test && make quest-apk && make quest-install
make quest-dynamic MODEL=magic-circle.glb
make quest-log
```

Push the generated GLB if necessary. Load it using Object mode. Verify the
animation first in VR, then toggle passthrough ON/OFF repeatedly (including
while playing, paused and without a model). Verify the camera underlay,
transparent Gaussian edges, color, UI, grab, FPS and VR restoration. Then load
train.splat using Auto/Scene with its matching camera sidecar, verify the
existing VR baseline and toggle MR. A dense scanned scene may hide most of
its real-world background. Switch back to GLB without restarting. Verify Exit,
relaunch, system-menu resume and headset removal; after relaunch VR is default.
Inspect `Passthrough ON/OFF`, `Passthrough unavailable` and XrResult logs.
On failure keep VR and use `make quest-start` as the unchanged fallback.

No claim of device compatibility or correct translucent compositor alpha until
actual Quest testing. The existing shader uses straight-alpha rendering and
StereoKit's projection layer is composited by OpenXR; check edge blending on
bright real backgrounds before changing any shader. Compare performance with
the same pose, resolution and content. Multiple renderer instances, shared
budget and cross-model transparency sorting are a separate development stage.

## Reference and license

OpenXR bindings and underlay ordering are based on the MIT-licensed example
[PassthroughFBExt.cs (StereoKit v0.3.11)](https://github.com/StereoKit/StereoKit/blob/v0.3.11/Examples/StereoKitTest/Tools/PassthroughFBExt.cs).
The following notice applies to that reference implementation:

Copyright (c) 2024 Nick Klingensmith
Copyright (c) 2024 Qualcomm Technologies, Inc.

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
