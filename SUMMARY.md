# Lost Boy Scout Adventure — Codebase Summary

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
