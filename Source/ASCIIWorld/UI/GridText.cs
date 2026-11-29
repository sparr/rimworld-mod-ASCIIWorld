using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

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

		public static void Apply(Harmony harmony)
		{
			overMap.Add(AccessTools.Method(typeof(GlobalControls), nameof(GlobalControls.GlobalControlsOnGUI)));
			overMap.Add(AccessTools.Method(typeof(DateReadout), nameof(DateReadout.DateOnGUI)));
			overMap.Add(AccessTools.Method(typeof(WeatherManager), nameof(WeatherManager.DoWeatherGUI)));
			overMap.Add(AccessTools.Method(typeof(ResourceReadout), nameof(ResourceReadout.DrawResourceSimple)));
			overMap.Add(AccessTools.Method(typeof(Message), nameof(Message.Draw)));
			var plain = new HarmonyMethod(typeof(GridText), nameof(Transpiler));
			var backdrop = new HarmonyMethod(typeof(GridText), nameof(TranspilerOverMap));
			MethodBase dateOnGUI = AccessTools.Method(typeof(DateReadout), nameof(DateReadout.DateOnGUI));
			foreach (MethodBase m in Targets())
				if (m != null && m != dateOnGUI)
					harmony.Patch(m, transpiler: overMap.Contains(m) ? backdrop : plain);
			// On 1.6 (Mono), patching DateReadout runs its static constructor, which translates
			// its date strings before the languages have loaded and logs an error for each. Vanilla
			// fills them again after loading, so the patch waits until then.
			LongEventHandler.ExecuteWhenFinished(() => harmony.Patch(dateOnGUI, transpiler: backdrop));
		}

		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
			Reroute(instructions, nameof(Label));

		public static IEnumerable<CodeInstruction> TranspilerOverMap(IEnumerable<CodeInstruction> instructions) =>
			Reroute(instructions, nameof(LabelOverMap));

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

		private static void Draw(Rect rect, string label, bool backdrop)
		{
			if (Capture != null)
			{
				if (!label.NullOrEmpty())
					Capture.Add(label);
				return;
			}
			if (!On || label.NullOrEmpty() || Text.Font != GameFont.Small)
			{
				Widgets.Label(rect, label);
				return;
			}
			string plain = label.IndexOf('<') >= 0 ? tags.Replace(label, "") : label;
			float w = UiGlyphs.CellSize / 2f, h = UiGlyphs.CellSize;
			float width = plain.Length * w;
			if (plain.IndexOf('\n') >= 0 || width > rect.width + w || !AllCp437(plain))
			{
				Widgets.Label(rect, label);
				return;
			}
			TextAnchor a = Text.Anchor;
			float x = a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight ? rect.xMax - width
				: a == TextAnchor.UpperCenter || a == TextAnchor.MiddleCenter || a == TextAnchor.LowerCenter ? rect.center.x - width / 2f
				: rect.x;
			float y = a == TextAnchor.MiddleLeft || a == TextAnchor.MiddleCenter || a == TextAnchor.MiddleRight ? rect.center.y - h / 2f
				: a == TextAnchor.LowerLeft || a == TextAnchor.LowerCenter || a == TextAnchor.LowerRight ? rect.yMax - h
				: rect.y;
			// Snap in screen coordinates, so text inside groups lines up with text outside them.
			Vector2 origin = GUIUtility.GUIToScreenPoint(Vector2.zero) / Prefs.UIScale;
			// Right-aligned text snaps left, so it never runs off the screen's edge.
			bool right = a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight;
			x = (right ? Mathf.Floor((origin.x + x) / w) : Mathf.Round((origin.x + x) / w)) * w - origin.x;
			y = UiGlyphs.SnapY(origin.y + y) - origin.y;
			// Snapping must not move text out of its rect, where a group would clip it.
			if (y < rect.y - 0.5f)
				y += h;
			else if (y + h > rect.yMax + 0.5f && y - h >= rect.y - h / 2f)
				y -= h;
			if (!right && x < rect.x - 0.5f)
				x += w;
			if (backdrop)
			{
				Color bg = Glyphs.BackgroundColor;
				bg.a = GUI.color.a;
				UiGlyphs.Fill(new Rect(x, y, width, h), bg);
			}
			UiGlyphs.Text(x, y, plain, GUI.color);
		}
	}
}
