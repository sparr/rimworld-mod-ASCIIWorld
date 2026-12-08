using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

// Drop pods show the same glyph falling, landed, and leaving; other skyfallers a star.
public class SkyfallerTests
{
	public static IEnumerable<object[]> Cases()
	{
		string version = Paths.VersionDirs().FirstOrDefault();
		if (version == null)
			yield break;
		foreach ((string def, char glyph) in new[]
		{
			("DropPodIncoming", 'Θ'), ("DropPodIncomingMechanoidRapid", 'Θ'), ("DropPodLeaving", 'Θ'), ("ActiveDropPod", 'Θ'),
			("MeteoriteIncoming", '*'), ("ShipChunkIncoming", '*'), ("CrashedShipPartIncoming", '*'),
		})
			yield return new object[] { Path.GetFileName(version), def, glyph.ToString() };
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void SkyfallerGlyph(string version, string defName, string expected)
	{
		VanillaData data = VanillaData.Load(Paths.Copy(version));
		var c = new Classifier(ModRules.GlyphRules(Paths.ModRoot));
		var def = data.Find("ThingDef", defName);
		Assert.NotNull(def);
		DefFacts f = data.Facts(def);
		GlyphSpec s = c.Classify(f);
		char got = s.Char(false, cp437: true);
		Assert.True(expected[0] == got, $"{defName}: expected {expected}, got {got} from {s.GlyphRule}");
	}
}
