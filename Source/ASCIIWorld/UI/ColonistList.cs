using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// The colonist list: the colonist bar as lines of text at the top of the screen,
	// "@ Name  [####----]  job", in columns of up to RowsPerColumn (more when the columns would
	// not fit in vanilla's widest bar), with a header line per map or caravan when there is
	// more than one. Vanilla keeps the bar's
	// entries, clicks, double clicks, box selection, and drag reordering: they all hit-test
	// against the bar's draw locations and entry size, which are set to the lines here.
	public static class ColonistList
	{
		private const int RowsPerColumn = 8;
		private const int RowChars = 46;
		// The glyph, name, and mood bar take 26 characters; the job text gets the rest.
		private const int MinRowChars = 34;

		// The layout's row length and column height: shorter rows, then taller columns, when
		// RowsPerColumn rows of RowChars do not fit in vanilla's widest bar.
		private static int rowChars = RowChars, rowsPerColumn = RowsPerColumn;

		private static readonly AccessTools.FieldRef<ColonistBar, List<ColonistBar.Entry>> cachedEntries = AccessTools.FieldRefAccess<ColonistBar, List<ColonistBar.Entry>>("cachedEntries");
		private static readonly MethodInfo thingIcon = AccessTools.Method(typeof(Widgets), nameof(Widgets.ThingIcon), new[] { typeof(Rect), typeof(Thing), typeof(float), typeof(Rot4?), typeof(bool), typeof(float), typeof(bool) });
		private static readonly MethodInfo newGroup = AccessTools.Method(typeof(ReorderableWidget), nameof(ReorderableWidget.NewGroup));

		private static readonly Dictionary<int, Rect> headers = new Dictionary<int, Rect>();
		private static readonly Dictionary<Pawn, (int frame, string text)> jobs = Caches.Track(new Dictionary<Pawn, (int, string)>());
		private static bool laidOutOn, laidOutDev;

		// The bottom of dev mode's toolbar (Verse.DebugWindowsOpener), centered at the top of the
		// screen from y 3, 25 tall; the list starts below it while dev mode is on.
		private const float DevToolbarBottom = 28f;

		public static bool On => Theme.On && ASCIIWorldMod.Settings.colonistList;

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(ColonistList));
			p.Patch(typeof(ColonistBarDrawLocsFinder), nameof(ColonistBarDrawLocsFinder.CalculateDrawLocs), new[] { typeof(List<Vector2>), typeof(float).MakeByRefType(), typeof(int) }, postfix: nameof(CalculateDrawLocsPostfix));
			p.Getter(typeof(ColonistBar), nameof(ColonistBar.Size), postfix: nameof(SizePostfix));
			p.Patch(typeof(ColonistBarColonistDrawer), nameof(ColonistBarColonistDrawer.DrawColonist), prefix: nameof(DrawColonistPrefix));
			p.Patch(typeof(ColonistBarColonistDrawer), nameof(ColonistBarColonistDrawer.DrawGroupFrame), prefix: nameof(DrawGroupFramePrefix));
			p.Patch(typeof(ColonistBar), nameof(ColonistBar.ColonistBarOnGUI), prefix: nameof(ColonistBarOnGUIPrefix), transpiler: nameof(Transpiler));
		}

		private static Vector2 RowSize => new Vector2(rowChars * UiGlyphs.TextWidth, UiGlyphs.CellSize);

		// Re-lay the bar when the list is switched on or off, or dev mode is.
		public static void ColonistBarOnGUIPrefix(ColonistBar __instance)
		{
			if (On != laidOutOn || On && Prefs.DevMode != laidOutDev)
			{
				laidOutOn = On;
				laidOutDev = Prefs.DevMode;
				__instance.MarkColonistsDirty();
			}
		}

		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
			Patcher.Reroute(instructions, (thingIcon, AccessTools.Method(typeof(ColonistList), nameof(WeaponIcon))),
				(newGroup, AccessTools.Method(typeof(ColonistList), nameof(NewGroup))));

		// The weapon vanilla can draw under each portrait: shown in the line instead.
		public static void WeaponIcon(Rect rect, Thing thing, float alpha, Rot4? rot, bool stackOfOne, float scale, bool grayscale)
		{
			if (!On)
				Widgets.ThingIcon(rect, thing, alpha, rot, stackOfOne, scale, grayscale);
		}

		// Lines reorder up and down, not across.
		public static int NewGroup(Action<int, int> reorderedAction, ReorderableDirection direction, Rect rect, float space, Action<int, Vector2> extra, bool sound)
		{
			return ReorderableWidget.NewGroup(reorderedAction, On ? ReorderableDirection.Vertical : direction, rect, On ? 0f : space, extra, sound);
		}

		public static void SizePostfix(ref Vector2 __result)
		{
			if (laidOutOn && On)
				__result = RowSize;
		}

		public static void CalculateDrawLocsPostfix(List<Vector2> outDrawLocs, ref float scale)
		{
			laidOutOn = On;
			laidOutDev = Prefs.DevMode;
			if (!On)
				return;
			var entries = cachedEntries(Find.ColonistBar);
			outDrawLocs.Clear();
			headers.Clear();
			scale = 1f;
			bool showGroups = false;
			for (int i = 1; i < entries.Count; i++)
				if (entries[i].group != entries[0].group)
					showGroups = true;
			// Lines in order, with a header before each group when there are several.
			var slots = new List<(int entry, int group)>();
			int lastGroup = int.MinValue;
			for (int i = 0; i < entries.Count; i++)
			{
				if (showGroups && entries[i].group != lastGroup)
					slots.Add((-1, entries[i].group));
				lastGroup = entries[i].group;
				slots.Add((i, entries[i].group));
			}
			float cell = UiGlyphs.CellSize, w = UiGlyphs.TextWidth;
			float widest = UI.screenWidth - 520f; // vanilla's MaxColonistBarWidth
			float Width(int cols, int chars) => cols * chars * w + (cols - 1) * cell;
			int columns = Mathf.Max(1, Mathf.CeilToInt(slots.Count / (float)RowsPerColumn));
			rowsPerColumn = RowsPerColumn;
			rowChars = RowChars;
			while (rowChars > MinRowChars && Width(columns, rowChars) > widest)
				rowChars--;
			if (Width(columns, rowChars) > widest)
			{
				while (columns > 1 && Width(columns, rowChars) > widest)
					columns--;
				rowsPerColumn = Mathf.CeilToInt(slots.Count / (float)columns);
			}
			Vector2 size = RowSize;
			float width = Width(columns, rowChars);
			float x0 = Mathf.Max(0f, Mathf.Round((UI.screenWidth - width) / 2f / w) * w);
			float y0 = UiGlyphs.OriginY;
			if (Prefs.DevMode)
				y0 += Mathf.Ceil((DevToolbarBottom - y0) / cell) * cell;
			for (int k = 0; k < slots.Count; k++)
			{
				var pos = new Vector2(x0 + k / rowsPerColumn * (size.x + cell), y0 + k % rowsPerColumn * cell);
				if (slots[k].entry < 0)
					headers[slots[k].group] = new Rect(pos, size);
				else
					outDrawLocs.Add(pos);
			}
		}

		public static bool DrawGroupFramePrefix(int group)
		{
			if (!On)
				return true;
			if (!headers.TryGetValue(group, out Rect r))
				return false;
			var entries = Find.ColonistBar.Entries;
			string label = "";
			foreach (ColonistBar.Entry e in entries)
			{
				if (e.group != group)
					continue;
				if (e.map != null)
					label = e.map.Parent?.LabelCap ?? "";
				else if (e.pawn?.GetCaravan() is Caravan c)
					label = c.LabelCap;
				break;
			}
			UiGlyphs.FillToEdges(r, Glyphs.BackgroundColor);
			char line = UiGlyphs.LineDrawing ? '─' : '-';
			string text = UiGlyphs.Fit(label, rowChars - 6);
			string head = new string(line, 2) + " " + text + " ";
			head += new string(line, Mathf.Max(0, rowChars - head.Length));
			UiGlyphs.Text(r.x, r.y, head, Theme.SectionFrame);
			return false;
		}

		private static string JobText(Pawn p)
		{
			if (p.Dead)
				return "dead";
			if (p.Downed)
				return "downed";
			if (p.InMentalState)
				return p.MentalStateDef?.label ?? "";
			if (p.Drafted)
				return "drafted";
			int now = Time.frameCount;
			if (jobs.TryGetValue(p, out var cached) && now - cached.frame < 30)
				return cached.text;
			string text = "";
			try
			{
				text = p.jobs?.curDriver?.GetReport() ?? "";
			}
			catch
			{
				// A job report can fail mid-change; show nothing for now.
			}
			text = text.TrimEnd('.');
			jobs[p] = (now, text);
			return text;
		}

		public static bool DrawColonistPrefix(Rect rect, Pawn colonist, bool highlight)
		{
			if (!On)
				return true;
			float cell = UiGlyphs.CellSize, w = UiGlyphs.TextWidth;
			EdgeDeadZones.Add(rect);
			bool selected = colonist.Dead ? Find.Selector.IsSelected(colonist.Corpse) : Find.Selector.IsSelected(colonist);
			Color bg = selected ? Theme.ButtonDown : Mouse.IsOver(rect) ? Theme.ButtonOver : highlight ? Theme.ButtonOver : (Color)Glyphs.BackgroundColor;
			UiGlyphs.FillToEdges(rect, bg);
			float x = rect.x;
			// The pawn's glyph, as on the map.
			Look look = Glyphs.ForPawn(colonist);
			char glyph = colonist.Dead ? '%' : '@';
			Color glyphColor = colonist.Dead ? (Color)Ink.DarkGray : (Color)look.Fg;
			UiGlyphs.TextGlyph(new Rect(x, rect.y, w, cell), glyph, glyphColor);
			x += 2f * w;
			string name = UiGlyphs.Fit(colonist.LabelShortCap ?? "", 12);
			UiGlyphs.Text(x, rect.y, name, Ink.White);
			x += 13f * w;
			// Mood as a bar of eight, colored by how close the pawn is to a break.
			Need_Mood mood = colonist.needs?.mood;
			if (mood != null && !colonist.Dead && Prefs.VisibleMood)
			{
				float level = mood.CurLevelPercentage;
				var breaker = colonist.mindState?.mentalBreaker;
				Color c = breaker == null ? Ink.LightGray
					: level < breaker.BreakThresholdExtreme ? Glyphs.Literal("LightRed", "FF4040")
					: level < breaker.BreakThresholdMajor ? Glyphs.Literal("Brown", "E08A30")
					: level < breaker.BreakThresholdMinor ? Ink.Yellow
					: Ink.LightGreen;
				int filled = Mathf.Clamp(Mathf.RoundToInt(level * 8f), 0, 8);
				Color bracket = Theme.ButtonBracket;
				UiGlyphs.Text(x, rect.y, "[", bracket);
				UiGlyphs.Text(x + w, rect.y, new string('#', filled), c);
				UiGlyphs.Text(x + (1 + filled) * w, rect.y, new string('-', 8 - filled), Ink.DarkGray);
				UiGlyphs.Text(x + 9f * w, rect.y, "]", bracket);
			}
			x += 11f * w;
			string job = UiGlyphs.Ellipsis(JobText(colonist), (int)((rect.xMax - x) / w));
			Color jobColor = colonist.InMentalState ? Ink.LightRed : colonist.Downed || colonist.Dead ? Ink.Yellow : Ink.LightGray;
			UiGlyphs.Text(x, rect.y, job, jobColor);
			return false;
		}
	}
}
