using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

public class LinkTests
{
	[Theory]
	[InlineData(0, '■')]
	[InlineData(LinkDir.North | LinkDir.South, '║')]
	[InlineData(LinkDir.East | LinkDir.West, '═')]
	[InlineData(LinkDir.North | LinkDir.East, '╚')]
	[InlineData(LinkDir.South | LinkDir.East, '╔')]
	[InlineData(LinkDir.South | LinkDir.West, '╗')]
	[InlineData(LinkDir.North | LinkDir.West, '╝')]
	[InlineData(LinkDir.North | LinkDir.South | LinkDir.East, '╠')]
	[InlineData(LinkDir.East | LinkDir.West | LinkDir.South, '╦')]
	[InlineData(15, '╬')]
	public void DoubleWalls(int mask, char expected) => Assert.Equal(expected, Links.Char(LinkStyle.Double, mask, cp437: true));

	[Fact]
	public void EveryMaskIsCp437()
	{
		for (int m = 0; m < 16; m++)
		{
			Assert.True(Cp437.Contains(Links.Char(LinkStyle.Double, m, true)), $"double {m}");
			Assert.True(Cp437.Contains(Links.Char(LinkStyle.Single, m, true)), $"single {m}");
			Assert.True(Cp437.IsAscii(Links.Char(LinkStyle.Double, m, false)), $"double ascii {m}");
			Assert.True(Cp437.IsAscii(Links.Char(LinkStyle.Single, m, false)), $"single ascii {m}");
		}
	}

	[Fact]
	public void SingleLinesFollowTheirNeighbors()
	{
		Assert.Equal('│', Links.Char(LinkStyle.Single, LinkDir.North | LinkDir.South, true));
		Assert.Equal('─', Links.Char(LinkStyle.Single, LinkDir.East | LinkDir.West, true));
		Assert.Equal('┼', Links.Char(LinkStyle.Single, 15, true));
		Assert.Equal('|', Links.Char(LinkStyle.Single, LinkDir.North, false));
		Assert.Equal('-', Links.Char(LinkStyle.Single, LinkDir.West, false));
		Assert.Equal('+', Links.Char(LinkStyle.Single, LinkDir.North | LinkDir.East, false));
	}
}

public class PatternTests
{
	private static string Draw(PatternKind kind, int w, int h, char glyph = 'Φ', bool cp437 = true)
	{
		var rows = new List<string>();
		for (int z = h - 1; z >= 0; z--)
		{
			var row = "";
			for (int x = 0; x < w; x++)
				row += Patterns.Char(kind, w, h, x, z, glyph, cp437);
			rows.Add(row);
		}
		return string.Join("\n", rows);
	}

	[Fact]
	public void SmallFootprintsRepeat()
	{
		Assert.Equal("==", Draw(PatternKind.Auto, 2, 1, '='));
		Assert.Equal("ππ\nππ", Draw(PatternKind.Auto, 2, 2, 'π'));
		Assert.Equal("&&&", Draw(PatternKind.Auto, 3, 1, '&'));
	}

	[Fact]
	public void LargeFootprintsGetABorder()
	{
		Assert.Equal("┌─┐\n│Φ│\n└─┘", Draw(PatternKind.Auto, 3, 3));
		Assert.Equal("┌──┐\n│ΦΦ│\n│ΦΦ│\n└──┘", Draw(PatternKind.Auto, 4, 4));
		Assert.Equal("+-+\n|Φ|\n+-+", Draw(PatternKind.Auto, 3, 3, cp437: false));
	}

	[Fact]
	public void RepeatOverridesTheBorder() => Assert.Equal("ΦΦΦ\nΦΦΦ\nΦΦΦ", Draw(PatternKind.Repeat, 3, 3));
}

public class StatusTests
{
	private static StatusFrame At(double t, params StatusKind[] k) => Statuses.Compute(k, t, 0.5f);

	[Fact]
	public void NoStatusesChangeNothing()
	{
		StatusFrame f = At(0.7);
		Assert.False(f.Invert);
		Assert.Equal('\0', f.Glyph);
		Assert.Null(f.Bg);
	}

	[Fact]
	public void PersistentStatusesAlwaysApply()
	{
		for (double t = 0; t < 3; t += 0.1)
		{
			Assert.True(At(t, StatusKind.Selected).Invert);
			Assert.Equal("Blue", At(t, StatusKind.Drafted).Bg.ansi);
		}
	}

	[Fact]
	public void AlternatingStatusesTakeTurnsWithThePlainGlyph()
	{
		// Periods: 0 plain, 1 first status, 2 plain, 3 second status, 4 plain, 5 first again.
		StatusKind[] k = { StatusKind.Asleep, StatusKind.Downed };
		Assert.Equal('\0', At(0.1, k).Glyph);
		Assert.Equal('_', At(0.6, k).Glyph); // Downed sorts before Asleep
		Assert.Equal('\0', At(1.1, k).Glyph);
		Assert.Equal('z', At(1.6, k).Glyph);
		Assert.Equal('\0', At(2.1, k).Glyph);
		Assert.Equal('_', At(2.6, k).Glyph);
	}

	[Fact]
	public void BlinksAreOnInTheFirstHalfOfEachPeriod()
	{
		// The berserk-type blink flashes the glyph red (or the other red), not the background.
		Assert.Equal("LightRed", At(0.1, StatusKind.MentalEffect).Fg.ansi);
		Assert.Equal("Red", At(0.1, StatusKind.MentalEffect).FgAlternate.ansi);
		Assert.Null(At(0.1, StatusKind.MentalEffect).Bg);
		Assert.Null(At(0.3, StatusKind.MentalEffect).Fg);
		Assert.NotNull(At(0.6, StatusKind.MentalEffect).Fg);
	}

	[Fact]
	public void EveryStatusGlyphHasAnAsciiFallback()
	{
		foreach (StatusStyle s in Statuses.Styles.Values)
			if (s.Glyph != '\0')
			{
				Assert.True(Cp437.Contains(s.Glyph), $"{s.Kind} glyph");
				Assert.True(Cp437.IsAscii(s.Ascii), $"{s.Kind} ascii");
			}
	}
}
