using System.Text;
using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

// Writes Tests/out/classification-<version>.txt: every vanilla def, its glyph, its colors
// in both modes, and the rules that chose them. Not an assertion; a report for review.
public class ReportTests
{
	[Theory]
	[MemberData(nameof(VanillaCoverageTests.Versions), MemberType = typeof(VanillaCoverageTests))]
	public void WriteClassificationReport(string version)
	{
		VanillaData data = VanillaData.Load(Path.Combine(Paths.Decompiled, version));
		var c = new Classifier(ModRules.GlyphRules(Paths.ModRoot));
		var colors = new ColorResolver(ModRules.ColorRules(Paths.ModRoot));
		var sixteen = new ColorOptions { Mode = PaletteMode.Sixteen };
		var truecolor = new ColorOptions();
		var sb = new StringBuilder();
		foreach (DefFacts f in data.AllFacts().OrderBy(f => f.Kind).ThenBy(f => f.Category).ThenBy(f => f.DefName, StringComparer.Ordinal))
		{
			GlyphSpec s = c.Classify(f);
			if (s.Hidden)
			{
				sb.AppendLine($"{f.Kind,-7} {f.Category,-10} {f.DefName,-40} (hidden: {s.GlyphRule})");
				continue;
			}
			var ctx = new ColorContext { Def = f };
			string fg16 = colors.Resolve(s.Fg, ctx, sixteen, false).Ansi.ToString();
			string fgTc = colors.Resolve(s.Fg, ctx, truecolor, false).Rgb.ToString();
			string glyph = s.GlyphLarge != '\0' ? $"{s.Glyph}/{s.GlyphLarge}" : s.Glyph.ToString();
			string ascii = s.GlyphLarge != '\0' ? $"{s.Ascii}/{s.AsciiLarge}" : s.Ascii.ToString();
			string size = f.HasRace ? $" size {f.BodySize}" : "";
			sb.AppendLine($"{f.Kind,-7} {f.Category,-10} {f.DefName,-40} {glyph,-4} {ascii,-4} {fg16,-12} {fgTc} [{s.GlyphRule}; {s.FgRule}{(s.BgRule != "" ? "; bg " + s.BgRule : "")}]{size}");
		}
		string dir = Path.Combine(Paths.ModRoot, "Tests", "out");
		Directory.CreateDirectory(dir);
		File.WriteAllText(Path.Combine(dir, $"classification-{version}.txt"), sb.ToString());
	}
}
