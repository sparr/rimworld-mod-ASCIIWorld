using System.Xml.Linq;
using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

public class UiIconTests
{
	public static IEnumerable<object[]> Versions() =>
		Paths.VersionDirs().Select(d => new object[] { Path.GetFileName(d) });

	private static List<(string tex, string glyph, string ascii)> Icons() =>
		XDocument.Load(Path.Combine(Paths.ModRoot, "Common", "Defs", "UiIcons.xml"))
			.Descendants("icons").Elements("li")
			.Select(li => ((string)li.Element("tex") ?? "", (string)li.Element("glyph") ?? "", (string)li.Element("ascii") ?? ""))
			.ToList();

	// Texture paths under Textures/, lowercased and without extensions, from the version's
	// asset table (textures.info on 1.7, ResourceManager.tsv on 1.6).
	private static HashSet<string> TexturePaths(string versionDir)
	{
		var set = new HashSet<string>();
		string info = Path.Combine(versionDir, "assets", "textures.info");
		string tsv = Path.Combine(versionDir, "assets", "ResourceManager.tsv");
		IEnumerable<string> paths = File.Exists(info)
			? File.ReadLines(info).Select(l => l.Split(' ')[0])
			: File.ReadLines(tsv).Select(l => l.Split('\t')[0]);
		foreach (string raw in paths)
		{
			string p = raw.ToLowerInvariant();
			if (p.StartsWith("resources/"))
				p = p.Substring("resources/".Length);
			if (!p.StartsWith("textures/"))
				continue;
			p = p.Substring("textures/".Length);
			int dot = p.IndexOf('.');
			set.Add(dot >= 0 ? p.Substring(0, dot) : p);
		}
		return set;
	}

	[Fact]
	public void GlyphsAreCp437AndFallbacksAscii()
	{
		var bad = new List<string>();
		foreach ((string tex, string glyph, string ascii) in Icons())
		{
			if (glyph.Length is < 1 or > 3 || glyph.Any(c => !Cp437.Contains(c)))
				bad.Add($"{tex}: glyph '{glyph}'");
			if (ascii.Length > 3 || ascii.Any(c => !Cp437.IsAscii(c)))
				bad.Add($"{tex}: ascii '{ascii}'");
			if (ascii.Length == 0 && glyph.Any(c => !Cp437.IsAscii(c)))
				bad.Add($"{tex}: glyph '{glyph}' needs an ascii fallback");
		}
		Assert.True(bad.Count == 0, string.Join("\n", bad));
	}

	[Theory]
	[MemberData(nameof(Versions))]
	public void TexturesExist(string version)
	{
		HashSet<string> known = TexturePaths(Path.Combine(Paths.Decompiled, version));
		Assert.NotEmpty(known);
		// Icons for textures a version lacks are allowed (they are skipped in game), but not
		// textures neither version has.
		var missing = Icons().Select(i => i.tex).Where(t => !known.Contains(t.ToLowerInvariant())).ToList();
		var all = Paths.VersionDirs().Select(TexturePaths).ToList();
		var nowhere = missing.Where(t => all.All(k => !k.Contains(t.ToLowerInvariant()))).ToList();
		Assert.True(nowhere.Count == 0, "textures in no version:\n" + string.Join("\n", nowhere));
	}
}
