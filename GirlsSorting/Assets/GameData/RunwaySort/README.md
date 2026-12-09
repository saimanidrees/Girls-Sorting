# Runway Sort — code map

Open `Assets/RunwaySort/Scenes/Game.unity` and press Play. Everything under `Assets/RunwaySort` was produced by
**Runway Sort ▸ Build ▸ Build Everything**, which is safe to re-run.

## Layers

| Assembly | Folder | What it is | Depends on |
|---|---|---|---|
| `RunwaySort.Core` | `Scripts/Core` | The rules, the solver, the level generator, the level table. Plain C#, no Unity types. | nothing |
| `RunwaySort.Game` | `Scripts/Game` | Views, input, VFX, audio, UI, game flow. | Core |
| `RunwaySort.Editor` | `Scripts/Editor` | Level baker, placeholder-art baker, prefab and scene builder. | Core, Game |

Core has no engine references, so it also builds and runs as a console program for fast testing.

## Core

- `BoardState` — the authoritative rules. Fixed byte arrays, no allocation after construction. `TryMove` applies a
  move and returns, as `BoardEvent`s, everything it caused (reveals, collections, locks opening, a ramp leaving, the
  next ramp rolling in, the win). The game, the hint solver and the generator all run this one class.
- `BoardSolver` — greedy best-first search. Proves levels solvable at bake time and finds hint moves at runtime.
- `LevelSpecTable` — the 50 rows of the level sheet, transcribed. Edit a row, then re-bake.
- `LevelGenerator` — turns a row into a full level: fills what the sheet leaves open (colors under "?" bags, models
  behind locks, incoming ramps, door colors) and keeps only candidates the solver can win.
- `LevelDefinition` — a baked level; plain serializable data.

## Game

- `BoardController` — runs one level: input → move → events → view. Owns undo, the Extra Ramp and hints.
  Input is never blocked: the next move can be made while a collected line is still walking out. Only the win
  and the "No More Moves" popup wait for the board to settle.
- `BoardView`, `RampView`, `ModelView` — presentation only. Pooled. `BoardView` keeps two lists: the ramps in play,
  always in `BoardState` order, and the columns on screen. A collected ramp keeps its column while its line walks
  out, but takes no touches; the next queued ramp joins the play list at once and becomes touchable when it rolls in.
- `BoardInput` — invisible full-screen UI graphic, so HUD buttons win over the board and one finger drives it.
- `GameManager` — level start, intros, tutorial, boosters, economy, win and fail flows, save.
- `Tween` — allocation-free tween engine (one MonoBehaviour, a struct array).
- `VfxService` — pooled particle effects. `AudioService` + `SfxSynth` — sound effects synthesized at startup.
- `PhotoShootView` — the end-of-level scene.

## Canvases

One Screen Space – Camera canvas per layer: `HudCanvas`, `PhotoShootCanvas`, `PopupCanvas`, `FlashCanvas`. They sort
together with the board sprites and particles, so confetti can sit above the HUD and below a popup. A canvas
re-batches as a whole when any child changes, so content that animates often sits on its own canvas: the HUD's
toast, praise text and flying icons are on a nested `Effects` canvas, apart from the static top and booster bars.
Hidden screens are deactivated and cost nothing.

## Rules decided where the concept left them open

- A covered model cannot be dragged, and neither can anyone between her and the door. She is revealed when she
  becomes the end of her line.
- A locked ramp can hold models; they are hidden behind a curtain and out of play until it opens (as in the
  reference game, Sort Streak).
- Undo is free and unlimited, but cannot reach back past a collection. A revealed model stays revealed.
- The level is failed when no useful move is left; restarting resets the win streak.
- Doors follow the reference game (Sort Streak) from level 1: a full one-color line walks out only through a door of
  its own color. White doors never open; they are holding ramps (the Extra Ramp booster adds one). Each level has
  exactly `goal` colored doors (one per collection); every other ramp is white. Levels copied from Magic Sort keep
  its empty bottles as white ramps, and a layout can name them with `[W]` and fix door colors with `[R]`; elsewhere
  the generator chooses door colors. Generated levels (beyond the reference) keep the older shape: the first start
  ramp is the only white one and the incoming ramps end with as few white ones as can carry the overflow.
- A VIP rope that rolls in after its color was already collected opens as it arrives.
- Levels after 50 replay levels 21–50 with the dress colors shuffled.

## Difficulty rhythm

All 50 levels come from the reference Magic Sort (video "Magic Sort Level 1–100"), read frame by frame:
levels 1–10 as exact copies (`Add` + `Queue` rows), levels 11–50 as `Ref` rows listing every bottle in screenshot
order (door end first). Our extra rules make the reference harder, so the generator adapts each `Ref` level:

- One row of at most six ramps (`LevelSpec.MaxStartRamps`). Empty bottles become white ramps and stay on the board
  for parking (white ramps that hold models start there too); the generator picks which filled bottles start on
  the board and which roll in, one after each collection, and keeps a split that is winnable.
- One colored door per collection; bottles beyond the color count are white.
- Wrapped bottles are VIP ropes with the wrap's models; a rope that rolls in after its color was collected opens on
  arrival. The reference's brown maps to our light blue; levels 38, 43, 44 and 49 drop one wrapped bottle (the
  reference uses ten colors there, we have nine), and level 22 drops one to ease it.
- To reach a level's target band the generator may show some of the "?" models, or add one or two empty white ramps
  in place of filled bottles (which then roll in).

The rhythm itself follows the reference: Hard at …4 (x2 coins), Super Hard at …9 (x3 coins), an easy reset after
each, covered models introduced at 7 and VIP ropes at 20. `PlaytestBot` (a simulated casual player that uses undo
but never plans ahead) scores each candidate; the bake log shows each level's role, bot win rate and target.

## Tuning

- `Data/GameConfig.asset` — layout, timings, economy, unlock levels, hint budget.
- `Data/DressPalette.asset` — the nine stars: sprites and colors.
- `Data/ArtLibrary.asset` — stage, UI and effect sprites.
- `Data/LevelDatabase.asset` — the baked levels (also editable by hand in the Inspector).

## Placeholder art and audio

The project ships model sprites only. Carpets, doors, ropes, icons, backdrop and particles are drawn by
`ArtBaker` into `Art/Generated`; sound effects are synthesized by `SfxSynth`; text uses TextMeshPro's default font.
To replace a sprite, overwrite its PNG (keep the name and 9-slice border). To replace a sound, assign a clip in
`AudioService.overrides`. For the Playfair Display / Poppins look, create TMP font assets and set them on the texts
(or change `Ui.Text` in `Scripts/Editor/Ui.cs` and rebuild the scene).

## QA helpers

- `Game` object ▸ `GameManager.debugStartLevel` — start at any level (Editor and development builds).
- `Game` object ▸ `AutoPlayer` — tick it to watch the solver play the level.
- **Runway Sort ▸ Clear Saved Progress**.

## UI art (sliced from the mockups)

- **Mockups:** `Assets/GameData/Graphics/UI/` (gameplayHUD, settings, lookbook, Splash; 941x1672).
- **Slicer:** `Assets/GameData/Graphics/UI/Slicer~/slice.py` (Python 3 with Pillow, NumPy and opencv-python-headless 4.10) cuts every piece with a clean alpha edge, paints out baked-in text (labels are live TextMeshPro) and rebuilds stretchable pieces as compact 9-slices. Run `python slice.py <outdir>`, then copy the PNGs to `Art/UI/`, `ui_borders.json` to `Art/UI/ui_borders.json`, and `splash_background.png` to `Art/Backgrounds/`.
- **Import:** `UiSpriteImporter` applies the sprite settings and the 9-slice borders from `ui_borders.json` (174 px per unit = the mockup's scale on the 1080x1920 canvas). The pieces are packed into `Art/Atlases/UI.spriteatlasv2`.
- **Scenes:** `SceneBuilder` (HUD, boosters, popup, lookbook, settings) and `SplashSceneBuilder` (Splash.unity: splash screen, then a loading screen with a live bar that loads Game.unity) use the pieces by name. Splash is the first scene in the build.
- **Settings:** music, sound, vibration and notification switches are saved in the player's progress. Sound mutes the game, and vibration buzzes on each collection (phones only). Music and notifications are stored but have nothing to drive yet. Set the Privacy Policy and Terms links in GameConfig; empty links show "Coming soon!".
- **Gameplay background:** `Art/Backgrounds/gameplay_background.png` was made by Codex image generation from the mockups. The prompt is in `Assets/GameData/Graphics/UI/Slicer~/codex_gameplay_background_prompt.txt`. `SceneBuilder` uses it when the file exists, otherwise it falls back to the generated gradient. `StageBackdrop.preserveAspect` cover-fits it without stretching.
- **Photo shoot screen** (from `Graphics/UI/Photoshoot.png`):
  - `Slicer~/slice_shoot.py` cuts these pieces from the mockup, with the baked-in text removed:
    - the Lookbook pill, the coin capsule and the info strip;
    - the green NEXT SHOW button, with its arrow kept in the art;
    - the laurel, the star coin and the check, flame and star icons.
  - Codex generated three images:
    - `shoot_masthead`, the RUNWAY banner with an empty subtitle plate;
    - `shoot_plaque`, the rating plaque with nothing on it;
    - `Art/Backgrounds/photoshoot_background.png`, the empty hall.
  - The Codex prompts are in `Slicer~/codex_photoshoot_*_prompt.txt`.
  - The banner and plaque were made on a flat green backdrop, which `Slicer~/key_green.py` removes.
  - To rebuild just this screen in the open scene (for example `GamePlay.unity`), use **Runway Sort > Build > Rebuild Photo Shoot Screen (open scene)**.
  - The info strip shows one slot each for the base reward, the streak and the rating bonus; a null slot is hidden.

## Banner ad space

The bottom of the screen is kept free for a banner ad. The banner sits at the bottom centre, just above the home bar, and is 50 dp tall on phones and 90 dp on tablets. `BannerSpace` (in `Scripts/Game/UI`) is the single place that works out this space.

What stays above the banner:
- The HUD's `SafeArea` (when `reserveBanner` is on).
- The board, through `StageCamera.BoardRect`.
- The popups and the photo shoot content, through a `BannerInset` on each.
- The photo shoot's hall background stays full screen; only its content moves up.

`BannerBackground` paints the strip black on its own top-most overlay canvas, `BannerCanvas`, and blocks taps there.

To turn the space off (for example after a "No Ads" purchase), set `BannerSpace.Reserved = false`. The black strip hides and everything slides back down.

To add all of this to a scene you keep by hand, use **Runway Sort > Build > Fit Open Scene For Banner Ad**.
