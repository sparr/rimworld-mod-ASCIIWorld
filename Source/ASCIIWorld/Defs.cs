using System.Collections.Generic;
using System.IO;
using ASCIIWorld.Core;
using RimWorld;
using Verse;

namespace ASCIIWorld
{
	// Field names match ASCIIWorld.Core.GlyphRule, which the unit tests read from the same XML.
	public class GlyphRuleDef : Def
	{
		public int priority;
		public RuleMatch match = new RuleMatch();
		public string glyph = "";
		public string ascii = "";
		public string glyphLarge = "";
		public string asciiLarge = "";
		public ColorSpec fg = new ColorSpec();
		public ColorSpec bg = new ColorSpec();
		public bool hidden;
		public LinkStyle link;
		public PatternKind pattern;

		public GlyphRule ToRule() => new GlyphRule
		{
			name = defName,
			priority = priority,
			match = match ?? new RuleMatch(),
			glyph = glyph ?? "",
			ascii = ascii ?? "",
			glyphLarge = glyphLarge ?? "",
			asciiLarge = asciiLarge ?? "",
			fg = fg ?? new ColorSpec(),
			bg = bg ?? new ColorSpec(),
			hidden = hidden,
			link = link,
			pattern = pattern,
		};
	}

	// A def's glyph set by the def itself, for other mods (or patches written for them):
	//   <modExtensions>
	//     <li Class="ASCIIWorld.GlyphExtension">
	//       <glyph>Ω</glyph><ascii>O</ascii>
	//       <fg><ansi>LightMagenta</ansi><rgb>E678E6</rgb></fg>
	//     </li>
	//   </modExtensions>
	// Every field is optional; the ones given win over the glyph rules, and the rest come from
	// the rules as usual. docs/MODDING.md describes the fields.
	public class GlyphExtension : DefModExtension
	{
		public string glyph;
		public string ascii;
		public string glyphLarge;
		public string asciiLarge;
		public ColorSpec fg;
		public ColorSpec bg;
		public bool? hidden;
		public LinkStyle? link;
		public PatternKind? pattern;

		public override IEnumerable<string> ConfigErrors()
		{
			foreach (string e in base.ConfigErrors())
				yield return e;
			foreach ((string name, string value) in new[] { ("glyph", glyph), ("glyphLarge", glyphLarge) })
				if (value != null && (value.Length != 1 || !Cp437.Contains(value[0])))
					yield return $"GlyphExtension {name} \"{value}\" is not one code page 437 character";
			foreach ((string name, string value) in new[] { ("ascii", ascii), ("asciiLarge", asciiLarge) })
				if (value != null && (value.Length != 1 || !Cp437.IsAscii(value[0])))
					yield return $"GlyphExtension {name} \"{value}\" is not one ASCII character";
		}

		// The rules' spec with this extension's fields over it.
		public GlyphSpec Apply(GlyphSpec s)
		{
			var r = new GlyphSpec
			{
				Glyph = s.Glyph, Ascii = s.Ascii, GlyphLarge = s.GlyphLarge, AsciiLarge = s.AsciiLarge,
				Fg = s.Fg, Bg = s.Bg, Hidden = s.Hidden, Fallback = s.Fallback, Link = s.Link, Pattern = s.Pattern,
				GlyphRule = s.GlyphRule, FgRule = s.FgRule, BgRule = s.BgRule,
			};
			if (!glyph.NullOrEmpty())
			{
				r.Glyph = glyph[0];
				r.Ascii = !ascii.NullOrEmpty() ? ascii[0] : Cp437.IsAscii(glyph[0]) ? glyph[0] : s.Ascii;
				r.Fallback = false;
				r.GlyphRule = "GlyphExtension";
			}
			else if (!ascii.NullOrEmpty())
				r.Ascii = ascii[0];
			if (!glyphLarge.NullOrEmpty())
			{
				r.GlyphLarge = glyphLarge[0];
				r.AsciiLarge = !asciiLarge.NullOrEmpty() ? asciiLarge[0] : Cp437.IsAscii(glyphLarge[0]) ? glyphLarge[0] : r.Ascii;
			}
			if (fg != null)
			{
				r.Fg = fg;
				r.FgRule = "GlyphExtension";
			}
			if (bg != null)
			{
				r.Bg = bg;
				r.BgRule = "GlyphExtension";
			}
			if (hidden.HasValue)
				r.Hidden = hidden.Value;
			if (link.HasValue)
				r.Link = link.Value;
			if (pattern.HasValue)
				r.Pattern = pattern.Value;
			return r;
		}
	}

	public class ColorRuleDef : Def
	{
		public int priority;
		public RuleMatch match = new RuleMatch();
		public string ansi = "";
		public string rgb = "";

		public ColorRule ToRule() => new ColorRule { name = defName, priority = priority, match = match ?? new RuleMatch(), ansi = ansi ?? "", rgb = rgb ?? "" };
	}

	// A glyph for the flecks listed (FleckGlyphs), drawn in the fleck's cell for its lifetime.
	// Flecks no def lists draw nothing.
	public class FleckGlyphDef : Def
	{
		public List<string> flecks = new List<string>();
		public string glyph = "";
		public string ascii = "";
		public ColorSpec fg = new ColorSpec();
	}

	// The cell background of a designation (Marks): the cells and things a designation targets
	// show their glyphs over this color. Designations no def lists use MarkColorDef "Default".
	public class MarkColorDef : Def
	{
		public List<string> designations = new List<string>();
		public ColorSpec bg = new ColorSpec();
	}

	// 16 colors in ANSI order (black, red, green, brown, blue, magenta, cyan, light gray,
	// then the bright variants), plus the theme's background.
	public class PaletteDef : Def
	{
		public string colors = "";
		public string background = "000000";

		private Palette palette;

		public Palette Palette
		{
			get
			{
				if (palette == null)
				{
					Rgb.TryParse(background, out Rgb bg);
					palette = new Palette(defName, Core.Palette.Parse(colors), bg);
				}
				return palette;
			}
		}

		public override IEnumerable<string> ConfigErrors()
		{
			foreach (string e in base.ConfigErrors())
				yield return e;
			string error = null;
			try
			{
				_ = Palette;
			}
			catch (System.Exception e)
			{
				error = $"bad colors: {e.Message}";
			}
			if (error != null)
				yield return error;
		}
	}

	public class FontAtlasRef
	{
		public string path = "";
		public int width;
		public int height;
	}

	public class FontSquareRef
	{
		public SquareVariant variant;
		public string path = "";
		public int cell;
		// How far the letters' ink sits from the cell center, in font pixels, +x right, +y down
		// (written by tools/make_glyphs.py). Glyphs are drawn shifted by this much.
		public float inkOffsetX;
		public float inkOffsetY;
		// Atlas texels per font pixel: 2 for tiles centered on half pixels (tile_from_bitmap).
		public int texelsPerPixel = 1;
		// How far below the cell center the @ glyph's ink reaches, in cells (PawnLabels).
		public float atBottom;
	}

	// Vanilla UI fonts by GameFont size: asset names in the font AssetBundle, and of the TTFs
	// in Fonts/<set>/ui/.
	public class UiFontRefs
	{
		public string Tiny = "";
		public string Small = "";
		public string Medium = "";
		public float TinySize = 12f;
		public float SmallSize = 14f;
		public float MediumSize = 21f;
	}

	// Written by tools/make_glyphs.py.
	public class FontSetDef : Def
	{
		public string mode = "bitmap";
		public FontAtlasRef text = new FontAtlasRef();
		public List<FontSquareRef> squares = new List<FontSquareRef>();
		public UiFontRefs uiFonts;

		public bool Bitmap => mode == "bitmap";

		public FontSquareRef Square(SquareVariant v)
		{
			FontSquareRef best = null;
			foreach (FontSquareRef s in squares)
			{
				if (s.variant == v)
					return s;
				if (s.variant == SquareVariant.Mixed)
					best = s;
			}
			return best ?? (squares.Count > 0 ? squares[0] : null);
		}

		// A path in the def, resolved against the mod's load folders, newest first.
		public string ResolvePath(string relative)
		{
			ModContentPack mod = modContentPack;
			if (mod != null)
			{
				foreach (string folder in mod.foldersToLoadDescendingOrder)
				{
					string full = Path.Combine(folder, relative);
					if (File.Exists(full))
						return full;
				}
				string root = Path.Combine(mod.RootDir, relative);
				if (File.Exists(root))
					return root;
			}
			return null;
		}
	}

	[DefOf]
	public static class ASCIIWorldDefOf
	{
		public static KeyBindingDef ASCIIWorld_Toggle;
		public static KeyBindingDef ASCIIWorld_CycleFontSet;
		public static KeyBindingDef ASCIIWorld_CycleSquareVariant;
		public static KeyBindingDef ASCIIWorld_CyclePaletteMode;
		public static KeyBindingDef ASCIIWorld_CyclePalette;
		public static KeyBindingDef ASCIIWorld_CycleBackground;
		public static KeyBindingDef ASCIIWorld_CycleTruecolorSource;
		public static KeyBindingDef ASCIIWorld_ToggleBrightForegrounds;
		public static KeyBindingDef ASCIIWorld_CycleCp437;
		public static KeyBindingDef ASCIIWorld_CyclePreset;
		public static KeyBindingDef ASCIIWorld_ToggleWorldView;
		public static KeyBindingDef ASCIIWorld_CycleWorldProjection;

		static ASCIIWorldDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ASCIIWorldDefOf));
	}
}
