using System.Collections.Generic;

namespace ASCIIWorld.Core
{
	// Code page 437: the 256 glyphs of the IBM PC character set, by code, as Unicode.
	// Atlases are laid out in this order (tools/make_glyphs.py).
	public static class Cp437
	{
		public const string Chars =
			"\u0000☺☻♥♦♣♠•◘○◙♂♀♪♫☼►◄↕‼¶§▬↨↑↓→←∟↔▲▼" +
			" !\"#$%&'()*+,-./0123456789:;<=>?" +
			"@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_" +
			"`abcdefghijklmnopqrstuvwxyz{|}~⌂" +
			"ÇüéâäàåçêëèïîìÄÅÉæÆôöòûùÿÖÜ¢£¥₧ƒ" +
			"áíóúñÑªº¿⌐¬½¼¡«»░▒▓│┤╡╢╖╕╣║╗╝╜╛┐" +
			"└┴┬├─┼╞╟╚╔╩╦╠═╬╧╨╤╥╙╘╒╓╫╪┘┌█▄▌▐▀" +
			"αßΓπΣσµτΦΘΩδ∞φε∩≡±≥≤⌠⌡÷≈°∙·√ⁿ²■ ";

		// Code 0 is drawn as a solid cell, for backgrounds.
		public const int Solid = 0;

		private static readonly Dictionary<char, int> codes = BuildCodes();

		private static Dictionary<char, int> BuildCodes()
		{
			var d = new Dictionary<char, int>();
			for (int i = 1; i < Chars.Length; i++)
				if (!d.ContainsKey(Chars[i]))
					d[Chars[i]] = i;
			return d;
		}

		public static bool TryCode(char c, out int code) => codes.TryGetValue(c, out code);

		public static bool Contains(char c) => codes.ContainsKey(c);

		public static bool IsAscii(char c) => c >= 0x20 && c < 0x7F;

		public static int CodeOrQuestion(char c) => codes.TryGetValue(c, out int code) ? code : '?';

		// The character for a code, '?' outside the table.
		public static char Char(int code) => code > 0 && code < Chars.Length ? Chars[code] : '?';
	}
}
