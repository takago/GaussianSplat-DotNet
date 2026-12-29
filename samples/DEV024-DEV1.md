# v0.2.4-dev1: sample-first development

Base: published GaussianSplat-DotNet v0.2.3; intended to apply to the current main
including the documentation-only update after the tag. Compatible Hub: v0.7.1.

This replacement patch adds the six examples with dependency-prefixed names.
It also includes a one-time migration of the existing Viewer, Viewer.Android and
LibraryHost folders/projects. Run from a clean checkout after applying the patch:

```sh
python3 tools/rename-sample-projects.py
git diff HEAD --stat
git add -A
git commit -m "Name existing StereoKit sample projects consistently"
```

The migration preserves application IDs, APK names, executable assembly names and
rendering behavior. It updates tracked source/build/documentation references.
The existing library code remains unchanged. The six examples demonstrate the existing API rather than
introduce a new renderer abstraction. Basic has no graphics dependency. The five
rendering samples share a small host and use the existing shader. Hub and TextTo3D
share runtime configuration and signed retrieval. TextTo3D uses the published generation
REST endpoints; no server-side changes, no direct LLM calls, no hardcoded keys.

First-stage boundaries: CLI prompts, desktop simulator/OpenXR, no extra APK, no new
NuGet publication, no new library public API or shader migration. Generation polling
cancellation is local only. The existing fixed renderer does not implement IDisposable;
this patch follows existing CompleteSort behavior and does not claim to fix resource
ownership. The next stage should be informed by actual sample build/run results, with
particular attention to Linux/Android shader packaging and a minimal in-window prompt UI.

Validation: patch authoring environment did not have .NET SDK, GitHub clone connectivity,
StereoKit hardware or access to a test Hub. The patch is source-reviewed against the public
APIs and should be built on the developer's system before any release. Existing version and
release policy are deliberately unchanged (only sample paths in scripts are updated); this is not a release candidate.
