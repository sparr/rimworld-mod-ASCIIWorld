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
