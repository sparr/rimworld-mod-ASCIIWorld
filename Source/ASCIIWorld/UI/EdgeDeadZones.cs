using System.Collections.Generic;
using HarmonyLib;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// Screen edge scrolling dead zones around the reworked panels that sit on a screen edge
	// (the colonist list, message log, letters, alerts, and the bottom right corner). Vanilla
	// leaves the four corners out of edge scrolling, and the camera's own check for windows
	// under the mouse does not see panels drawn outside the window stack, so the mouse over a
	// panel's top row would scroll the map. Panels add their rects as they draw; the camera
	// drivers treat the mouse as over the interface when it is within a cell of one.
	public static class EdgeDeadZones
	{
		private static readonly List<Rect> current = new List<Rect>(), previous = new List<Rect>();
		private static int frame = -1;

		private static readonly AccessTools.FieldRef<CameraDriver, bool> mapCovered = AccessTools.FieldRefAccess<CameraDriver, bool>("mouseCoveredByUI");
		private static readonly AccessTools.FieldRef<WorldCameraDriver, bool> worldCovered = AccessTools.FieldRefAccess<WorldCameraDriver, bool>("mouseCoveredByUI");

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(CameraDriver), "CalculateCurInputDollyVect"),
				prefix: new HarmonyMethod(typeof(EdgeDeadZones), nameof(MapDollyPrefix)));
			harmony.Patch(AccessTools.Method(typeof(WorldCameraDriver), "CalculateCurInputDollyVect"),
				prefix: new HarmonyMethod(typeof(EdgeDeadZones), nameof(WorldDollyPrefix)));
		}

		private static void Roll()
		{
			if (frame == Time.frameCount)
				return;
			frame = Time.frameCount;
			previous.Clear();
			previous.AddRange(current);
			current.Clear();
		}

		// Called by panels as they repaint.
		public static void Add(Rect r)
		{
			if (Event.current == null || Event.current.type != EventType.Repaint)
				return;
			Roll();
			current.Add(r);
		}

		// The camera updates before the interface draws, so it checks the last frame's panels.
		public static bool Contains(Vector2 ui)
		{
			if (!Theme.On)
				return false;
			Roll();
			float margin = UiGlyphs.CellSize;
			foreach (Rect r in previous)
				if (r.ExpandedBy(margin).Contains(ui))
					return true;
			return false;
		}

		public static void MapDollyPrefix(CameraDriver __instance)
		{
			if (Contains(UI.MousePositionOnUIInverted))
				mapCovered(__instance) = true;
		}

		public static void WorldDollyPrefix(WorldCameraDriver __instance)
		{
			if (Contains(UI.MousePositionOnUIInverted))
				worldCovered(__instance) = true;
		}
	}
}
