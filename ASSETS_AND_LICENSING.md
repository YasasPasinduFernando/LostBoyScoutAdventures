# Assets & Licensing Audit

**Status:** **Scoped MIT License applied** (`LICENSE`) to original source code (`Assets/Scripts/**`) and custom shaders (`Assets/Shaders/**`) only.  
**Third-party audio, stock images, bundled fonts, and pre-built binary builds are explicitly excluded from the MIT license.**

The clean, MIT-only source release archive (`LostBoyScoutAdventure-Source-Scripts-MIT.zip`) is published under release tag **`v1.0.0-source`** and contains **zero** restricted third-party audio, stock images, or meme tracks.

## Category Breakdown

| Path / Asset Group | Origin / License Status | Redistribution Note |
|--------------------|-------------------------|---------------------|
| `Assets/Scripts/**` (34 C# files, 13,624 LOC) | Original academic coursework code (`CS6P05ES`) | **Covered by scoped MIT License (`LICENSE`).** Included in `v1.0.0-source`. |
| `Assets/Shaders/**` | Original custom shaders | **Covered by scoped MIT License (`LICENSE`).** Included in `v1.0.0-source`. |
| `Assets/Audio/helicopter-helicopter-parakofer-parakofer.mp3` | Viral meme audio track (third-party copyright) | **Excluded from MIT & `v1.0.0-source`.** Replace with CC0 helicopter SFX if distributing full binary forks. |
| `Assets/Audio/mixkit-*.wav`, `mixkit-*.mp3` | Mixkit Sound Effects Free License | Mixkit permits use inside games/projects, **not** standalone redistribution/sublicensing in open-source asset packs. Excluded from `v1.0.0-source`. |
| `Assets/Audio/hitslab-game-gaming-video-game-music-459876.mp3` | Third-party royalty-free music track | Excluded from MIT & `v1.0.0-source`. Verify original source license before reusing. |
| `Assets/Audio/ElevenLabs_Deep_tiger_growl,_menacing_and_fierce.mp3` | ElevenLabs generated audio | Excluded from MIT & `v1.0.0-source`. Verify ElevenLabs plan rights before reusing. |
| `Assets/Sprites/pxfuel.jpg`, `20516.jpg`, `raindrops-window-with-blue-sky.jpg`, `top-view-bright-green-grass-texture-background.jpg` | Third-party stock / wallpaper images | Excluded from MIT & `v1.0.0-source`. Replace with CC0/original art in forks. |
| `Assets/Sprites/*.png` (scout, wolf, lion, shelter, food, water, helicopter, exit, etc.) | Mixed custom / edited / generated sprites from coursework | Excluded from MIT & `v1.0.0-source` pending per-file provenance verification. |
| `Assets/TextMesh Pro/Fonts/**` & `Examples & Extras/Fonts/**` | Mixed bundled Unity / OFL / AFL fonts | Retain individual license files (`OFL.txt`, `AFL.txt`). Excluded from `v1.0.0-source`. |
| `LostBoyScoutAdventure.zip` (`windows-build` release) | Archived standalone Windows academic build | Showcase build only — **not** relicensed under MIT. |

## Contributor & Academic Context
- Started around **February/March 2026** as a group project for `CS6P05ES` (Artificial Intelligence, Coursework 02).
- Approved by the module lecturer to be completed and submitted individually during final preparation (deadline April 27, 2026; report signed May 7, 2026).
- `LICENSE` preserves attribution to `Yasas Pasindu Fernando and CS6P05ES Project Contributors`.
