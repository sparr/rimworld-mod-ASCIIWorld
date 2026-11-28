using System;
using System.Collections.Generic;

namespace ASCIIWorld.Core
{
	// Statuses a glyph can show: only what vanilla shows on the map, as a
	// pose, an attached effect, the selection brackets, or an overlay icon. The order is the
	// order alternating statuses take their turns in.
	public enum StatusKind
	{
		Selected,
		Drafted,
		MentalEffect, // a mental state vanilla marks with an effect on the pawn (berserk)
		Downed,
		BurningWick, // vanilla's burning-wick icon, on explosives about to go off
		Asleep,
		BrokenDown,
		Unpowered,
		OutOfFuel,
		Question,
	}

	public enum StatusMode
	{
		Persistent, // always applied: inverted colors, a background color, dimming
		Blink, // a foreground or background color during the "on" half of each blink
		Alternate, // takes turns with the plain glyph: one blink plain, one blink this status
	}

	public sealed class StatusStyle
	{
		public StatusKind Kind;
		public StatusMode Mode;
		public char Glyph; // Alternate: the glyph shown on its turn ('\0': keep the glyph)
		public char Ascii;
		public ColorSpec Fg; // the glyph's color on its turn, or during a blink
		public ColorSpec FgAlternate; // a blink's color for a glyph that already has Fg's color
		public ColorSpec Bg;
		public bool Invert;
		public bool Dim;
	}

	// What a glyph shows at one moment, given its statuses.
	public struct StatusFrame
	{
		public bool Invert;
		public bool Dim;
		public char Glyph; // '\0': unchanged
		public char Ascii;
		public ColorSpec Fg; // null: unchanged
		public ColorSpec FgAlternate; // when not null: use this instead of Fg if the glyph already has Fg's color
		public ColorSpec Bg; // null: unchanged
	}

	public static class Statuses
	{
		public static readonly Dictionary<StatusKind, StatusStyle> Styles = new Dictionary<StatusKind, StatusStyle>
		{
			{ StatusKind.Selected, new StatusStyle { Kind = StatusKind.Selected, Mode = StatusMode.Persistent, Invert = true } },
			{ StatusKind.Drafted, new StatusStyle { Kind = StatusKind.Drafted, Mode = StatusMode.Persistent, Bg = new ColorSpec("Blue", "28468C") } },
			// The glyph flashes red, or the other red if it is red already.
			{ StatusKind.MentalEffect, new StatusStyle { Kind = StatusKind.MentalEffect, Mode = StatusMode.Blink, Fg = new ColorSpec("LightRed", "FF3C3C"), FgAlternate = new ColorSpec("Red", "A01414") } },
			{ StatusKind.Downed, new StatusStyle { Kind = StatusKind.Downed, Mode = StatusMode.Alternate, Glyph = '_', Ascii = '_' } },
			{ StatusKind.BurningWick, new StatusStyle { Kind = StatusKind.BurningWick, Mode = StatusMode.Alternate, Glyph = '^', Ascii = '^', Fg = new ColorSpec("LightRed", "FF6428") } },
			{ StatusKind.Asleep, new StatusStyle { Kind = StatusKind.Asleep, Mode = StatusMode.Alternate, Glyph = 'z', Ascii = 'z', Fg = new ColorSpec("LightBlue", "8CA0FF") } },
			{ StatusKind.BrokenDown, new StatusStyle { Kind = StatusKind.BrokenDown, Mode = StatusMode.Alternate, Glyph = 'x', Ascii = 'x', Fg = new ColorSpec("LightRed", "FF5050") } },
			{ StatusKind.Unpowered, new StatusStyle { Kind = StatusKind.Unpowered, Mode = StatusMode.Alternate, Glyph = '☼', Ascii = '*', Fg = new ColorSpec("DarkGray", "646464") } },
			{ StatusKind.OutOfFuel, new StatusStyle { Kind = StatusKind.OutOfFuel, Mode = StatusMode.Alternate, Glyph = '¡', Ascii = '!', Fg = new ColorSpec("Brown", "C8823C") } },
			{ StatusKind.Question, new StatusStyle { Kind = StatusKind.Question, Mode = StatusMode.Alternate, Glyph = '?', Ascii = '?', Fg = new ColorSpec("Yellow", "FFDC3C") } },
		};

		private static readonly List<StatusStyle> alternates = new List<StatusStyle>();

		// The frame at time t (seconds) for these statuses, with blinks lasting period seconds.
		// Persistent statuses always apply. Blinks are on in the first half of each period.
		// Alternating statuses take turns: the plain glyph for one period, then the next
		// alternating status for one, and so on, so with two statuses the sequence is plain, A,
		// plain, B.
		public static StatusFrame Compute(IEnumerable<StatusKind> active, double t, float period)
		{
			var frame = new StatusFrame();
			if (active == null)
				return frame;
			period = Math.Max(0.05f, period);
			long slot = (long)Math.Floor(t / period);
			bool blinkOn = t - slot * period < period / 2;
			alternates.Clear();
			foreach (StatusKind k in active)
			{
				if (!Styles.TryGetValue(k, out StatusStyle s))
					continue;
				switch (s.Mode)
				{
					case StatusMode.Persistent:
						frame.Invert |= s.Invert;
						frame.Dim |= s.Dim;
						if (s.Bg != null)
							frame.Bg = s.Bg;
						break;
					case StatusMode.Blink:
						frame.Dim |= s.Dim;
						if (blinkOn && s.Bg != null)
							frame.Bg = s.Bg;
						if (blinkOn && s.Fg != null)
						{
							frame.Fg = s.Fg;
							frame.FgAlternate = s.FgAlternate;
						}
						break;
					case StatusMode.Alternate:
						if (!alternates.Contains(s))
							alternates.Add(s);
						break;
				}
			}
			if (alternates.Count > 0 && slot % 2 != 0)
			{
				alternates.Sort((a, b) => a.Kind.CompareTo(b.Kind));
				StatusStyle turn = alternates[(int)((slot / 2) % alternates.Count + alternates.Count) % alternates.Count];
				frame.Glyph = turn.Glyph;
				frame.Ascii = turn.Ascii;
				if (turn.Fg != null)
				{
					frame.Fg = turn.Fg;
					frame.FgAlternate = null;
				}
			}
			return frame;
		}
	}
}
