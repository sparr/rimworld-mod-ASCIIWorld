# Compatibility with other mods

ASCIIWorld replaces how things are drawn, not what they are, so most mods work with it unchanged: their things get glyphs from the glyph rules, their windows take the text theme, and their icons keep their own art unless a glyph is listed for them (`docs/MODDING.md`). What does not fit is a mod that draws its own pictures (a minimap, portraits, art in dialogs), or one that adds to a part of vanilla's interface ASCIIWorld draws itself (the time controls, the colonist bar, the command buttons, the main-button bar).

## Tested

Each list below was loaded all at once, between Harmony and ASCIIWorld, with RimWorld 1.7.5028 and 1.6.4871 (2026-12-05). ASCIIWorld's in-game tests pass with each list on both versions, and the game log has no errors or exceptions. `COMPAT=1 ./test.sh 1.6 1.7` repeats the first run and `COMPAT=1 COMPAT_LIST=Tests/compat-ui-mods.txt ./test.sh 1.6 1.7` the second. With other mods loaded, the tests also open every main tab, inspector tab on a colonist and a shelf, and settings window those mods add, and screenshot each with ASCIIWorld on and off.

Popular mods, and mods that draw where ASCIIWorld does (`Tests/compat-mods.txt`; 153 of 153 checks on each version). Dubs Mint Minimap, Clean Research Sort, and Keyz' Allow Utilities are no longer in the test machine's Workshop folder; they were last in the run on 2026-11-29, with fewer checks.

| Mod | Workshop | Result |
|---|---|---|
| Vanilla Expanded Framework | 2023507013 | Works. |
| Smart Speed | 1504723424 | Works. ASCIIWorld draws the time controls itself, so anything Smart Speed adds to vanilla's time control buttons does not show there. |
| Dubs Mint Menus | 1446523594 | Works. |
| Dubs Mint Minimap | 1662119905 | Worked on 2026-11-29. The minimap shows the game's own colors and pictures, not glyphs. |
| Achtung! | 730936602 | Works. Its welcome dialog shows its own tutorial pictures, inside the text-style window; its "Selection tools" command is a row in the command bar. |
| Quality Colors (Continued) | 3513846773 | Works. |
| Nice Bill Tab | 3520130671 | Works. |
| Clean Research Sort | 3566639513 | Worked on 2026-11-29. ASCIIWorld's research list orders projects by tech level and then by their place in the tree; switch the research list off (Interface settings) to see the tree. |
| Keyz' Allow Utilities | 3524716849 | Worked on 2026-11-29. |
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

"Works" means the mod loads and runs alongside ASCIIWorld through the tests (a colony, its windows and tabs, the world map, and clicks on the reworked interface) with no errors. It does not mean every feature of the mod was tried.

## Known limits

- Mods that draw over the map with their own pictures (overlays, minimaps, effects) show those pictures, not glyphs.
- Mods that add buttons by patching vanilla's drawing of the time controls, the colonist bar, the gizmo grid, or the main-button bar lose those additions while ASCIIWorld's version of that part is switched on. Each part has its own setting under Interface, so it can be switched back to vanilla's.
- Mods' own icons, and panels drawn in their own colors, keep their art until a `UiIconDef` lists the icons. Mixing glyphs for some icons with art for others looked worse than keeping all of the art, so icons are not guessed from their names.
- Things from mods with custom graphics classes, render nodes, or draw overrides may still draw their own sprites; a `GlyphExtension` or a glyph rule covers most of them.
