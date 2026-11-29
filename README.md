# ASCIIWorld

A RimWorld mod that draws the game as a roguelike. Every map cell is one glyph from the IBM PC's code page 437 (or plain ASCII), colonists are `@`, dogs are `d`, walls are box-drawing lines, and color and blinking carry what pictures used to. The interface is redrawn in the same text: framed windows, `[x]` checkboxes, lettered menus, a message log, a colonist list, a command list, and a flat world map.

It changes only how the game is drawn. Saves, mods, and the game's rules are untouched, and it can be switched off at any time in its settings.

## Features

- **The map in glyphs.** Terrain, rock, walls and doors, buildings, items, plants, creatures, fire, projectiles, explosions, weather, and fog, each from glyph rules that cover every vanilla def. Walls and fences join their neighbors with box drawing; large buildings get outlines or repeated glyphs.
- **Color and status.** Truecolor from the game's own colors, or a 16-color palette (VGA and others). Statuses vanilla shows on the map (selected, drafted, downed, sleeping, broken down, out of power or fuel, mental breaks) show as blinking or alternating glyphs and colors.
- **Fonts.** Two font sets: Wyse 700 and IBM VGA bitmap fonts, drawn pixel perfect, and DejaVu Sans Mono. Zoom moves in whole steps so bitmap glyphs stay sharp.
- **The interface in text.** Windows with box-drawn frames, text buttons and checkboxes, glyph icons, and these reworked parts, each with its own setting:
  - a message log at the top left, with history;
  - a colonist list of `@ Name [mood] job` lines;
  - the selection's commands as a list of hotkeys and names;
  - the date, weather, temperature, alerts, and time controls at the bottom right, on the grid;
  - the architect's designators and the research projects as text lists;
  - the inspect pane, pawn tabs, main tabs, and dialogs in text glyphs;
  - float menus with letter keys.
- **A flat world map.** The planet as a grid of glyphs (biomes, mountains, rivers, roads, settlements as `@` in their faction's color), in an equirectangular, equal-area, or Mollweide projection, driven by the game's own world camera. The globe is a setting away.
- **The main menu and new colony pages**, including the starting site on the flat map.

## Requirements

- RimWorld 1.7 or 1.6.
- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077).

## Other mods

Things from other mods get glyphs from the same rules as vanilla's. A mod, or a patch written for one, can set its own glyphs with a `GlyphExtension`, and add glyph rules, world map rules, icons, palettes, and font sets: see [docs/MODDING.md](docs/MODDING.md). Mods tested alongside ASCIIWorld are listed in [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Building and testing

See [AGENTS.md](AGENTS.md): the layout of the code, `test.sh` (unit tests, and in-game tests in an isolated copy of the game that never reaches Steam), and `play.sh` (a game with the current build). Paths on your machine go in `local.env` (start from `local.env.example`).

## License

MIT for the code and data ([LICENSE](LICENSE)), except the fonts and the atlases made from them, which keep their fonts' licenses ([Common/Fonts/README.md](Common/Fonts/README.md)).
