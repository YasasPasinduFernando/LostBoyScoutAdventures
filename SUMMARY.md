********# Lost Boy Scout Adventure — Codebase Summary

A simple Unity 2D top-down survival game where an AI-controlled boy scout must survive in a forest, avoid wolves, manage hunger/water/energy, and either reach the exit or get rescued by a helicopter.

---

## Table of Contents

1. [Project Structure](#project-structure)
2. [High-Level Architecture](#high-level-architecture)
3. [Scripts Overview](#scripts-overview)
4. [Detailed Script Documentation](#detailed-script-documentation)
   - [ScoutAI.cs](#1-scoutaics)
   - [WolfAI.cs](#2-wolfaics)
   - [ItemPickup.cs](#3-itempickupcs)
   - [GameManager.cs](#4-gamemanagercs)
5. [Tags Reference](#tags-reference)
6. [Unity Setup Checklist](#unity-setup-checklist)
7. [Gameplay Flow](#gameplay-flow)
8. [Extension Ideas](#extension-ideas)

---

## Project Structure

```
LostBoyScoutAdventure/
├── Assets/
│   ├── Scenes/              Unity scenes
│   ├── Scripts/             All C# game scripts
│   │   ├── ScoutAI.cs          Scout's finite state machine AI
│   │   ├── WolfAI.cs           Wolf patrol + chase AI
│   │   ├── ItemPickup.cs       Food / Water pickup handler
│   │   └── GameManager.cs      Day/night, rain, rescue, win/lose
│   ├── Sprites/             Sprite assets (images)
│   ├── Prefabs/             Reusable prefabs (Scout, Wolf, Food...)
│   ├── UI/                  UI-related assets
│   └── Settings/            URP render settings
├── Packages/
├── ProjectSettings/
└── SUMMARY.md               (this file)
```

---

## High-Level Architecture

```
┌─────────────────────────────────────────────────────────┐
│                     GameManager                         │
│  ┌─────────────────────────────────────────────────┐    │
│  │  - Day/Night cycle timer                        │    │
│  │  - Rain random events                           │    │
│  │  - Helicopter rescue chance                     │    │
│  │  - Win / Lose state                             │    │
│  │  - UI text updates (TextMeshPro)                │    │
│  └─────────────────────────────────────────────────┘    │
└────────────────────┬────────────────────────────────────┘
                     │ (read isNight, win, lose)
                     │ (call TriggerWin / TriggerLose)
                     ▼
     ┌────────────────────────────────────────────┐
     │               ScoutAI (Player)             │
     │  FSM: Idle / Explore / SearchFood /        │
     │       SearchWater / EscapeDanger /         │
     │       GoToShelter / GoToExit / Win / Lose  │
     │  Stats: hunger, water, energy (0-100)      │
     └────────────────────────────────────────────┘
                     ▲       ▲           ▲
                     │       │           │
        ┌────────────┘       │           └─────────────┐
        │                    │                         │
┌───────┴──────┐    ┌────────┴────────┐     ┌──────────┴──────┐
│   WolfAI     │    │   ItemPickup    │     │  Shelter / Exit │
│  Patrol      │    │  Food / Water   │     │  (tagged only,  │
│  Chase       │    │  restores stats │     │  no script)     │
└──────────────┘    └─────────────────┘     └─────────────────┘
```

---

## Scripts Overview

| Script | Attached To | Purpose |
|--------|-------------|---------|
| `ScoutAI.cs` | Scout GameObject (tag: `Player`) | AI brain — decides what the scout does each frame |
| `WolfAI.cs` | Wolf GameObject (tag: `Wolf`) | Patrol + chase enemy |
| `ItemPickup.cs` | Food/Water GameObjects (tag: `Food`/`Water`) | Restores stats on pickup |
| `GameManager.cs` | Empty GameObject named `GameManager` | Global world state, win/lose, UI |

---

## Detailed Script Documentation

### 1. `ScoutAI.cs`

**Location:** `Assets/Scripts/ScoutAI.cs`

The scout is controlled by a **Finite State Machine (FSM)** that re-evaluates its state every frame based on survival stats and the surrounding world.

#### States (enum `State`)

| State | Trigger | Behaviour |
|-------|---------|-----------|
| `Idle` | Default initial state | Do nothing |
| `Explore` | No urgent need | Wander to random points within `exploreRadius` |
| `SearchFood` | `hunger < hungerLowThreshold` | Move to nearest `Food` object |
| `SearchWater` | `water < waterLowThreshold` | Move to nearest `Water` object |
| `EscapeDanger` | Wolf within `dangerRange` | Move **away** from the wolf |
| `GoToShelter` | `gameManager.isNight == true` | Move to nearest `Shelter` |
| `GoToExit` | Exit within `exitDetectRange` **AND** all stats > `statsSafeThreshold` | Move to nearest `Exit` |
| `Win` | Reached exit / rescued | Stop moving |
| `Lose` | Any stat hit 0 | Stop moving |

#### Priority order (highest → lowest)

`EscapeDanger` > `SearchFood` > `SearchWater` > `GoToShelter` > `GoToExit` > `Explore`

#### Public Inspector fields

```csharp
[Header("Survival Stats (0 - 100)")]
public float hunger = 100f;
public float water  = 100f;
public float energy = 100f;

[Header("Drain Rates (per second)")]
public float hungerDrain = 1.5f;
public float waterDrain  = 2.0f;
public float energyDrain = 0.5f;

[Header("Thresholds")]
public float hungerLowThreshold = 40f;
public float waterLowThreshold  = 40f;
public float statsSafeThreshold = 50f;

[Header("Movement")]
public float moveSpeed     = 3f;
public float arriveDistance = 0.2f;

[Header("Danger")]
public float dangerRange = 4f;

[Header("Exit")]
public float exitDetectRange = 8f;

[Header("Explore")]
public float exploreRadius    = 5f;
public float exploreChangeTime = 3f;

[Header("Game Manager")]
public GameManager gameManager;
```

#### Key methods

| Method | Purpose |
|--------|---------|
| `Start()` | Caches GameManager reference, picks initial explore target |
| `Update()` | Checks game over → updates stats → decides state → executes state |
| `UpdateStats()` | Drains hunger/water/energy based on `Time.deltaTime` |
| `DecideState()` | FSM transition logic (priority list above) |
| `ExecuteState()` | Runs behaviour for the currently active state |
| `MoveToward(Vector2)` | `Vector2.MoveTowards`-based movement helper |
| `FindNearestWithTag(string)` | Returns closest GameObject with given tag |
| `OnTriggerEnter2D` | Handles Shelter entry, Exit win condition |
| `OnTriggerStay2D` | Restores energy while overlapping `Shelter` |
| `OnDrawGizmosSelected` | Visualises danger/exit/explore ranges in Scene view |

#### Trigger interactions

| Touching object | Result |
|-----------------|--------|
| `Food` (has `ItemPickup`) | Restores hunger, food is destroyed |
| `Water` (has `ItemPickup`) | Restores water, item is destroyed |
| `Shelter` | Restores +10 energy/sec while overlapping |
| `Exit` (with safe stats) | Calls `gameManager.TriggerWin()` |

#### Requirements

- `Rigidbody2D` (added automatically via `[RequireComponent]`)
  - `Gravity Scale = 0`
  - `Freeze Rotation Z = true`
- `Collider2D` (non-trigger, e.g. `CircleCollider2D`)
- Tag: `Player`

---

### 2. `WolfAI.cs`

**Location:** `Assets/Scripts/WolfAI.cs`

A simple two-state enemy: **Patrol** → **Chase** → back to **Patrol**.

#### States

| State | Meaning |
|-------|---------|
| `Patrol` | Wander around `homePosition` (the wolf's spawn point), waiting a bit at each patrol target |
| `Chase` | Move straight toward the scout |

#### Transitions

- **Patrol → Chase:** Scout enters `detectionRange`
- **Chase → Patrol:** Scout leaves `chaseRange` (must be > `detectionRange` to avoid flicker)

#### Public Inspector fields

```csharp
[Header("Ranges")]
public float patrolRange    = 4f;    // radius around home for random patrol targets
public float detectionRange = 5f;    // "I see the scout!"
public float chaseRange     = 8f;    // "I lost them..."

[Header("Movement")]
public float moveSpeed = 2.5f;       // slower than scout for fairness

[Header("Patrol Timing")]
public float arriveDistance = 0.2f;
public float patrolWaitTime = 1.5f;
```

#### Key methods

| Method | Purpose |
|--------|---------|
| `Start()` | Records `homePosition`, caches scout reference |
| `Update()` | FSM update loop |
| `DecideState()` | Patrol ↔ Chase transitions based on distance |
| `DoPatrol()` | Wander around home with wait pauses |
| `DoChase()` | `MoveTowards` the scout |
| `PickNewPatrolTarget()` | Random point inside `patrolRange` around `homePosition` |
| `OnDrawGizmosSelected` | Visualises patrol/detection/chase circles |

#### Requirements

- `Collider2D`
- Tag: `Wolf`
- Scout must be tagged `Player`

#### Balance tip

Always keep `chaseRange > detectionRange`. Otherwise the wolf detects, immediately gives up, then re-detects next frame → flicker.

---

### 3. `ItemPickup.cs`

**Location:** `Assets/Scripts/ItemPickup.cs`

A generic pickup that works for **both Food and Water** items.

#### Enum

```csharp
public enum PickupType { Food, Water }
```

#### Public Inspector fields

```csharp
public PickupType pickupType = PickupType.Food;
[Range(0f, 100f)]
public float restoreAmount = 40f;
```

#### Behaviour

When the scout (tag = `Player`) enters the trigger:

1. Grabs the `ScoutAI` component on the scout.
2. If `pickupType == Food` → `scout.hunger += restoreAmount` (clamped 0–100).
3. If `pickupType == Water` → `scout.water += restoreAmount` (clamped 0–100).
4. `Destroy(gameObject)` → pickup disappears.

#### Requirements

- `Collider2D` with **Is Trigger = true**
- Tag: `Food` or `Water`

---

### 4. `GameManager.cs`

**Location:** `Assets/Scripts/GameManager.cs`

The world controller. Singleton-style (one per scene). Uses **TextMeshPro** for UI.

#### Systems

##### (a) Day / Night Cycle

```csharp
public float dayDuration   = 30f;
public float nightDuration = 15f;
public bool  isNight       = false;
```

A timer flips `isNight` between day and night. `ScoutAI` reads this to decide when to go to a `Shelter`.

##### (b) Random Rain Events

```csharp
public bool  rainEnabled       = true;
public float rainStartChance   = 0.2f;   // per check
public float rainCheckInterval = 10f;    // seconds
public float rainDuration      = 8f;
public bool  isRaining;                  // read-only runtime value
```

Every `rainCheckInterval` seconds, roll a dice. If `< rainStartChance`, start raining for `rainDuration` seconds. `isRaining` can be used later for particle effects or stat modifiers.

##### (c) Helicopter Rescue

```csharp
public float rescueUnlockTime    = 45f;  // survive this long first
public float rescueChance        = 0.1f;
public float rescueCheckInterval = 15f;
```

After the scout has survived for `rescueUnlockTime` seconds, a check happens every `rescueCheckInterval`. On success → `WinGame("A helicopter rescued the scout!")`.

##### (d) Win / Lose API

```csharp
public bool win;
public bool lose;

public void WinGame(string reason);   // sets win=true, updates UI
public void LoseGame(string reason);  // sets lose=true, updates UI

// Backward-compat wrappers used by ScoutAI:
public void TriggerWin();
public void TriggerLose();
```

Once a game ends (`win || lose`), all systems freeze.

##### (e) TextMeshPro UI references (all optional)

```csharp
public TextMeshProUGUI dayNightText;  // "Day" / "Night"
public TextMeshProUGUI stateText;     // "Day | Raining | Rescue possible"
public TextMeshProUGUI resultText;    // "YOU WIN!\n..." or "GAME OVER\n..."
```

If a reference is `null`, that label simply isn't updated — the rest of the game still works.

#### Key methods

| Method | Purpose |
|--------|---------|
| `Start()` | Initialises timers, clears result text |
| `Update()` | Early-out on game end, ticks all subsystems |
| `UpdateDayNight()` | Flips `isNight` when cycle timer expires |
| `UpdateRain()` | Rolls for rain, counts down active rain |
| `UpdateRescue()` | Rolls for helicopter after unlock time |
| `WinGame(reason)` | Sets `win = true`, logs + UI |
| `LoseGame(reason)` | Sets `lose = true`, logs + UI |
| `UpdateUI()` | Pushes current values to TMP texts |

#### Dependencies

- `using UnityEngine.UI;` (legacy — currently only referenced for compilation consistency)
- `using TMPro;` (required for TextMeshPro)
- Requires **TMP Essentials** imported via `Window > TextMeshPro > Import TMP Essential Resources`

---

## Tags Reference

Create these in **Edit → Project Settings → Tags and Layers**:

| Tag | Used By | Purpose |
|-----|---------|---------|
| `Player` | `ScoutAI` on Scout | `WolfAI` finds the scout with this tag |
| `Food` | Apple/berry/etc. | `ScoutAI.SearchFood` looks for this tag |
| `Water` | Pond/river/etc. | `ScoutAI.SearchWater` looks for this tag |
| `Wolf` | Wolf object | `ScoutAI.EscapeDanger` detects this tag |
| `Shelter` | Tent/cave | `ScoutAI.GoToShelter` uses this (night only) |
| `Exit` | Gate/border | `ScoutAI.GoToExit` uses this |

> `Player` is a Unity default tag — no need to create it.

---

## Unity Setup Checklist

### Scene hierarchy (example)

```
Scene
├── Main Camera
├── GameManager                 (empty + GameManager.cs)
├── Canvas                      (Scale With Screen Size)
│   ├── DayNightText            (TextMeshPro)
│   ├── StateText               (TextMeshPro)
│   └── ResultText              (TextMeshPro)
├── EventSystem                 (auto-created with Canvas)
├── Scout                       (tag: Player)
│   ├── Rigidbody2D (gravity 0, freeze rotation Z)
│   ├── Collider2D (not trigger)
│   └── ScoutAI component
├── Wolf                        (tag: Wolf)
│   ├── Rigidbody2D (gravity 0)
│   ├── Collider2D
│   └── WolfAI component
├── Apple                       (tag: Food,  ItemPickup type=Food, trigger ✓)
├── Pond                        (tag: Water, ItemPickup type=Water, trigger ✓)
├── Tent                        (tag: Shelter, trigger ✓)
└── Gate                        (tag: Exit,    trigger ✓)
```

### Step-by-step

1. Create all required **Tags** (see table above).
2. Create `GameManager` empty GameObject → attach `GameManager.cs`.
3. Create `Canvas` (UI → Canvas).
4. Add 3× `Text - TextMeshPro` children → name them `DayNightText`, `StateText`, `ResultText`.
5. Click **Import TMP Essentials** when prompted.
6. On `GameManager`, drag the 3 TMP texts into the UI fields.
7. Create `Scout` → add `Rigidbody2D` (gravity 0, freeze Z), `Collider2D`, tag = `Player`, attach `ScoutAI.cs`.
8. Create `Wolf` → similar components, tag = `Wolf`, attach `WolfAI.cs`.
9. Create food/water/shelter/exit objects with correct tags + triggers.
10. On food/water objects, attach `ItemPickup.cs` and set the `PickupType` in the Inspector.
11. Press **Play ▶**.

---

## Gameplay Flow

```
1. Scout starts with hunger=100, water=100, energy=100.
2. Stats drain every frame.
3. Scout explores by default.
4. When hunger drops below 40 → finds nearest Food → eats it.
5. When water drops below 40 → finds nearest Water → drinks.
6. When a Wolf gets within 4 units → Scout flees opposite direction.
7. At night (GameManager.isNight=true) → Scout heads to Shelter, rests (energy regenerates).
8. When ALL stats > 50 AND Exit is within 8 units → Scout heads to Exit.
9. On touching Exit with safe stats → WIN.
10. Any stat hitting 0 → LOSE.
11. After surviving 45 seconds → helicopter rescue chance ticks (10% every 15s).
12. Rain events happen randomly but currently don't affect gameplay (yet).
```

---

## Extension Ideas

Things you can add next:

- **Visual day/night:** A `DayNightVisual.cs` script that tints the camera's background or fades a dark overlay when `isNight`.
- **Rain particles:** A ParticleSystem enabled/disabled based on `GameManager.isRaining`.
- **Rain affects stats:** Speed up `waterDrain` reduction or slow `moveSpeed` while raining.
- **Health bars UI:** Three TMP sliders or bar fill images bound to `scout.hunger`, `scout.water`, `scout.energy`.
- **Multiple wolves:** Duplicate the Wolf prefab — each keeps its own `homePosition`.
- **Sound effects:** Add `AudioSource` components and play clips on pickups, wolf spotted, win, lose.
- **Scene restart:** Add a "Restart" button on game over that calls `SceneManager.LoadScene(0)`.
- **Scoring:** Track how many items collected, time survived, etc.
- **Pathfinding:** Replace `MoveTowards` with Unity NavMesh or A* for obstacle avoidance.

---

## File Line Counts (as written)

| File | Lines | Size |
|------|-------|------|
| `ScoutAI.cs` | ~370 | 13.3 KB |
| `GameManager.cs` | ~270 | 8.0 KB |
| `WolfAI.cs` | ~195 | 6.2 KB |
| `ItemPickup.cs` | ~50 | 1.7 KB |
| **Total** | **~885 lines** | **~29 KB** |

---

**Game:** Lost Boy Scout Adventure
**Engine:** Unity 2D (URP)
**Language:** C#
**UI:** TextMeshPro
**Generated:** 2026-04-23

---

# Distinction-Level Upgrade (2026-04-22)

This section documents the intelligent-agent enhancements added on top
of the prototype. The goal is to make the scout feel like a real
autonomous agent: it **perceives**, **remembers**, **decides**, and
**adapts**.

## New scripts

| Script | Purpose |
|--------|---------|
| `ScoutMemory.cs` | Learning system. Stores danger zones + known food / water / shelter / exit locations with decay and merging. Drives flee target selection and resource return-trips. |
| `ScoutPerception.cs` | Real-world physics indicator. Vision **cone** (angle + range) + omni-directional **hearing**. Night reduces vision; rain reduces both vision and hearing. |
| `ScoutDebugPanel.cs` | On-screen AI reasoning panel (TextMeshPro). Shows current state, reason, target, stats, environment flags, perception ranges, and memory counters. |
| `GameRestartButton.cs` | Tiny helper that wires any UI Button to `GameManager.RestartGame()`. |

## Updated scripts

### `ScoutAI.cs` — now an intelligent-agent FSM

- `[RequireComponent]` on `ScoutMemory` and `ScoutPerception` — automatically present on every scout.
- Uses **perception** for all targets (`FindNearestVisibleWithTag` / `FindNearestSensedWithTag`) instead of omniscient `FindGameObjectsWithTag`.
- Uses **memory** as a fallback: "If I can't see a shelter, do I *remember* one?"
- LEARNING entry points clearly marked:
  - `memory.RecordDanger(...)` inside every `EscapeDanger` transition.
  - `memory.RememberShelter / RememberExit` inside `OnTriggerEnter2D`.
  - `RecordVisibleResourcesToMemory()` runs every frame — anything in the vision cone is remembered.
- **Memory-aware flee:** `ChooseFleeTarget` now penalises flee candidates that are inside a known danger zone (scout won't run back into the wolf's old territory).
- **Weather affects stats:** `rainEnergyDrainMultiplier`, `rainWaterDrainMultiplier`.
- **Weather + fatigue affect speed:** `GetEffectiveMoveSpeed` applies rain, night, and low-energy multipliers.
- **FSM stability:** minimum state duration cooldown on non-critical transitions (`minStateDuration`) kills jitter. Critical states (EscapeDanger, GoToExit) bypass the cooldown.
- Decision reason + target name exposed (`CurrentReason`, `CurrentTargetName`, `DangerDetected`) for the debug panel.
- Stat-zero lose now reports *which* stat failed (`starvation` / `dehydration` / `exhaustion`).

### `WolfAI.cs` — smarter predator

- New state **`Investigate`** — wolf walks to last seen scout position instead of forgetting instantly.
- **Vision cone** (`visionAngle`) with facing direction derived from movement; the scout can now sneak around behind the wolf.
- **Night vision** multiplier — wolf senses slightly farther after dark (raises tension).
- **Speed jitter** per patrol leg → unpredictability.
- Wait time randomised by ±30%.

### `GameManager.cs` — restart + unpredictability

- `RestartGame()` reloads the current scene.
- `ShowGameOverPanel()` reveals an optional panel when the game ends.
- Auto-wires a `restartButton` in `Start()` if one is assigned.
- `randomiseTimings` applies a jitter (±`timingJitter`) to day/night/rain/rescue timings so no two runs are identical.
- Result text uses TMP rich-text colour for better readability.

### `ItemPickup.cs`

- On food/water pickup, calls `memory.RememberFood` / `RememberWater` so the scout remembers the spot even after the object is consumed.

## How each distinction criterion is now demonstrated

| Criterion | Where to point in viva |
|-----------|------------------------|
| **Perception** | Yellow vision cone gizmo on scout and orange cone on wolf; cyan hearing ring. |
| **Decision making** | `ScoutAI.DecideState` with 8 prioritised branches and cooldown. |
| **Searching / path behaviour** | Explore's 4-sample danger-aware target picker + memory-based return trips. |
| **Learning** | `ScoutMemory` lists visibly grow in the Inspector; red danger circles appear in Scene view. |
| **State-based behaviour** | `currentState` visible in Inspector + shown live in the debug panel. |
| **Real-world physics** | Night shrinks vision; rain shrinks vision + hearing, slows movement, drains energy faster. |
| **Alternative outcomes** | Wolf catch / stat-zero (3 sub-reasons) / exit reach / helicopter rescue / timing jitter. |
| **Professionalism** | Debug panel + game-over panel + restart button + stat sliders + coloured result text. |

## Inspector setup checklist (after pulling)

1. **Scout GameObject** — `ScoutAI` will auto-add `ScoutMemory` and `ScoutPerception`. Expand them to tune vision / hearing / memory decay.
2. **Canvas**
   - Add a Panel for `gameOverPanel` (initially disabled). Put the `resultText` (TMP) and a `Button - TextMeshPro` inside. Drag both into `GameManager.gameOverPanel` and `GameManager.restartButton`.
   - Alternatively, attach `GameRestartButton.cs` to any Button and you're done.
   - Create a `TextMeshProUGUI` for the reasoning panel. Attach `ScoutDebugPanel` to its parent and drag the text + scout.
3. **Tags** — make sure `Food`, `Water`, `Wolf`, `Shelter`, `Exit`, `Player` all exist.

## Runtime tuning guidance

| Knob | Try |
|------|-----|
| `ScoutPerception.baseVisionRange` | 6 – 9 |
| `ScoutPerception.visionAngle` | 120 – 160 |
| `ScoutPerception.nightVisionMultiplier` | 0.35 – 0.55 |
| `ScoutMemory.dangerForgetTime` | 30 – 60 s |
| `ScoutAI.minStateDuration` | 0.4 – 0.8 s |
| `WolfAI.investigateDuration` | 3 – 6 s |
| `WolfAI.visionAngle` | 140 – 180 |
| `GameManager.timingJitter` | 0.2 – 0.4 |

## Bugfix log — survival crisis vs. shelter

**Symptom:** Scout survived wolf attacks but would sit inside the shelter at
night and starve to death even when food/water were scattered around it.

**Root cause:** `DecideState` tried food-search → water-search first, but if
perception couldn't see any resource (night vision shrinks to ~45 %) and
memory was empty, the branches didn't `return`. Execution fell through to
the *GoToShelter* branch, which claimed the frame because it was night.
Scout hugged the shelter, regenerated energy, and hunger drained to 0.

**Fix (ScoutAI.DecideState):**
- Computed `hungerCrisis` / `waterCrisis` booleans at the top of the body.
- Guarded the GoToShelter branch with `!hungerCrisis && !waterCrisis` so
  the scout never prefers rest over survival.
- When the default Explore branch fires during a crisis, the reason string
  is now `"HUNGRY - actively searching for food"` (or thirsty / both), so
  the debug panel clearly shows that the agent is hunting for resources
  even though no food is yet perceived or remembered.

**Behaviour after fix:**
- Night + hunger < 40 ⇒ scout skips shelter, starts map-wide Explore,
  walks until its (smaller) night vision cone spots food, stores it in
  memory, eats it, survives.
- First successful food pickup is then remembered, so the next
  crisis is solved directly by memory instead of random exploration.

## Bugfix log — "ghost food" memory

**Symptom:** Scout often died of starvation while pacing at the exact
spot where it had eaten a food item earlier. Inspector showed
`State = SearchFood`, `Reason = "Hunger low - using MEMORY to return to
known food"`, but Hunger was ticking down to zero at that spot.

**Root cause (2 parts):**

1. `ItemPickup.OnTriggerEnter2D` *called* `memory.RememberFood()` just
   before destroying the item. So after eating, the memory list still
   contained that now-empty position. `TryGetNearest(knownFood)`
   happily returned it, and the scout walked back to a ghost spot.
2. Once the scout arrived at the ghost position, `MoveToward` saw it
   was already there, so the scout stopped. Every frame
   `DecideState` kept picking `SearchFood` with the same memory target,
   so the scout stood still until Hunger hit zero.

**Fix:**

- `ScoutMemory` now exposes `ForgetNear(list, pos, radius)` plus the
  convenience helpers `ForgetFoodNear(pos)` / `ForgetWaterNear(pos)`.
- `ItemPickup.OnTriggerEnter2D` now calls `ForgetFoodNear` /
  `ForgetWaterNear` instead of `RememberFood` / `RememberWater`.
  Real learning stays in `ScoutAI.RecordVisibleResourcesToMemory` — the
  correct place to add memories is when the resource is *seen*, not
  when it is about to be destroyed.
- `ScoutAI.ExecuteState` (SearchFood / SearchWater) now self-heals: if
  the scout arrives at a memory-only target (no live Transform) and
  nothing gets picked up, the memory point is forgotten on the spot,
  freeing the next `DecideState` tick to pick a fresh target or
  fallback to crisis-Explore.

**Behaviour after fix:**
- Scout eats food → that memory point disappears the same frame.
- Scout never revisits an empty spot.
- If, for any other reason, a memory target turns out to be empty on
  arrival, the scout forgets it and immediately moves on.

---

# Behaviour Tree rebuild (2026-04-24)

The FSMs driving both agents were replaced with a lightweight Behaviour
Tree (BT) runtime. This was done in response to repeated gameplay
evidence that the old priority-plus-cooldown FSM could not express the
kinds of persistent, pre-emptable, failure-aware behaviour the
assignment demanded.

## Why a Behaviour Tree

Problems the flat FSM could not cleanly solve:

1. **Wolf "hira wenawa"** (wolf gets stuck in place). `WolfAI.PickNewPatrolTarget`
   was sampling `homePosition + insideUnitCircle * patrolRange` (4 world
   units). If the wolf started in the top of the map it never saw the
   bottom half, so the scout could live on the opposite side unchallenged.
2. **Scout "blinking" during flee.** `ChooseFleeTarget` was recomputed
   every frame; with larger `dangerRange`/`fleeDistance` values, the
   winning direction flickered frame-to-frame and the scout oscillated
   in one spot.
3. **Ghost memory starvation.** Even after the forget-on-pickup fix, the
   FSM had no clean way to express *"try see, then try memory, then give
   up and wander"* — it was always a priority chain with manual cooldowns.
4. **Stuck against map edges.** When a flee target clamped into a
   corner, the scout had no recovery behaviour.
5. **Extensibility.** Each new behaviour added another `case` to the
   switch and another priority rung in `DecideState`. Maintaining that
   ordering by hand was becoming brittle.

A BT fixes each of these with well-known primitives: **Selector**
(priority OR), **Sequence** (guarded AND), **Running** propagation
(actions commit across frames), and **decorators** (Inverter for NOT,
Cooldown to rate-limit).

## New files

| File | Purpose |
|------|---------|
| `Assets/Scripts/AI/BehaviorTree.cs` | Runtime framework. `NodeStatus`, `BTNode`, `Selector`, `Sequence`, `ConditionLeaf`, `ActionLeaf`, `Inverter`, `Cooldown`, and a `BehaviorTree` wrapper that records the last-ticked path for debugging. |
| `Assets/Scripts/AI/SteeringAgent.cs` | Shared movement helper. `MoveTowards` with arrival slow-down ring, world-bound clamping, a sliding-window stuck detector, `ApplyNudge` for un-wedging, and a reusable `ApplySeparation`. |
| `Assets/Scripts/AI/WolfBrain.cs` | Wolf BT + blackboard. Catch / Chase / Investigate / Roam with last-seen bias. |
| `Assets/Scripts/AI/ScoutBrain.cs` | Scout BT + blackboard. Critical / Exit / Danger / Hunger / Water / Shelter / Wander. |

## Facade pattern

`ScoutAI.cs` and `WolfAI.cs` were converted to **thin facades**:

- Every `[SerializeField]` Inspector field that existed on the old FSM
  is still there, so **no prefab relinking is required** and every
  previously-tuned value is preserved.
- Public properties used by other scripts (`scout.hunger`,
  `scout.CurrentReason`, `wolf.currentState`, etc.) are still published
  each frame.
- `Start()` builds a config struct from the Inspector fields, constructs
  the brain, and hands it the memory/perception/gameManager references.
- `Update()` delegates to `brain.Tick()` and then mirrors the brain's
  state back onto the facade's public fields.
- One-shot guards (`fatalHandled`, `caughtScout`) stay on the facade so
  the scene's win/lose UI can never fire twice.
- `OnTriggerEnter2D` / `OnCollisionEnter2D` catch fallbacks stay on the
  facade so any sprite-vs.-collider mismatch is still covered.

## Scout tree

```
Selector Root
  ├─ Sequence CriticalDanger   [WolfInCriticalRange -> RecordDanger -> FleeSticky]
  ├─ Sequence GoToExit         [ExitInRange -> StatsSafe -> MoveToExit]
  ├─ Sequence Danger           [WolfInDangerRange -> RecordDanger -> FleeSticky]
  ├─ Sequence Hunger           [HungerCrisis -> Selector{ VisibleFood, MemoryFood, CrisisWander }]
  ├─ Sequence Water            [WaterCrisis  -> Selector{ VisibleWater, MemoryWater, CrisisWander }]
  ├─ Sequence Shelter          [NightOrRain -> !HungerCrisis -> !WaterCrisis -> Selector{ VisibleShelter, MemoryShelter }]
  └─ Action   Wander           (default map-wide waypoint)
```

Priority is encoded by child order of the root Selector: the first
Sequence whose guards pass runs, and any child returning **Running**
"latches" so the scout commits to the action across frames until it
finishes or a higher-priority branch pre-empts it. This replaces every
hand-coded `minStateDuration` cooldown.

Notable nodes:

- **FleeSticky** — flees toward a cached target. Target is only
  re-picked when the cooldown expires, the wolf has moved more than
  `fleeRetargetWolfMove`, or the scout is almost at the waypoint.
  Kills the "blinking in place" bug globally instead of just inside the
  old `EscapeDanger` branch.
- **MemoryMoveWithForgetOnArrival** — on arrival at a memory-only
  resource target with no pickup fired, the memory point is forgotten
  and the Sequence falls through to the next branch (CrisisWander) the
  next frame. Ghost-food spots now self-heal everywhere.
- **CrisisWander** — used by both hunger and water Sequences as the
  last branch. Guarantees the crisis branch never falls through to
  Shelter, so the scout keeps exploring instead of sitting safely and
  starving.

## Wolf tree

```
Selector Root
  ├─ Sequence Catch        [InCatchRange -> DoCatch]              <-- one-shot lose
  ├─ Sequence Chase        [CanSeeScout -> RememberLastSeen -> MoveToScout]
  ├─ Sequence Investigate  [HasLastSeen && timer > 0 -> MoveToLastSeen]
  └─ Action   Roam         (map-wide waypoint with last-seen bias)
```

Key change: **Roam samples waypoints from the whole world bounds**
(clamped to `minX..maxX`, `minY..maxY`) instead of a small radius around
`homePosition`. A 30% `lastSeenBiasChance` draws the candidate from a
circle around the scout's last-seen position, so after losing sight the
wolf still feels like it is hunting, not just ambling.

The top-priority `Catch` Sequence runs a frame-by-frame distance check
against `catchRange`, so the lose state fires reliably regardless of how
the wolf/scout sprite and collider happen to overlap.

## SteeringAgent — the shared movement layer

`SteeringAgent` is a plain C# helper (not a MonoBehaviour). One instance
is owned by each brain, binding that brain to a single `Transform` and
the world bounds. It provides:

- **MoveTowards** with an arrival slow-down ring (1 unit by default): as
  the agent approaches its target, its effective speed is ramped down
  linearly to 25% so it settles softly instead of overshooting and
  bouncing. All movement is clamped to the world bounds.
- **SampleStuck** / **HasBeenStuckFor** — a 0.25-second-resolution
  sliding window of displacement. `HasBeenStuckFor(1.5f)` returns true
  when the agent has drifted less than `stuckThreshold` (0.15 units)
  for 1.5 seconds while pursuing a target. Brains react by re-picking a
  waypoint and calling `ResetStuck`.
- **ApplyNudge** — a one-shot perpendicular nudge for ~0.5 seconds. Used
  after `HasBeenStuckFor` so the agent slides sideways out of a corner
  instead of walking back into the thing it was fleeing.
- **ApplySeparation** — soft push-apart when two agents overlap. The
  scout uses this against the wolf during flee; the wolf doesn't need
  it (it wants to overlap).

Because stuck detection lives here, both the scout and the wolf get the
same fix: the wolf no longer pins against the map edge when its roam
waypoint clamps into a corner; the scout no longer stands still when
its flee target pins against a wall.

## Debug panel extension

`ScoutDebugPanel.cs` now prints an extra **Active Node** line such as
`Root/Danger/FleeSticky`. The path is produced by the tree's
`BTContext.PathBuilder` as composites descend, so the examiner can see
exactly which branch is Running this frame. Everything else on the
panel (state, reason, stats, environment, memory counters) continues to
work untouched because the facade still publishes the same public
fields.

## Behaviour guarantees (for the viva)

- **Pre-emption** — a higher-priority Sequence can take over from a
  lower-priority Running branch on the very next frame. Example:
  Hunger-Wander is interrupted mid-stride if a wolf enters `dangerRange`.
- **Commitment** — while no pre-empter fires, a Running action holds
  the wheel, so the scout stops "changing its mind" every frame (the
  old FSM's jitter symptom).
- **Failure-aware sub-plans** — each crisis Sequence is a mini-plan
  (visible ↓ memory ↓ crisis-wander). If the top rung fails, the next
  rung is tried within the same frame, so the scout never "gives up" on
  a crisis just because one approach didn't work.
- **Explainability** — every node has a `DebugName`, and the currently
  running path is a single-line string, so the reasoning panel reflects
  the actual decision, not a hand-written narration of it.

## Staged rollout

Development was done in four independently-playable stages so there was
always a running build to fall back to:

1. **Framework.** `BehaviorTree.cs` + `SteeringAgent.cs` compiled with
   no live references. Game still uses old FSM.
2. **Wolf first.** `WolfBrain.cs` + `WolfAI.cs` facade. Wolf now roams
   the whole map; scout still on old FSM.
3. **Scout.** `ScoutBrain.cs` + `ScoutAI.cs` facade. Full BT game.
4. **Polish.** Debug-panel active-node line + this document.

---

# Demo polish, menus, manual play and second predator (2026-04-28)

After the Behaviour-Tree rebuild stabilised the AI, the project entered a
final demo-polish phase. The goal was to make the scene presentable for
viva: a real **main menu**, a **pause menu**, a styled **game-over
screen**, an optional **manual play** mode the examiner can drive, a
second predator (**Lion**) for a harder Level 2, and a layer of
visualisations (vision cones, action labels, weather, day/night) so
every AI decision can be read straight from the screen.

## New scripts (gameplay & control)

| Script | Purpose |
|--------|---------|
| `MainMenuPauseController.cs` | Auto-builds a styled main menu (PLAY AI / MANUAL PLAY / LEVEL 1 / LEVEL 2 / QUIT) and a pause menu (RESUME / MAIN MENU / QUIT). Handles `Esc`/`P` toggle on both Legacy and New Input Systems, persists the selected mode/level across scene reloads via static fields, and exposes `PrepareRestartInCurrentMode` and `GoToMainMenuFromGameOver` so the game-over UI can route through it cleanly. |
| `DemoScenarioController.cs` | Demo-friendly scenario manager. Spawns and shuffles food/water pickups with an actor-aware spread score, strictly places `Shelter` and `Exit` at opposite map corners, derives `resourceBounds` from the actual `mapRenderer`, and (only in Manual mode) auto-refills food/water when their counts fall below configurable minimums. |
| `LionAI.cs` | Second predator. Built as a parallel of `WolfAI` so all wolf-tuned values translate 1:1, but tagged `Lion` and reports `"Killed by Lion"` on catch. Exposes `CurrentFacing`, `VisionAngle`, `DetectionRange`, `CurrentVisionRange` for its visual companions. |

## New scripts (visualisations & HUD)

| Script | Purpose |
|--------|---------|
| `ScoutVisionConeView.cs` / `WolfVisionConeView.cs` / `LionVisionConeView.cs` | Render coloured vision cones in Game view (not just Gizmos) so the examiner can literally see what each agent perceives. The Wolf and Lion cones use distinct palettes and the chase state blinks at slightly different rates. |
| `ScoutActionLabelView.cs` / `WolfActionLabelView.cs` / `LionActionLabelView.cs` | Floating world-space labels that read out the active behaviour (e.g. "Searching food", "Stalking", "Hunting scout"). The Scout label overrides everything with `Escaped!!!` (green) on win and `Defeated` (red) on lose. |
| `TempleRunHudPanel.cs` | A clean centre/top HUD that mirrors the survival stats and current state in a Temple-Run-style readout. |
| `AIKnowledgeLegendPanel.cs` | A side legend that explains what every overlay colour, label and cone state means — a one-page key for the viva session. |
| `ScoutDiscoveryPresenter.cs` | Surfaces a one-line "discovered" message whenever the scout newly perceives a resource/threat, making learning visible without reading the debug panel. |

## New scripts (environment & weather)

| Script | Purpose |
|--------|---------|
| `NightMapVisualController.cs` | Tints the world (and crops the scout's vision cone) when `GameManager.isNight` flips. Replaces ad-hoc `Camera.backgroundColor` tinting with a controlled overlay. |
| `RainEffectView.cs` | Drives a rain particle overlay and softens the visuals while `GameManager.isRaining`. |
| `EnvironmentAnnouncementOverlay.cs` | Shows a banner ("Night falls", "It starts to rain", "Helicopter incoming") whenever the environment changes state, so the audience doesn't miss subtle effects. |
| `WeatherControlPanel.cs` | Tiny in-game panel that lets the examiner force Rain/Night on or off mid-run for the demo. |

## New shaders

| Shader | Purpose |
|--------|---------|
| `Assets/Shaders/GlassRainOverlay.shader` | Glass-with-rain post-effect overlay used by `RainEffectView` for the storm look. |
| `Assets/Shaders/GrayscaleSprite.shader` | Sprite shader used to fade non-essential props during night/rain so the player and threats stay readable. |

## Updated scripts

### `GameManager.cs`

- Holds `mainMenuPanel`, `pauseMenuPanel`, and a `gameOverRedOverlay` reference.
- `Start()` boots into `ShowMainMenu()` (with a safe fallback to `StartGame()` if no menu is present in the scene), so the game no longer freezes when launched without UI wiring.
- `Update()` listens for `Esc`/`P` to toggle pause/resume once a round has started, with `#if ENABLE_LEGACY_INPUT_MANAGER` / `#if ENABLE_INPUT_SYSTEM` branches for build robustness.
- `RestartGame()` now coordinates with `MainMenuPauseController.PrepareRestartInCurrentMode()` so the player keeps their chosen mode/level after a scene reload.
- `GoToMainMenu()` is a new public entry point used by the game-over UI; it delegates to `MainMenuPauseController.GoToMainMenuFromGameOver()` (which reloads the scene cleanly and then surfaces the main menu, preserving the last mode/level selection).
- `EnsureGameOverPanelExists()` programmatically rebuilds the game-over card every time it is shown: a normalised `RectTransform` size, an `Outline`, a `GAME OVER` title, an italic reason line, a styled `RESTART` button, and a new slate-grey `MAIN MENU` button. The legacy `resultText` is hidden to avoid duplication.
- `ShowGameOverPanel()` adds a dedicated `Canvas` + `GraphicRaycaster` to the panel and bumps `sortingOrder` to 5000 so the card always renders **above the red overlay**, fixing the "card behind filter" regression.
- `EnsureGameOverRedOverlayExists()` now auto-creates the red filter image if none has been assigned in the Inspector.

### `ScoutAI.cs`

- New `manualPlayerControl` flag and `IsManualPlayerControl` property.
- `Update()` short-circuits the AI brain's `Tick` when manual control is active and routes to `HandleManualPlayerMovement()` instead.
- `HandleManualPlayerMovement()` reads WASD / arrow input, applies the same speed multipliers as the AI (rain, night, fatigue), and clamps to world bounds via `SteeringAgent`.
- `ReadMovementInput()` is a unified input reader that compiles against either Legacy Input or the New Input System.
- `SetManualPlayerControl(bool)` toggles the mode and updates the scout's reasoning string so the debug panel and action label reflect the change immediately.

### `ScoutBrain.cs`

- `NearestSensedWolf()` now considers **both** `Wolf`-tagged and `Lion`-tagged threats and returns the closer of the two. The whole danger / flee / critical-flee chain therefore handles Level 2 (Wolf + Lion) without any other code change.

### `MainScene.unity`

- Wired up the new menu panels, the red overlay, the action labels and vision-cone views, the HUD, and the demo scenario controller. All survive a scene reload because the controllers re-create missing UI on `Start()`.

## Game flow (after the update)

```
Launch
  ▼
Main Menu  ─────────────────────────────────────────────┐
  ├─ PLAY (AI)        ─► AI scout, level applied        │
  ├─ MANUAL PLAY      ─► WASD/arrow scout, level applied│
  ├─ LEVEL 1 / LEVEL 2 (toggle)                         │
  └─ QUIT                                               │
                      │                                 │
                      ▼                                 │
              Round running                             │
   Esc/P ──► Pause Menu (Resume / Main Menu / Quit) ────┘
                      │
                      ▼
              Win / Lose triggered
                      │
                      ▼
              Game-Over card (above red overlay)
                      ├─ RESTART     ─► reload scene, same mode/level
                      └─ MAIN MENU   ─► reload scene, show main menu,
                                        remember last mode/level
```

Persistence across scene reloads is implemented with three `static`
fields on `MainMenuPauseController`: `pendingRestartMode`,
`pendingRestartLevel`, and the new `hasPendingShowMainMenu`. `Start()`
inspects them in priority order — pending restart first, otherwise
pending main menu, otherwise show the main menu fresh.

## Resource placement improvements (`DemoScenarioController`)

- `GetRandomResourcePosition()` now runs `randomPositionAttempts` candidate samples and falls back to `GetBestSpreadFallbackPoint()` which scores each candidate on distance from the scout, both predators, and other live pickups. Result: no more clusters of food on top of the scout's spawn or under the wolf's nose.
- `PlaceCornerObjects()` is strict — `Shelter` and `Exit` are placed at opposing corners derived from `mapRenderer.bounds`. There is no random fallback inside the play area; if a manual scene shuffle is requested, those two objects always snap back to corners.
- `MaintainMinimumPickups()` (manual mode only, gated by `autoRefillInManualMode` and a configurable `refillCheckInterval`) tops up food and water whenever their counts drop below `minFoodPickups` / `minWaterPickups`, capping the work done per check at `maxAddsPerCheck` so big shortages still feel paced.

## Demo / viva talking points unlocked by this section

| Talking point | Where to point |
|---------------|----------------|
| "Two play modes" | Main menu PLAY AI vs MANUAL PLAY buttons; same scout, same brain, same stats — only `manualPlayerControl` flips. |
| "Two levels of difficulty" | LEVEL 1 (Wolf only) vs LEVEL 2 (Wolf + Lion). Same brain code, the brain just sees both threat tags. |
| "Pre-emption is real" | Switch to MANUAL, walk near a Lion in Level 2 — the Scout's flee logic activates the same on-screen warnings whether the player is driving or the AI is. |
| "Demo never softlocks" | Manual mode auto-refills food/water under 3, and the scenario controller respawns shuffled resources away from clusters. |
| "Game over is readable" | Red overlay + high-`sortingOrder` card + `RESTART` and `MAIN MENU` buttons; both routes reload cleanly. |

## Repository hygiene fix (also 2026-04-28)

`.gitignore` had been re-saved partially as UTF-16 LE, which inserted
`NUL` bytes in the middle of pattern lines. Git ended up parsing one of
those broken lines as the pattern `*`, and as a result every newly
authored asset and script was being silently ignored — including
`MainMenuPauseController.cs`, `DemoScenarioController.cs`, `LionAI.cs`,
the new vision-cone / label views, the HUD scripts, the shaders and the
sprites listed above.

The fix:

- Rewrote `.gitignore` as proper UTF-8 (no BOM) with LF line endings.
- Restored the original Unity ignore rules.
- Added explicit ignores for `/Assets/_Recovery/` and `/AI_DebugLogs/`,
  which are auto-generated and were previously blocked only by the
  catch-all bug.

After the fix, all the new scripts/sprites/shaders described in this
section were committed in a single follow-up commit — they had been
present in the working copy for several sessions but had never reached
the repository.

## Update log (2026-04-30)

### Main menu and options flow

- `MainMenuPauseController` now uses a two-step menu flow:
  - **Primary view:** Level selection + `PLAY (AI)` + `MANUAL PLAY` + `OPTIONS` + `QUIT`.
  - **Options view:** Difficulty, Auto Rescue, Auto Food/Water, Fix Energy Level, Debug Mode, and a `BACK` button.
- Added explicit menu-group switching (`ShowOptionsMenu()` / `ShowPrimaryMenu()`) so the options panel does not clutter the first screen.
- Increased main menu card height to keep all option toggles visible without overlap/cropping.

### New gameplay toggles in options

- **Auto Rescue** (`AUTO RESCUE: ON/OFF`):
  - Keeps random helicopter unlock+chance pipeline optional from the main menu.
- **Auto Food+Water** (`AUTO FOOD+WATER: ON/OFF`):
  - Now defaults to **ON**.
  - Now applies to **both AI and Manual** modes (not AI-only anymore).
  - Routed through `DemoScenarioController.SetAutoRefillForAllModes(bool)`.
- **Fix Energy Level** (`FIX ENERGY: ON/OFF`):
  - New toggle that pins scout energy to full while enabled.
  - Applied through `ScoutAI.SetFixedEnergyLevelEnabled(bool)`.
- **Debug Mode** remains controlled from options and still gates the weather/debug control panel visibility.

### Rescue fairness adjustment

- Fixed a balancing side effect where `Rescue ON` felt easier than `Rescue OFF`.
- `GameManager.IsHelicopterScoutSurvivalPause()` now pauses stat drain **only** when rescue is actually committed:
  - `rescuePendingWin` or `rescueSequenceRunning`.
- The mere "rescue possible/unlock visible" phase no longer freezes survival stats.

### Scout energy behaviour improvements

- Added idle-based energy recovery in `ScoutAI.UpdateStats()`:
  - If movement is below a small speed threshold, the scout is treated as waiting/resting.
  - While waiting, energy regenerates gradually (`idleEnergyRecoverPerSecond`).
- This works alongside existing drain/weather logic and stays clamped to `[0..100]`.
- `FIX ENERGY` toggle still takes priority when enabled (forces full energy).

### Demo scenario controller update

- `DemoScenarioController` now supports refill control for both modes:
  - `autoRefillInManualMode`
  - `autoRefillInAiMode`
- Added `SetAutoRefillForAllModes(bool)` for one-call synchronization from the main menu.
