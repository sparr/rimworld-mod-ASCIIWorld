using System;
using System.Collections.Generic;
using System.Globalization;

namespace ASCIIWorld.Core
{
	public struct Rgb : IEquatable<Rgb>
	{
		public byte R, G, B;

		public Rgb(byte r, byte g, byte b)
		{
			R = r;
			G = g;
			B = b;
		}

		public static Rgb FromFloats(float r, float g, float b) =>
			new Rgb(ToByte(r), ToByte(g), ToByte(b));

		private static byte ToByte(float f) => (byte)Math.Max(0, Math.Min(255, (int)Math.Round(f * 255f)));

		public static readonly Rgb Black = new Rgb(0, 0, 0);

		// "AA5500" or "#AA5500".
		public static bool TryParse(string s, out Rgb rgb)
		{
			rgb = Black;
			if (string.IsNullOrEmpty(s))
				return false;
			s = s.Trim().TrimStart('#');
			if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
				return false;
			rgb = new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
			return true;
		}

		public Rgb Scaled(float f) => FromFloats(R / 255f * f, G / 255f * f, B / 255f * f);

		public int DistanceSquared(Rgb o)
		{
			// Weighted for perceived brightness ("redmean" approximation).
			int rm = (R + o.R) / 2;
			int dr = R - o.R, dg = G - o.G, db = B - o.B;
			return (((512 + rm) * dr * dr) >> 8) + 4 * dg * dg + (((767 - rm) * db * db) >> 8);
		}

		public bool Equals(Rgb o) => R == o.R && G == o.G && B == o.B;
		public override bool Equals(object obj) => obj is Rgb o && Equals(o);
		public override int GetHashCode() => (R << 16) | (G << 8) | B;
		public override string ToString() => $"{R:X2}{G:X2}{B:X2}";
	}

	// The 16 text-mode colors, in ANSI order, with DOS names.
	public enum Ansi
	{
		Black, Red, Green, Brown, Blue, Magenta, Cyan, LightGray,
		DarkGray, LightRed, LightGreen, Yellow, LightBlue, LightMagenta, LightCyan, White,
	}

	public static class AnsiNames
	{
		public static bool TryParse(string s, out Ansi ansi)
		{
			ansi = Ansi.Black;
			if (string.IsNullOrEmpty(s))
				return false;
			return Enum.TryParse(s.Trim(), true, out ansi) && Enum.IsDefined(typeof(Ansi), ansi);
		}

		// Without bright foregrounds, a bright color becomes its normal variant. Dark gray
		// becomes light gray rather than black, so that it stays visible.
		public static Ansi WithoutBright(Ansi a)
		{
			if (a == Ansi.DarkGray)
				return Ansi.LightGray;
			return (int)a >= 8 ? (Ansi)((int)a - 8) : a;
		}
	}

	public sealed class Palette
	{
		public readonly string Name;
		public readonly Rgb[] Colors;
		public readonly Rgb Background;

		public Palette(string name, Rgb[] colors, Rgb background)
		{
			if (colors == null || colors.Length != 16)
				throw new ArgumentException("A palette needs 16 colors", nameof(colors));
			Name = name;
			Colors = colors;
			Background = background;
		}

		public Rgb this[Ansi a] => Colors[(int)a];

		// The nearest of the palette's colors first to last.
		public Ansi Nearest(Rgb c, int first = 0, int last = 15)
		{
			int best = first, bestD = int.MaxValue;
			for (int i = first; i <= last; i++)
			{
				int d = Colors[i].DistanceSquared(c);
				if (d < bestD)
				{
					bestD = d;
					best = i;
				}
			}
			return (Ansi)best;
		}

		public static readonly Palette Vga = new Palette("VGA", Parse(
			"000000 AA0000 00AA00 AA5500 0000AA AA00AA 00AAAA AAAAAA " +
			"555555 FF5555 55FF55 FFFF55 5555FF FF55FF 55FFFF FFFFFF"), Rgb.Black);

		public static Rgb[] Parse(string hexes)
		{
			var list = new List<Rgb>();
			foreach (string s in hexes.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries))
			{
				if (!Rgb.TryParse(s, out Rgb c))
					throw new FormatException($"Bad color '{s}'");
				list.Add(c);
			}
			return list.ToArray();
		}
	}
}
