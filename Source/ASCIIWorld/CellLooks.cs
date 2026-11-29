using System.Collections.Generic;
using ASCIIWorld.Core;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// The glyph a thing shows in one of its cells: linked walls and fences, multi-cell patterns,
	// and statuses on top of Glyphs.For.
	public static class CellLooks
	{
		public static Look For(Thing t, IntVec3 cell, bool withStatuses)
		{
			Look look = Glyphs.For(t);
			if (look.Hidden)
				return look;
			GlyphSpec spec = SpecShown(t);
			if (spec != null)
			{
				if (spec.Link != LinkStyle.None && t.Spawned)
					look.Code = Glyphs.Code(Links.Char(spec.Link, LinkMask(t, cell), Glyphs.MapCp437));
				else if (t.def.size.x > 1 || t.def.size.z > 1)
					look.Code = PatternCode(t, cell, spec, look.Code);
			}
			// Work progress in four shades, from ░ to █ (in ASCII, . : #).
			if (t is MoteProgressBar bar)
			{
				int step = Mathf.Clamp(Mathf.FloorToInt(bar.progress * 4f), 0, 3);
				look.Code = Glyphs.Code(Glyphs.MapCp437 ? "░▒▓█"[step] : ".:##"[step]);
			}
			look = Marks.Mark(look, t.Map, cell, t);
			if (withStatuses)
				look = Apply(look, Statuses.Compute(StatusesOf(t), Time.realtimeSinceStartup, ASCIIWorldMod.Settings.blinkPeriod));
			return look;
		}

		// The spec whose glyph the thing shows: the built def's for blueprints and frames.
		private static GlyphSpec SpecShown(Thing t)
		{
			if ((t is Blueprint || t is Frame) && t.def.entityDefToBuild is ThingDef built)
				return Glyphs.SpecFor(built);
			return t is Pawn || t is Corpse || t is MinifiedThing ? null : Glyphs.SpecFor(t.def);
		}

		private static LinkFlags LinkFlagsOf(Thing t)
		{
			ThingDef d = (t is Blueprint || t is Frame) ? t.def.entityDefToBuild as ThingDef : t.def;
			return d?.graphicData?.linkFlags ?? LinkFlags.None;
		}

		// Neighbors this cell links to: things whose link flags overlap ours, as vanilla's linked
		// graphics decide, and for double-lined walls also doors, so walls run through them.
		public static int LinkMask(Thing t, IntVec3 cell)
		{
			LinkFlags mine = LinkFlagsOf(t) & ~LinkFlags.MapEdge;
			bool wall = Glyphs.SpecFor(t is Blueprint || t is Frame ? (Def)t.def.entityDefToBuild : t.def)?.Link == LinkStyle.Double;
			Map map = t.Map;
			int mask = 0;
			for (int i = 0; i < 4; i++)
			{
				IntVec3 c = cell + GenAdj.CardinalDirections[i];
				if (!c.InBounds(map))
					continue;
				if (OccupiedBy(t, c) || LinksAt(map, c, mine, wall))
					mask |= i == 0 ? LinkDir.North : i == 1 ? LinkDir.East : i == 2 ? LinkDir.South : LinkDir.West;
			}
			return mask;
		}

		private static bool OccupiedBy(Thing t, IntVec3 c) => t.OccupiedRect().Contains(c);

		private static bool LinksAt(Map map, IntVec3 c, LinkFlags mine, bool wall)
		{
			List<Thing> things = map.thingGrid.ThingsListAtFast(c);
			for (int i = 0; i < things.Count; i++)
			{
				Thing o = things[i];
				if (wall && (o is Building_Door || o.def.IsDoor))
					return true;
				if (mine != LinkFlags.None && (LinkFlagsOf(o) & mine) != LinkFlags.None)
					return true;
			}
			return false;
		}

		private static int PatternCode(Thing t, IntVec3 cell, GlyphSpec spec, int code)
		{
			CellRect r = t.OccupiedRect();
			char glyph = Cp437.Chars[code & 255];
			return Glyphs.Code(Patterns.Char(spec.Pattern, r.Width, r.Height, cell.x - r.minX, cell.z - r.minZ, glyph, Glyphs.MapCp437));
		}

		// Overlay types drawn this frame, by thing (OverlayDrawer, read in Patches.DrawAllOverlaysPrefix).
		public static readonly Dictionary<Thing, OverlayTypes> FrameOverlays = new Dictionary<Thing, OverlayTypes>();

		private static readonly List<StatusKind> statuses = new List<StatusKind>();

		public static List<StatusKind> StatusesOf(Thing t)
		{
			statuses.Clear();
			if (Find.Selector != null && Find.Selector.IsSelected(t))
				statuses.Add(StatusKind.Selected);
			// Fire is not a status: it is its own glyph, cycling with what it burns (Overlays.Cycles).
			if (t is Pawn p)
				PawnStatuses(p);
			if (FrameOverlays.TryGetValue(t, out OverlayTypes o))
			{
				// Forbidden shows only while the forbid or allow tool is selected (DragHighlights).
				if ((o & (OverlayTypes.NeedsPower | OverlayTypes.PowerOff | OverlayTypes.SelfShutdown)) != 0)
					statuses.Add(StatusKind.Unpowered);
				if ((o & OverlayTypes.BrokenDown) != 0)
					statuses.Add(StatusKind.BrokenDown);
				if ((o & OverlayTypes.OutOfFuel) != 0)
					statuses.Add(StatusKind.OutOfFuel);
				if ((o & OverlayTypes.QuestionMark) != 0)
					statuses.Add(StatusKind.Question);
				if ((o & OverlayTypes.BurningWick) != 0)
					statuses.Add(StatusKind.BurningWick);
			}
			return statuses;
		}

		private static void PawnStatuses(Pawn p)
		{
			if (p.Drafted)
				statuses.Add(StatusKind.Drafted);
			// Vanilla shows only some mental states on the map, with an effect on the pawn
			// (MentalStateDef.stateEffecter, such as berserk); the rest show in the name label's color.
			if (p.MentalStateDef?.stateEffecter != null)
				statuses.Add(StatusKind.MentalEffect);
			if (p.Downed)
				statuses.Add(StatusKind.Downed);
			if (p.Spawned && !p.Awake())
				statuses.Add(StatusKind.Asleep);
		}

		// Whether a glyph color already is the blink color: equal to either of its two shades in
		// 16-color mode; in truecolor, the same dominant channel, by a clear margin.
		private static bool SameHue(Color32 c, Color32 a, Color32 b)
		{
			if (Glyphs.Sixteen)
				return Eq(c, a) || Eq(c, b);
			int ch = Dominant(c);
			return ch >= 0 && ch == Dominant(a);
		}

		private static int Dominant(Color32 c)
		{
			int[] v = { c.r, c.g, c.b };
			for (int i = 0; i < 3; i++)
				if (v[i] >= 1.6f * v[(i + 1) % 3] && v[i] >= 1.6f * v[(i + 2) % 3] && v[i] > 40)
					return i;
			return -1;
		}

		private static bool Eq(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;

		private static int Brightness(Color32 c) => c.r + c.g + c.b;

		private static Color32 Darker(Color32 a, Color32 b) => Brightness(a) <= Brightness(b) ? a : b;

		private static Color32 Brighter(Color32 a, Color32 b) => Brightness(a) > Brightness(b) ? a : b;

		public static Look Apply(Look look, StatusFrame f)
		{
			if (f.Glyph != '\0')
				look.Code = Glyphs.Code(Glyphs.MapCp437 ? f.Glyph : f.Ascii);
			if (f.Fg != null)
			{
				Color32 fg = Glyphs.Literal(f.Fg.ansi, f.Fg.rgb);
				if (f.FgAlternate != null)
				{
					Color32 alt = Glyphs.Literal(f.FgAlternate.ansi, f.FgAlternate.rgb);
					if (SameHue(look.Fg, fg, alt))
						fg = Brightness(look.Fg) >= (Brightness(fg) + Brightness(alt)) / 2 ? Darker(fg, alt) : Brighter(fg, alt);
				}
				look.Fg = fg;
			}
			if (f.Dim)
				look.Fg = Glyphs.Sixteen ? Glyphs.Literal("DarkGray", "") : Glyphs.Dim(look.Fg, 0.55f);
			if (f.Bg != null)
				look.Bg = Glyphs.Literal(f.Bg.ansi, f.Bg.rgb, background: true);
			if (f.Invert)
			{
				Color32 fg = look.Fg;
				look.Fg = look.Bg;
				look.Bg = fg;
			}
			return look;
		}
	}
}
