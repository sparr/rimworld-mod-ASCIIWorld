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
		private static readonly FieldInfo searchFilter = AccessTools.Field(typeof(ArchitectCategoryTab), "quickSearchFilter");
		private static readonly MethodInfo doInfoBox = AccessTools.Method(typeof(ArchitectCategoryTab), "DoInfoBox");

		public static bool On => Theme.On && ASCIIWorldMod.Settings.architectList;

		// The rows drawn in the last repaint, for the in-game tests to click.
		public static readonly List<(Designator designator, Rect rect)> Rows = new List<(Designator, Rect)>();

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(ArchitectCategoryTab), nameof(ArchitectCategoryTab.DesignationTabOnGUI)),
				prefix: new HarmonyMethod(typeof(ArchitectList), nameof(DesignationTabPrefix)));
			harmony.Patch(AccessTools.PropertyGetter(typeof(ArchitectCategoryTab), nameof(ArchitectCategoryTab.InfoRect)),
				postfix: new HarmonyMethod(typeof(ArchitectList), nameof(InfoRectPostfix)));
		}

		private static MainTabWindow_Architect Window => (MainTabWindow_Architect)MainButtonDefOf.Architect.TabWindow;

		// The architect window's top as the window snapping places it (Theme.WindowOnGUIPrefix).
		private static float ArchitectTop()
		{
			float h = UiGlyphs.CellSize;
			float height = Mathf.Max(h, Mathf.Round(Window.WinHeight / h) * h);
			return UiGlyphs.SnapY(UI.screenHeight - 35f) - height;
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
			var filter = (QuickSearchFilter)searchFilter.GetValue(__instance);
			List<Designator> items = __instance.def.ResolvedAllowedDesignators.Where(d => d.Visible).ToList();
			Designator mouseover = Draw(items, filter, forceActivatedCommand);
			// Vanilla draws the box empty when there is nothing to describe; here it is left out.
			if ((mouseover ?? selected) != null)
				doInfoBox.Invoke(__instance, new object[] { ArchitectCategoryTab.InfoRect, mouseover ?? selected });
			return false;
		}

		// The designators that own their hotkey: as in vanilla's GizmoGridDrawer, only the first
		// designator with a key shows it and responds to it.
		private static readonly HashSet<Designator> keyOwners = new HashSet<Designator>();

		private static void FindKeyOwners(List<Designator> items)
		{
			keyOwners.Clear();
			var seen = new HashSet<KeyCode>();
			foreach (Designator d in items)
			{
				KeyCode k = d.hotKey?.MainKey ?? KeyCode.None;
				if (k != KeyCode.None && seen.Add(k))
					keyOwners.Add(d);
			}
		}

		private static string KeyLabel(Designator d) =>
			keyOwners.Contains(d) ? d.hotKey.MainKey.ToStringReadable() : "";

		private static Designator Draw(List<Designator> items, QuickSearchFilter filter, Designator forced)
		{
			if (items.Count == 0)
				return null;
			FindKeyOwners(items);
			float cell = UiGlyphs.CellSize, w = cell / 2f;
			float bottom = UiGlyphs.SnapY(UI.screenHeight - 35f);
			int maxRows = Mathf.Max(4, Mathf.FloorToInt((bottom - ArchitectCategoryTab.InfoRect.y) / cell) - 2);
			int rows = Mathf.Min(items.Count, maxRows), cols = Mathf.CeilToInt(items.Count / (float)rows);
			int keyWidth = Mathf.Max(1, items.Max(d => KeyLabel(d).Length));
			int labelWidth = items.Max(d => d.LabelCap.Length);
			float colWidth = (keyWidth + 1 + 2 + labelWidth + 2) * w;
			// To the right of the architect window, which ends at 200 (a whole number of text cells).
			var panel = new Rect(Mathf.Ceil(Window.windowRect.xMax / w) * w, bottom - (rows + 2) * cell, cols * colWidth + 2f * w, (rows + 2) * cell);
			UiGlyphs.Fill(panel, Theme.WindowBg);
			UiGlyphs.Frame(panel, UiGlyphs.Lines.Single, Theme.WindowFrame);

			Designator mouseover = null;
			Designator selected = Find.DesignatorManager.SelectedDesignator;
			if (Event.current.type == EventType.Repaint)
				Rows.Clear();
			for (int i = 0; i < items.Count; i++)
			{
				Designator d = items[i];
				int col = i / rows, row = i % rows;
				var r = new Rect(panel.x + w + col * colWidth, panel.y + cell + row * cell, colWidth, cell);
				if (Event.current.type == EventType.Repaint)
					Rows.Add((d, r));
				bool over = Mouse.IsOver(r);
				if (over)
					mouseover = d;
				bool disabled = d.Disabled;
				bool searching = filter != null && filter.Active;
				bool match = !searching || filter.Matches(d.Label);
				if (d == selected)
					UiGlyphs.Fill(r, Theme.ButtonDown);
				else if (over && !disabled)
					UiGlyphs.Fill(r, Theme.ButtonOver);
				else if (searching && match)
					UiGlyphs.Fill(r, Glyphs.Literal("Blue", "283C78"));
				string key = KeyLabel(d);
				Color keyColor = disabled || !match ? Glyphs.Literal("DarkGray", "6E6E6E") : Glyphs.Literal("Yellow", "F0DC50");
				Color labelColor = disabled || !match ? Glyphs.Literal("DarkGray", "6E6E6E") : Glyphs.Literal("White", "FFFFFF");
				UiGlyphs.Text(r.x + (keyWidth - key.Length) * w, r.y, key, keyColor);
				// The thing a build designator places, in its map glyph and colors.
				if (d is Designator_Build b && b.PlacingDef != null)
				{
					Look look = b.PlacingDef is ThingDef td ? Glyphs.ForDef(td, b.StuffDef ?? (td.MadeFromStuff ? GenStuff.DefaultStuffFor(td) : null))
						: b.PlacingDef is TerrainDef ter ? Glyphs.ForTerrain(ter) : default;
					if (!look.Hidden && look.Code != 0)
					{
						var g = new Rect(r.x + (keyWidth + 1) * w, r.y, w, cell);
						UiGlyphs.Fill(g, look.Bg);
						UiGlyphs.TextGlyph(g, Core.Cp437.Char(look.Code), disabled || !match ? (Color)Glyphs.Literal("DarkGray", "6E6E6E") : (Color)look.Fg);
					}
				}
				UiGlyphs.Text(r.x + (keyWidth + 3) * w, r.y, d.LabelCap, labelColor);
				if (!d.tutorTag.NullOrEmpty())
					UIHighlighter.HighlightOpportunity(r, d.tutorTag);
				if (over)
				{
					string tip = disabled && !d.disabledReason.NullOrEmpty() ? d.disabledReason : null;
					if (tip != null)
						TooltipHandler.TipRegion(r, tip);
					MouseoverSounds.DoRegion(r, SoundDefOf.Mouseover_Command);
				}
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
				if (keyOwners.Contains(d) && d.hotKey.KeyDownEvent)
				{
					Activate(d);
					Event.current.Use();
				}
				if (d == forced)
					Activate(d);
			}
			GenUI.AbsorbClicksInRect(panel);
			return mouseover;
		}

		private static void Activate(Designator d)
		{
			if (d.Disabled)
			{
				if (!d.disabledReason.NullOrEmpty())
					Messages.Message(d.disabledReason, MessageTypeDefOf.RejectInput, historical: false);
				return;
			}
			d.ProcessInput(Event.current);
		}
	}
}
