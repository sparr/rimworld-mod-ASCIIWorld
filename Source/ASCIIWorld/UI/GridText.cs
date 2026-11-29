using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Steam;

namespace ASCIIWorld.Interface
{
	// Labels drawn in text glyphs on the screen's cell grid instead of in the game's font, for
	// the parts of the interface reworked so far: the status column at the bottom right (date,
	// weather, temperature, and the readouts below them), the resource readout, alerts,
	// messages, and the learning helper. Vanilla keeps the layout, tooltips,
	// and clicks; only the text drawing changes. Labels that do not fit on one line, or are in a
	// font other than Small, keep vanilla's drawing.
	public static class GridText
	{
		private static readonly MethodInfo widgetsLabel = AccessTools.Method(typeof(Widgets), nameof(Widgets.Label), new[] { typeof(Rect), typeof(string) });
		private static readonly Regex tags = new Regex("<[^>]*>");

		// While set, labels are collected here instead of drawn, for callers that lay the text
		// out themselves (Corner).
		public static List<string> Capture;

		public static bool On => Theme.On && ASCIIWorldMod.Settings.statusLine;

		// Methods drawn over the map with nothing behind their text: their labels get a solid
		// backdrop of the palette's background, as a terminal's cells have.
		private static readonly HashSet<MethodBase> overMap = new HashSet<MethodBase>();

		public static IEnumerable<MethodBase> Targets()
		{
			yield return AccessTools.Method(typeof(GlobalControls), nameof(GlobalControls.GlobalControlsOnGUI));
			yield return AccessTools.Method(typeof(DateReadout), nameof(DateReadout.DateOnGUI));
			yield return AccessTools.Method(typeof(WeatherManager), nameof(WeatherManager.DoWeatherGUI));
			yield return AccessTools.Method(typeof(ResourceReadout), nameof(ResourceReadout.DrawResourceSimple));
			yield return AccessTools.Method(typeof(Alert), nameof(Alert.DrawAt));
			yield return AccessTools.Method(typeof(Message), nameof(Message.Draw));
			// The learning helper: every method of it that draws a label.
			foreach (MethodInfo m in typeof(LearningReadout).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				if (!m.IsGenericMethodDefinition && m.GetMethodBody() != null && PatchProcessor.GetCurrentInstructions(m).Any(i => i.Calls(widgetsLabel)))
					yield return m;
		}

		// The side panel: the inspect pane and the pawn tabs, whose
		// labels wrap over several lines.
		private static readonly System.Type[] panelTypes =
		{
			typeof(InspectPaneUtility), typeof(InspectPaneFiller), typeof(ITab_Pawn_Character), typeof(CharacterCardUtility),
			typeof(ITab_Pawn_Health), typeof(HealthCardUtility), typeof(ITab_Pawn_Gear), typeof(ITab_Pawn_Needs), typeof(NeedsCardUtility),
			typeof(Need), typeof(ITab_Pawn_Social), typeof(SocialCardUtility), typeof(ITab_Pawn_Log), typeof(ITab_Pawn_Log_Utility),
			typeof(ITab_Pawn_Training), typeof(ITab_Pawn_Guest), typeof(ITab_Pawn_Prisoner), typeof(ITab_Pawn_Visitor),
			// The start-of-game pages (step 11).
			typeof(Page), typeof(Page_SelectScenario), typeof(ScenarioUI), typeof(Page_SelectStoryteller), typeof(StorytellerUI),
			typeof(Page_CreateWorldParams), typeof(Page_SelectStartingSite), typeof(Page_ConfigureStartingPawns),
			// The other main tabs (step 9).
			typeof(MainTabWindow_Quests), typeof(MainTabWindow_Factions), typeof(FactionUIUtility), typeof(MainTabWindow_History),
			typeof(MainTabWindow_Menu),
			// Dialogs (step 10), and the widgets they share.
			typeof(Dialog_Trade), typeof(TradeUI), typeof(TransferableUIUtility), typeof(TransferableOneWayWidget),
			typeof(Dialog_FormCaravan), typeof(RimWorld.Planet.CaravanUIUtility), typeof(Dialog_LoadTransporters),
			typeof(Dialog_BillConfig), typeof(BillStack), typeof(Bill), typeof(ThingFilterUI), typeof(Listing_TreeThingFilter),
			typeof(ITab_Bills), typeof(ITab_Storage), typeof(Dialog_MessageBox), typeof(Dialog_NodeTree), typeof(Dialog_InfoCard),
			typeof(StatsReportUtility), typeof(Listing_Standard),
		};

		private static readonly MethodInfo widgetsLabelTagged = AccessTools.Method(typeof(Widgets), nameof(Widgets.Label), new[] { typeof(Rect), typeof(TaggedString) });

		public static IEnumerable<MethodBase> PanelTargets()
		{
			foreach (System.Type root in panelTypes)
			{
				var types = new List<System.Type> { root };
				types.AddRange(root.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic));
				foreach (System.Type t in types)
				{
					if (t.ContainsGenericParameters)
						continue;
					foreach (MethodInfo m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
					{
						if (m.IsGenericMethodDefinition || m.IsAbstract || m.GetMethodBody() == null)
							continue;
						if (PatchProcessor.GetCurrentInstructions(m).Any(i => i.Calls(widgetsLabel) || i.Calls(widgetsLabelTagged)))
							yield return m;
					}
				}
			}
		}

		public static bool PanelOn => On && ASCIIWorldMod.Settings.sidePanel;

		public static IEnumerable<CodeInstruction> TranspilerPanel(IEnumerable<CodeInstruction> instructions)
		{
			MethodInfo ours = AccessTools.Method(typeof(GridText), nameof(LabelPanel));
			MethodInfo oursTagged = AccessTools.Method(typeof(GridText), nameof(LabelPanelTagged));
			foreach (CodeInstruction i in instructions)
			{
				if (i.Calls(widgetsLabel))
					i.operand = ours;
				else if (i.Calls(widgetsLabelTagged))
					i.operand = oursTagged;
				yield return i;
			}
		}

		public static void LabelPanel(Rect rect, string label)
		{
			if (!PanelOn)
			{
				Widgets.Label(rect, label);
				return;
			}
			Draw(rect, label, false, multiline: true);
		}

		public static void LabelPanelTagged(Rect rect, TaggedString label) => LabelPanel(rect, label.Resolve());

		public static int PanelPatched;

		public static void Apply(Harmony harmony)
		{
			var panel = new HarmonyMethod(typeof(GridText), nameof(TranspilerPanel));
			foreach (MethodBase m in PanelTargets().ToList())
			{
				try
				{
					harmony.Patch(m, transpiler: panel);
					PanelPatched++;
				}
				catch (System.Exception e)
				{
					Log.Warning($"[ASCIIWorld] side panel text not on the grid in {m.DeclaringType?.Name}.{m.Name}: {e.Message}");
				}
			}
			overMap.Add(AccessTools.Method(typeof(GlobalControls), nameof(GlobalControls.GlobalControlsOnGUI)));
			overMap.Add(AccessTools.Method(typeof(DateReadout), nameof(DateReadout.DateOnGUI)));
			overMap.Add(AccessTools.Method(typeof(WeatherManager), nameof(WeatherManager.DoWeatherGUI)));
			overMap.Add(AccessTools.Method(typeof(ResourceReadout), nameof(ResourceReadout.DrawResourceSimple)));
			overMap.Add(AccessTools.Method(typeof(Message), nameof(Message.Draw)));
			var plain = new HarmonyMethod(typeof(GridText), nameof(Transpiler));
			var backdrop = new HarmonyMethod(typeof(GridText), nameof(TranspilerOverMap));
			var resource = new HarmonyMethod(typeof(GridText), nameof(TranspilerResource));
			MethodBase resourceSimple = AccessTools.Method(typeof(ResourceReadout), nameof(ResourceReadout.DrawResourceSimple));
			var readout = new HarmonyMethod(typeof(GridText), nameof(TranspilerReadout));
			harmony.Patch(AccessTools.Method(typeof(MouseoverReadout), nameof(MouseoverReadout.MouseoverReadoutOnGUI)), transpiler: readout);
			harmony.Patch(AccessTools.Method(typeof(MouseoverReadout), "DrawGas"), transpiler: readout);
			harmony.Patch(AccessTools.Method(typeof(ResourceReadout), nameof(ResourceReadout.ResourceReadoutOnGUI)),
				prefix: new HarmonyMethod(typeof(GridText), nameof(ResourceReadoutPrefix)));
			harmony.Patch(AccessTools.Method(typeof(VersionControl), nameof(VersionControl.DrawInfoInCorner)),
				prefix: new HarmonyMethod(typeof(GridText), nameof(InfoInCornerPrefix)));
			MethodBase dateOnGUI = AccessTools.Method(typeof(DateReadout), nameof(DateReadout.DateOnGUI));
			foreach (MethodBase m in Targets())
				if (m != null && m != dateOnGUI)
					harmony.Patch(m, transpiler: m == resourceSimple ? resource : overMap.Contains(m) ? backdrop : plain);
			// On 1.6 (Mono), patching DateReadout runs its static constructor, which translates
			// its date strings before the languages have loaded and logs an error for each. Vanilla
			// fills them again after loading, so the patch waits until then.
			LongEventHandler.ExecuteWhenFinished(() => harmony.Patch(dateOnGUI, transpiler: backdrop));
			ownHarmony = harmony;
		}

		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
			Reroute(instructions, nameof(Label));

		public static IEnumerable<CodeInstruction> TranspilerOverMap(IEnumerable<CodeInstruction> instructions) =>
			Reroute(instructions, nameof(LabelOverMap));

		public static IEnumerable<CodeInstruction> TranspilerCorner(IEnumerable<CodeInstruction> instructions) =>
			Reroute(instructions, nameof(LabelCorner));

		public static IEnumerable<CodeInstruction> TranspilerResource(IEnumerable<CodeInstruction> instructions) =>
			Reroute(instructions, nameof(LabelResource));

		public static IEnumerable<CodeInstruction> TranspilerReadout(IEnumerable<CodeInstruction> instructions) =>
			Reroute(instructions, nameof(LabelReadout));

		private static IEnumerable<CodeInstruction> Reroute(IEnumerable<CodeInstruction> instructions, string method)
		{
			MethodInfo ours = AccessTools.Method(typeof(GridText), method);
			foreach (CodeInstruction i in instructions)
			{
				if (i.Calls(widgetsLabel))
					i.operand = ours;
				yield return i;
			}
		}

		// Text glyphs exist only for code page 437; other scripts keep the game's font.
		private static bool AllCp437(string s)
		{
			foreach (char c in s)
				if (!Core.Cp437.Contains(c))
					return false;
			return true;
		}

		public static void Label(Rect rect, string label) => Draw(rect, label, false);

		public static void LabelOverMap(Rect rect, string label) => Draw(rect, label, true);

		// Labels other mods add to the corner's version text: from the screen's left edge when
		// they are within a cell of it.
		public static void LabelCorner(Rect rect, string label)
		{
			if (!On)
			{
				Widgets.Label(rect, label);
				return;
			}
			if (rect.x < UiGlyphs.CellSize)
				rect.x = 0f;
			// Translucent text (vanilla's corner text is at half alpha) as an opaque dimmer color,
			// so that the backdrop hides the map.
			Color was = GUI.color;
			Color opaque = Color.Lerp((Color)Glyphs.BackgroundColor, was, was.a);
			opaque.a = 1f;
			GUI.color = opaque;
			Draw(rect, label, true);
			GUI.color = was;
		}

		// The mouseover readout at the bottom left: vanilla stacks its lines 19 units apart,
		// upward from 65 units above the screen's bottom and 15 from its left; here they stack
		// on consecutive grid rows from the corner, each over a solid backdrop, at full brightness.
		public static void LabelReadout(Rect rect, string label)
		{
			if (!On)
			{
				Widgets.Label(rect, label);
				return;
			}
			int line = Mathf.RoundToInt((UI.screenHeight - 65f - rect.y) / 19f);
			float h = UiGlyphs.CellSize;
			// In the screen's bottom left corner: the first line rests on the main-button bar.
			rect.x = 0f;
			rect.y = UI.screenHeight - 35f - (line + 1) * h;
			rect.height = h;
			Color was = GUI.color;
			GUI.color = new Color(was.r, was.g, was.b, 1f);
			Draw(rect, label, true);
			GUI.color = was;
		}

		// The resource readout's counts: its rows are 24 units apart inside a group of their
		// height, so a count snapped to the grid lands below its icon and is clipped. They keep
		// vanilla's vertical place, beside the icon.
		public static void LabelResource(Rect rect, string label) => Draw(rect, label, true, multiline: true);

		private static int resourceScroll;
		private static readonly MethodInfo versionExtraInfo = AccessTools.Method(typeof(VersionControl), "GetVersionExtraInfo");

		// The resource readout (vanilla's uncategorized one): a row per resource in the screen's
		// top left corner, its map glyph and count over a solid background. The categorized
		// readout keeps vanilla's layout, with its counts on the grid (LabelResource).
		public static bool ResourceReadoutPrefix()
		{
			if (!On || Prefs.ResourceReadoutCategorized || Event.current.type == EventType.Layout || Current.ProgramState != ProgramState.Playing
				|| Find.MainTabsRoot.OpenTab == MainButtonDefOf.Menu || Find.CurrentMap == null)
				return true;
			float h = UiGlyphs.CellSize, w = h / 2f;
			var rows = new List<(ThingDef def, string count)>();
			int longest = 1;
			foreach (KeyValuePair<ThingDef, int> a in Find.CurrentMap.resourceCounter.AllCountedAmounts)
			{
				if (a.Value <= 0 && !a.Key.resourceReadoutAlwaysShow)
					continue;
				string count = a.Value.ToStringCached();
				longest = Mathf.Max(longest, count.Length);
				rows.Add((a.Key, count));
			}
			if (rows.Count == 0)
				return false;
			float y0 = UiGlyphs.OriginY;
			int fit = Mathf.Max(1, Mathf.FloorToInt((UI.screenHeight - 200f - y0) / h));
			int shown = Mathf.Min(fit, rows.Count);
			float width = h + w + longest * w + w;
			var panel = new Rect(0f, y0, width, shown * h);
			EdgeDeadZones.Add(panel);
			if (Mouse.IsOver(panel) && Event.current.type == EventType.ScrollWheel)
			{
				resourceScroll += Event.current.delta.y > 0f ? 1 : -1;
				Event.current.Use();
			}
			resourceScroll = Mathf.Clamp(resourceScroll, 0, rows.Count - shown);
			Text.Font = GameFont.Small;
			for (int k = 0; k < shown; k++)
			{
				(ThingDef def, string count) = rows[resourceScroll + k];
				var r = new Rect(0f, y0 + k * h, width, h);
				UiGlyphs.FillToEdges(r, Glyphs.BackgroundColor);
				Widgets.ThingIcon(new Rect(0f, r.y, h, h), def);
				UiGlyphs.Text(h + w, r.y, count, Color.white);
				if (Mouse.IsOver(r))
					TooltipHandler.TipRegion(r, def.LabelCap + ": " + def.description.CapitalizeFirst());
			}
			return false;
		}

		// The version and build date vanilla shows in the top left corner of the main menu and
		// the escape menu, on the grid from the corner over a solid background, dimmed as vanilla
		// dims them.
		private static Harmony ownHarmony;
		private static bool cornerPostfixesPatched;

		// Lines other mods add under the version in the corner (Harmony's own version, say):
		// their labels on the grid over a backdrop, as the version's are. Mods patch the corner
		// after this mod's patches are applied, so this waits for its first draw.
		private static void PatchCornerPostfixes()
		{
			cornerPostfixesPatched = true;
			MethodBase corner = AccessTools.Method(typeof(VersionControl), nameof(VersionControl.DrawInfoInCorner));
			HarmonyLib.Patches info = Harmony.GetPatchInfo(corner);
			if (info == null || ownHarmony == null)
				return;
			var backdrop = new HarmonyMethod(typeof(GridText), nameof(TranspilerCorner));
			foreach (Patch p in info.Postfixes)
			{
				if (p.owner == ownHarmony.Id)
					continue;
				try
				{
					ownHarmony.Patch(p.PatchMethod, transpiler: backdrop);
				}
				catch (System.Exception e)
				{
					Log.Warning($"[ASCIIWorld] corner text of {p.owner} not on the grid: {e.Message}");
				}
			}
		}

		public static bool InfoInCornerPrefix()
		{
			if (!Theme.On)
				return true;
			if (!cornerPostfixesPatched)
				PatchCornerPostfixes();
			string text = "VersionIndicator".Translate(VersionControl.CurrentVersionString);
			string extra = versionExtraInfo?.Invoke(null, null) as string;
			if (!extra.NullOrEmpty())
				text += " (" + extra + ")";
			text += "\n" + "CompiledOn".Translate(VersionControl.CurrentBuildDate.ToString("MMM d yyyy"));
			if (SteamManager.Initialized)
				text += "\n" + "LoggedIntoSteamAs".Translate(SteamUtility.SteamPersonaName);
			float h = UiGlyphs.CellSize, w = h / 2f, y = UiGlyphs.OriginY;
			Text.Font = GameFont.Small;
			Color dim = Color.Lerp((Color)Glyphs.BackgroundColor, Color.white, 0.6f);
			foreach (string line in text.Split('\n'))
			{
				if (AllCp437(line))
				{
					UiGlyphs.FillToEdges(new Rect(0f, y, (line.Length + 1) * w, h), Glyphs.BackgroundColor);
					UiGlyphs.Text(0f, y, line, dim);
				}
				else
				{
					float width = Text.CalcSize(line).x + w;
					UiGlyphs.FillToEdges(new Rect(0f, y, width, h), Glyphs.BackgroundColor);
					GUI.color = dim;
					Widgets.Label(new Rect(0f, y, width, h), line);
					GUI.color = Color.white;
				}
				y += h;
			}
			Current.Root.gameObject.GetComponent<LatestVersionGetter>()?.DrawAt(new Rect(0f, y, 330f, 999f));
			return false;
		}

		// One row of text glyphs ending at x = right, at y, over a backdrop unless the caller
		// has filled the row itself. Text outside CP437
		// is drawn in the game's font instead.
		public static void Row(float right, float y, string label, Color color, bool backdrop = true)
		{
			if (label.NullOrEmpty())
				return;
			string plain = label.IndexOf('<') >= 0 ? tags.Replace(label, "") : label;
			float w = UiGlyphs.CellSize / 2f, h = UiGlyphs.CellSize;
			if (!AllCp437(plain))
			{
				TextAnchor was = Text.Anchor;
				Text.Anchor = TextAnchor.MiddleRight;
				Widgets.Label(new Rect(right - 400f, y, 400f, h), label);
				Text.Anchor = was;
				return;
			}
			float x = right - plain.Length * w;
			if (backdrop)
			{
				Color bg = Glyphs.BackgroundColor;
				bg.a = color.a;
				UiGlyphs.Fill(new Rect(x, y, plain.Length * w, h), bg);
			}
			UiGlyphs.Text(x, y, plain, color);
		}

		private static void Draw(Rect rect, string label, bool backdrop, bool multiline = false)
		{
			if (Capture != null)
			{
				if (!label.NullOrEmpty())
					Capture.Add(label);
				return;
			}
			if (!On || label.NullOrEmpty() || Text.Font != GameFont.Small && !UiFonts.OneSize)
			{
				Widgets.Label(rect, label);
				return;
			}
			float w = UiGlyphs.CellSize / 2f, h = UiGlyphs.CellSize;
			List<List<(string text, Color color)>> lines = Layout(label, Mathf.FloorToInt((rect.width + w / 2f) / w), multiline);
			if (lines == null || lines.Count * h > Mathf.Max(rect.height, h) + h / 2f)
			{
				Widgets.Label(rect, label);
				return;
			}
			TextAnchor a = Text.Anchor;
			bool right = a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight;
			bool center = a == TextAnchor.UpperCenter || a == TextAnchor.MiddleCenter || a == TextAnchor.LowerCenter;
			float block = lines.Count * h;
			float y = a == TextAnchor.MiddleLeft || a == TextAnchor.MiddleCenter || a == TextAnchor.MiddleRight ? rect.center.y - block / 2f
				: a == TextAnchor.LowerLeft || a == TextAnchor.LowerCenter || a == TextAnchor.LowerRight ? rect.yMax - block
				: rect.y;
			// Snap in screen coordinates, so text inside groups lines up with text outside them.
			Vector2 origin = GUIUtility.GUIToScreenPoint(Vector2.zero) / Prefs.UIScale;
			if (multiline)
			{
				// Panels lay out rows at the game font's spacing, often in rects shorter than a
				// grid row, so their text keeps vanilla's vertical place (on a whole pixel) and
				// snaps only across.
				y = UiGlyphs.Pixel(y);
			}
			else
			{
				y = UiGlyphs.SnapY(origin.y + y) - origin.y;
				// Snapping must not move text out of its rect, where a group would clip it.
				if (y < rect.y - 0.5f)
					y += h;
				else if (y + block > rect.yMax + 0.5f && y - h >= rect.y - h / 2f)
					y -= h;
			}
			Color tint = GUI.color;
			foreach (List<(string text, Color color)> line in lines)
			{
				int length = line.Sum(seg => seg.text.Length);
				float width = length * w;
				float x = right ? rect.xMax - width : center ? rect.center.x - width / 2f : rect.x;
				// Right-aligned text snaps left, so it never runs off the screen's edge.
				x = (right ? Mathf.Floor((origin.x + x) / w) : Mathf.Round((origin.x + x) / w)) * w - origin.x;
				if (!right && x < rect.x - 0.5f)
					x += w;
				if (backdrop)
				{
					Color bg = Glyphs.BackgroundColor;
					bg.a = tint.a;
					UiGlyphs.Fill(new Rect(x, y, width, h), bg);
				}
				foreach ((string text, Color color) in line)
				{
					UiGlyphs.Text(x, y, text, color * tint);
					x += text.Length * w;
				}
				y += h;
			}
		}

		private static readonly Regex tagPattern = new Regex("<(/?)([a-zA-Z]+)(?:=([^>]*))?>");

		// The label's text as lines of colored runs, wrapped at word boundaries to width
		// characters when multiline (single-line labels must fit), or null when it cannot be
		// drawn in text glyphs (characters outside CP437, or too long for one line).
		// Layouts by label, width, and mode: a dialog draws hundreds of labels a frame, and most do
		// not change between frames.
		private static readonly Dictionary<(string, int, bool), List<List<(string, Color)>>> layouts =
			new Dictionary<(string, int, bool), List<List<(string, Color)>>>();

		private static List<List<(string, Color)>> Layout(string label, int width, bool multiline)
		{
			var key = (label, width, multiline);
			if (layouts.TryGetValue(key, out var cached))
				return cached;
			if (layouts.Count > 5000)
				layouts.Clear();
			cached = LayoutUncached(label, width, multiline);
			layouts[key] = cached;
			return cached;
		}

		private static List<List<(string, Color)>> LayoutUncached(string label, int width, bool multiline)
		{
			// Colored runs from <color> tags; other tags (<b>, <i>, <size>) are dropped.
			var runs = new List<(string, Color)>();
			var colors = new Stack<Color>();
			colors.Push(Color.white);
			int pos = 0;
			foreach (Match m in tagPattern.Matches(label))
			{
				if (m.Index > pos)
					runs.Add((label.Substring(pos, m.Index - pos), colors.Peek()));
				pos = m.Index + m.Length;
				string tag = m.Groups[2].Value.ToLowerInvariant();
				if (tag != "color")
					continue;
				if (m.Groups[1].Value == "/")
				{
					if (colors.Count > 1)
						colors.Pop();
				}
				else
				{
					colors.Push(ColorUtility.TryParseHtmlString(m.Groups[3].Value.Trim('"'), out Color c) ? c : colors.Peek());
				}
			}
			if (pos < label.Length)
				runs.Add((label.Substring(pos), colors.Peek()));

			var lines = new List<List<(string, Color)>> { new List<(string, Color)>() };
			int col = 0;
			foreach ((string text, Color color) in runs)
			{
				foreach (char ch in text)
					if (ch != '\n' && ch != '\r' && !Core.Cp437.Contains(ch))
						return null;
				string[] paragraphs = text.Replace("\r", "").Split('\n');
				for (int p = 0; p < paragraphs.Length; p++)
				{
					if (p > 0)
					{
						if (!multiline)
							return null;
						lines.Add(new List<(string, Color)>());
						col = 0;
					}
					// Words with the spaces after them, so runs join without losing spaces.
					foreach (Match word in Regex.Matches(paragraphs[p], @"\S+\s*|\s+"))
					{
						string wd = word.Value;
						string bare = wd.TrimEnd();
						if (col + bare.Length > width && col > 0)
						{
							if (!multiline)
								return null;
							lines.Add(new List<(string, Color)>());
							col = 0;
							wd = wd.TrimStart();
							bare = wd.TrimEnd();
						}
						while (bare.Length > width)
						{
							if (!multiline)
								return null;
							lines[lines.Count - 1].Add((bare.Substring(0, width), color));
							lines.Add(new List<(string, Color)>());
							bare = bare.Substring(width);
							wd = bare;
						}
						if (col + wd.Length > width)
							wd = wd.Substring(0, Mathf.Max(0, width - col));
						lines[lines.Count - 1].Add((wd, color));
						col += wd.Length;
					}
				}
			}
			return lines;
		}
	}
}
