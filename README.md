# Lost Boy Scout Adventure

A Unity 2D top-down survival game built around **classical intelligent-agent programming** (reactive Behaviour Trees, partial observability, decaying spatial memory, steering, predator AI, dynamic weather/day-night cycles, and rescue mechanics).

> **Note:** This project uses classical game AI written in C# — **not** a trained machine learning, reinforcement learning, or generative AI/LLM model.

- **Engine:** Unity `6000.3.10f1` (Unity 6, Universal Render Pipeline 2D)
- **Language:** C# (34 scripts, 13,624 lines under `Assets/Scripts/`)
- **Academic Module:** CS6P05ES — Artificial Intelligence (Coursework 02)
- **Playable Build (Windows):** [`windows-build` release (`LostBoyScoutAdventure.zip`, 56.2 MB)](https://github.com/YasasPasinduFernando/LostBoyScoutAdventures/releases/tag/windows-build)
- **Case Study:** [portfolio.yasaboy.com/projects/lost-boy-scout/](https://portfolio.yasaboy.com/projects/lost-boy-scout/)
- **Earlier Prototype Repo:** [`LostBoyScoutAdventure`](https://github.com/YasasPasinduFernando/LostBoyScoutAdventure) (initial 4-script prototype)

## Project Context & Attribution

This project began around **February/March 2026** as an academic group project for the Artificial Intelligence module (`CS6P05ES`). Following practical scheduling difficulties during the final preparation stage, the module lecturer approved completing and submitting the coursework individually (submission deadline April 27, 2026; report signed May 7, 2026).

My main work covered Unity development, C# programming, the reactive Behaviour Tree agent architecture (`ScoutAI`, `ScoutBrain`), predator AI (`WolfAI`, `WolfBrain`, `LionAI`), perception/memory systems, world cycle and rescue logic (`GameManager`), UI/HUD overlays, user manual, and technical documentation.

## Repository Comparison

| Repository | Role | Scripts | AI Architecture |
|------------|------|---------|-----------------|
| **`LostBoyScoutAdventures`** (this repo) | Canonical final source + Windows release | 34 C# files (13,624 LOC) | Reactive Behaviour Trees |
| [`LostBoyScoutAdventure`](https://github.com/YasasPasinduFernando/LostBoyScoutAdventure) | Earlier prototype | 4 C# files | Simple FSM |

> **Important:** [`SUMMARY.md`](SUMMARY.md) in the root of this repository documents the **earlier 4-script FSM prototype** and does not reflect the final Behaviour Tree implementation in `Assets/Scripts/AI/`.

## Intelligent-Agent Architecture

### 1. Reactive Behaviour Tree Runtime (`Assets/Scripts/AI/BehaviorTree.cs`)
Every frame, the root `Selector` re-evaluates children left-to-right from index 0 (non-latching), allowing higher-priority threats or needs to pre-empt lower-priority actions such as wandering. Includes `Selector`, `Sequence`, `Inverter`, `Cooldown`, `ConditionLeaf`, `ActionLeaf`, and `BTContext.PathBuilder` for live debug path output (e.g., `Root/Danger/WolfInDangerRange/RecordDanger/FleeSticky`).

### 2. Scout Decision Hierarchy (`Assets/Scripts/AI/ScoutBrain.cs`)
12-branch root `Selector` priority order in `BuildRoot()`:
1. `CriticalDanger` — predator in kill range, immediate sticky flee
2. `GoToExit` — escape when exit is reachable or acts as a survival lifeline
3. `HelicopterRescue` — move to and hold inside the pickup ring once rescue commits
4. `DangerShelterEscape` — flee into nearby shelter when threatened
5. `Danger` — normal predator flee (bypassed for distant threats during hunger/water crisis)
6. `HungerCrisis` — starving (`< 40`): visible → memory → emergency probe → crisis wander
7. `WaterCrisis` — dehydrated (`< 40`): visible → memory → emergency probe → crisis wander
8. `RecoverEnergy` — brief rest recovery stop when energy is low
9. `HungerSeek` — proactive foraging (`< 70`)
10. `WaterSeek` — proactive hydration (`< 70`)
11. `Shelter` — seek shelter during night/rain when not in crisis
12. `Wander` — default exploration

### 3. Predators (`WolfAI.cs`, `WolfBrain.cs`, `LionAI.cs`)
- `WolfBrain` uses a 4-branch reactive `Selector`: `Catch` → `Chase` → `Investigate` → `Roam`, with omni-directional hearing fallback, night vision multiplier, chase-range hysteresis, patience/give-up cooldown, and last-seen investigation memory.
- `LionAI` (Level 2) reuses the shared `WolfBrain` core with a wider `160°` vision cone, `1.25×` night detection multiplier, and shelter outer-avoidance buffer.

### 4. Perception & Memory (`ScoutPerception.cs`, `ScoutMemory.cs`)
- **Vision cone:** `7.0u` base range, `140°` arc; modified by Night (`×0.45`) and Rain (`×0.75`).
- **Hearing ring:** `5.0u` omni-directional; modified by Rain (`×0.70`).
- **Resource smell:** `4.0u` weather-invariant short-range sense so the scout can locate nearby survival resources in night+rain.
- **Decaying memory:** 5 lists (`dangerZones` forgotten in `45s`, `knownFood` / `knownWater` / `knownShelters` / `knownExits` forgotten in `120s`), `1.5u` spatial merging, `3.0u` danger avoidance radius, and immediate `ForgetNear()` removal when pickups are consumed.

### 5. Movement & Known Limitations (`SteeringAgent.cs`)
- Arrival slow-down ring, world-bound clamping, sliding-window stuck detection, edge-aware perpendicular nudges, and soft agent separation.
- **Known limitation:** Full A\* obstacle-aware pathfinding is **not** implemented; movement uses steering with stuck recovery.

## Gameplay & Running

### Pre-built Windows Package
1. Download `LostBoyScoutAdventure.zip` (56.2 MB) from the [`windows-build` release](https://github.com/YasasPasinduFernando/LostBoyScoutAdventures/releases/tag/windows-build).
2. Extract the archive and run `LostBoyScoutAdventure.exe` alongside `UnityPlayer.dll` and `LostBoyScoutAdventure_Data/`.
3. Choose **Play (AI)** for autonomous Behaviour Tree evaluation or **Manual Play** (WASD / Arrow keys; Esc / P to pause).

### Opening in Unity
1. Install Unity **`6000.3.10f1`** via Unity Hub.
2. Open this repository folder as a Unity project and load `Assets/MainScene.unity`.

## Licensing Status

**Scoped MIT License (`LICENSE`)** applies to all original source code (`Assets/Scripts/**`) and custom shaders (`Assets/Shaders/**`), preserving attribution to `Yasas Pasindu Fernando and CS6P05ES Project Contributors`.

Third-party audio, stock images, bundled TextMesh Pro fonts, and the archived `windows-build` binary are **explicitly excluded** from the MIT license. See [`ASSETS_AND_LICENSING.md`](ASSETS_AND_LICENSING.md) for the complete breakdown.

For a clean **MIT-only source archive** with zero restricted assets, download `LostBoyScoutAdventure-Source-Scripts-MIT.zip` from the [`v1.0.0-source` release](https://github.com/YasasPasinduFernando/LostBoyScoutAdventures/releases/tag/v1.0.0-source).

## Documentation

- [AI Architecture Guide](docs/AI_ARCHITECTURE.md)
- [Wine & Proton Compatibility Notes](docs/WINE_PROTON_COMPATIBILITY.md)
- [Assets & Licensing Audit](ASSETS_AND_LICENSING.md)
- [Changelog](CHANGELOG.md)
- [Early Prototype Summary (`SUMMARY.md`)](SUMMARY.md) *(4-script FSM prototype)*

## Key Learning Outcomes
- Implementing a reactive, non-latching Behaviour Tree runtime with live path tracing.
- Designing partial observability with weather-dependent sensory degradation.
- Syncing spatial memory with dynamic world state (avoiding stale "ghost" resource loops).
- Balancing competing survival pressures (predator avoidance vs starvation/dehydration).
- Separating autonomous simulation logic from debug overlays and manual-play testing modes.
