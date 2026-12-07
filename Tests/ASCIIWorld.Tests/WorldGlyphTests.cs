using System.Xml.Linq;
using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

public class WorldGlyphTests
{
	public static IEnumerable<object[]> Versions() =>
		Paths.VersionDirs().Select(d => new object[] { Path.GetFileName(d) });

	private static List<XElement> Rules() =>
		XDocument.Load(Path.Combine(Paths.ModRoot, "Common", "Defs", "WorldGlyphs", "WorldGlyphs.xml"))
			.Descendants("ASCIIWorld.WorldGlyphDef").ToList();

	[Fact]
	public void GlyphsAreCp437AndFallbacksAscii()
	{
		var bad = new List<string>();
		foreach (XElement r in Rules())
		{
			string name = (string)r.Element("defName"), glyph = (string)r.Element("glyph") ?? "", ascii = (string)r.Element("ascii") ?? "";
			if (glyph.Length > 1 || glyph.Any(c => !Cp437.Contains(c)))
				bad.Add($"{name}: glyph '{glyph}'");
			if (ascii.Length > 1 || ascii.Any(c => !Cp437.IsAscii(c)))
				bad.Add($"{name}: ascii '{ascii}'");
			if (ascii.Length == 0 && glyph.Any(c => !Cp437.IsAscii(c)))
				bad.Add($"{name}: glyph '{glyph}' needs an ascii fallback");
		}
		Assert.True(bad.Count == 0, string.Join("\n", bad));
	}

	[Theory]
	[MemberData(nameof(Versions))]
	public void EveryVanillaBiomeHasAGlyph(string version)
	{
		string dir = Path.Combine(Paths.GameData(Paths.Copy(version)), "Core", "Defs");
		var biomes = Directory.EnumerateFiles(dir, "*.xml", SearchOption.AllDirectories)
			.SelectMany(f => XDocument.Load(f).Descendants("BiomeDef"))
			.Where(b => (string)b.Attribute("Abstract") != "True")
			.Select(b => (string)b.Element("defName"))
			.Where(n => n != null)
			.Distinct().ToList();
		Assert.NotEmpty(biomes);
		var covered = Rules().Where(r => r.Element("glyph") != null)
			.Select(r => (string)r.Element("match")?.Element("biome")).Where(b => b != null).ToHashSet();
		var missing = biomes.Where(b => !covered.Contains(b)).ToList();
		Assert.True(missing.Count == 0, "biomes without a world glyph: " + string.Join(", ", missing));
	}
}
