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
	// The research tab as a text list, in place of the tree: the
	// current tab's projects in columns, grouped by tech level and ordered as the tree reads from
	// left to right, so prerequisites come before what needs them. Each row is a status glyph
	// (finished, current, available, locked), the name, and the progress or cost. Clicking a row
	// selects the project for vanilla's info panel, which starts it. The tree stays a setting.
	public static class ResearchList
	{
		private static readonly FieldInfo tabsField = AccessTools.Field(typeof(MainTabWindow_Research), "tabs");
		private static readonly FieldInfo selectedField = AccessTools.Field(typeof(MainTabWindow_Research), "selectedProject");
		private static readonly FieldInfo searchField = AccessTools.Field(typeof(MainTabWindow_Research), "quickSearchWidget");

		public static bool On => Theme.On && ASCIIWorldMod.Settings.researchList;

		// The rows drawn in the last repaint, in screen coordinates (the list is drawn inside the
		// research window), for the in-game tests to click.
		public static readonly List<(ResearchProjectDef project, Rect rect)> Rows = new List<(ResearchProjectDef, Rect)>();

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(MainTabWindow_Research), "DrawRightRect"),
				prefix: new HarmonyMethod(typeof(ResearchList), nameof(DrawRightRectPrefix)));
		}

		public static bool DrawRightRectPrefix(MainTabWindow_Research __instance, Rect rightOutRect, float maxTabX)
		{
			if (!On)
				return true;
			// Vanilla's tabs and section, as DrawRightRect draws them.
			var tabs = ((System.Collections.IEnumerable)tabsField.GetValue(__instance)).Cast<TabRecord>().ToList();
			Rect baseRect = rightOutRect;
			baseRect.xMax = maxTabX;
			rightOutRect.yMin += TabDrawer.GetOverflowTabHeight(baseRect, tabs, 100f, 200f);
			Widgets.DrawMenuSection(rightOutRect);
			TabDrawer.DrawTabsOverflow(baseRect, tabs, 100f, 200f);
			Draw(__instance, rightOutRect.ContractedBy(UiGlyphs.CellSize));
			return false;
		}

		private static void Draw(MainTabWindow_Research window, Rect area)
		{
			float cell = UiGlyphs.CellSize, w = cell / 2f;
			ResearchTabDef tab = window.CurTab;
			var selected = (ResearchProjectDef)selectedField.GetValue(window);
			var search = searchField.GetValue(window) as QuickSearchWidget;
			bool searching = search != null && search.filter.Active;
			List<ResearchProjectDef> projects = window.VisibleResearchProjects.Where(p => p.tab == tab)
				.OrderBy(p => p.techLevel).ThenBy(p => p.ResearchViewX).ThenBy(p => p.ResearchViewY).ToList();
			// Lines: a header per tech level, then its projects.
			var lines = new List<(ResearchProjectDef project, string header)>();
			TechLevel? level = null;
			foreach (ResearchProjectDef p in projects)
			{
				if (level != p.techLevel)
				{
					level = p.techLevel;
					lines.Add((null, p.techLevel.ToStringHuman().CapitalizeFirst()));
				}
				lines.Add((p, null));
			}
			int rowsPerColumn = Mathf.Max(4, Mathf.FloorToInt(area.height / cell));
			const int chars = 34;
			float colWidth = (chars + 2) * w;
			if (Event.current.type == EventType.Repaint)
				Rows.Clear();
			Color dim = Glyphs.Literal("DarkGray", "6E6E6E");
			for (int i = 0; i < lines.Count; i++)
			{
				int col = i / rowsPerColumn, row = i % rowsPerColumn;
				var r = new Rect(UiGlyphs.Pixel(area.x + col * colWidth), UiGlyphs.Pixel(area.y + row * cell), chars * w, cell);
				if (r.xMax > area.xMax)
					break;
				(ResearchProjectDef p, string header) = lines[i];
				if (p == null)
				{
					UiGlyphs.Text(r.x, r.y, header.Length > chars ? header.Substring(0, chars) : header, Glyphs.Literal("Yellow", "F0DC50"));
					continue;
				}
				if (Event.current.type == EventType.Repaint)
					Rows.Add((p, new Rect(GUIUtility.GUIToScreenPoint(r.position) / Prefs.UIScale, r.size)));
				bool over = Mouse.IsOver(r);
				bool current = Find.ResearchManager.IsCurrentProject(p);
				bool match = !searching || search.filter.Matches(p.LabelCap);
				if (p == selected)
					UiGlyphs.Fill(r, Theme.ButtonDown);
				else if (over)
					UiGlyphs.Fill(r, Theme.ButtonOver);
				else if (searching && match)
					UiGlyphs.Fill(r, Glyphs.Literal("Blue", "283C78"));
				bool line = UiGlyphs.LineDrawing;
				(char mark, Color markColor) = p.IsFinished ? (line ? '√' : 'v', (Color)Glyphs.Literal("LightGreen", "64DC64"))
					: current ? (line ? '►' : '>', (Color)Glyphs.Literal("LightCyan", "64DCDC"))
					: p.CanStartNow ? (line ? '·' : '.', (Color)Glyphs.Literal("White", "FFFFFF"))
					: ('x', dim);
				string amount = p.IsFinished ? "" : current || p.ProgressPercent > 0f ? $"{p.ProgressPercent * 100f:0}%" : $"{p.CostApparent:0}";
				string name = p.LabelCap.RawText ?? p.defName;
				int room = chars - 2 - amount.Length - 1;
				if (name.Length > room)
					name = name.Substring(0, Mathf.Max(0, room - 2)) + "..";
				Color text = !match || !p.IsFinished && !p.CanStartNow && !current ? dim : Glyphs.Literal("White", "FFFFFF");
				UiGlyphs.TextGlyph(new Rect(r.x, r.y, w, cell), mark, markColor);
				UiGlyphs.Text(r.x + 2f * w, r.y, name, text);
				UiGlyphs.Text(r.x + (chars - amount.Length) * w, r.y, amount, current ? (Color)Glyphs.Literal("LightCyan", "64DCDC") : dim);
				if (over)
				{
					string needs = p.prerequisites != null && p.prerequisites.Count > 0 ? string.Join(", ", p.prerequisites.Select(q => q.LabelCap.RawText)) : "-";
					TooltipHandler.TipRegion(r, $"{p.LabelCap}\n{"ResearchPrerequisites".Translate()}: {needs}");
					if (Widgets.ButtonInvisible(r))
					{
						SoundDefOf.Click.PlayOneShotOnCamera();
						selectedField.SetValue(window, p);
					}
				}
			}
		}
	}
}
