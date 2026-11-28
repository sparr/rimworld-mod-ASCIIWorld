using System.Text;
using ASCIIWorld.Core;
using Xunit;
using Xunit.Abstractions;

namespace ASCIIWorld.Tests;

public class VanillaCoverageTests
{
	private readonly ITestOutputHelper output;

	public VanillaCoverageTests(ITestOutputHelper output) => this.output = output;

	public static IEnumerable<object[]> Versions() =>
		Paths.VersionDirs().Select(d => new object[] { Path.GetFileName(d) });

	private static Classifier Classifier() => new Classifier(ModRules.GlyphRules(Paths.ModRoot));

	private static ColorResolver Colors() => new ColorResolver(ModRules.ColorRules(Paths.ModRoot));

	[Fact]
	public void RulesAreValid()
	{
		var errors = Classifier().RuleErrors.Concat(Colors().RuleErrors).ToList();
		Assert.True(errors.Count == 0, string.Join("\n", errors));
	}

	[Theory]
	[MemberData(nameof(Versions))]
	public void EveryVanillaDefHasAGlyph(string version)
	{
		VanillaData data = VanillaData.Load(Path.Combine(Paths.Decompiled, version));
		Classifier c = Classifier();
		var missing = new StringBuilder();
		int n = 0;
		foreach (DefFacts f in data.AllFacts())
		{
			GlyphSpec s = c.Classify(f);
			if (!s.Fallback)
				continue;
			n++;
			missing.AppendLine($"{f.Kind} {f.DefName} ({f.Label}) cat={f.Category} class={f.ThingClasses.FirstOrDefault()} tags={string.Join(",", f.Tags.Where(t => !t.StartsWith("tc:") && !t.StartsWith("category:")))} parents={string.Join(",", f.Parents)} -> {s.Glyph}");
		}
		output.WriteLine(missing.ToString());
		Assert.True(n == 0, $"{n} vanilla defs fall back to a letter:\n{missing}");
	}

	[Theory]
	[MemberData(nameof(Versions))]
	public void EveryVanillaColorIsAuthored(string version)
	{
		VanillaData data = VanillaData.Load(Path.Combine(Paths.Decompiled, version));
		Classifier c = Classifier();
		ColorResolver colors = Colors();
		var stuffs = data.AllFacts().Where(f => f.IsStuff).ToList();
		var missing = new StringBuilder();
		int n = 0;
		var o = new ColorOptions { Mode = PaletteMode.Sixteen };
		foreach (DefFacts f in data.AllFacts())
		{
			GlyphSpec s = c.Classify(f);
			if (s.Hidden)
				continue;
			// FromStuff resolves through each possible stuff; check the def itself and all stuffs once below.
			var ctx = new ColorContext { Def = f };
			foreach ((string what, ColorSpec spec) in new[] { ("fg", s.Fg), ("bg", s.Bg) })
			{
				if (spec.ansi == "FromStuff" && f.MadeFromStuff)
					continue;
				ResolvedColor r = colors.Resolve(spec, ctx, o, what == "bg");
				if (r.Fallback)
				{
					n++;
					missing.AppendLine($"{f.Kind} {f.DefName} ({f.Label}) {what} {spec} [{s.FgRule}] color={f.DefColor} -> {r.Ansi}");
				}
			}
		}
		foreach (DefFacts stuff in stuffs)
		{
			if (!colors.TryAuthoredAnsi(stuff, out _))
			{
				n++;
				missing.AppendLine($"stuff {stuff.DefName} ({stuff.Label}) cats={string.Join(",", stuff.StuffCategories)} color={stuff.DefColor}");
			}
		}
		output.WriteLine(missing.ToString());
		Assert.True(n == 0, $"{n} colors have no authored 16-color index:\n{missing}");
	}
}
