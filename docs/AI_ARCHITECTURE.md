# AI Architecture Guide

**Lost Boy Scout Adventure** implements **classical game AI and intelligent-agent programming** in C# inside Unity `6000.3.10f1`. It does **not** use trained machine learning, reinforcement learning, neural networks, or large language models (LLMs).

> **Historical note:** Root [`SUMMARY.md`](../SUMMARY.md) describes the earlier 4-script FSM prototype (matching the separate [`LostBoyScoutAdventure`](https://github.com/YasasPasinduFernando/LostBoyScoutAdventure) repository). This document describes the canonical 34-script (`13,624` LOC) reactive Behaviour Tree implementation in `Assets/Scripts/`.

## 1. Behaviour Tree Runtime (`Assets/Scripts/AI/BehaviorTree.cs`)

Core node types in namespace `LostBoyScout.AI`:
- **`NodeStatus`**: `Success`, `Failure`, `Running`
- **`Selector`** *(reactive, non-latching)*: re-evaluates children left-to-right from index `0` every frame so high-priority threats or crises immediately pre-empt lower-priority tasks such as wandering.
- **`Sequence`** *(reactive)*: re-evaluates guards every frame; aborts cleanly the same frame a condition turns false.
- **`Inverter`**: flips `Success`/`Failure`, leaves `Running` unchanged.
- **`Cooldown`**: locks a child to `Failure` for `N` seconds after returning `Success`.
- **`ConditionLeaf` / `ActionLeaf`**: lambda-backed leaves.
- **`BTContext.PathBuilder`**: builds the live active node path string (e.g., `Root/Danger/WolfInDangerRange/RecordDanger/FleeSticky`) surfaced in `ScoutDebugPanel` and console logs.

## 2. Scout Priority Tree (`Assets/Scripts/AI/ScoutBrain.cs`)

`ScoutBrain.BuildRoot()` wires a 12-branch reactive `Selector`:

| Priority | Branch | Purpose |
|----------|--------|---------|
| 01 | `CriticalDanger` | Predator in kill range — record danger and sticky flee |
| 02 | `GoToExit` | Reach forest exit when safe or when acting as a survival lifeline |
| 03 | `HelicopterRescue` | Navigate to and hold inside pickup circle once rescue commits |
| 04 | `DangerShelterEscape` | Predator near and shelter within emergency range |
| 05 | `Danger` | Normal predator flee (bypassed for distant threats during crisis) |
| 06 | `HungerCrisis` | Starving (`< 40`): visible → memory → emergency global probe → crisis wander |
| 07 | `WaterCrisis` | Dehydrated (`< 40`): visible → memory → emergency global probe → crisis wander |
| 08 | `RecoverEnergy` | Brief idle rest stop when energy falls below recovery threshold |
| 09 | `HungerSeek` | Proactive foraging (`< 70`) |
| 10 | `WaterSeek` | Proactive hydration (`< 70`) |
| 11 | `Shelter` | Seek shelter during night/rain when not in hunger/water crisis |
| 12 | `Wander` | Default map-wide exploratory roaming |

## 3. Predator AI (`WolfBrain.cs`, `WolfAI.cs`, `LionAI.cs`)

- **`WolfBrain`** implements a 4-branch reactive `Selector`:
  1. `Catch` — distance `<= catchRange` triggers capture check (respecting shelter safety).
  2. `Chase` — directional vision cone OR omni-directional hearing fallback within `chaseRange` hysteresis, remembering last-seen position.
  3. `Investigate` — moves to last-seen coordinates until `investigateDuration` expires.
  4. `Roam` — patrol with optional bias toward last-seen coordinates and stuck recovery.
- **`LionAI`** (Level 2) **reuses `WolfBrain`** directly with its own tuned Inspector defaults (`160°` vision cone, `1.25×` night detection multiplier, shelter outer-avoidance buffer).

## 4. Partial Observability & Memory (`ScoutPerception.cs`, `ScoutMemory.cs`)

| Channel | Default Range / Arc | Weather / Time Modifier |
|---------|---------------------|-------------------------|
| Vision Cone | `7.0u`, `140°` arc | Night `×0.45`, Rain `×0.75` |
| Hearing Ring | `5.0u`, `360°` omni | Rain `×0.70` |
| Resource Smell | `4.0u`, `360°` omni | Weather-invariant (food, water, shelter, exit) |

Memory lists in `ScoutMemory.cs`:
- `dangerZones` — forgotten after `45s`, `3.0u` avoidance radius.
- `knownFood`, `knownWater`, `knownShelters`, `knownExits` — forgotten after `120s`.
- Nearby entries within `1.5u` (`mergeRadius`) are spatially merged to avoid duplicates.
- **`ForgetNear()` ghost-resource fix**: `ItemPickup.Consume()` removes consumed food/water coordinates immediately so the scout never loops back to an already-eaten item.

## 5. Steering & Known Limitations (`SteeringAgent.cs`)

- Arrival slow-down ring prevents target overshoot/bounce.
- World-bound clamping keeps agents inside playable map bounds.
- Sliding-window stuck detection (`0.25s` sampling) triggers edge-aware perpendicular nudges.
- Soft separation pushes overlapping agents apart.

### Known Engineering Limitations & Audit Notes
- **No A\* pathfinding:** Movement uses direct steering with stuck-recovery nudges rather than grid/navmesh obstacle avoidance.
- **Per-frame lookups:** `ItemPickup.Update()` calls `GameObject.FindGameObjectWithTag("Player")`, and `ScoutPerception` calls `FindObjectsByType<ItemPickup>()` multiple times per tick (acceptable at small coursework item counts; cacheable for larger maps).
- **Vision cone mesh allocation:** `ScoutVisionConeView.LateUpdate()` rebuilds mesh vertex/triangle arrays every frame and creates a runtime `Material` without an `OnDestroy()` cleanup hook.
- **Stale doc comments:** `ScoutAI.cs` header lists 7 branches (actual `ScoutBrain` has 12), and `ScoutDebugPanel.cs` header says `"Current FSM state"` while displaying `Active Node: scout.ActiveBTPath`.
- **Single-scene lifecycle:** Only `Assets/MainScene.unity` is enabled in `EditorBuildSettings.asset`; `GameManager.RestartGame()` resets `Time.timeScale = 1f` and reloads the scene cleanly.
