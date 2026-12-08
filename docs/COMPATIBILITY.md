# Compatibility with other mods

ASCIIWorld replaces how things are drawn, not what they are, so most mods work with it unchanged: their things get glyphs from the glyph rules, their windows take the text theme, and their icons keep their own art unless a glyph is listed for them (`docs/MODDING.md`). What does not fit is a mod that draws its own pictures (a minimap, portraits, art in dialogs), one that replaces a vanilla screen with its own, or one that adds to a part of vanilla's interface ASCIIWorld draws itself (the time controls, the colonist bar, the command buttons, the main-button bar).

## Tested

Each list below was loaded all at once, between Harmony and ASCIIWorld, with RimWorld 1.7.5028 and 1.6.4871 (2026-12-05). ASCIIWorld's in-game tests pass with each list on both versions, and the game log has no errors or exceptions. `COMPAT=1 ./test.sh 1.6 1.7` repeats the first run and `COMPAT=1 COMPAT_LIST=Tests/compat-ui-mods.txt ./test.sh 1.6 1.7` the second. With other mods loaded, the tests also open every main tab, inspector tab on a colonist and a shelf, and settings window those mods add, and screenshot each with ASCIIWorld on and off.

Popular mods, and mods that draw where ASCIIWorld does (`Tests/compat-mods.txt`; 153 of 153 checks on each version). Dubs Mint Minimap, Clean Research Sort, and Keyz' Allow Utilities were not in that run; they pass with the rest of the list on 1.7.5031 and 1.6.4871 (2026-12-08, 168 of 168 checks on each).

| Mod | Workshop | Result |
|---|---|---|
| Vanilla Expanded Framework | 2023507013 | Works. |
| Smart Speed | 1504723424 | Works. ASCIIWorld draws the time controls itself, so anything Smart Speed adds to vanilla's time control buttons does not show there. |
| Dubs Mint Menus | 1446523594 | Works. |
| Dubs Mint Minimap | 1662119905 | Works. The minimap shows the game's own colors and pictures, not glyphs; its toggle and toolbar are glyphs. |
| Achtung! | 730936602 | Works. Its welcome dialog shows its own tutorial pictures, inside the text-style window; its "Selection tools" command is a row in the command bar. |
| Quality Colors (Continued) | 3513846773 | Works. |
| Nice Bill Tab | 3520130671 | Works. |
| Clean Research Sort | 3566639513 | Works. ASCIIWorld's research list orders projects by tech level and then by their place in the tree; switch the research list off (Interface settings) to see the tree. |
| Keyz' Allow Utilities | 3524716849 | Works. |
| Follow Target | 3555423377 | Works. |

The twelve most subscribed 1.7 mods that add or change interface, not counting those above (`Tests/compat-ui-mods.txt`; 149 of 149 checks on each version):

| Mod | Workshop | Result |
|---|---|---|
| Loading Progress | 3535481557 | Works. Its loading window was not looked at: the runs start straight into a colony. |
| Map Preview | 2800857642 | Works. Its settings window is in text; its map previews (on the new colony and world map screens) were not looked at. |
| DragSelect | 2599942235 | Works. |
| Level Up! | 1701592470 | Works. |
| Float Sub-Menus | 2864015430 | Works. |
| Nice Health Tab | 3328729902 | Works. Its body figure, condition icons, and checkboxes keep their own art. |
| Nice Inventory Tab | 3609897594 | Works. Its icons and panel colors keep their own art. |
| Useful Marks | 3506573327 | Works. |
| Dubs Performance Analyzer | 2038874626 | Works. Its logos keep their own art. |
| Architect Icons | 1195427067 | Works. The category icons keep their own art, beside the names. |
| Hospitality (Continued) | 3509486825 | Works, including its Guests tab. |
| Trade UI Revised | 2683622537 | Works. |

### On 1.7.5031 and 1.6.4871 (2026-12-08)

Five more lists, loaded the same way, with RimWorld 1.7.5031 and 1.6.4871. `COMPAT=1 COMPAT_LIST=<list> ./test.sh 1.6 1.7` repeats each, leaving out on 1.6 a mod made only for 1.7. ASCIIWorld's in-game tests pass with each list on both versions; with Better Architect Menu, the architect click test is skipped (below). With these lists the tests also report, by mod, any of the mod's things that fall back to a letter (none did), textures drawn without a glyph, and methods both mods patch; and with Vehicle Framework loaded, they spawn a vehicle and screenshot it.

Interface mods common in large mod lists (`Tests/compat-common-ui.txt`):

| Mod | Workshop | Result |
|---|---|---|
| Numbers | 1414302321 | Works. Its tab takes the text theme. |
| Architect Icons | 1195427067 | Works (see above). |
| Architect Menu Optimizer | 3697920753 | Works. |
| Better Architect Menu | 3563882422 | Works. It replaces the architect panel, so ASCIIWorld's architect list does not show (its click test is skipped), and its category icons keep their own art. |
| Nice Plants Menu | 3685058533 | Works. Its temperature icon is a glyph. |
| Nice Bill Tab | 3520130671 | Works. Its pause and settings buttons are glyphs; its progress bars keep their art. |
| Nice Bill Tab - Expansion | 3721023311 | Works. Its hide recipe button is a glyph. |
| [DR] Dream's Damage Indicators | 3789796309 | Works. Its damage numbers draw as text glyphs in its colors. |
| Mine Sight | 3769804600 | Works. Its ore overlay toggle is a glyph. |
| Perfect Placement | 3628576625 | Works. |
| Pawn Editor Forked | 3667931113 | Works. Its button in dev mode's toolbar is a glyph. |
| Replace Stuff - Continued | 3526354009 | Works. Its blueprint-over-rock toggle is a glyph. |
| Smarter Construction | 2202185773 | Works. |

Content mods common in large mod lists (`Tests/compat-common-content.txt`):

| Mod | Workshop | Result |
|---|---|---|
| Vehicle Framework, Vanilla Vehicles Expanded (with Tier 3 and Upgrades) | 3014915404, 3014906877, 3047892432, 3302208420 | Works. Vehicles draw as a box the size of their footprint, with `#` inside larger ones. Some vehicle parts (a Tier 3 turret) keep their art in the vehicle's icon. |
| Medieval Overhaul (with [SYR] Processor Framework) | 3219596926, 3210544395 | Works. Its Dark Forest biome shows its initial on the world map (see Known limits). |
| Vanilla Furniture Expanded, its Production module, Vanilla Weapons Expanded - Tribal and - Heavy Weapons | 1718190143, 1880253632, 2454918552, 2329126791 | Works. |
| Adaptive Storage Framework, [sbz] Neat Storage, Fridge, Bookcase | 3033901359, 3416243474, 3486264784, 3789304104 | Works. |
| Giddy-Up 2 - Continued | 3674332861 | Works. Its mount button is a glyph. |
| RunAndGun - Continued | 3562365100 | Works. |
| Dub's Paint Shop | 1579516669 | Works. Its paint brush command is a glyph. |
| Simple sidearms | 927155256 | Works, on 1.6.4871 too. It has no 1.7 build, so 1.7 loads its 1.6 one. Selecting a colonist froze the game in 0.1.0, when its command's label was drawn in a rect narrower than a character. |

The most subscribed 1.7 mods not in the lists above and needing no DLC, in two lists (`Tests/compat-popular-1.txt`, `Tests/compat-popular-2.txt`). All work:

- Vanilla Weapons Expanded with Quickdraw, Laser, Non-Lethal, Coilguns, Frontier, and Makeshift; Vanilla Furniture Expanded's Security, Medical, Farming, Power, Art, Spacer, Props and Decor, and Architect modules; Vanilla Armour Expanded and Vanilla Apparel Expanded; Vanilla Events Expanded and Vanilla Traits Expanded.
- Vanilla Textures Expanded. It gives vanilla's main buttons icons; those buttons show their labels instead.
- Dubs Bad Hygiene. Its need icons are glyphs.
- Vanilla Plants Expanded with More Plants and Succulents; Vanilla Cooking Expanded with Stews and Sushi; Vanilla Fishing Expanded with Fishing Treasures; Vanilla Brewing Expanded with Coffees and Teas; Vanilla Factions Expanded - Settlers and - Pirates; Vanilla Outposts Expanded; Vanilla Animals Expanded and - Endangered; Alpha Animals; Geological Landforms; XML Extensions; Vanilla Storytellers Expanded - Perry Persistent.

Popular mods that draw interface or pawns their own way, and Mod Menu+ (`Tests/compat-popular-3.txt`):

| Mod | Workshop | Result |
|---|---|---|
| RimHUD | 1508850027 | Works. Its pane keeps its own layout and colors; its play setting toggle is a glyph. |
| Interaction Bubbles | 1516158345 | Works. Its play setting toggle is a glyph. |
| Character Editor | 1874644848 | Works. Its main button and its editor's arrow buttons are glyphs; the editor's other buttons keep their own art. Its teleport tool ("select pawn") takes clicks on the map until it is cancelled, as without ASCIIWorld. |
| [NL] Facial Animation - WIP | 1635901197 | Works. Its main button is a glyph; its face editor keeps its own art. |
| Mod Menu+ | 3822565585 | Works. 1.7 only. |

Popular mods whose 1.7 builds are on GitHub, run from their repositories (no list file): Camera+ (zoom follows Camera+'s own zoom range and the map still draws pixel-perfect; at far zoom its colonist and animal markers cover the glyphs, and setting its dot size to 0 hides them), Humanoid Alien Races, Common Sense (its unload command is a glyph), Vanilla Social Interactions Expanded, Dubs Rimatomics (its main button and settings icons are glyphs), Rimefeller, Vanilla Hair Expanded, Vanilla Books Expanded, Vanilla Apparel Expanded - Accessories, Vanilla Weapons Expanded - Grenades, Vanilla Textures Expanded - Variations, and [FSF] Filth Vanishes With Rain And Time. All work.

"Works" means the mod loads and runs alongside ASCIIWorld through the tests (a colony, its windows and tabs, the world map, and clicks on the reworked interface) with no errors. It does not mean every feature of the mod was tried.

## Compatibility data

`Compat/<packageId>/` holds data that loads only with that mod: glyphs for its icons, and glyph rules for its things. There is data for Vehicle Framework (vehicles as boxes), Mine Sight, Replace Stuff - Continued, [DR] Dream's Damage Indicators, Dubs Bad Hygiene, Dubs Mint Minimap, Dubs Rimatomics, Dub's Paint Shop, Common Sense, Giddy-Up 2, Nice Bill Tab and its Expansion, Nice Plants Menu, Pawn Editor Forked, RimHUD, Interaction Bubbles, Character Editor, and [NL] Facial Animation. `docs/MODDING.md` describes the defs, for a mod that wants to ship its own.

## Known limits

- Mods that draw over the map with their own pictures (overlays, minimaps, effects) show those pictures, not glyphs.
- Mods that replace a vanilla screen or tab with their own (a research tree, a health or inventory tab, a trade window) show their version: its text and standard widgets take the text theme, but its art and layout stay, and ASCIIWorld's version of that screen, such as the research list, does not appear.
- Mods that add buttons by patching vanilla's drawing of the time controls, the colonist bar, the gizmo grid, or the main-button bar lose those additions while ASCIIWorld's version of that part is switched on. Each part has its own setting under Interface, so it can be switched back to vanilla's.
- Mods' own icons, and panels drawn in their own colors, keep their art until a `UiIconDef` lists the icons. Mixing glyphs for some icons with art for others looked worse than keeping all of the art, so icons are not guessed from their names.
- Biomes from mods and DLCs show their label's initial on the flat world map until a world glyph rule lists them.
- Things from mods with custom graphics classes, render nodes, or draw overrides may still draw their own sprites; a `GlyphExtension` or a glyph rule covers most of them.
