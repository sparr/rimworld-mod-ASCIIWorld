using System;
using System.Collections.Generic;
using System.Linq;

namespace ASCIIWorld.Core
{
	// The result of classifying a def: which glyph and colors it draws with.
	public sealed class GlyphSpec
	{
		public char Glyph = '?';
		public char Ascii = '?';
		public char GlyphLarge;
		public char AsciiLarge;
		public ColorSpec Fg = new ColorSpec(ColorSpec.FromDef, ColorSpec.FromDef);
		public ColorSpec Bg = new ColorSpec();
		public bool Hidden;
		public bool Fallback;
		public LinkStyle Link;
		public PatternKind Pattern;
		public string GlyphRule = "";
		public string FgRule = "";
		public string BgRule = "";

		public GlyphSpec Clone() => (GlyphSpec)MemberwiseClone();

		// The character to draw. cp437 false means the ASCII fallback.
		public char Char(bool large, bool cp437)
		{
			if (large && GlyphLarge != '\0')
				return cp437 ? GlyphLarge : AsciiLarge;
			return cp437 ? Glyph : Ascii;
		}

		public override string ToString() =>
			Hidden ? $"(hidden, {GlyphRule})" : $"{Glyph}{(GlyphLarge != '\0' ? "/" + GlyphLarge : "")} fg {Fg} ({GlyphRule}; {FgRule})";
	}

	public sealed class Classifier
	{
		private readonly List<GlyphRule> rules;

		public readonly List<string> RuleErrors = new List<string>();

		public Classifier(IEnumerable<GlyphRule> glyphRules)
		{
			// Highest priority first; OrderBy is stable, so equal priorities keep load order.
			rules = glyphRules.OrderByDescending(r => r.priority).ToList();
			foreach (GlyphRule r in rules)
				CheckRule(r);
		}

		private void CheckRule(GlyphRule r)
		{
			if (r.match == null || r.match.IsEmpty)
				RuleErrors.Add($"{r.name}: no match conditions");
			CheckGlyph(r, r.glyph, r.ascii, "glyph");
			CheckGlyph(r, r.glyphLarge, r.asciiLarge, "glyphLarge");
			CheckColor(r, r.fg, "fg");
			CheckColor(r, r.bg, "bg");
		}

		// "{Initial}" and "{initial}": the label's first letter, upper or lower case.
		public const string InitialUpper = "{Initial}";
		public const string InitialLower = "{initial}";

		private void CheckGlyph(GlyphRule r, string glyph, string ascii, string field)
		{
			if (string.IsNullOrEmpty(glyph) || glyph == InitialUpper || glyph == InitialLower)
				return;
			if (glyph.Length != 1)
				RuleErrors.Add($"{r.name}: {field} '{glyph}' is not one character");
			else if (!Cp437.Contains(glyph[0]))
				RuleErrors.Add($"{r.name}: {field} '{glyph}' is not in code page 437");
			else if (!Cp437.IsAscii(glyph[0]) && (string.IsNullOrEmpty(ascii) || ascii.Length != 1 || !Cp437.IsAscii(ascii[0])))
				RuleErrors.Add($"{r.name}: {field} '{glyph}' needs a one-character ASCII fallback");
		}

		private void CheckColor(GlyphRule r, ColorSpec c, string field)
		{
			if (c == null || c.IsEmpty)
				return;
			if (!string.IsNullOrEmpty(c.ansi) && !ColorSpec.IsSource(c.ansi) && !AnsiNames.TryParse(c.ansi, out _))
				RuleErrors.Add($"{r.name}: {field} ansi '{c.ansi}' is not a color name, FromStuff, or FromDef");
			if (!string.IsNullOrEmpty(c.rgb) && !ColorSpec.IsSource(c.rgb) && !Rgb.TryParse(c.rgb, out _))
				RuleErrors.Add($"{r.name}: {field} rgb '{c.rgb}' is not RRGGBB, FromStuff, or FromDef");
		}

		// Rules layer: the highest-priority rule with a glyph decides the glyph, and the
		// highest-priority rules with fg and bg decide those, so a color-only rule can
		// recolor one species without restating its family's glyph.
		public GlyphSpec Classify(DefFacts f)
		{
			var spec = new GlyphSpec();
			bool haveGlyph = false, haveFg = false, haveBg = false;
			foreach (GlyphRule r in rules)
			{
				if (haveGlyph && haveFg && haveBg)
					break;
				bool givesGlyph = !string.IsNullOrEmpty(r.glyph) || r.hidden;
				bool givesFg = r.fg != null && !r.fg.IsEmpty;
				bool givesBg = r.bg != null && !r.bg.IsEmpty;
				if (!(givesGlyph && !haveGlyph || givesFg && !haveFg || givesBg && !haveBg))
					continue;
				if (!r.match.Matches(f))
					continue;
				if (givesGlyph && !haveGlyph)
				{
					haveGlyph = true;
					spec.GlyphRule = r.name;
					spec.Link = r.link;
					spec.Pattern = r.pattern;
					if (r.hidden)
					{
						spec.Hidden = true;
					}
					else
					{
						spec.Glyph = GlyphChar(r.glyph, f);
						spec.Ascii = Cp437.IsAscii(spec.Glyph) ? spec.Glyph : FirstOr(r.ascii, '?');
						if (!string.IsNullOrEmpty(r.glyphLarge))
						{
							spec.GlyphLarge = GlyphChar(r.glyphLarge, f);
							spec.AsciiLarge = Cp437.IsAscii(spec.GlyphLarge) ? spec.GlyphLarge : FirstOr(r.asciiLarge, '?');
						}
					}
				}
				if (givesFg && !haveFg)
				{
					haveFg = true;
					spec.Fg = r.fg;
					spec.FgRule = r.name;
				}
				if (givesBg && !haveBg)
				{
					haveBg = true;
					spec.Bg = r.bg;
					spec.BgRule = r.name;
				}
			}
			if (!haveGlyph)
				ApplyFallback(spec, f);
			return spec;
		}

		private static char FirstOr(string s, char d) => string.IsNullOrEmpty(s) ? d : s[0];

		private static char GlyphChar(string glyph, DefFacts f)
		{
			if (glyph == InitialUpper)
				return char.ToUpperInvariant(Initial(f));
			if (glyph == InitialLower)
				return char.ToLowerInvariant(Initial(f));
			return glyph[0];
		}

		public static char Initial(DefFacts f)
		{
			string source = string.IsNullOrEmpty(f.Label) ? f.DefName : f.Label;
			char c = source.FirstOrDefault(char.IsLetterOrDigit);
			return c == '\0' || !Cp437.IsAscii(c) ? '?' : c;
		}

		// The label's first letter, lower case for things smaller than a person and for
		// items, upper case otherwise.
		private static void ApplyFallback(GlyphSpec spec, DefFacts f)
		{
			spec.Fallback = true;
			spec.GlyphRule = "(fallback)";
			char c = Initial(f);
			if (f.HasRace)
			{
				spec.Glyph = spec.Ascii = char.ToLowerInvariant(c);
				spec.GlyphLarge = spec.AsciiLarge = char.ToUpperInvariant(c);
			}
			else if (f.Category == "Item")
			{
				spec.Glyph = spec.Ascii = char.ToLowerInvariant(c);
			}
			else
			{
				spec.Glyph = spec.Ascii = char.ToUpperInvariant(c);
			}
		}
	}
}
