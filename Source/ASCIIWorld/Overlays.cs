using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Everything drawn each frame on top of the printed map, in place of vanilla's overlay icons
	// (OverlayDrawer.DrawAllOverlays): statuses on printed things.
	public static class Overlays
	{
		private static readonly AccessTools.FieldRef<OverlayDrawer, Dictionary<Thing, OverlayTypes>> toDraw =
			AccessTools.FieldRefAccess<OverlayDrawer, Dictionary<Thing, OverlayTypes>>("overlaysToDraw");
		private static readonly AccessTools.FieldRef<OverlayDrawer, Dictionary<Thing, ThingOverlaysHandle>> handles =
			AccessTools.FieldRefAccess<OverlayDrawer, Dictionary<Thing, ThingOverlaysHandle>>("overlayHandles");

		private static readonly HashSet<Thing> withStatuses = new HashSet<Thing>();

		public static bool DrawAllOverlaysPrefix(OverlayDrawer __instance)
		{
			if (!Glyphs.Active)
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
				DrawPrintedStatuses(map);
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
					GlyphDrawer.DrawCell(Glyphs.Atlas, new Vector3(c.x + 0.5f, y, c.z + 0.5f), CellLooks.For(t, c, withStatuses: true));
			}
		}

		// Selection shows as inverted colors (StatusKind.Selected), so vanilla's brackets are not drawn.
		public static bool SelectionBracketPrefix(object obj) => !(Glyphs.Active && obj is Thing);
	}
}
