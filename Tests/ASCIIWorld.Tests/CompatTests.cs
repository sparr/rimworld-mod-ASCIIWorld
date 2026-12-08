using System.Text.RegularExpressions;
using System.Xml.Linq;
using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

// Compat/<packageId>/: data for other mods, each folder loaded only with its mod.
public class CompatTests
{
	private static IEnumerable<string> CompatDirs() =>
		Directory.Exists(Path.Combine(Paths.ModRoot, "Compat"))
			? Directory.GetDirectories(Path.Combine(Paths.ModRoot, "Compat"))
			: Enumerable.Empty<string>();

	public static IEnumerable<object[]> CompatMods() => CompatDirs().Select(d => new object[] { Path.GetFileName(d) });

	private static List<(string tex, string glyph, string ascii)> Icons(string dir) =>
		Directory.GetFiles(dir, "*.xml", SearchOption.AllDirectories)
			.SelectMany(f => XDocument.Load(f).Descendants("icons").Elements("li"))
			.Select(li => ((string)li.Element("tex") ?? "", (string)li.Element("glyph") ?? "", (string)li.Element("ascii") ?? ""))
			.ToList();

	// The mod's folder in $RIMWORLD_WORKSHOP, by the packageId in its About.xml, or null.
	private static string? WorkshopMod(string packageId)
	{
		string? workshop = Environment.GetEnvironmentVariable("RIMWORLD_WORKSHOP");
		if (string.IsNullOrEmpty(workshop) || !Directory.Exists(workshop))
			return null;
		foreach (string dir in Directory.GetDirectories(workshop))
		{
			string about = Path.Combine(dir, "About", "About.xml");
			if (!File.Exists(about))
				continue;
			string? id = XDocument.Load(about).Root?.Element("packageId")?.Value.Trim();
			if (string.Equals(id, packageId, StringComparison.OrdinalIgnoreCase))
				return dir;
		}
		return null;
	}

	[Theory]
	[MemberData(nameof(CompatMods))]
	public void LoadsOnlyWithItsMod(string packageId)
	{
		XDocument doc = XDocument.Load(Path.Combine(Paths.ModRoot, "LoadFolders.xml"));
		foreach (string version in new[] { "v1.6", "v1.7" })
		{
			XElement? entry = doc.Root?.Element(version)?.Elements("li").FirstOrDefault(li => li.Value.Trim() == "Compat/" + packageId);
			Assert.True(entry != null, $"{version} does not load Compat/{packageId}");
			Assert.Equal(packageId, (string?)entry!.Attribute("IfModActive"));
		}
	}

	// A file in a later load folder replaces one at the same relative path in an earlier one,
	// so a compat folder's Defs/UiIcons.xml would drop every icon in Common's.
	[Theory]
	[MemberData(nameof(CompatMods))]
	public void FilesReplaceNothingInCommonOrVersions(string packageId)
	{
		string dir = Path.Combine(Paths.ModRoot, "Compat", packageId);
		var clashes = new List<string>();
		foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
		{
			string rel = Path.GetRelativePath(dir, file);
			foreach (string other in new[] { "Common", "1.6", "1.7" })
				if (File.Exists(Path.Combine(Paths.ModRoot, other, rel)))
					clashes.Add($"{rel} is also in {other}/");
			foreach (string otherCompat in Directory.GetDirectories(Path.Combine(Paths.ModRoot, "Compat")).Where(d => d != dir))
				if (File.Exists(Path.Combine(otherCompat, rel)))
					clashes.Add($"{rel} is also in Compat/{Path.GetFileName(otherCompat)}/");
		}
		Assert.True(clashes.Count == 0, string.Join("\n", clashes));
	}

	[Theory]
	[MemberData(nameof(CompatMods))]
	public void GlyphsAreCp437AndFallbacksAscii(string packageId)
	{
		var bad = new List<string>();
		foreach ((string tex, string glyph, string ascii) in Icons(Path.Combine(Paths.ModRoot, "Compat", packageId)))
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

	// Each icon's texture is in the mod, in any of its Textures folders, when the mod is in
	// $RIMWORLD_WORKSHOP; without it there is nothing to check.
	[Theory]
	[MemberData(nameof(CompatMods))]
	public void TexturesAreTheMods(string packageId)
	{
		string? mod = WorkshopMod(packageId);
		if (mod == null)
			return;
		var textures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string file in Directory.GetFiles(mod, "*.*", SearchOption.AllDirectories))
		{
			Match m = Regex.Match(file.Substring(mod.Length).Replace('\\', '/'), "/Textures/(.+)\\.(png|jpg|jpeg|dds|psd)$", RegexOptions.IgnoreCase);
			if (m.Success)
				textures.Add(m.Groups[1].Value);
		}
		List<string> missing = Icons(Path.Combine(Paths.ModRoot, "Compat", packageId)).Select(i => i.tex).Where(t => !textures.Contains(t)).ToList();
		Assert.True(missing.Count == 0, $"not in {mod}: {string.Join(", ", missing)}");
	}
}
