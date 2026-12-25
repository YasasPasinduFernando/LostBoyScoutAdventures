# Wine & Proton Compatibility Notes

This document records the verified Linux/Wine-Proton compatibility issue observed when running the archived Windows release (`windows-build` / `LostBoyScoutAdventure.exe`, Unity `6000.3.10f1`).

## Observed Behaviour (`wine-proton-11.0-3-amd64`, `-force-d3d11`)
- **Works cleanly at `1920×1080`:** Direct3D 11.1 rendering on Mesa Intel HD Graphics 630, full scene loading, autonomous AI (`Play (AI)`), manual keyboard control (`Manual Play` + `WASD`), predator chasing/fleeing, foraging, rain/umbrella, night torch, shelter safe zones, helicopter rescue pickup/extraction, and all **TextMeshPro SDF** HUD bars and AI state labels.
- **Missing glyphs:** Main Menu, Level Select, Win/Lose modal buttons, and the bottom notification toast bar render as blank colored rectangles with no text.

## Verified Root Cause
1. `Assets/Scripts/MainMenuPauseController.cs` (lines 1328–1333) assigns Unity's legacy built-in font for UI buttons and modal labels:
   ```csharp
   cachedUiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
   ```
2. By contrast, in-game HUD bars and AI labels (`Exploring`, `Patrolling`, `Investigating`, `Fleeing predator`, `Searching food`, `Going shelter`, `Helicopter pickup`, etc.) use **TextMeshPro SDF** (`LiberationSans SDF.asset`), whose glyphs are pre-baked directly into a texture atlas in the build.
3. Under portable `wine-proton-11.0-3-amd64`, Wine logged `Wine cannot find the FreeType font library.` Copying `LiberationSans` TTF files as `arial.ttf`, `segoeui.ttf`, and `tahoma.ttf` into `C:\windows\Fonts` and registering them in the Wine registry did **not** restore `LegacyRuntime.ttf` glyphs.

## Native Windows Status
- Renders properly on Windows (verified via original project captures `main-menu-report` and `win-screen`).

## Recommended Fix for a Future Unity Rebuild
Because Unity `6000.3.10f1` is not required to be modified blindly without compiling and testing, this release preserves the existing working C# scripts untouched. In a future Unity `6000.3.10f1` build, migrating `MainMenuPauseController` button/label text (and the toast bar) from legacy `UnityEngine.UI.Text` (`LegacyRuntime.ttf`) to **`TMPro.TextMeshProUGUI`** using the baked `LiberationSans SDF` atlas removes the OS/FreeType dependency across Wine, Proton, and native Windows.
