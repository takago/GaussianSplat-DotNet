# Remote content — v0.2.0 integration guide

> Historical release documentation. For the current Hub v0.7.10+ contract and profile setup, see [Hub setup](../samples/README.md#hub-setup--hubの接続設定). Do not use the legacy content-signature settings below with the current client.

Base: released v0.1.9 `71b23ba9daa619a4ec3ad81dfe4a404035fd4f1c`. Companion: GaussianSplat-Server v0.1.0 (`/v1` API). No changes to shaders, projection, sorting, prediction, selection, GaussianArt, normalization or existing local model formats. The implementation originated in dev1. Final version 0.2.0 uses Android versionCode 21 and APK `dist/GaussianSplat-Viewer-v0.2.0-arm64.apk`. See the [release checklist](V020-RELEASE-CHECK.md).

## Start with a trusted local network

Run the existing Server in its Python environment. If not already running, for Linux only use `make run` (localhost). For a Quest on the same isolated, trusted LAN, explicitly bind the server to the LAN address (or all interfaces if needed) and restrict the port at the firewall. Do **not** expose plaintext HTTP to the Internet. Prefer a valid HTTPS reverse proxy in production. For temporary testing without transmitting an administrator API key, use `GS_PUBLIC_READ=1` (all content is then public to reachable clients; upload/delete still need the administrator key). Stop/restart the running server to change these settings.

```bash
# In GaussianSplat-Server, with its venv active, after stopping previous server
set -a; source .env; set +a
GS_PUBLIC_READ=1 python -m uvicorn server.main:create_app --factory --host 0.0.0.0 --port 8000 --workers 1
```

Register test Scene/Object via the management page (SPZ and animated Gaussian GLB); ensure the camera sidecar is in RDF. Export the **public** signing key on the trusted server host, using the actual GS_DATA_DIR (default `data`). Never copy the private key to Viewer.

```bash
# On server host
openssl pkey -in "${GS_DATA_DIR:-data}/signing-key.pem" -pubout > "$HOME/Downloads/gsplat-public.pem"
```

In DotNet, generate one trusted server profile (replace LAN IP with actual host address). For localhost/Linux use `http://127.0.0.1:8000`. For Quest use the LAN IP/DNS, not localhost. The PEM must have been obtained through a trusted channel. For a valid HTTPS server, use `https://...` and omit `--insecure-http`; `--ignore-tls` is an explicit development-only option. If reads require authentication, `--ask-key` prompts without echo; the Server v0.1.0 key currently grants administration, not read-only scope. Avoid sending it over HTTP or unverified TLS. Use no API key in public-read test profiles.

```bash
python3 tools/server-profile.py http://192.168.1.100:8000 \
  --name Lab --public-key "$HOME/Downloads/gsplat-public.pem" \
  --signature required --insecure-http --output "$HOME/Downloads/servers.json"
```

`--append` adds another profile. Profile file is an array; never commit it. On Linux place it beside the chosen dynamic settings file (default `$XDG_DATA_HOME/GaussianSplat-DotNet/servers.json` or `~/.local/share/GaussianSplat-DotNet/servers.json`, using .NET LocalApplicationData). Or copy it into the model directory and choose Import in the Viewer. On Quest `make quest-servers CONFIG=...` stages it in the app-specific external models directory; choose Import explicitly (replaces stored profiles). After importing, delete that external copy if it contains credentials. Internally profile settings and cache live beside the existing private dynamic quality settings. API keys are plaintext in the local profile, not encrypted/Android Keystore; use trusted devices and no admin key for ordinary clients. Neither key nor TLS bypass is automatically adopted from server responses.

## Tests and Linux

```bash
make remote-test
make release-check
make build
# CLI (no StereoKit initialization) — list or download+parse one item
DOTNET=dotnet # use $HOME/.dotnet/dotnet if not on PATH
"$DOTNET" run -c Release --project tools/ServerClient -- "$HOME/Downloads/servers.json" /tmp/gsplat-client-test scene
"$DOTNET" run -c Release --project tools/ServerClient -- "$HOME/Downloads/servers.json" /tmp/gsplat-client-test scene REPLACE_WITH_UUID
# repeat last command: cached=True, rehashed rather than re-downloaded
./run.sh --server-viewer --models "$HOME/Downloads/gsplat-models"
```

Create the model directory and put `servers.json` there for the Import button, or add a profile through UI. The ordinary Linux Viewer and existing `--dynamic` launch paths are unchanged unless `--server-viewer` is specified. The new Linux mode uses the same unified panel as Quest. Select Scene/Add Object > Server models > Import servers.json (replace) or Add server > Test connection > Search / refresh > choose result. Optional thumbnail preview downloads only on selection; Download model verifies detail and every asset, then opens existing placement confirmation. Server list is six items per page; labels show trust status. UI input can edit URL, API key, TLS/HTTP and signature mode; trusted PEM is imported via profile file rather than typed in XR. No automatic key download or trust-on-first-use. On startup no remote requests until explicitly selected. To switch server use Next server. No automatic refresh or background download. Cancellation or closing panel cancels pending operation. Existing models remain displayed during download and decode.

## Quest

```bash
make quest-apk
make quest-install
make quest-servers CONFIG="$HOME/Downloads/servers.json"
make quest-start
```

Select Scene > Server models > Import servers.json (replace) > Test connection > Search / refresh. Select the model, download, then Load Scene. Repeat with Add Object, including an animated GLB. Use the same server with valid TLS or self-signed certificate and explicit Verify TLS OFF only on a development network. Check `make quest-log`. Existing local files, presets, passthrough, grab and animation are unchanged; no retransfer or uninstall necessary. Cleartext transport is enabled at the Android manifest level for test networks, but this client blocks HTTP unless the selected profile explicitly allows it. The TLS callback is per client and never global. Confirm on actual Android runtime; not verified here.

## Security and cache

- Required rejects absent or invalid signature; Optional permits absent but rejects invalid or unknown key; Disabled skips JWS and still verifies size/digest (not authenticity). ES256 verifies exact compact JWS header/payload bytes, P1363 64-byte signature, pinned SPKI SHA-256 `kid`, duplicate JSON names and envelope consistency. Reject other algorithms, unexpected role, mismatching identity, unsupported coordinate frame, count and asset sizes. Fetch only known collection, UUID, asset routes from configured base; reject redirects. Bound list JSON to 1 MiB, asset to 256 MiB (camera 4 MiB, thumbnail 8 MiB); timeouts 30 s JSON/10 min asset. Use TLS validation in production; signing cannot protect API keys over unauthenticated TLS/HTTP. Signature does not prove that an asset is harmless; rely on existing model loader and server validator for geometry, and do not accept arbitrary untrusted servers in sensitive environments. Thumbnail preview checks PNG signature/IHDR and 512x512 bounds before native decoder; not a full PNG validator.
- Cache path uses server URL hash, collection, UUID, revision and manifest SHA-256; all files are fixed-name, rehashed before a cache hit; camera resides beside SPZ as `model.cameras.json`. Staging is separate and renamed atomically only after hashes/lengths match; failed downloads clean staging. Extra files in cache set rejected; invalid existing cache must be removed manually. On crash partial directories can remain. No total cache quota/eviction, offline catalogue or offline trust, revocation/freshness/rollback protection, range-resume, automatic cache repair, scoped reader key, encrypted credential storage or direct URL loading yet. Cache hits currently need server catalogue/detail access. Do not treat a signed older revision as proof of freshness.
- A signed model is not proof of safe geometry. The existing viewer loader still decodes and checks model data before committing a rendering session. A failed decode can leave a cached, hash-correct but unsupported asset; user can remove it. Initial compatibility only with v0.1.9 server-supported extension-free SPZ and Gaussian GLB subset. No higher SH rendering or new rendering code.

## Verification scope

The archived v0.1.8 plus all three published v0.1.9 patches were reapplied locally, and GitHub main/tag checked. Python actual-server fixture created and signature verified; source includes C# tests of Python-produced signed payload, transport, cache/tamper, redirect and cancellation, and existing SPZ decode. Local environment lacks .NET SDK and Android workload; C# build/tests and the final release APK cannot be executed here. The developer confirmed remote download and display on Quest using dev1; a high-density Object was reported sparse relative to SuperSplat. No controlled quality comparison or separate real-device cache/signature/GLB result was supplied. Complete the release checklist on the target system. Docker verification remains separate.
