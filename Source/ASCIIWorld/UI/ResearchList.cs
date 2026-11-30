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
		private static readonly AccessTools.FieldRef<MainTabWindow_Research, IEnumerable<TabRecord>> tabsField = AccessTools.FieldRefAccess<MainTabWindow_Research, IEnumerable<TabRecord>>("tabs");
		private static readonly AccessTools.FieldRef<MainTabWindow_Research, ResearchProjectDef> selectedField = AccessTools.FieldRefAccess<MainTabWindow_Research, ResearchProjectDef>("selectedProject");
		private static readonly AccessTools.FieldRef<MainTabWindow_Research, QuickSearchWidget> searchField = AccessTools.FieldRefAccess<MainTabWindow_Research, QuickSearchWidget>("quickSearchWidget");

		public static bool On => Theme.On && ASCIIWorldMod.Settings.researchList;

		// The rows drawn in the last repaint, in screen coordinates (the list is drawn inside the
		// research window), for the in-game tests to click.
		public static readonly List<(ResearchProjectDef project, Rect rect)> Rows = new List<(ResearchProjectDef, Rect)>();

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(ResearchList));
			p.Patch(typeof(MainTabWindow_Research), "DrawRightRect", prefix: nameof(DrawRightRectPrefix));
		}

		public static bool DrawRightRectPrefix(MainTabWindow_Research __instance, Rect rightOutRect, float maxTabX)
		{
			if (!On)
				return true;
			// Vanilla's tabs and section, as DrawRightRect draws them.
			List<TabRecord> tabs = tabsField(__instance).ToList();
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
			float cell = UiGlyphs.CellSize, w = UiGlyphs.TextWidth;
			ResearchTabDef tab = window.CurTab;
			ResearchProjectDef selected = selectedField(window);
			QuickSearchWidget search = searchField(window);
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
			Color dim = Ink.DarkGray;
			for (int i = 0; i < lines.Count; i++)
			{
				int col = i / rowsPerColumn, row = i % rowsPerColumn;
				var r = new Rect(UiGlyphs.Pixel(area.x + col * colWidth), UiGlyphs.Pixel(area.y + row * cell), chars * w, cell);
				if (r.xMax > area.xMax)
					break;
				(ResearchProjectDef p, string header) = lines[i];
				if (p == null)
				{
					UiGlyphs.Text(r.x, r.y, UiGlyphs.Fit(header, chars), Ink.Yellow);
					continue;
				}
				if (Event.current.type == EventType.Repaint)
					Rows.Add((p, new Rect(GUIUtility.GUIToScreenPoint(r.position) / Prefs.UIScale, r.size)));
				bool over = Mouse.IsOver(r);
				bool current = Find.ResearchManager.IsCurrentProject(p);
				bool match = !searching || search.filter.Matches(p.LabelCap);
				TextList.Background(r, p == selected, over || searching && match);
				bool line = UiGlyphs.LineDrawing;
				(char mark, Color markColor) = p.IsFinished ? (line ? '√' : 'v', (Color)Ink.LightGreen)
					: current ? (line ? '►' : '>', (Color)Ink.LightCyan)
					: p.CanStartNow ? (line ? '·' : '.', (Color)Ink.White)
					: ('x', dim);
				string amount = p.IsFinished ? "" : current || p.ProgressPercent > 0f ? $"{p.ProgressPercent * 100f:0}%" : $"{p.CostApparent:0}";
				string name = UiGlyphs.Ellipsis(p.LabelCap.RawText ?? p.defName, Mathf.Max(2, chars - 2 - amount.Length - 1));
				Color text = !match || !p.IsFinished && !p.CanStartNow && !current ? dim : Ink.White;
				UiGlyphs.TextGlyph(new Rect(r.x, r.y, w, cell), mark, markColor);
				UiGlyphs.Text(r.x + 2f * w, r.y, name, text);
				UiGlyphs.Text(r.x + (chars - amount.Length) * w, r.y, amount, current ? (Color)Ink.LightCyan : dim);
				if (over)
				{
					string needs = p.prerequisites != null && p.prerequisites.Count > 0 ? string.Join(", ", p.prerequisites.Select(q => q.LabelCap.RawText)) : "-";
					TooltipHandler.TipRegion(r, $"{p.LabelCap}\n{"ResearchPrerequisites".Translate()}: {needs}");
					if (Widgets.ButtonInvisible(r))
					{
						SoundDefOf.Click.PlayOneShotOnCamera();
						selectedField(window) = p;
					}
				}
			}
		}
	}
}
