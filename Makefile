.PHONY: build run test clean
build:
	./tools/build.sh
run: build
	./run.sh --spin
test:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/CoreSmoke/CoreSmoke.csproj
clean:
	dotnet clean samples/StereoKit.Viewer/StereoKit.Viewer.csproj
.PHONY: bench
bench:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/SortBench/SortBench.csproj

.PHONY: quest-apk quest-install quest-start quest-legacy quest-push quest-log quest-stop
quest-apk:
	./tools/quest.sh build
quest-install:
	./tools/quest.sh install
quest-start:
	./tools/quest.sh start
quest-legacy:
	./tools/quest.sh legacy-start
quest-push:
	./tools/quest.sh push "$(MODEL)"
.PHONY: quest-push-scene quest-push-object
quest-push-scene:
	./tools/quest.sh push-scene "$(MODEL)"
quest-push-object:
	./tools/quest.sh push-object "$(MODEL)"
quest-log:
	./tools/quest.sh log
quest-stop:
	./tools/quest.sh stop

.PHONY: view-select-test
view-select-test:
	python3 tools/check-view-selection.py
	python3 tools/compare-view-selection.py

.PHONY: view-select-bench
view-select-bench:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tools/ViewSelectBench/ViewSelectBench.csproj -- "$(MODEL)" samples/ViewCheck/train.cameras.json 50000 3

.PHONY: dev6-launch-test
dev6-launch-test:
	python3 tools/check-dev6-launch.py

.PHONY: dev7-test
dev7-test: dev6-launch-test
	python3 tools/check-dev7-math.py

.PHONY: quest-live release-check
quest-live:
	./tools/quest.sh perf-start recommended

# Independent numerical oracle; actual C# parity is part of `make test`.
.PHONY: dev8-test
dev8-test: dev7-test
	python3 tools/check-dev8-math.py

release-check: test view-select-test dev8-test
	python3 tools/check-projection-math.py
	python3 samples/GLB/validate.py

.PHONY: quest-dynamic dynamic-test
quest-dynamic:
	@test -z "$(CAMERA)" || { echo "CAMERA is no longer supported; Screen Area is automatic." >&2; exit 2; }
	./tools/quest.sh dynamic-start "$(notdir $(MODEL))" "$(COUNT)" "$(RADIUS)" "$(SCALE)"

dynamic-test:
	python3 tools/check-quest-placement-push.py
	python3 tools/check-quest-default-launch.py
	python3 tools/check-dynamic-launch.py
	python3 tools/check-dynamic-math.py

release-check: dynamic-test library-build

.PHONY: library-build
library-build:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" build -c Release samples/StereoKit.LibraryHost/StereoKit.LibraryHost.csproj

# Offline animated sample playback, independent of the removed generator.
.PHONY: bundled-art-test
bundled-art-test:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/BundledArtSmoke/BundledArtSmoke.csproj -- samples/GLB

# CPU-only scene budgets, hand hit math and placement policy.
.PHONY: viewer-scene-test
viewer-scene-test:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/ViewerSceneSmoke/ViewerSceneSmoke.csproj

release-check: viewer-scene-test bundled-art-test

.PHONY: spz-test
spz-test:
	python3 tools/spz-fixtures.py generate test-logs/spz-fixtures
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/SpzSmoke/SpzSmoke.csproj -- test-logs/spz-fixtures

# SPZ release gates: independent fixtures and production load dispatch.
release-check: spz-test

.PHONY: remote-test quest-servers
remote-test:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/RemoteSmoke/RemoteSmoke.csproj
release-check: remote-test
quest-servers:
	./tools/quest.sh servers "$(CONFIG)"

.PHONY: object-experiment-test
object-experiment-test: object-experiment-settings-test test

.PHONY: object-experiment-settings-test
object-experiment-settings-test:
	python3 tools/check-object-experiment.py

release-check: object-experiment-settings-test

# PC-only image metrics and orchestration tests (mock renderer, no GPU).
.PHONY: object-quality-matrix-test
object-quality-matrix-test:
	python3 tools/check-object-quality-matrix.py

# CPU-only automation/report tests. C# parity runs in the existing CoreSmoke.
.PHONY: dev6-evaluation-test
dev6-evaluation-test:
	python3 tools/check-dev6-evaluate.py

# v0.2.3-dev7 offline report checks (distinct from historical v0.1.7 dev7-test).
.PHONY: dev7-evaluation-test
dev7-evaluation-test:
	python3 tools/check-dev7-evaluate.py

# v0.2.3-dev8 developer-only structure confidence evaluation.
.PHONY: dev8-evaluation-test
dev8-evaluation-test:
	python3 tools/check-dev8-evaluate.py

.PHONY: dev9-evaluation-test
dev9-evaluation-test:
	python3 tools/check-dev9-evaluate.py

.PHONY: dev10-evaluation-test
dev10-evaluation-test:
	python3 tools/check-dev10-evaluate.py

# v0.2.3 policy and developer automation regressions.
.PHONY: dev15-evaluation-test
dev15-evaluation-test:
	python3 tools/check-dev11-evaluate.py
	python3 tools/check-dev12-evaluate.py
	python3 tools/check-dev13-evaluate.py
	python3 tools/check-dev15-launch.py
release-check: dev15-evaluation-test

.PHONY: samples-build
samples-build:
	bash samples/build-examples.sh

release-check: samples-build

# Unity compatibility and local UPM packaging; actual Editor testing is separate.
.PHONY: unity-test unity-package
unity-test: spz-test
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/UnityCoreParity -- samples/GLB test-logs/spz-fixtures
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/UnityHubSmoke
	python3 tools/check-unity-install.py
	python3 tools/check-aiworld-unity-install.py
	python3 tools/check-unity-package.py
	python3 tools/check-summoning-math.py
	python3 tools/check-upm-git-tree.py

unity-package:
	python3 tools/unity-package.py

release-check: unity-test

.PHONY: apk-notices apk-notices-test
apk-notices:
	python3 tools/apk-notices.py
apk-notices-test:
	python3 tools/check-apk-notices.py
release-check: apk-notices-test

.PHONY: aiworld-test
aiworld-test:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/AIWorldSmoke
release-check: aiworld-test
