using System.Collections.Generic;
using ASCIIWorld.Core;
using RimWorld;
using Verse;

namespace ASCIIWorld
{
	// The glyph a thing shows in one of its cells: linked walls and fences, and multi-cell
	// patterns, on top of Glyphs.For.
	public static class CellLooks
	{
		public static Look For(Thing t, IntVec3 cell)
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
	}
}
