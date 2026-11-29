using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Forbidden things on a red background while the forbid or allow tool is selected, and a
	// designator's drag as cell backgrounds: the cells or things it would designate in one
	// background color, in place of vanilla's circles, and the dragged rectangle's perimeter
	// cells in another, in place of vanilla's thin outline. Each cell keeps the glyph it shows.
	public static class DragHighlights
	{
		private static readonly float Altitude = AltitudeLayer.MetaOverlays.AltitudeFor();

		private static Color32 Highlight => Glyphs.Literal("Blue", "284678", background: true);
		private static Color32 Perimeter => Glyphs.Literal("Cyan", "1E7882", background: true);

		private static bool inDraggerOnGUI;

		private static readonly System.Reflection.MethodInfo currentBoundary = AccessTools.Method(typeof(DesignationDragger), "GetCurrentBoundary");

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(DesignatorUtility), nameof(DesignatorUtility.RenderHighlightOverSelectableCells)),
				prefix: new HarmonyMethod(typeof(DragHighlights), nameof(CellsPrefix)));
			harmony.Patch(AccessTools.Method(typeof(DesignatorUtility), nameof(DesignatorUtility.RenderHighlightOverSelectableThings)),
				prefix: new HarmonyMethod(typeof(DragHighlights), nameof(ThingsPrefix)));
			harmony.Patch(AccessTools.Method(typeof(DesignatorManager), nameof(DesignatorManager.DesignatorManagerUpdate)),
				postfix: new HarmonyMethod(typeof(DragHighlights), nameof(DesignatorManagerUpdatePostfix)));
			harmony.Patch(AccessTools.Method(typeof(DesignationDragger), nameof(DesignationDragger.DraggerUpdate)),
				postfix: new HarmonyMethod(typeof(DragHighlights), nameof(DraggerUpdatePostfix)));
			harmony.Patch(AccessTools.Method(typeof(DesignationDragger), nameof(DesignationDragger.DraggerOnGUI)),
				prefix: new HarmonyMethod(typeof(DragHighlights), nameof(DraggerOnGUIPrefix)),
				finalizer: new HarmonyMethod(typeof(DragHighlights), nameof(DraggerOnGUIFinalizer)));
		}

		// Vanilla's outline box is drawn by DraggerOnGUI; the perimeter cells replace it.
		public static bool SuppressBox => inDraggerOnGUI;

		public static void DraggerOnGUIPrefix() => inDraggerOnGUI = Glyphs.Active;

		public static void DraggerOnGUIFinalizer() => inDraggerOnGUI = false;

		public static bool CellsPrefix(Designator designator, List<IntVec3> dragCells)
		{
			if (!Glyphs.Active)
				return true;
			Map map = designator.Map;
			foreach (IntVec3 c in dragCells)
				DrawCell(map, c, Highlight, Altitude);
			return false;
		}

		private static readonly HashSet<IntVec3> thingCells = new HashSet<IntVec3>();

		public static bool ThingsPrefix(Designator designator, List<IntVec3> dragCells)
		{
			if (!Glyphs.Active)
				return true;
			Map map = designator.Map;
			thingCells.Clear();
			foreach (IntVec3 c in dragCells)
			{
				List<Thing> things = c.GetThingList(map);
				for (int i = 0; i < things.Count; i++)
					if (designator.CanDesignateThing(things[i]).Accepted)
						foreach (IntVec3 o in things[i].OccupiedRect())
							if (o.InBounds(map))
								thingCells.Add(o);
			}
			foreach (IntVec3 c in thingCells)
				DrawCell(map, c, Highlight, Altitude);
			thingCells.Clear();
			return false;
		}

		public static void DraggerUpdatePostfix(DesignationDragger __instance)
		{
			if (!Glyphs.Active || !__instance.Dragging)
				return;
			DrawStyleDef style = Find.DesignatorManager.SelectedStyle;
			if (style?.DrawStyleWorker == null || style.DrawStyleWorker.SingleCell || !style.drawOutline)
				return;
			Designator des = Find.DesignatorManager.SelectedDesignator;
			Map map = des?.Map;
			if (map == null)
				return;
			var (start, end) = ((IntVec3, IntVec3))currentBoundary.Invoke(__instance, null);
			var rect = CellRect.FromLimits(start, end);
			if (rect.Width < 2 && rect.Height < 2)
				return;
			CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
			float above = Altitude + Altitudes.AltInc / 2f;
			foreach (IntVec3 c in rect.EdgeCells)
				if (view.Contains(c) && c.InBounds(map))
					DrawCell(map, c, Perimeter, above);
		}

		private static Color32 Forbidden => Glyphs.Literal("Red", "8C1E1E", background: true);

		// While the forbid or allow tool is selected, forbidden things show on a red background,
		// under the drag's own highlights.
		public static void DesignatorManagerUpdatePostfix(DesignatorManager __instance)
		{
			if (!Glyphs.Active || !(__instance.SelectedDesignator is Designator_Forbid || __instance.SelectedDesignator is Designator_Unforbid))
				return;
			Map map = Find.CurrentMap;
			if (map == null)
				return;
			float below = Altitude - Altitudes.AltInc / 2f;
			thingCells.Clear();
			foreach (IntVec3 c in Find.CameraDriver.CurrentViewRect.ClipInsideMap(map))
			{
				List<Thing> things = map.thingGrid.ThingsListAtFast(c);
				for (int i = 0; i < things.Count; i++)
				{
					CompForbiddable f = things[i].TryGetComp<CompForbiddable>();
					if (f != null && f.Forbidden)
					{
						thingCells.Add(c);
						break;
					}
				}
			}
			foreach (IntVec3 c in thingCells)
				DrawCell(map, c, Forbidden, below);
			thingCells.Clear();
		}

		// The glyph the cell shows (its highest drawn thing, or its terrain) over bg.
		private static void DrawCell(Map map, IntVec3 c, Color32 bg, float altitude)
		{
			Look look;
			if (map.fogGrid.IsFogged(c))
				look = new Look { Code = 0 };
			else
				look = Shown(map, c);
			look.Bg = bg;
			look.Hidden = false;
			GlyphDrawer.DrawCell(Glyphs.Atlas, new Vector3(c.x + 0.5f, altitude, c.z + 0.5f), look);
		}

		private static Look Shown(Map map, IntVec3 c)
		{
			List<Thing> things = map.thingGrid.ThingsListAtFast(c);
			Thing top = null;
			for (int i = 0; i < things.Count; i++)
			{
				Thing t = things[i];
				if (Glyphs.For(t).Hidden)
					continue;
				if (top == null || t.def.Altitude > top.def.Altitude)
					top = t;
			}
			if (top != null)
				return Lighting.Band(CellLooks.For(top, c, withStatuses: false), map, c);
			return Lighting.Band(Glyphs.ForTerrain(map.terrainGrid.TerrainAt(c)), map, c);
		}
	}
}
