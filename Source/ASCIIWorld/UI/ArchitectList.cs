using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ASCIIWorld.Interface
{
	// The open architect category's designators as a text list to the right of the architect
	// window, in place of vanilla's grid of gizmo buttons: one row per designator, its hotkey and
	// then its label. Clicks, right-click menus, hotkeys, the quick search, and the info box
	// above the architect window work as they do for the buttons.
	public static class ArchitectList
	{
		private static readonly AccessTools.FieldRef<ArchitectCategoryTab, QuickSearchFilter> searchFilter = AccessTools.FieldRefAccess<ArchitectCategoryTab, QuickSearchFilter>("quickSearchFilter");
		private static readonly Action<ArchitectCategoryTab, Rect, Designator> doInfoBox =
			AccessTools.MethodDelegate<Action<ArchitectCategoryTab, Rect, Designator>>(AccessTools.Method(typeof(ArchitectCategoryTab), "DoInfoBox"));

		public static bool On => Theme.On && ASCIIWorldMod.Settings.architectList;

		// The rows drawn in the last repaint, for the in-game tests to click.
		public static readonly List<(Designator designator, Rect rect)> Rows = new List<(Designator, Rect)>();

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(ArchitectList));
			p.Patch(typeof(ArchitectCategoryTab), nameof(ArchitectCategoryTab.DesignationTabOnGUI), prefix: nameof(DesignationTabPrefix));
			p.Getter(typeof(ArchitectCategoryTab), nameof(ArchitectCategoryTab.InfoRect), postfix: nameof(InfoRectPostfix));
		}

		private static MainTabWindow_Architect Window => (MainTabWindow_Architect)MainButtonDefOf.Architect.TabWindow;

		// The architect window's top as the window snapping places it (Theme.WindowOnGUIPrefix).
		private static float ArchitectTop()
		{
			float h = UiGlyphs.CellSize;
			float height = Mathf.Max(h, Mathf.Round(Window.WinHeight / h) * h);
			return UiGlyphs.SnapY(UiGlyphs.BarTop) - height;
		}

		// The info box above the architect window, on the grid, so it does not move when window
		// snapping catches up with it.
		public static void InfoRectPostfix(ref Rect __result)
		{
			if (!Theme.On || !ASCIIWorldMod.Settings.snapWindows)
				return;
			float h = UiGlyphs.CellSize;
			float height = Mathf.Round(__result.height / h) * h;
			__result = new Rect(__result.x, ArchitectTop() - height, __result.width, height);
		}

		public static bool DesignationTabPrefix(ArchitectCategoryTab __instance, Designator forceActivatedCommand)
		{
			if (!On)
				return true;
			Designator selected = Find.DesignatorManager.SelectedDesignator;
			selected?.DoExtraGuiControls(0f, ArchitectCategoryTab.InfoRect.y);
			QuickSearchFilter filter = searchFilter(__instance);
			List<Designator> items = __instance.def.ResolvedAllowedDesignators.Where(d => d.Visible).ToList();
			Designator mouseover = Draw(items, filter, forceActivatedCommand);
			// Vanilla draws the box empty when there is nothing to describe; here it is left out.
			if ((mouseover ?? selected) != null)
				doInfoBox(__instance, ArchitectCategoryTab.InfoRect, mouseover ?? selected);
			return false;
		}

		private static int KeyLength(Designator d) =>
			d.hotKey != null && d.hotKey.MainKey != KeyCode.None ? d.hotKey.MainKey.ToStringReadable().Length : 0;

		private static Designator Draw(List<Designator> items, QuickSearchFilter filter, Designator forced)
		{
			if (items.Count == 0)
				return null;
			float cell = UiGlyphs.CellSize, w = UiGlyphs.TextWidth;
			float bottom = UiGlyphs.SnapY(UiGlyphs.BarTop);
			int maxRows = Mathf.Max(4, Mathf.FloorToInt((bottom - ArchitectCategoryTab.InfoRect.y) / cell) - 2);
			int rows = Mathf.Min(items.Count, maxRows), cols = Mathf.CeilToInt(items.Count / (float)rows);
			int keyWidth = Mathf.Max(1, items.Max(KeyLength));
			int labelWidth = items.Max(d => d.LabelCap.Length);
			float colWidth = (keyWidth + 1 + 2 + labelWidth + 2) * w;
			// To the right of the architect window, which ends at 200 (a whole number of text cells).
			var panel = new Rect(Mathf.Ceil(Window.windowRect.xMax / w) * w, bottom - (rows + 2) * cell, cols * colWidth + 2f * w, (rows + 2) * cell);
			TextList.Panel(panel);

			Designator mouseover = null;
			Designator selected = Find.DesignatorManager.SelectedDesignator;
			bool searching = filter != null && filter.Active;
			if (Event.current.type == EventType.Repaint)
				Rows.Clear();
			// Each key shows on the first designator that has it, as vanilla's gizmo grid does.
			GizmoGridDrawer.drawnHotKeys.Clear();
			for (int i = 0; i < items.Count; i++)
			{
				Designator d = items[i];
				Rect r = TextList.RowRect(panel.x + w, panel.y + cell, i, rows, colWidth);
				if (Event.current.type == EventType.Repaint)
					Rows.Add((d, UiGlyphs.OnScreen(r)));
				bool over = Mouse.IsOver(r);
				if (over)
					mouseover = d;
				bool disabled = d.Disabled;
				bool match = !searching || filter.Matches(d.Label);
				TextList.Background(r, d == selected, over && !disabled || searching && match);
				bool dim = disabled || !match;
				TextList.Key(r, keyWidth, TextList.HotKey(d, keyWidth, out bool keyPressed), dim);
				// The thing a build designator places, in its map glyph and colors.
				if (d is Designator_Build b && b.PlacingDef != null)
				{
					Look look = b.PlacingDef is ThingDef td ? Glyphs.ForDef(td, b.StuffDef ?? (td.MadeFromStuff ? GenStuff.DefaultStuffFor(td) : null))
						: b.PlacingDef is TerrainDef ter ? Glyphs.ForTerrain(ter) : default;
					if (!look.Hidden && look.Code != 0)
					{
						var g = new Rect(r.x + (keyWidth + 1) * w, r.y, w, cell);
						UiGlyphs.Fill(g, look.Bg);
						UiGlyphs.TextGlyph(g, Core.Cp437.Char(look.Code), dim ? (Color)Ink.DarkGray : (Color)look.Fg);
					}
				}
				UiGlyphs.Text(r.x + (keyWidth + 3) * w, r.y, d.LabelCap, TextList.LabelColor(dim));
				TextList.CommandRow(r, d, over);
				if (over && Event.current.type == EventType.MouseDown)
				{
					if (Event.current.button == 0)
						Activate(d);
					else if (Event.current.button == 1)
					{
						List<FloatMenuOption> options = d.RightClickFloatMenuOptions.ToList();
						if (options.Count > 0)
							Find.WindowStack.Add(new FloatMenu(options));
					}
					Event.current.Use();
				}
				if (keyPressed || d == forced)
					Activate(d);
			}
			GenUI.AbsorbClicksInRect(panel);
			return mouseover;
		}

		private static void Activate(Designator d)
		{
			if (d.Disabled)
			{
				TextList.Refuse(d);
				return;
			}
			d.ProcessInput(Event.current);
		}
	}
}
