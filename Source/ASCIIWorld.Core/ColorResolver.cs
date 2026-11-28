using System;
using System.Collections.Generic;
using System.Linq;

namespace ASCIIWorld.Core
{
	public enum PaletteMode { Truecolor, Sixteen }

	public enum TruecolorSource { GameColors, AuthoredOnly }

	public enum BackgroundMode { Black, Palette }

	public sealed class ColorOptions
	{
		public PaletteMode Mode = PaletteMode.Truecolor;
		public Palette Palette = Palette.Vga;
		public TruecolorSource Source = TruecolorSource.GameColors;
		public bool BrightForegrounds = true;
		public BackgroundMode Background = BackgroundMode.Black;
	}

	// The inputs a ColorSpec can refer to for one thing.
	public struct ColorContext
	{
		public DefFacts Def;
		public DefFacts Stuff; // null when not made from stuff
		public Rgb? DefColor; // the thing's own game color (its graphic color), if any
		public Rgb? StuffColor; // the stuff's game color, if any
	}

	public struct ResolvedColor
	{
		public Rgb Rgb;
		public Ansi Ansi;
		public bool Fallback; // no authored 16-color index; nearest palette color used
	}

	public sealed class ColorResolver
	{
		private readonly List<ColorRule> rules;
		private readonly Dictionary<string, ColorRule> byDef = new Dictionary<string, ColorRule>();

		public readonly List<string> RuleErrors = new List<string>();

		public ColorResolver(IEnumerable<ColorRule> colorRules)
		{
			rules = colorRules.Select((r, i) => (r, i)).OrderByDescending(p => p.r.priority).ThenBy(p => p.i).Select(p => p.r).ToList();
			foreach (ColorRule r in rules)
			{
				if (r.match == null || r.match.IsEmpty)
					RuleErrors.Add($"{r.name}: no match conditions");
				if (!AnsiNames.TryParse(r.ansi, out _))
					RuleErrors.Add($"{r.name}: ansi '{r.ansi}' is not a color name");
				if (!string.IsNullOrEmpty(r.rgb) && !Rgb.TryParse(r.rgb, out _))
					RuleErrors.Add($"{r.name}: rgb '{r.rgb}' is not RRGGBB");
			}
		}

		public ColorRule RuleFor(DefFacts f)
		{
			if (f == null)
				return null;
			string key = f.Kind + ":" + f.DefName;
			if (byDef.TryGetValue(key, out ColorRule r))
				return r;
			r = rules.FirstOrDefault(x => x.match.Matches(f));
			byDef[key] = r;
			return r;
		}

		public bool TryAuthoredAnsi(DefFacts f, out Ansi ansi)
		{
			ansi = Ansi.LightGray;
			ColorRule r = RuleFor(f);
			return r != null && AnsiNames.TryParse(r.ansi, out ansi);
		}

		public Rgb? AuthoredRgb(DefFacts f)
		{
			ColorRule r = RuleFor(f);
			return r != null && Rgb.TryParse(r.rgb, out Rgb c) ? c : (Rgb?)null;
		}

		public ResolvedColor Resolve(ColorSpec spec, ColorContext ctx, ColorOptions o, bool background)
		{
			Palette pal = o.Palette;
			if (spec == null || spec.IsEmpty)
				return BackgroundColor(o);

			// 16-color index.
			bool fallback = false;
			Ansi ansi;
			DefFacts source = spec.ansi == "FromStuff" ? (ctx.Stuff ?? ctx.Def) : spec.ansi == "FromDef" ? ctx.Def : null;
			if (source != null)
			{
				if (!TryAuthoredAnsi(source, out ansi))
				{
					Rgb? game = source == ctx.Stuff ? ctx.StuffColor : ctx.DefColor;
					game = game ?? source.DefColor ?? AuthoredRgb(source);
					ansi = game.HasValue ? pal.Nearest(game.Value) : Ansi.LightGray;
					fallback = true;
				}
			}
			else if (AnsiNames.TryParse(spec.ansi, out Ansi named))
			{
				ansi = named;
			}
			else if (Rgb.TryParse(spec.rgb, out Rgb lit))
			{
				ansi = pal.Nearest(lit);
			}
			else
			{
				ansi = Ansi.LightGray;
				fallback = true;
			}

			if (o.Mode == PaletteMode.Sixteen)
			{
				if (background && ansi == Ansi.Black)
					return BackgroundColor(o);
				if (!background && !o.BrightForegrounds)
					ansi = AnsiNames.WithoutBright(ansi);
				return new ResolvedColor { Rgb = pal[ansi], Ansi = ansi, Fallback = fallback };
			}

			// Truecolor.
			Rgb rgb;
			if (Rgb.TryParse(spec.rgb, out Rgb literal))
			{
				rgb = literal;
			}
			else if (spec.rgb == "FromStuff" || spec.rgb == "FromDef")
			{
				bool stuff = spec.rgb == "FromStuff" && ctx.Stuff != null;
				DefFacts src = stuff ? ctx.Stuff : ctx.Def;
				Rgb? game = o.Source == TruecolorSource.GameColors ? (stuff ? ctx.StuffColor : ctx.DefColor) ?? src?.DefColor : null;
				rgb = game ?? AuthoredRgb(src) ?? pal[ansi];
			}
			else
			{
				rgb = (source != null ? AuthoredRgb(source) : null) ?? pal[ansi];
			}
			if (background && ansi == Ansi.Black && string.IsNullOrEmpty(spec.rgb))
				return BackgroundColor(o);
			return new ResolvedColor { Rgb = rgb, Ansi = ansi, Fallback = fallback };
		}

		public static ResolvedColor BackgroundColor(ColorOptions o) => new ResolvedColor
		{
			Rgb = o.Background == BackgroundMode.Palette ? o.Palette.Background : Rgb.Black,
			Ansi = Ansi.Black,
		};
	}
}
