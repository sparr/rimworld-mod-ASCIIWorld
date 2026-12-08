using System.Collections.Generic;
using System.Linq;
using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

public class TextWrapTests
{
	private static List<string> Lines(string text, int width, bool multiline = true) =>
		TextWrap.Wrap(new[] { (text, 0) }, width, multiline)?.Select(l => string.Concat(l.Select(r => r.text))).ToList();

	[Fact]
	public void WrapsAtWords() => Assert.Equal(new[] { "one two ", "three" }, Lines("one two three", 8));

	[Fact]
	public void CutsWordsLongerThanALine() => Assert.Equal(new[] { "abcd", "efgh", "ij" }, Lines("abcdefghij", 4));

	// A rect narrower than half a character gives a width of 0, which once looped forever
	// adding empty lines (Simple Sidearms' gizmo label).
	[Theory]
	[InlineData(0, true)]
	[InlineData(-3, true)]
	[InlineData(0, false)]
	public void NoWidthIsNotText(int width, bool multiline) => Assert.Null(Lines("Sidearms", width, multiline));

	[Fact]
	public void SingleLineMustFit()
	{
		Assert.Null(Lines("one two three", 8, multiline: false));
		Assert.Null(Lines("a\nb", 8, multiline: false));
		Assert.Equal(new[] { "one two" }, Lines("one two", 8, multiline: false));
	}

	[Fact]
	public void KeepsRunPayloads()
	{
		var lines = TextWrap.Wrap(new[] { ("red ", 1), ("blue", 2) }, 20, true);
		Assert.Equal(new[] { ("red ", 1), ("blue", 2) }, lines.Single());
	}
}
