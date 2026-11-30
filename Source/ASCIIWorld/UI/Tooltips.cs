using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// Tooltips pinned beside what they describe, not following the mouse: above the region
	// that showed them when it is in the screen's lower half, below it otherwise, from its
	// left edge. Regions taller than PinnedRows rows (whole panels) keep vanilla's placement
	// beside the mouse, since their edge can be far from what the mouse is over.
	public static class Tooltips
	{
		private const float PinnedRows = 4f;
		private const float Gap = 2f;

		// Each hovered tip's region on the screen in UI units, from this frame's repaint and the
		// last frame's. A tip is placed in the frame it appears, after its region is recorded.
		private static Dictionary<int, Rect> regions = new Dictionary<int, Rect>(), lastFrame = new Dictionary<int, Rect>();
		private static int regionsFrame = -1;

		private static Dictionary<int, Rect> Regions
		{
			get
			{
				if (regionsFrame != Time.frameCount)
				{
					regionsFrame = Time.frameCount;
					(regions, lastFrame) = (lastFrame, regions);
					regions.Clear();
				}
				return regions;
			}
		}

		// The last pinned tooltip and the region it was pinned to, for the in-game tests.
		public static Rect? LastPinned { get; private set; }
		public static Rect LastRegion { get; private set; }

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(Tooltips));
			p.Patch(typeof(TooltipHandler), nameof(TooltipHandler.TipRegion), new[] { typeof(Rect), typeof(TipSignal) }, prefix: nameof(TipRegionPrefix), postfix: nameof(TipRegionPostfix));
			p.Patch(typeof(MainButtonWorker), nameof(MainButtonWorker.DoButton), prefix: nameof(MainButtonPrefix), finalizer: nameof(MainButtonFinalizer));
			p.Patch(typeof(TooltipHandler), "CalculateInitialTipPosition", prefix: nameof(InitialPositionPrefix));
		}

		// A main button's tooltip is pinned above it, over the tab the button opened, so none is
		// shown while that tab is open.
		private static bool openTabButton;

		public static void MainButtonPrefix(MainButtonWorker __instance) =>
			openTabButton = Theme.On && Find.MainTabsRoot.OpenTab == __instance.def;

		public static Exception MainButtonFinalizer(Exception __exception)
		{
			openTabButton = false;
			return __exception;
		}

		public static bool TipRegionPrefix() => !openTabButton;

		public static void TipRegionPostfix(Rect rect, TipSignal tip)
		{
			if (!Theme.On || Event.current.type != EventType.Repaint || !Mouse.IsOver(rect))
				return;
			// The rect is in the current GUI group's coordinates; the mouse's position in both
			// gives the offset to the screen's.
			Vector2 offset = UI.MousePositionOnUIInverted - Event.current.mousePosition;
			Regions[tip.uniqueId] = new Rect(rect.position + offset, rect.size);
		}

		public static bool InitialPositionPrefix(List<ActiveTip> drawingTips, ref Vector2 __result)
		{
			if (!Theme.On)
				return true;
			Rect? around = null;
			float width = 0f, height = 0f;
			for (int i = 0; i < drawingTips.Count; i++)
			{
				Rect tip = drawingTips[i].TipRect;
				height += tip.height + (i > 0 ? Gap : 0f);
				width = Mathf.Max(width, tip.width);
				int id = drawingTips[i].signal.uniqueId;
				if (!Regions.TryGetValue(id, out Rect r) && !lastFrame.TryGetValue(id, out r))
					return true;
				around = around.HasValue ? Union(around.Value, r) : r;
			}
			if (!around.HasValue || around.Value.height > PinnedRows * UiGlyphs.CellSize)
				return true;
			Rect a = around.Value;
			float y = a.center.y > UI.screenHeight / 2f ? a.y - Gap - height : a.yMax + Gap;
			y = Mathf.Clamp(y, 0f, Mathf.Max(0f, UI.screenHeight - height));
			float x = Mathf.Clamp(a.x, 0f, Mathf.Max(0f, UI.screenWidth - width));
			__result = new Vector2(x, y);
			LastPinned = new Rect(x, y, width, height);
			LastRegion = a;
			return false;
		}

		private static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
	}
}
