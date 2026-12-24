# Assets & Licensing Audit

**Status:** Pending explicit license selection and third-party asset clearance.  
**No blanket MIT/Apache/GPL license is currently applied to this repository.**

This audit keeps the academic coursework historically intact while clearly separating original source code from third-party assets so developers and students know what may be reused.

## Category Breakdown

| Path / Asset Group | Origin / License Status | Redistribution Note |
|--------------------|-------------------------|---------------------|
| `Assets/Scripts/**` (34 C# files, 13,624 LOC) | Original academic coursework code (CS6P05ES) | Eligible for permissive licensing (e.g. MIT) once author/academic policy permits. |
| `Assets/Shaders/**` | Original custom shaders | Same as `Assets/Scripts/**`. |
| `Assets/Audio/helicopter-helicopter-parakofer-parakofer.mp3` | Viral meme audio track (third-party copyright) | **Do not redistribute under an open-source license.** Replace or remove before relicensing the full repository. |
| `Assets/Audio/mixkit-*.wav`, `mixkit-*.mp3` | Mixkit Sound Effects Free License | Mixkit permits use inside games/projects, **not** standalone redistribution/sublicensing in open-source asset packs. |
| `Assets/Audio/hitslab-game-gaming-video-game-music-459876.mp3` | Third-party royalty-free music track | Verify original source license terms before sublicensing or redistributing separately. |
| `Assets/Audio/ElevenLabs_Deep_tiger_growl,_menacing_and_fierce.mp3` | ElevenLabs generated audio | Subject to ElevenLabs plan/terms at generation time; verify redistribution rights. |
| `Assets/Sprites/pxfuel.jpg`, `20516.jpg`, `raindrops-window-with-blue-sky.jpg`, `top-view-bright-green-grass-texture-background.jpg` | Third-party stock / wallpaper images | Do not relicense under MIT; verify attribution/source licenses or replace with CC0/original art. |
| `Assets/Sprites/*.png` (scout, wolf, lion, shelter, food, water, helicopter, exit, etc.) | Mixed custom / edited / generated sprites from coursework | Verify provenance before relicensing as a standalone asset pack. |
| `Assets/TextMesh Pro/Fonts/**` & `Examples & Extras/Fonts/**` | Mixed bundled Unity / OFL / AFL fonts | Retain individual license files (`OFL.txt`, `AFL.txt`); verify `Electronic Highway Sign.TTF` before redistributing. |
| `LostBoyScoutAdventure.zip` (`windows-build` release) | Compiled Windows academic build containing the above assets | Provided as an archived academic showcase build only — not relicensed under MIT. |

## Recommended Path for Full Open-Source Release

1. Confirm academic institution and former group-stage intellectual property rules allow public open-source licensing of `Assets/Scripts/**` and `Assets/Shaders/**`.
2. Either:
   - **Option A (Recommended):** License only original code (`Assets/Scripts/**`, `Assets/Shaders/**`) under MIT via a scoped `LICENSE` note, and exclude or remove restricted third-party audio/stock files from the open-source distribution.
   - **Option B:** Replace `helicopter-helicopter-parakofer-parakofer.mp3`, Mixkit/ElevenLabs/Pixabay audio, and stock images with verified CC0 equivalents before applying a repository-wide license.
