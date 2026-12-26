.PHONY: build run test clean
build:
	./tools/build.sh
run: build
	./run.sh --spin
test:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/CoreSmoke/CoreSmoke.csproj
clean:
	dotnet clean samples/Viewer/Viewer.csproj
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
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" build -c Release samples/LibraryHost/LibraryHost.csproj

# GaussianArt is opt-in; existing build/run/Quest paths remain unchanged.
.PHONY: gaussianart-build gaussianart-test gaussianart-generate gaussianart-demo gaussianart-sample2 gaussianart-demo2
ART_SAMPLE ?= sample1
ART_OUTPUT ?= samples/GaussianArt/output/$(if $(filter sample2 nembutsu namuamidabutsu nembutsu-ring,$(ART_SAMPLE)),magic-circle-namuamidabutsu,magic-circle).glb
ART_SPACING ?= 0.012
ART_MAX ?= 20000
ART_FLAGS ?=
gaussianart-build:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" build -c Release samples/GaussianArt/GaussianArt.csproj

gaussianart-test:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/GaussianArtSmoke/GaussianArtSmoke.csproj

gaussianart-generate: gaussianart-build
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --no-build --project samples/GaussianArt/GaussianArt.csproj -- generate "$(ART_OUTPUT)" --sample "$(ART_SAMPLE)" --spacing "$(ART_SPACING)" --max "$(ART_MAX)" $(ART_FLAGS)

gaussianart-demo: build gaussianart-generate
	./run.sh "$(ART_OUTPUT)" --max "$(ART_MAX)" --size 1.2 --radius 3 --controls


gaussianart-sample2:
	$(MAKE) gaussianart-generate ART_SAMPLE=sample2 ART_OUTPUT=samples/GaussianArt/output/magic-circle-namuamidabutsu.glb

gaussianart-demo2: build gaussianart-sample2
	./run.sh samples/GaussianArt/output/magic-circle-namuamidabutsu.glb --max "$(ART_MAX)" --size 1.2 --radius 3 --controls

# CPU-only scene budgets, hand hit math and placement policy.
.PHONY: viewer-scene-test
viewer-scene-test:
	@d=$${DOTNET:-dotnet}; if ! command -v "$$d" >/dev/null; then d="$$HOME/.dotnet/dotnet"; fi; "$$d" run -c Release --project tests/ViewerSceneSmoke/ViewerSceneSmoke.csproj

release-check: viewer-scene-test gaussianart-test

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
