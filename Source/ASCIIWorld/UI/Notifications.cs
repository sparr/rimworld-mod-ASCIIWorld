using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ASCIIWorld.Interface
{
	// Letters and alerts on the right edge, on the cell grid over a solid background: each
	// letter one row with its label and a block of its letter color, each alert as many rows as
	// its label needs. Clicks, right-click dismissal, mouseover text, and bundling work as in
	// vanilla (LetterStack.LettersOnGUI, Letter.DrawButtonAt, Alert.DrawAt).
	public static class Notifications
	{
		private const int LetterColumns = 13;
		private const int AlertCells = 10;

		private static readonly AccessTools.FieldRef<LetterStack, float> lastTopY = AccessTools.FieldRefAccess<LetterStack, float>("lastTopYInt");
		private static readonly Func<Letter, string> postProcessedLabel = AccessTools.MethodDelegate<Func<Letter, string>>(AccessTools.Method(typeof(Letter), "PostProcessedLabel"));
		private static readonly Func<Letter, string> mouseoverText = AccessTools.MethodDelegate<Func<Letter, string>>(AccessTools.Method(typeof(Letter), "GetMouseoverText"));
		private static readonly Action<Alert> alertOnClick = AccessTools.MethodDelegate<Action<Alert>>(AccessTools.Method(typeof(Alert), "OnClick"));
		private static readonly Func<Alert, Color> alertBgColor = AccessTools.MethodDelegate<Func<Alert, Color>>(AccessTools.PropertyGetter(typeof(Alert), "BGColor"));
		private static readonly List<Letter> bundled = new List<Letter>();

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(Notifications));
			p.Patch(typeof(LetterStack), nameof(LetterStack.LettersOnGUI), prefix: nameof(LettersPrefix));
			p.Patch(typeof(Alert), nameof(Alert.DrawAt), prefix: nameof(AlertDrawAtPrefix));
			p.Getter(typeof(Alert), nameof(Alert.Height), postfix: nameof(AlertHeightPostfix));
			p.Patch(typeof(Alert), nameof(Alert.DrawInfoPane), prefix: nameof(AlertInfoPanePrefix), postfix: nameof(AlertInfoPanePostfix));
		}

		// The alert under the mouse in the last DrawAt, and its row's top.
		private static Alert hoveredAlert;
		private static float hoveredAlertTop;

		// Vanilla places an alert's explanation at the mouse's height, so it follows the mouse
		// over the alert. Here it stays at the alert's top, as a letter's does: the mouse's
		// height is moved there for the call and put back after.
		public static void AlertInfoPanePrefix(Alert __instance, out Vector2? __state)
		{
			__state = null;
			if (!GridText.On || __instance != hoveredAlert || Event.current == null)
				return;
			Vector2 m = Event.current.mousePosition;
			__state = m;
			Event.current.mousePosition = new Vector2(m.x, hoveredAlertTop);
		}

		public static void AlertInfoPanePostfix(Vector2? __state)
		{
			if (__state.HasValue && Event.current != null)
				Event.current.mousePosition = __state.Value;
		}


		// The letter rows drawn in the last repaint, for the in-game tests to click.
		public static readonly List<(Letter letter, Rect rect)> LetterRows = new List<(Letter, Rect)>();
		private static float Right => UiGlyphs.GridRight;

		public static bool LettersPrefix(LetterStack __instance, float baseY)
		{
			if (!GridText.On)
				return true;
			float cell = UiGlyphs.CellSize;
			float y = UiGlyphs.SnapY(baseY);
			if (Event.current.type == EventType.Repaint)
				LetterRows.Clear();
			List<Letter> letters = __instance.LettersListForReading;
			int fit = Mathf.Max(1, Mathf.FloorToInt((y - Find.Alerts.AlertsHeight) / cell));
			int first = Mathf.Max(letters.Count - fit, 0);
			if (first > 0)
				first++;
			for (int i = letters.Count - 1; i >= first; i--)
			{
				y -= cell;
				Row(letters[i], y);
			}
			if (first > 0)
			{
				bundled.Clear();
				for (int i = 0; i < first && i < letters.Count; i++)
					bundled.Add(letters[i]);
				__instance.BundleLetter.SetLetters(bundled);
				y -= cell;
				Row(__instance.BundleLetter, y);
				bundled.Clear();
			}
			lastTopY(__instance) = y;
			return false;
		}

		private static void Row(Letter letter, float y)
		{
			float cell = UiGlyphs.CellSize, w = UiGlyphs.TextWidth, right = Right;
			var home = new Rect(right - LetterColumns * cell, y, LetterColumns * cell, cell);
			bool over = Mouse.IsOver(home);
			LetterDef def = letter.def;
			float age = Time.time - letter.arrivalTime;
			// Vanilla's bounce for letters that ask for it (threats): every 5 seconds after the
			// first 15, the letter swings out left and back over one second. Here the row moves
			// in whole text cells.
			if (def != null && def.bounce && !over && age > 15f && age % 5f < 1f)
			{
				float k = 2f * (age % 1f) - 1f;
				right -= Mathf.Round(UI.screenWidth * 0.06f * (1f - k * k) / w) * w;
			}
			var row = new Rect(right - LetterColumns * cell, y, LetterColumns * cell, cell);
			if (Event.current.type == EventType.Repaint)
				LetterRows.Add((letter, UiGlyphs.OnScreen(home)));
			EdgeDeadZones.Add(home);
			Color ground = over ? Theme.ButtonOver : (Color)Glyphs.BackgroundColor;
			// Vanilla's flash for letters with a flash interval (threats): one second in each
			// interval, starting a second after arrival, vanilla flashes the screen's edge in the
			// letter's flash color. Here the letter's row flashes it.
			if (def != null && def.flashInterval > 0f)
			{
				float t = age - 1f;
				if (t > 0f && t % def.flashInterval < 1f)
				{
					Color flash = def.flashColor;
					flash.a = 1f;
					ground = Color.Lerp(ground, flash, Pulser.PulseBrightness(1f, 1f, t) * 0.7f);
				}
			}
			if (row.x != home.x)
				UiGlyphs.Fill(home, Glyphs.BackgroundColor);
			UiGlyphs.Fill(row, ground);
			Color color = def?.color ?? Color.white;
			color.a = 1f;
			// A block of the letter's color, two cells wide, with its glyph.
			var block = new Rect(right - 2f * cell, y, 2f * cell, cell);
			UiGlyphs.Fill(block, color * 0.45f + new Color(0f, 0f, 0f, 0.55f));
			UiGlyphs.TextGlyph(new Rect(block.x + 1.5f * w, y, w, cell), UiGlyphs.LineDrawing ? '≡' : '=', color);
			string label = UiGlyphs.Ellipsis(postProcessedLabel(letter) ?? "", (int)((row.width - block.width) / w) - 2);
			GridText.Row(block.x - w, y, label, Color.white, backdrop: false);
			if (!over)
				return;
			Find.LetterStack.Notify_LetterMouseover(letter);
			string tip = mouseoverText(letter);
			if (!tip.NullOrEmpty())
			{
				Text.Font = GameFont.Small;
				float height = Text.CalcHeight(tip, 310f) + 20f;
				var info = new Rect(row.x - 340f, Mathf.Max(y - height / 2f, 0f), 330f, height);
				Find.WindowStack.ImmediateWindow(2768333, info, WindowLayer.Super, () =>
				{
					Text.Font = GameFont.Small;
					Widgets.Label(info.AtZero().ContractedBy(10f), tip);
				});
			}
			if (Event.current.type == EventType.MouseDown && Event.current.button == 1 && letter.CanDismissWithRightClick)
			{
				SoundDefOf.Click.PlayOneShotOnCamera();
				Find.LetterStack.RemoveLetter(letter);
				Event.current.Use();
			}
			else if (Widgets.ButtonInvisible(row))
			{
				letter.OpenLetter();
				Event.current.Use();
			}
		}

		// An alert's height in whole rows: one per line of its label.
		public static void AlertHeightPostfix(ref float __result)
		{
			if (!GridText.On)
				return;
			float line = Mathf.Max(1f, Text.LineHeightOf(GameFont.Small));
			__result = UiGlyphs.CellSize * Mathf.Max(1f, Mathf.Round(__result / line));
		}

		public static bool AlertDrawAtPrefix(Alert __instance, float topY, ref Rect __result)
		{
			if (!GridText.On)
				return true;
			float cell = UiGlyphs.CellSize;
			var rect = new Rect(Right - AlertCells * cell, UiGlyphs.SnapY(topY), AlertCells * cell, __instance.Height);
			EdgeDeadZones.Add(rect);
			UiGlyphs.Fill(rect, Glyphs.BackgroundColor);
			Color bg = alertBgColor(__instance);
			if (bg.a > 0.001f)
				UiGlyphs.Fill(rect, bg);
			if (Mouse.IsOver(rect))
			{
				UiGlyphs.Fill(rect, new Color(1f, 1f, 1f, 0.12f));
				hoveredAlert = __instance;
				hoveredAlertTop = rect.y;
			}
			Text.Anchor = TextAnchor.MiddleRight;
			GridText.Label(new Rect(rect.x, rect.y, rect.width - cell / 2f, rect.height), __instance.Label);
			Text.Anchor = TextAnchor.UpperLeft;
			if (Widgets.ButtonInvisible(rect))
				alertOnClick(__instance);
			__result = rect;
			return false;
		}
	}
}
