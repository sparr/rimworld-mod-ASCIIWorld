using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Everything drawn each frame on top of the printed map, in place of vanilla's overlay icons
	// (OverlayDrawer.DrawAllOverlays): statuses on printed things, and cell cycling.
	public static class Overlays
	{
		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(Overlays));
			p.Patch(typeof(OverlayDrawer), nameof(OverlayDrawer.DrawAllOverlays), prefix: nameof(DrawAllOverlaysPrefix));
			p.Patch(typeof(SelectionDrawer), nameof(SelectionDrawer.DrawSelectionBracketFor), prefix: nameof(SelectionBracketPrefix));
		}

		// For a cycled thing shown over the things above it: above every candidate (fire, at
		// PawnState, is the highest), below blueprints, lighting, and fog.
		private static readonly float CycleAltitude = AltitudeLayer.PawnState.AltitudeFor() + Altitudes.AltInc / 2f;

		private static readonly AccessTools.FieldRef<OverlayDrawer, Dictionary<Thing, OverlayTypes>> toDraw =
			AccessTools.FieldRefAccess<OverlayDrawer, Dictionary<Thing, OverlayTypes>>("overlaysToDraw");
		private static readonly AccessTools.FieldRef<OverlayDrawer, Dictionary<Thing, ThingOverlaysHandle>> handles =
			AccessTools.FieldRefAccess<OverlayDrawer, Dictionary<Thing, ThingOverlaysHandle>>("overlayHandles");

		private static readonly HashSet<Thing> withStatuses = new HashSet<Thing>();
		private static readonly List<Thing> candidates = new List<Thing>();

		public static bool DrawAllOverlaysPrefix(OverlayDrawer __instance)
		{
			if (!GlyphsState.Active)
				return true;
			Map map = Find.CurrentMap;
			CellLooks.FrameOverlays.Clear();
			foreach (KeyValuePair<Thing, ThingOverlaysHandle> h in handles(__instance))
				if (!h.Key.Fogged())
					Add(h.Key, h.Value.OverlayTypes);
			foreach (KeyValuePair<Thing, OverlayTypes> o in toDraw(__instance))
				Add(o.Key, o.Value);
			toDraw(__instance).Clear();
			if (map != null && Glyphs.Atlas != null)
			{
				Lighting.TrackSky(map);
				Marks.TrackZones(map);
				FleckGlyphs.Draw(map);
				Effects.DrawExplosions(map);
				Effects.DrawWeather(map);
				DrawPrintedStatuses(map);
				if (ASCIIWorldMod.Settings.cellCycling)
					DrawCycling(map);
			}
			return false;
		}

		private static void Add(Thing t, OverlayTypes types)
		{
			CellLooks.FrameOverlays.TryGetValue(t, out OverlayTypes old);
			CellLooks.FrameOverlays[t] = old | types;
		}

		// Things drawn per frame (pawns, doors, fire) apply their statuses themselves.
		public static bool DrawnPerFrame(Thing t) => t.def.drawerType == DrawerType.RealtimeOnly;

		private static void DrawPrintedStatuses(Map map)
		{
			withStatuses.Clear();
			foreach (Thing t in CellLooks.FrameOverlays.Keys)
				withStatuses.Add(t);
			foreach (object o in Find.Selector.SelectedObjectsListForReading)
				if (o is Thing t)
					withStatuses.Add(t);
			foreach (Thing t in withStatuses)
			{
				if (!t.Spawned || t.Map != map || DrawnPerFrame(t) || t.Fogged())
					continue;
				float y = GlyphDrawer.AltitudeOf(t) + 2f * GlyphDrawer.GlyphLift;
				foreach (IntVec3 c in t.OccupiedRect())
					GlyphDrawer.DrawCell(Glyphs.Atlas, new Vector3(c.x + 0.5f, y, c.z + 0.5f), Lighting.Band(CellLooks.For(t, c, withStatuses: true), map, c));
			}
		}

		// What a cell can cycle through: pawns, items, furniture-height buildings, and fire, its
		// own glyph whether on the ground or attached to a pawn or building; not plants, filth,
		// conduits, floors, or other effects.
		public static bool Cycles(Thing t)
		{
			if (t is Fire)
				return true;
			switch (t.def.category)
			{
				case ThingCategory.Pawn:
				case ThingCategory.Item:
					return true;
				case ThingCategory.Building:
					AltitudeLayer a = t.def.altitudeLayer;
					return a >= AltitudeLayer.DoorMoveable && a <= AltitudeLayer.BuildingOnTop && !(t.def.building?.isNaturalRock ?? false);
				default:
					return false;
			}
		}

		// The things a cell shows in turn, top first; fewer than two means no cycling, and a cell
		// holding fewer than two things gives none.
		public static List<Thing> CycleCandidates(Map map, IntVec3 c)
		{
			candidates.Clear();
			List<Thing> things = map.thingGrid.ThingsListAtFast(c);
			if (things.Count < 2)
				return candidates;
			for (int i = 0; i < things.Count; i++)
				if (Cycles(things[i]) && !Glyphs.For(things[i]).Hidden)
					candidates.Add(things[i]);
			// Highest first, keeping the cell's own order among equals, so the item printed in
			// the cell (the first) is the one shown on the first turn.
			for (int i = 1; i < candidates.Count; i++)
			{
				Thing t = candidates[i];
				int j = i - 1;
				while (j >= 0 && candidates[j].def.Altitude < t.def.Altitude)
				{
					candidates[j + 1] = candidates[j];
					j--;
				}
				candidates[j + 1] = t;
			}
			return candidates;
		}

		// The index into CycleCandidates shown now: each thing gets one cycle interval in turn.
		public static int CycleIndex(int count) =>
			count < 2 ? 0 : (int)(Time.realtimeSinceStartup / Mathf.Max(0.1f, ASCIIWorldMod.Settings.cycleInterval)) % count;

		private static void DrawCycling(Map map)
		{
			CellRect view = Find.CameraDriver.CurrentViewRect.ClipInsideMap(map);
			foreach (IntVec3 c in view)
			{
				if (map.fogGrid.IsFogged(c))
					continue;
				List<Thing> list = CycleCandidates(map, c);
				int i = CycleIndex(list.Count);
				if (i == 0)
					continue;
				GlyphDrawer.DrawCell(Glyphs.Atlas, new Vector3(c.x + 0.5f, CycleAltitude, c.z + 0.5f), Lighting.Band(CellLooks.For(list[i], c, withStatuses: true), map, c));
			}
		}

		// Selection shows as inverted colors (StatusKind.Selected), so vanilla's brackets are not drawn.
		public static bool SelectionBracketPrefix(object obj) => !(GlyphsState.Active && obj is Thing);
	}
}
