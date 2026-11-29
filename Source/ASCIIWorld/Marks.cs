using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Designations, plans, and zones as cell backgrounds, in place of vanilla's designation
	// icons and its translucent zone and plan layers. A cell's glyph keeps its own colors over
	// the mark's background. In order: a designation on the thing drawn, one on the cell, the
	// cell's plan, then its zone while vanilla shows zones.
	//
	// Marks are part of the printed glyphs, so the sections holding a cell are reprinted when
	// its marks change: on designation changes, zone and plan changes (their own mesh flags),
	// and when zones are shown or hidden.
	public static class Marks
	{
		private static ulong ReprintFlags => (ulong)MapMeshFlagDefOf.Things | (ulong)MapMeshFlagDefOf.Buildings | (ulong)MapMeshFlagDefOf.Terrain;

		private static readonly Dictionary<DesignationDef, Color32> colors = new Dictionary<DesignationDef, Color32>();
		private static int colorsBuiltFor = -1;

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(DesignationManager), nameof(DesignationManager.DrawDesignations)),
				prefix: new HarmonyMethod(typeof(Marks), nameof(DrawDesignationsPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Designation), nameof(Designation.Notify_Added)),
				postfix: new HarmonyMethod(typeof(Marks), nameof(DesignationChanged)));
			harmony.Patch(AccessTools.Method(typeof(Designation), "Notify_Removing"),
				postfix: new HarmonyMethod(typeof(Marks), nameof(DesignationChanged)));
		}

		public static bool Active => GlyphsState.Active;

		public static bool DrawDesignationsPrefix() => !Active;

		public static void DesignationChanged(Designation __instance)
		{
			if (!Active)
				return;
			Map map = __instance.designationManager?.map;
			if (map == null)
				return;
			LocalTargetInfo target = __instance.target;
			if (target.HasThing)
			{
				if (target.Thing.Spawned)
					foreach (IntVec3 c in target.Thing.OccupiedRect())
						if (c.InBounds(map))
							map.mapDrawer.MapMeshDirty(c, ReprintFlags);
			}
			else if (target.Cell.InBounds(map))
				map.mapDrawer.MapMeshDirty(target.Cell, ReprintFlags);
		}

		// Zone and plan changes reprint the glyphs in their cells. Called from the MapMeshDirty prefix.
		public static void MapMeshDirtyPrefix(ref ulong dirtyFlags)
		{
			if (Active && (dirtyFlags & ((ulong)MapMeshFlagDefOf.Zone | (ulong)MapMeshFlagDefOf.Plan)) != 0)
				dirtyFlags |= ReprintFlags;
		}

		private static readonly Dictionary<Map, bool> zonesShown = new Dictionary<Map, bool>();

		// Vanilla shows zones while its "show zones" setting is on or a zone tool is in use; the
		// map is reprinted when that changes. Called each frame.
		public static void TrackZones(Map map)
		{
			if (!Active)
			{
				zonesShown.Remove(map);
				return;
			}
			bool shown = ZonesShown;
			if (zonesShown.TryGetValue(map, out bool was) && was == shown)
				return;
			bool first = !zonesShown.ContainsKey(map);
			zonesShown[map] = shown;
			if (!first)
				map.mapDrawer.WholeMapChanged(ReprintFlags);
		}

		// The setting, or a zone tool in use this frame or the last (as OverlayDrawHandler decides).
		private static bool ZonesShown => OverlayDrawHandler.ShouldDrawZones || Find.DesignatorManager?.SelectedDesignator is Designator_Zone;

		public static Look Mark(Look look, Map map, IntVec3 c, Thing t)
		{
			if (look.Hidden || !Active || map == null || !c.InBounds(map))
				return look;
			if (TryColor(map, c, t, out Color32 bg))
			{
				look.Bg = bg;
				look.Marked = true;
			}
			return look;
		}

		private static bool TryColor(Map map, IntVec3 c, Thing t, out Color32 bg)
		{
			DesignationManager dm = map.designationManager;
			if (t != null && t.Spawned)
			{
				Designation d = dm.DesignationOn(t);
				if (d != null)
				{
					bg = ColorOf(d.def);
					return true;
				}
			}
			// AllDesignationsAt also lists the designations on the cell's things.
			List<Designation> atCell = dm.AllDesignationsAt(c);
			for (int i = 0; i < atCell.Count; i++)
			{
				if (!atCell[i].target.HasThing)
				{
					bg = ColorOf(atCell[i].def);
					return true;
				}
			}
			Plan plan = map.planManager?.PlanAt(c);
			if (plan != null && !plan.Hidden && plan.Color != null)
			{
				bg = Glyphs.BackgroundFromGame(plan.Color.color);
				return true;
			}
			if (zonesShown.TryGetValue(map, out bool shown) ? shown : ZonesShown)
			{
				Zone zone = map.zoneManager.ZoneAt(c);
				if (zone != null && !zone.Hidden)
				{
					bg = Glyphs.BackgroundFromGame(zone.color);
					return true;
				}
			}
			bg = default;
			return false;
		}

		private static Color32 ColorOf(DesignationDef def)
		{
			if (colorsBuiltFor != Glyphs.Generation)
			{
				colors.Clear();
				colorsBuiltFor = Glyphs.Generation;
			}
			if (colors.TryGetValue(def, out Color32 c))
				return c;
			MarkColorDef found = null, fallback = null;
			foreach (MarkColorDef m in DefDatabase<MarkColorDef>.AllDefsListForReading)
			{
				if (m.designations.Contains(def.defName))
					found = m;
				if (m.defName == "Default")
					fallback = m;
			}
			MarkColorDef use = found ?? fallback;
			c = use != null ? Glyphs.Literal(use.bg.ansi, use.bg.rgb, background: true) : Glyphs.Literal("Cyan", "1E6E6E", background: true);
			colors[def] = c;
			return c;
		}
	}
}
