# Compatibility with other mods

ASCIIWorld replaces how things are drawn, not what they are, so most mods work with it unchanged: their things get glyphs from the glyph rules, their windows take the text theme, and their icons keep their own art unless a glyph is listed for them (`docs/MODDING.md`). What does not fit is a mod that draws its own pictures (a minimap, portraits, art in dialogs), or one that adds to a part of vanilla's interface ASCIIWorld draws itself (the time controls, the colonist bar, the command buttons, the main-button bar).

## Tested

With RimWorld 1.7.5021 and 1.6.4871, all at once, loaded between Harmony and ASCIIWorld: ASCIIWorld's in-game tests pass (136 of 136 on each version) with these mods active, and the game log has no errors or exceptions. Dubs Mint Minimap, Clean Research Sort, and Keyz' Allow Utilities were last in the run before 2026-11-29, with fewer checks. `COMPAT=1 ./test.sh` repeats the run; `Tests/compat-mods.txt` lists the mods.

| Mod | Workshop | Result |
|---|---|---|
| Vanilla Expanded Framework | 2023507013 | Works. |
| Smart Speed | 1504723424 | Works. ASCIIWorld draws the time controls itself, so anything Smart Speed adds to vanilla's time control buttons does not show there. |
| Dubs Mint Menus | 1446523594 | Works. |
| Dubs Mint Minimap | 1662119905 | Works. The minimap shows the game's own colors and pictures, not glyphs. |
| Achtung! | 730936602 | Works. Its welcome dialog shows its own tutorial pictures, inside the text-style window; its "Selection tools" command is a row in the command bar. |
| Quality Colors (Continued) | 3513846773 | Works. |
| Nice Bill Tab | 3520130671 | Works. |
| Clean Research Sort | 3566639513 | Works. ASCIIWorld's research list orders projects by tech level and then by their place in the tree; switch the research list off (Interface settings) to see the tree. |
| Keyz' Allow Utilities | 3524716849 | Works. |
| Follow Target | 3555423377 | Works. |

"Works" means the mod loads and runs alongside ASCIIWorld through the tests (a colony, its windows and tabs, the world map, and clicks on the reworked interface) with no errors. It does not mean every feature of the mod was tried.

## Known limits

- Mods that draw over the map with their own pictures (overlays, minimaps, effects) show those pictures, not glyphs.
- Mods that add buttons by patching vanilla's drawing of the time controls, the colonist bar, the gizmo grid, or the main-button bar lose those additions while ASCIIWorld's version of that part is switched on. Each part has its own setting under Interface, so it can be switched back to vanilla's.
- Mods' own icons keep their art until a `UiIconDef` lists them.
- Things from mods with custom graphics classes, render nodes, or draw overrides may still draw their own sprites; a `GlyphExtension` or a glyph rule covers most of them.
