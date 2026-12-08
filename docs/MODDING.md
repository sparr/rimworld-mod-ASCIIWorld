# Glyphs for other mods

ASCIIWorld draws every thing, terrain, and world tile as one glyph, and most of the interface as text. Content from other mods gets a glyph the same way vanilla content does, from the rules described here. Where the rules guess wrong for a mod, the mod, or a patch written for it, can say what to draw.

All of the formats below are ordinary Defs and XML, loaded by the game. None need code, and none need ASCIIWorld as a dependency, as long as they are only loaded when ASCIIWorld is: put `MayRequire="sparr.asciiworld"` on a `GlyphExtension`'s list item (the game skips the item when ASCIIWorld is not active, instead of reporting an unknown class), and put Defs of ASCIIWorld's types in a folder that `LoadFolders.xml` loads only `IfModActive="sparr.asciiworld"`, or add them with `PatchOperationFindMod`.

## Colors

Every color is a `ColorSpec` with two parts, one for each palette mode:

```xml
<fg><ansi>LightGreen</ansi><rgb>64DC64</rgb></fg>
```

- `ansi`: the color in 16-color mode, one of `Black`, `Red`, `Green`, `Brown`, `Blue`, `Magenta`, `Cyan`, `LightGray`, `DarkGray`, `LightRed`, `LightGreen`, `Yellow`, `LightBlue`, `LightMagenta`, `LightCyan`, `White`. `FromDef` and `FromStuff` take the 16-color index of the def, or of the thing's stuff, from the color rules below.
- `rgb`: the color in truecolor mode, as `RRGGBB`. `FromDef` and `FromStuff` take the game's own color for the def or its stuff. Left empty, truecolor uses the palette color of `ansi`.

## GlyphExtension

A `DefModExtension` on a `ThingDef` or `TerrainDef`. It wins over every glyph rule. Every field is optional; fields left out come from the rules.

```xml
<ThingDef>
  <defName>MyMod_Ansible</defName>
  ...
  <modExtensions>
    <li Class="ASCIIWorld.GlyphExtension" MayRequire="sparr.asciiworld">
      <glyph>Ω</glyph>
      <ascii>O</ascii>
      <fg><ansi>LightMagenta</ansi><rgb>E678E6</rgb></fg>
    </li>
  </modExtensions>
</ThingDef>
```

From another mod, or for a mod you do not maintain, add it with a patch that runs only when ASCIIWorld is active:

```xml
<Patch>
  <Operation Class="PatchOperationFindMod">
    <mods><li>ASCIIWorld</li></mods>
    <match Class="PatchOperationAddModExtension">
      <xpath>Defs/ThingDef[defName="MyMod_Ansible"]</xpath>
      <value>
        <li Class="ASCIIWorld.GlyphExtension">
          <glyph>Ω</glyph>
          <ascii>O</ascii>
        </li>
      </value>
    </match>
  </Operation>
</Patch>
```

| Field | Meaning |
|---|---|
| `glyph` | One code page 437 character (the IBM PC character set: ASCII plus `☺♥♣♠•○►▲≈≡±÷°·█▓▒░` and box drawing). |
| `ascii` | One ASCII character, shown when code page 437 is off. Needed when `glyph` is not ASCII; otherwise `glyph` is used. |
| `glyphLarge`, `asciiLarge` | For creatures at or above the size threshold (human size by default), as with vanilla's small and large animals. |
| `fg`, `bg` | The glyph's color and its cell's background, as `ColorSpec`s. |
| `hidden` | `true` draws nothing for the def. |
| `link` | `Double` or `Single`: draw as box-drawing lines joined to linked neighbors, as walls and fences do. |
| `pattern` | For buildings larger than one cell: `Repeat` (the glyph in every cell), `Border` (a box-drawn outline with the glyph in the middle), or `Auto` (the default, chosen by size). |

The game reports a glyph that is not one valid character as a config error at startup.

## Glyph rules: GlyphRuleDef

The rules ASCIIWorld ships (`Common/Defs/GlyphRules/`) give every vanilla def a glyph. A mod can add its own. A rule matches defs by the facts below; among matching rules, the glyph comes from the highest-priority rule that sets one, the foreground color from the highest that sets `fg`, and the background from the highest that sets `bg`, so a rule can recolor without changing the glyph.

```xml
<ASCIIWorld.GlyphRuleDef>
  <defName>MyMod_Robots</defName>
  <priority>45</priority>
  <match><thingClasses><li>MyMod.Robot</li></thingClasses></match>
  <glyph>r</glyph>
  <glyphLarge>R</glyphLarge>
  <fg><ansi>LightCyan</ansi><rgb>64DCDC</rgb></fg>
</ASCIIWorld.GlyphRuleDef>
```

Priorities used by the shipped rules: 0 generic by category, 10 by tag, 20 by body or class, 30 by keyword, 40 and up for specific defs. Each file in `Common/Defs/GlyphRules/` lists its own at the top.

`match` takes any of these lists; a rule matches when every list it gives matches:

| List | Matches when |
|---|---|
| `kinds` | the def is a `Thing` or a `Terrain`. |
| `defNames` | the def's `defName` is listed. |
| `keywords` | a word of the def's `defName`, or a run of consecutive words, is listed, ignoring case. Words are split at capitals, digits, and underscores: `Mech_CentipedeBlaster` has `Mech`, `Centipede`, and `Blaster`, and matches `CentipedeBlaster` too. |
| `tags` | the def has any of these tags (below). |
| `allTags` | the def has all of these tags. |
| `notTags` | the def has none of these tags. |
| `bodies` | a creature's `BodyDef` is listed. |
| `thingClasses` | the def's `thingClass`, or a class it derives from, is listed (by class name). |
| `stuffCategories` | a stuff def is in one of these stuff categories. |

Tags come from the def itself: `terrain`, `water`, `deepWater`, `bridge`, `floor`, `terrain:<tag>`; `thing`, `category:<ThingCategory>`, `item`, `building`, `plant`, `pawn`, `projectile`, `filth`, `mote`, `gas`; `stuff`, `madeFromStuff`, `stuff:<category>`; `creature`, `humanlike`, `animal`, `mechanoid`, `insect`, `entity`; `corpse`, `minified`, `blueprint`, `frame`, `fire`; `door`, `bed`, `trap`, `workbench`, `storage`, `turret`, `seat`, `naturalRock`, `ore`, `wall`, `fence`, `conduit`, `light`, `power`; `tree`, `crop`; `apparel`, `weapon`, `drug`, `food`, `medicine`, `chunk`; `tc:<ThingCategoryDef>` for each of its thing categories and their parents.

A rule's fields beyond `match` are those of `GlyphExtension`. A def no rule gives a glyph shows its label's first letter; the dev-mode debug action "ASCIIWorld, Glyph fallback report" lists those, which is the list of defs that need a rule.

## Color rules: ColorRuleDef

The 16-color index (and the truecolor color, for the "authored only" truecolor source) of a stuff or other def, which `FromStuff` and `FromDef` resolve to. Matched like glyph rules; the highest-priority match wins.

```xml
<ASCIIWorld.ColorRuleDef>
  <defName>MyMod_Obsidian</defName>
  <priority>40</priority>
  <match><defNames><li>MyMod_BlocksObsidian</li></defNames></match>
  <ansi>DarkGray</ansi><rgb>2A2234</rgb>
</ASCIIWorld.ColorRuleDef>
```

## World map tiles: WorldGlyphDef

The flat world map draws a glyph per tile from these rules (`Common/Defs/WorldGlyphs/`), layered like glyph rules. A mod that adds biomes should give each one a rule.

```xml
<ASCIIWorld.WorldGlyphDef>
  <defName>MyMod_World_CrystalFields</defName>
  <priority>10</priority>
  <match><biome>MyMod_CrystalFields</biome></match>
  <glyph>♦</glyph>
  <ascii>*</ascii>
  <fg><ansi>LightCyan</ansi><rgb>96E6F0</rgb></fg>
</ASCIIWorld.WorldGlyphDef>
```

`match` takes `biome` (a `BiomeDef`), `hilliness` (`Flat`, `SmallHills`, `LargeHills`, `Mountainous`, `Impassable`), `river` (`true` for tiles with a river), `road` (`true` for tiles with a road), and `roads` (a list of `RoadDef`s). The shipped priorities: 5 to 7 hilliness backgrounds, 10 biomes, 20 mountains, 30 rivers, 40 roads.

## Interface icons: UiIconDef

Icons drawn from a texture path are replaced by glyphs listed in a `UiIconDef` (`Common/Defs/UiIcons.xml`). Icons of things and terrain need no entry: they show the def's map glyph. A mod with its own gizmo or button icons can list them:

```xml
<ASCIIWorld.Interface.UiIconDef>
  <defName>MyMod_Icons</defName>
  <icons>
    <li><tex>UI/Commands/MyMod_Overclock</tex><glyph>↑</glyph><ascii>^</ascii><fg><ansi>Yellow</ansi><rgb>F0DC50</rgb></fg></li>
  </icons>
</ASCIIWorld.Interface.UiIconDef>
```

| Field | Meaning |
|---|---|
| `tex` | The texture's path under `Textures/`, as `ContentFinder` loads it. |
| `glyph`, `ascii` | One character draws a square glyph; two or three draw as text. |
| `fg` | The color. |
| `text` | `true` draws one character as a text glyph, to match neighbors drawn as text. |
| `tint` | `true` takes the color vanilla tints the icon with instead of `fg`. |
| `block` | `true` fills the whole icon with the color, darkened, with the glyph in its corner, for icons vanilla draws labels over. |

An icon with no entry keeps its own texture. In a game run with `-asciiworldtest`, the test report lists the textures it drew without a glyph.

## Designation colors: MarkColorDef

The cells and things a designation targets show their glyphs over a background color (`Common/Defs/MarkColors.xml`). A mod that adds a `DesignationDef` can give it one; designations no def lists use the def named `Default`.

```xml
<ASCIIWorld.MarkColorDef>
  <defName>MyMod_Marks</defName>
  <designations><li>MyMod_Polish</li></designations>
  <bg><ansi>Cyan</ansi><rgb>1E5A64</rgb></bg>
</ASCIIWorld.MarkColorDef>
```

Keep these dark, so glyphs stay readable over them; in 16 colors, use the dark half of the palette (`Red` to `Cyan`). Zones and plans use their own colors.

## Flecks: FleckGlyphDef

Vanilla draws no flecks while ASCIIWorld is on. Flecks listed in a `FleckGlyphDef` (`Common/Defs/FleckGlyphs.xml`) show as a glyph in their cell for their lifetime:

```xml
<ASCIIWorld.FleckGlyphDef>
  <defName>MyMod_Sparkle</defName>
  <flecks><li>MyMod_SparkleFleck</li></flecks>
  <glyph>*</glyph>
  <fg><ansi>Yellow</ansi><rgb>F0DC50</rgb></fg>
</ASCIIWorld.FleckGlyphDef>
```

Motes are things, and take glyph rules like any other (`Common/Defs/GlyphRules/Misc.xml` hides them unless a rule gives one a glyph). So are skyfallers (`Skyfaller` and its subclasses), which draw where vanilla puts them in flight rather than on a cell, above the lighting. The "Show motes and falling objects" setting hides both, except progress bars.

## Font sets: FontSetDef

A font set is a pair of glyph atlases (square glyphs for the map, and half-width glyphs for text) and, optionally, the fonts for vanilla's interface text. `tools/make_glyphs.py` renders them and writes `Common/Defs/FontSets.xml`; the defs are not written by hand.

To add a font set, add an entry to `FONT_SETS` in `tools/make_glyphs.py`, put the font files and their license under `tools/fonts/<dir>/`, and run `python3 -I tools/make_glyphs.py`. An entry gives:

- a name, a label, and the mode: `bitmap` for pixel fonts drawn at whole-number scales, `truetype` for outline fonts drawn filtered;
- `text`: the text font, its size in points, and its cell size in pixels (width, height, with the width half the height);
- optionally `square_native`: a real square font for the map; without one, the square glyphs are made from the text font, centered, doubled in width, or mixed (line drawing doubled, the rest centered);
- optionally `ui`: the fonts for vanilla's `Tiny`, `Small`, and `Medium` text, with their sizes. After changing these, run `tools/unity-fonts/build.sh` to rebuild the font bundle (see `AGENTS.md`).

Each atlas is a 16 by 16 grid of cells in code page 437 order, white glyphs on transparent, with cell 0 solid for backgrounds. A font set may come from another mod: its `FontSetDef` paths are resolved in that mod's folders.

## Palettes: PaletteDef

The 16 colors of the 16-color mode, in ANSI order (black, red, green, brown, blue, magenta, cyan, light gray, then dark gray and the bright variants), and the background used when the background option is "palette":

```xml
<ASCIIWorld.PaletteDef>
  <defName>MyMod_Amber</defName>
  <label>amber monitor</label>
  <colors>000000 552200 774400 AA6600 663300 884400 AA7722 DD9933 332200 BB5500 DD8800 FFBB33 995511 CC7722 FFCC55 FFEE99</colors>
  <background>000000</background>
</ASCIIWorld.PaletteDef>
```
