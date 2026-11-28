using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

// Creature glyphs by body size: lower case below human size, upper case
// at human size and above, at the default threshold of 1.0.
public class CreatureTests
{
	public static IEnumerable<object[]> Cases()
	{
		string version = Paths.VersionDirs().FirstOrDefault();
		if (version == null)
			yield break;
		foreach ((string def, char glyph) in new[]
		{
			("Human", '@'),
			("YorkshireTerrier", 'd'), ("LabradorRetriever", 'd'), ("Husky", 'd'), ("Warg", 'D'),
			("Cat", 'f'), ("Lynx", 'f'),
			("Rat", 'r'), ("Squirrel", 'r'), ("GuineaPig", 'r'), ("Raccoon", 'r'), ("Capybara", 'r'),
			("Chicken", 'b'), ("Duck", 'b'), ("Turkey", 'b'), ("Emu", 'b'), ("Ostrich", 'B'),
			("Goat", 'q'), ("Sheep", 'q'), ("Gazelle", 'q'),
			("Deer", 'Q'), ("Caribou", 'Q'), ("Alpaca", 'Q'), ("Ibex", 'Q'), ("Muffalo", 'Q'), ("Cow", 'Q'), ("Horse", 'Q'), ("Elk", 'Q'), ("Pig", 'Q'),
			("Elephant", 'Q'), ("Rhinoceros", 'Q'), ("Megasloth", 'Q'), ("Thrumbo", 'Q'),
			("Cobra", 's'), ("Iguana", 's'), ("Tortoise", 's'),
			("Monkey", 'y'),
			("Megascarab", 'a'), ("Spelopede", 'a'), ("Megaspider", 'A'),
			("Mech_Termite", 'M'), ("Mech_Lancer", 'M'),
		})
			yield return new object[] { Path.GetFileName(version), def, glyph.ToString() };
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void CreatureGlyph(string version, string defName, string expected)
	{
		VanillaData data = VanillaData.Load(Path.Combine(Paths.Decompiled, version));
		var c = new Classifier(ModRules.GlyphRules(Paths.ModRoot));
		var def = data.Find("ThingDef", defName);
		Assert.NotNull(def);
		DefFacts f = data.Facts(def);
		GlyphSpec s = c.Classify(f);
		char got = s.Char(f.BodySize >= 1f, cp437: true);
		Assert.True(expected[0] == got, $"{defName} (size {f.BodySize}, tags {string.Join(",", f.Tags.Where(t => !t.StartsWith("tc:")))}): expected {expected}, got {got} from {s.GlyphRule}");
	}
}
