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

	// Which glyph each cell of a multi-cell thing shows.
	public enum PatternKind { Auto, Repeat, Border }

	public static class Patterns
	{
		// The character for cell (x, z) of a w by h footprint, x east and z north, 0-based.
		// Repeat: the glyph in every cell. Border: a single-line box around the footprint with the
		// glyph inside. Auto: Border when both sides are at least 3 cells, Repeat otherwise.
		public static char Char(PatternKind kind, int w, int h, int x, int z, char glyph, bool cp437)
		{
			if (kind == PatternKind.Auto)
				kind = w >= 3 && h >= 3 ? PatternKind.Border : PatternKind.Repeat;
			if (kind == PatternKind.Repeat || w < 2 || h < 2)
				return glyph;
			bool left = x == 0, right = x == w - 1, bottom = z == 0, top = z == h - 1;
			if (!(left || right || bottom || top))
				return glyph;
			int mask = 0;
			if (!top) mask |= LinkDir.North;
			if (!bottom) mask |= LinkDir.South;
			if (!left) mask |= LinkDir.West;
			if (!right) mask |= LinkDir.East;
			// A border cell links along the edge it is on, not inward.
			if ((left || right) && !(top || bottom))
				mask &= LinkDir.North | LinkDir.South;
			if ((top || bottom) && !(left || right))
				mask &= LinkDir.East | LinkDir.West;
			return Links.Char(LinkStyle.Single, mask, cp437);
		}
	}
}
