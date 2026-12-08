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

		// The def whose glyph the thing shows: the built def for blueprints and frames.
		private static BuildableDef ShownDef(Thing t) => t is Blueprint || t is Frame ? t.def.entityDefToBuild : t.def;

		// The spec whose links and patterns the thing shows; a floor's blueprint keeps its own.
		private static GlyphSpec SpecShown(Thing t)
		{
			if (ShownDef(t) is ThingDef shown && shown != t.def)
				return Glyphs.SpecFor(shown);
			// A pawn takes its rule's pattern only when the rule names one (vehicles, which draw as
			// multi-cell objects); creatures keep their glyph in every cell.
			if (t is Pawn)
			{
				GlyphSpec s = Glyphs.SpecFor(t.def);
				return s.Pattern != PatternKind.Auto ? s : null;
			}
			return t is Corpse || t is MinifiedThing ? null : Glyphs.SpecFor(t.def);
		}

		private static LinkFlags LinkFlagsOf(Thing t) => (ShownDef(t) as ThingDef)?.graphicData?.linkFlags ?? LinkFlags.None;

		// Neighbors this cell links to: things whose link flags overlap ours, as vanilla's linked
		// graphics decide, and for double-lined walls also doors, so walls run through them.
		public static int LinkMask(Thing t, IntVec3 cell)
		{
			LinkFlags mine = LinkFlagsOf(t) & ~LinkFlags.MapEdge;
			bool wall = Glyphs.SpecFor(ShownDef(t))?.Link == LinkStyle.Double;
			Map map = t.Map;
			CellRect occupied = t.OccupiedRect();
			int mask = 0;
			// GenAdj.CardinalDirections runs north, east, south, west, as LinkDir's bits do.
			for (int i = 0; i < 4; i++)
			{
				IntVec3 c = cell + GenAdj.CardinalDirections[i];
				if (c.InBounds(map) && (occupied.Contains(c) || LinksAt(map, c, mine, wall)))
					mask |= 1 << i;
			}
			return mask;
		}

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
			// Patterns.Char gives back the glyph passed for cells the pattern leaves alone.
			CellRect r = t.OccupiedRect();
			char c = Patterns.Char(spec.Pattern, r.Width, r.Height, cell.x - r.minX, cell.z - r.minZ, '\0', Glyphs.MapCp437);
			return c == '\0' ? code : Glyphs.Code(c);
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
				return Glyphs.SameRgb(c, a) || Glyphs.SameRgb(c, b);
			int ch = Dominant(c);
			return ch >= 0 && ch == Dominant(a);
		}

		// The channel (0 red, 1 green, 2 blue) well above both others, or -1.
		private static int Dominant(Color32 c)
		{
			bool Over(int v, int a, int b) => v > 40 && v >= 1.6f * a && v >= 1.6f * b;
			return Over(c.r, c.g, c.b) ? 0 : Over(c.g, c.b, c.r) ? 1 : Over(c.b, c.r, c.g) ? 2 : -1;
		}

		private static int Brightness(Color32 c) => c.r + c.g + c.b;

		private static Color32 Darker(Color32 a, Color32 b) => Brightness(a) <= Brightness(b) ? a : b;

		private static Color32 Brighter(Color32 a, Color32 b) => Brightness(a) > Brightness(b) ? a : b;

		public static Look Apply(Look look, StatusFrame f)
		{
			if (f.Glyph != '\0')
				look.Code = Glyphs.Code(Glyphs.MapCp437 ? f.Glyph : f.Ascii);
			if (f.Fg != null)
			{
				Color32 fg = Glyphs.Literal(f.Fg);
				if (f.FgAlternate != null)
				{
					Color32 alt = Glyphs.Literal(f.FgAlternate);
					if (SameHue(look.Fg, fg, alt))
						fg = Brightness(look.Fg) >= (Brightness(fg) + Brightness(alt)) / 2 ? Darker(fg, alt) : Brighter(fg, alt);
				}
				look.Fg = fg;
			}
			if (f.Bg != null)
				look.Bg = Glyphs.Resolve(f.Bg, null, null, true);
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
