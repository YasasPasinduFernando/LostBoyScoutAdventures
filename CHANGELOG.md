# Changelog

All notable recorded milestones in **Lost Boy Scout Adventure** (`LostBoyScoutAdventures`).

## [1.0.0-source] — 2026-12-25
- Added scoped **MIT License (`LICENSE`)** covering original source code (`Assets/Scripts/**`) and custom shaders (`Assets/Shaders/**`), preserving attribution to `Yasas Pasindu Fernando and CS6P05ES Project Contributors` and excluding all third-party audio, stock images, bundled fonts, and archived binary builds.
- Published clean MIT-only source archive (`LostBoyScoutAdventure-Source-Scripts-MIT.zip` + `SHA256SUMS`) under GitHub Release tag **`v1.0.0-source`** (zero restricted assets included).
- Added [`docs/WINE_PROTON_COMPATIBILITY.md`](docs/WINE_PROTON_COMPATIBILITY.md) documenting the verified Wine-Proton `11.0-3` `LegacyRuntime.ttf` menu button text issue and the recommended future `TextMeshProUGUI` migration.
- Updated `README.md` and `ASSETS_AND_LICENSING.md` to reflect the scoped MIT release.

## [2026-12-25] Documentation, Architecture & Licensing Audit
- Added `README.md` with accurate Unity `6000.3.10f1` setup instructions, gameplay guide, classical game AI summary, and `SUMMARY.md` FSM-vs-BT distinction.
- Added `ASSETS_AND_LICENSING.md` documenting original C# scripts versus third-party audio, stock images, and bundled fonts (no blanket MIT license applied pending clearance).
- Added `docs/AI_ARCHITECTURE.md` detailing `BehaviorTree.cs`, `ScoutBrain.BuildRoot()` (12 reactive priorities), `WolfBrain`, `LionAI`, `ScoutPerception`, `ScoutMemory`, `SteeringAgent`, and known engineering findings.
- Verified unauthenticated GitHub Release download (`windows-build` / `LostBoyScoutAdventure.zip`, `56,180,829` bytes, `sha256:f731be6e01daeda036fe372f3d782d0c85f842df2d88f123ff42e05dfb342de3`).
- Verified `gitleaks` clean across full Git history and static scan clean for hardcoded paths/secrets in source scripts.

## [2026-08-02] Release: `windows-build`
- Published pre-built standalone Windows package (`LostBoyScoutAdventure.zip`, `56,180,829` bytes) to GitHub Releases for direct download from `portfolio.yasaboy.com`.

## [2026-05-02] Final Coursework Source Snapshot (`9acc3bc`)
- Added optional shelter-entry SFX (`GameManager` + `ScoutAI`).
- Updated rescue countdown label wording (`Rescue possible in Ns`).
- Expanded shelter safe zones (~2x trigger + predator padding) and added shelter safe labels.
- Fixed manual mode HUD sync for danger and shelter labels.
- Added QA/demo cheat codes (`cocacola`, `kfc`, weather & speed cheats) and help entries.
- Stopped tracking `.cursor` IDE folder and `worktrees.json`.

## [2026-04-26 to 2026-05-01] Behaviour Tree, Predator & UI Expansion
- Expanded from the initial 4-script FSM prototype (preserved in `LostBoyScoutAdventure`) into a 34-script (`13,624` LOC) reactive Behaviour Tree implementation.
- Added `LionAI` (Level 2 predator reusing `WolfBrain`), helicopter rescue hold/lock mechanics, night/rain visual controllers, vision cone overlays, debug panel, and weather control panel.

## [2026-04-23] Initial Repository Commit (`23f564d`)
- Initial Unity `6000.3.10f1` project baseline (following earlier Feb/Mar 2026 CS6P05ES group-project concept and prototype work).
