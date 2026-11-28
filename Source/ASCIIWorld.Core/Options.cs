namespace ASCIIWorld.Core
{
	// How a square glyph is made from a font set's 1:2 text glyphs (or taken from a real square font).
	public enum SquareVariant { Native, Centered, Doubled, Mixed }

	// Off: 7-bit ASCII everywhere. InterfaceLines: line drawing in the interface only. On: code page 437 everywhere.
	public enum Cp437Level { Off, InterfaceLines, On }
}
