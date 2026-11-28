namespace ASCIIWorld.Core
{
	// How a linked glyph (walls, fences) joins its neighbors.
	public enum LinkStyle { None, Double, Single }

	// Neighbor bits for a link mask.
	public static class LinkDir
	{
		public const int North = 1, East = 2, South = 4, West = 8;
	}

	// The box drawing character for a cell whose linked neighbors are given by a LinkDir mask.
	public static class Links
	{
		// Indexed by mask: none, N, E, NE, S, NS, ES, NES, W, NW, EW, NEW, SW, NSW, ESW, NESW.
		private const string DoubleChars = "■║═╚║║╔╠═╝═╩╗╣╦╬";
		private const string SingleChars = "┼│─└││┌├─┘─┴┐┤┬┼";

		public static char Char(LinkStyle style, int mask, bool cp437)
		{
			mask &= 15;
			if (!cp437)
				return style == LinkStyle.Double ? '#' : AsciiSingle(mask);
			return style == LinkStyle.Double ? DoubleChars[mask] : SingleChars[mask];
		}

		// ASCII: | for runs north to south, - for east to west, + for corners, ends, and junctions.
		private static char AsciiSingle(int mask)
		{
			bool ns = (mask & (LinkDir.North | LinkDir.South)) != 0;
			bool ew = (mask & (LinkDir.East | LinkDir.West)) != 0;
			if (ns && !ew)
				return '|';
			if (ew && !ns)
				return '-';
			return '+';
		}
	}

}
