# Gaussian AI World dev2 — StereoKit desktop

```sh
make build
ASSETS="$PWD/samples/StereoKit.Viewer/bin/Release/net10.0/Assets"
dotnet run -c Release --project samples/StereoKit.AIWorld -- samples/GLB/robot-animated.glb samples/GLB/magic-circle.glb "$ASSETS"
```

Click Summon local robot twice, select each instance, move/rotate/scale/remove independently. Try removal while loading, capacity (4), and closing during loading. Append --xr for PC OpenXR. This is not a Quest APK. Local mode does not connect to Hub.

Use existing GS_HUB_URL and private GS_API_KEY/CA settings. Append --hub for catalogue listing and summoning; append --service=UUID --model=idol for an explicit red dragon generation button (real job, possible cost). Use StereoKit.TextTo3D -- list to identify the generator. The dev2 spatial test panel lists the first eight results; text search/entry comes with dialogue UI. Job UUID appears on stdout. Removal is local only; shutdown cancels local waits, not server jobs. No POST retries.

CPU decoding is on workers; GPU install and drawing happen on the frame thread. The existing renderer does not expose deterministic disposal, so CompleteSort and dropping references follow the existing sample lifecycle. GPU memory reclamation and frame performance need measurement. Initial circle scene decode is synchronous before the frame loop; rendering/sorting and GPU upload still cost frame time. Independent circles add temporary memory. Objects have 50k budget each; no global transparency sort. Circle height can adjust when bounds arrive; positions refer to model origin, not floor contact.
