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
	// The colonist list: the colonist bar as lines of text at the
	// top of the screen, "@ Name  [####----]  job", in columns of up to RowsPerColumn, with a
	// header line per map or caravan when there is more than one. Vanilla keeps the bar's
	// entries, clicks, double clicks, box selection, and drag reordering: they all hit-test
	// against the bar's draw locations and entry size, which are set to the lines here.
	public static class ColonistList
	{
		private const int RowsPerColumn = 8;
		private const int RowChars = 46;

		private static readonly FieldInfo cachedEntries = AccessTools.Field(typeof(ColonistBar), "cachedEntries");
		private static readonly MethodInfo thingIcon = AccessTools.Method(typeof(Widgets), nameof(Widgets.ThingIcon), new[] { typeof(Rect), typeof(Thing), typeof(float), typeof(Rot4?), typeof(bool), typeof(float), typeof(bool) });
		private static readonly MethodInfo newGroup = AccessTools.Method(typeof(ReorderableWidget), nameof(ReorderableWidget.NewGroup));

		private static readonly Dictionary<int, Rect> headers = new Dictionary<int, Rect>();
		private static readonly Dictionary<Pawn, (int frame, string text)> jobs = new Dictionary<Pawn, (int, string)>();
		private static bool laidOutOn;

		public static bool On => Theme.On && ASCIIWorldMod.Settings.colonistList;

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(ColonistBarDrawLocsFinder), nameof(ColonistBarDrawLocsFinder.CalculateDrawLocs), new[] { typeof(List<Vector2>), typeof(float).MakeByRefType(), typeof(int) }),
				postfix: new HarmonyMethod(typeof(ColonistList), nameof(CalculateDrawLocsPostfix)));
			harmony.Patch(AccessTools.PropertyGetter(typeof(ColonistBar), nameof(ColonistBar.Size)),
				postfix: new HarmonyMethod(typeof(ColonistList), nameof(SizePostfix)));
			harmony.Patch(AccessTools.Method(typeof(ColonistBarColonistDrawer), nameof(ColonistBarColonistDrawer.DrawColonist)),
				prefix: new HarmonyMethod(typeof(ColonistList), nameof(DrawColonistPrefix)));
			harmony.Patch(AccessTools.Method(typeof(ColonistBarColonistDrawer), nameof(ColonistBarColonistDrawer.DrawGroupFrame)),
				prefix: new HarmonyMethod(typeof(ColonistList), nameof(DrawGroupFramePrefix)));
			harmony.Patch(AccessTools.Method(typeof(ColonistBar), nameof(ColonistBar.ColonistBarOnGUI)),
				prefix: new HarmonyMethod(typeof(ColonistList), nameof(ColonistBarOnGUIPrefix)),
				transpiler: new HarmonyMethod(typeof(ColonistList), nameof(Transpiler)));
		}

		private static float Cell => UiGlyphs.CellSize;
		private static Vector2 RowSize => new Vector2(RowChars * Cell / 2f, Cell);

		// Re-lay the bar when the list is switched on or off.
		public static void ColonistBarOnGUIPrefix(ColonistBar __instance)
		{
			if (On != laidOutOn)
			{
				laidOutOn = On;
				__instance.MarkColonistsDirty();
			}
		}

		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			foreach (CodeInstruction i in instructions)
			{
				if (i.Calls(thingIcon))
					i.operand = AccessTools.Method(typeof(ColonistList), nameof(WeaponIcon));
				else if (i.Calls(newGroup))
					i.operand = AccessTools.Method(typeof(ColonistList), nameof(NewGroup));
				yield return i;
			}
		}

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
			if (!On)
				return;
			var entries = (List<ColonistBar.Entry>)cachedEntries.GetValue(Find.ColonistBar);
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
			Vector2 size = RowSize;
			float cell = Cell, w = cell / 2f;
			int columns = Mathf.Max(1, Mathf.CeilToInt(slots.Count / (float)RowsPerColumn));
			float width = columns * size.x + (columns - 1) * cell;
			float x0 = Mathf.Round((UI.screenWidth - width) / 2f / w) * w;
			float y0 = UiGlyphs.OriginY;
			for (int k = 0; k < slots.Count; k++)
			{
				var pos = new Vector2(x0 + k / RowsPerColumn * (size.x + cell), y0 + k % RowsPerColumn * cell);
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
			string text = label.Length > RowChars - 6 ? label.Substring(0, RowChars - 6) : label;
			string head = new string(line, 2) + " " + text + " ";
			head += new string(line, Mathf.Max(0, RowChars - head.Length));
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
			float cell = Cell, w = cell / 2f;
			EdgeDeadZones.Add(rect);
			bool selected = colonist.Dead ? Find.Selector.IsSelected(colonist.Corpse) : Find.Selector.IsSelected(colonist);
			Color bg = selected ? Theme.ButtonDown : Mouse.IsOver(rect) ? Theme.ButtonOver : highlight ? Glyphs.Literal("Blue", "283C78") : (Color)Glyphs.BackgroundColor;
			UiGlyphs.FillToEdges(rect, bg);
			float x = rect.x;
			// The pawn's glyph, as on the map.
			Look look = Glyphs.ForPawn(colonist);
			char glyph = colonist.Dead ? '%' : '@';
			Color glyphColor = colonist.Dead ? (Color)Glyphs.Literal("DarkGray", "6E6E6E") : (Color)look.Fg;
			UiGlyphs.TextGlyph(new Rect(x, rect.y, w, cell), glyph, glyphColor);
			x += 2f * w;
			string name = colonist.LabelShortCap ?? "";
			if (name.Length > 12)
				name = name.Substring(0, 12);
			UiGlyphs.Text(x, rect.y, name, Glyphs.Literal("White", "FFFFFF"));
			x += 13f * w;
			// Mood as a bar of eight, colored by how close the pawn is to a break.
			Need_Mood mood = colonist.needs?.mood;
			if (mood != null && !colonist.Dead && Prefs.VisibleMood)
			{
				float level = mood.CurLevelPercentage;
				var breaker = colonist.mindState?.mentalBreaker;
				Color c = breaker == null ? Glyphs.Literal("LightGray", "B4B4B4")
					: level < breaker.BreakThresholdExtreme ? Glyphs.Literal("LightRed", "FF4040")
					: level < breaker.BreakThresholdMajor ? Glyphs.Literal("Brown", "E08A30")
					: level < breaker.BreakThresholdMinor ? Glyphs.Literal("Yellow", "F0DC50")
					: Glyphs.Literal("LightGreen", "64DC64");
				int filled = Mathf.Clamp(Mathf.RoundToInt(level * 8f), 0, 8);
				Color bracket = Theme.ButtonBracket;
				UiGlyphs.Text(x, rect.y, "[", bracket);
				UiGlyphs.Text(x + w, rect.y, new string('#', filled), c);
				UiGlyphs.Text(x + (1 + filled) * w, rect.y, new string('-', 8 - filled), Glyphs.Literal("DarkGray", "6E6E6E"));
				UiGlyphs.Text(x + 9f * w, rect.y, "]", bracket);
			}
			x += 11f * w;
			string job = JobText(colonist);
			int room = (int)((rect.xMax - x) / w);
			if (job.Length > room)
				job = job.Substring(0, Mathf.Max(0, room - 2)) + "..";
			Color jobColor = colonist.InMentalState ? Glyphs.Literal("LightRed", "FF5050") : colonist.Downed || colonist.Dead ? Glyphs.Literal("Yellow", "F0DC50") : Glyphs.Literal("LightGray", "B4B4B4");
			UiGlyphs.Text(x, rect.y, job, jobColor);
			return false;
		}
	}
}
