# ASCIIWorld

A RimWorld 1.7 and 1.6 mod that draws the map as a roguelike: one glyph per cell on a solid background, in code page 437 or ASCII, with truecolor or 16-color palettes.

## Layout

- `Source/ASCIIWorld.Core/`: game-independent code (`netstandard2.0`): the code page 437 table, colors and palettes, `DefFacts` and the tags derived from them, glyph and color rules, the `Classifier`, the `ColorResolver`, box drawing for links and multi-cell patterns (`Links.cs`), and the status schedule (`Statuses.cs`). Compiled into the mod assembly, and on its own for the unit tests.
- `Source/ASCIIWorld/`: the game side. Multi-targets `net48` (1.6) and `net10.0` (1.7) against `Krafs.Rimworld.Ref`, with Harmony from the Harmony mod's Workshop folder (`HarmonyMod` property), and writes `1.6/Assemblies/` and `1.7/Assemblies/`. Both versions are targets: 1.7 is the native one, and every feature is built and tested on 1.6 too. 1.6-only code: the UI font AssetBundle, and `xdotool` input in the tests.
  - `Defs.cs`: `GlyphRuleDef`, `ColorRuleDef`, `PaletteDef`, `FontSetDef`. Rule Def fields match the Core rule classes field for field, because the unit tests read the same XML into the Core types.
  - `FactsBuilder.cs`: `DefFacts` from loaded defs. `Tests/ASCIIWorld.Tests/VanillaData.cs` builds the same facts from vanilla XML; change both together.
  - `Glyphs.cs`: classification and color caches, the current atlas, and `For(Thing)`, which turns a thing and its state (faction, door open, crop stage, fire, projectile direction, blueprint, corpse) into a glyph and colors.
  - `GlyphAtlas.cs`, `GlyphDrawer.cs`: atlas textures and materials, printing into section meshes, per-frame drawing, `SectionLayer_GlyphTerrain`, and `SectionLayer_GlyphFog`. `GlyphAtlas.Load` keeps one atlas per file, and `AtlasTextures` loads each atlas texture once for the map and the interface and reads its pixels once for code that composes glyphs on the CPU (the cursor, the main menu, the world chunks).
  - `MapReprint.cs`: the glyph layers' mesh flags, and a per-map condition that reprints the map when it changes. `Caches.cs`: static caches holding maps, pawns, or world data register here, and are cleared when the maps and world are cleared or a map is removed.
  - `CellLooks.cs`: the glyph one cell of a thing shows: linked walls and fences, multi-cell patterns, and statuses (`Core/Statuses.cs` schedules them).
  - `Overlays.cs`: drawn each frame in place of vanilla's `OverlayDrawer` icons: statuses on printed things, and cell cycling.
  - `Lighting.cs`: `SectionLayer_GlyphLighting` (vanilla's lighting overlay, flat per cell) in truecolor, and dark-cell bands in 16-color mode.
  - `Effects.cs`: explosions and weather as overlay glyphs.
  - `UI/UiGlyphs.cs`, `UI/Theme.cs` (namespace `ASCIIWorld.Interface`, since `ASCIIWorld.UI` would hide Verse's `UI`): the interface toolkit's glyphs and frames, and the theme for vanilla's windows, sections, and buttons. `UI/TextWidgets.cs`: vanilla's checkboxes, radio buttons, sliders, close buttons, bars, and IMGUI's skin as text, through a prefix on the method every `GUI.DrawTexture` overload ends in (`TextWidgets.DrawTextureTarget`), so other mods' draws are covered too. `UI/Chrome.cs`: the main-button bar's subtle buttons, gizmo backgrounds, and tabs. `UI/GridText.cs`: labels in text glyphs on the screen grid: placed for the reworked readouts, the resource readout, and the version text in the corner, and wrapped in place for every other `Widgets.Label`, other mods' windows included, through one prefix. Panels along a screen edge fill out to it with `UiGlyphs.FillToEdges`, since the grid's rows meet the main-button bar and rarely start at the top. Enlarged bitmap glyphs are drawn as solid rectangles (`UiGlyphs.DrawEnlarged`): 1.7's interface drawing samples textures bilinearly whatever their filter mode. `UI/Corner.cs`: the map's and the world's bottom right corner on the grid. `UI/Notifications.cs`: letters and alerts as grid rows, their popups pinned beside them. `UI/Tooltips.cs`: tooltips pinned beside the region that shows them, not following the mouse. `UI/MouseAttachment.cs`: a selected designator's icon drawn into the hardware cursor, so it does not trail the mouse. `UI/CommandBar.cs`: the selection's commands as a text list. `UI/TextList.cs`: what the command bar, architect list, and research list share (panel, rows, hotkeys, a command row's tooltip and refusal). `UI/ColonistList.cs`: the colonist bar as lines of text. `UI/EdgeDeadZones.cs`: no edge scrolling over the panels on the screen's edges. `UI/MessageLog.cs`: messages and letters as a log. `UI/Menus.cs`: lettered float menus. `UI/ResearchList.cs`: the research tab as a text list. `UI/ArchitectList.cs`: the architect category's designators as a text list. `UI/MainMenu.cs`: the main menu's starfield, planet, and title, composed once into one texture. `UI/Icons.cs`: icons as glyphs, from things' and terrain's map glyphs, pawns' glyphs for portraits, and `Common/Defs/UiIcons.xml` for vanilla's UI textures; `Tests/out/<version>/spikes.txt` lists textures drawn without one.
  - `GlyphsState`: windows are drawn on the loading screen, before `Glyphs` may initialize. Code that can run then checks `GlyphsState.Active`, never `Glyphs.Active`, whose static constructor would otherwise run with no defs loaded.
  - `UiFonts.cs`: vanilla's UI text in the interface font set's fonts, from `Common/AssetBundles/asciiworld_fonts_<platform>`, or on 1.7 from the TTFs in `Common/Fonts/<set>/ui/`.
  - `Patcher.cs`: registers one class's Harmony patches. Each patched class has an `Apply(Harmony)` that `Patches.Apply` calls. A missing target or a rejected patch is logged as a warning and skipped, so the rest of the mod still patches; the in-game startup test fails on any (`Patcher.Failures`).
  - `Patches.cs`: prefixes on every declared override of `Thing.Print` and `Thing.DynamicDrawPhaseAt` in every loaded assembly, found by reflection at startup, so other mods' thing classes are covered. Also hides the vanilla section layers listed in `SuppressedLayers`, flecks, weather, and silhouettes, and snaps the camera for pixel-perfect bitmap fonts. Every patch does nothing while the mod is switched off.
  - `World/FlatWorld.cs`, `World/WorldGlyphs.cs`: the flat world map, its tile glyph rules (`WorldGlyphDef`), and the longitude and latitude to tile lookup. `Core/WorldProjection.cs` holds the projections and the cell grid in the projected plane.
  - `Settings.cs`, `ASCIIWorldMod.cs`: options, presets, the settings window, and the experiment keys.
- `Common/`: the load folder shared by both versions.
  - `Defs/GlyphRules/*.xml`, `Defs/ColorRules/*.xml`: the rules. Priorities are documented at the top of each file.
  - `Defs/WorldGlyphs/WorldGlyphs.xml`: world map tile rules (a unit test checks that every vanilla biome has one).
  - `Defs/Palettes.xml`, `Defs/KeyBindings.xml`, `Defs/UiIcons.xml` (vanilla UI texture paths to glyphs; a unit test checks the paths against the textures in 1.7's `Assets.zip`).
  - `Defs/FontSets.xml` and `Fonts/<set>/*.png`: generated by `tools/make_glyphs.py` from the fonts in `tools/fonts/`. Do not edit them by hand.
- `Compat/<packageId>/`: data for another mod (`UiIconDef`s for its textures, glyph rules), loaded by `LoadFolders.xml` only while that mod is active (`IfModActive`). `Tests/ASCIIWorld.Tests/CompatTests.cs` checks each folder's load entries and glyphs, and its texture paths against the mod when the mod is in `$RIMWORLD_WORKSHOP`.
- `tools/make_glyphs.py`: renders the atlases (a 16x16 grid by CP437 code, cell 0 solid) and writes `FontSets.xml`. Run with `python3 -I tools/make_glyphs.py`.
- `tools/fonts/`: font sources, each with its license.
- `tools/unity-fonts/`: a Unity 2022.3.35f1 project (RimWorld 1.6's version) whose `build.sh` builds the UI font AssetBundle from `fonts.json`, which `make_glyphs.py` writes. Keep the `com.unity.modules.*` built-ins in its `Packages/manifest.json`; without the assetbundle module, 1.6 rejects the bundle. Run it after changing a font set's UI fonts.
- `LICENSE`: MIT for the code and data, except the fonts and atlases, which keep their fonts' licenses (`Common/Fonts/README.md`).

The built DLLs and atlases are committed, so the repository is a working mod folder.

## Paths on this machine

`test.sh`, `play.sh`, and the builds take machine-specific paths from the environment or from `local.env` in the mod root (gitignored; start from `local.env.example`): `RIMWORLD_COPIES` (runnable game copies: copies of the install folder with `steam_appid.txt` removed, one per version, named by `Version.txt`; the unit tests read them and the in-game tests run them) and `RIMWORLD_WORKSHOP` (Steam's Workshop content for RimWorld, for the Harmony mod the build references, and the compatibility run's mods). None has a default; each script says which it needs.

## Building

    dotnet build -c Release Source/ASCIIWorld/ASCIIWorld.csproj   # with RIMWORLD_WORKSHOP set (see above)

## Testing

    ./test.sh            # 1.7
    ./test.sh 1.6 1.7    # both versions
    ./test.sh 1.6        # one version
    SKIP_GAME=1 ./test.sh
    HEADLESS=1 ./test.sh 1.7
    COMPAT=1 ./test.sh  # also the map tests with the mods in Tests/compat-mods.txt loaded
    COMPAT=1 COMPAT_LIST=Tests/compat-ui-mods.txt ./test.sh  # the same with twelve popular interface mods
    COMPAT=1 COMPAT_ONLY=1 ./test.sh  # only the runs with other mods
    ./test.sh 1.7.5028  # a full version runs that copy rather than the newest

1. Stage 2, `Tests/ASCIIWorld.Tests`: xUnit tests of Core. They also load every vanilla def from the newest copy of each version in `$RIMWORLD_COPIES` (`Data/`, with `ParentName` inheritance, and class ancestry read from its `Assembly-CSharp.dll` by `GameTypes.cs`) and fail if any def falls back to its label's initial, or lacks an authored 16-color index. `ReportTests` writes `Tests/out/classification-<version>.txt`, every vanilla def with its glyph, colors, and the rules that chose them.
2. Stage 4, `Tests/ASCIIWorld.GameTests`: a test mod, run in the game copy from `$RIMWORLD_COPIES/<version>/` with `-quicktest`. It does nothing unless the game is started with `-asciiworldtest=<report path>`. It checks the loaded state (4a), then builds a fixed scene in the colony, checks the glyph chosen for each thing in it, and takes a screenshot under each of several display options into `Tests/out/<version>/screenshots/` (4b). Then it clicks the reworked interface (4c, `ClickTests.cs`): synthetic mouse and key input goes into UnityStubs' `InputRuntime` from a coroutine waiting on `WaitForEndOfFrame`, which resumes just before Waylith dispatches the frame's input, so the clicks travel the game's own input path; each click is checked against the game's state (drafted, selected, toggled, time speed, open dialog). On 1.6, which runs on a private X display (headless gamescope's), the same input goes to the game's window as X events through `xdotool` (pointer moves relative to the window, buttons and keys through XTEST). A startup check fails if anything logged an error while the game loaded. The panels record the rects they drew in their last repaint for the tests to aim at. With other mods loaded (`COMPAT=1`), it also opens every main tab, inspector tab on the colonist and the shelf, and settings window those mods add, and screenshots each with ASCIIWorld on and off (`ModWindowTests.cs`, `mod-*.png`); adds scenes for things those mods add (`CompatScenes.cs`: a Vehicle Framework vehicle on the map and in its info card); and writes `compat.txt` beside the report (`CompatReport.cs`), grouped by mod: their defs whose glyph falls back to the label's initial, biomes without a world rule, textures drawn without a glyph, and methods ASCIIWorld patches that they patch too. It writes a JSON report and quits. A second, short run of each version without `-quicktest` stops at the main menu, closes the first-launch dialog, and takes its screenshot, then one of the loading screen during a long event it queues, then steps through a new colony's pages (generating a world) with a screenshot of each (report in `Tests/out/<version>/menu/`).

Stage 4 launches through `Tests/rimworld-env.sh`. It gives each run a fresh `HOME`, `XDG_CONFIG_HOME`, and `-savedatafolder` under `Tests/out/<version>/`, refuses a copy containing `steam_appid.txt`, fails if `~/.local/share/Steam/logs/gameprocess_log.txt` gains a line for app 294100, and links the mods into the copy's `Mods/` only for the run. For screenshots, 1.7 renders offscreen on the GPU (`WAYLITH_BACKEND=Offscreen`) and 1.6 renders on the GPU in headless `gamescope`, into its private Xwayland display (or on `Xvfb` with software GL where gamescope is missing). `HEADLESS=1` runs 1.7 with `-Headless` instead, which renders nothing.

## Playing

    ./play.sh                 # 1.7, at the main menu, on your display
    ./play.sh 1.6 -quicktest

Builds the mod and starts the game with Harmony and ASCIIWorld, isolated in the same way, with its profile and saves kept in `Tests/out/play/<version>/`. The experiment keys are unbound by default; bind them under Options, Keyboard config, ASCIIWorld.
