using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ASCIIWorld.Interface
{
	// The bottom right corner of the map and of the world (vanilla's GlobalControls and
	// WorldGlobalControls) on the cell grid, over a solid
	// background: the play settings as one-cell glyph buttons whose background shows whether
	// each is on, the time speeds as a row of text buttons, and the date, weather, and
	// temperature as text rows. Game conditions, debug readouts, the raid countdown, and the
	// letters above keep vanilla's drawing. Vanilla still runs the play settings and the date
	// and weather readouts, for their toggles, tooltips, and key bindings; only the layout and
	// drawing are replaced.
	public static class Corner
	{
		private const int Columns = 13;

		private static readonly AccessTools.FieldRef<GlobalControls, WidgetRow> rowVisibility =
			AccessTools.FieldRefAccess<GlobalControls, WidgetRow>("rowVisibility");
		private static readonly AccessTools.FieldRef<WorldGlobalControls, WidgetRow> worldRowVisibility =
			AccessTools.FieldRefAccess<WorldGlobalControls, WidgetRow>("rowVisibility");
		private static readonly Func<string> temperatureString =
			AccessTools.MethodDelegate<Func<string>>(AccessTools.Method(typeof(GlobalControls), "TemperatureString"));
		private static readonly Action<TimeSpeed> playSoundOf =
			AccessTools.MethodDelegate<Action<TimeSpeed>>(AccessTools.Method(typeof(TimeControls), "PlaySoundOf"));
		private static readonly FieldInfo activeAlerts = AccessTools.Field(typeof(AlertsReadout), "activeAlerts");
		private static readonly MethodInfo doCountdownTimer = AccessTools.Method(typeof(GlobalControls), "DoCountdownTimer");

		// Set while the play settings run, so that their WidgetRow calls land in grid cells.
		private static bool laying;
		private static int cellIndex;
		private static float right, bottom;
		private static float lastTop = -1f;

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(GlobalControls), nameof(GlobalControls.GlobalControlsOnGUI)),
				prefix: new HarmonyMethod(typeof(Corner), nameof(GlobalControlsPrefix)));
			harmony.Patch(AccessTools.Method(typeof(WorldGlobalControls), nameof(WorldGlobalControls.WorldGlobalControlsOnGUI)),
				prefix: new HarmonyMethod(typeof(Corner), nameof(WorldGlobalControlsPrefix)));
			harmony.Patch(AccessTools.Method(typeof(WidgetRow), nameof(WidgetRow.ToggleableIcon)),
				prefix: new HarmonyMethod(typeof(Corner), nameof(ToggleableIconPrefix)));
			harmony.Patch(AccessTools.Method(typeof(WidgetRow), nameof(WidgetRow.ButtonIcon)),
				prefix: new HarmonyMethod(typeof(Corner), nameof(ButtonIconPrefix)));
		}

		private static float Cell => UiGlyphs.CellSize;

		// What the last repaint drew, for the in-game tests to click.
		public static readonly List<(Texture2D tex, Rect rect)> Toggles = new List<(Texture2D, Rect)>();
		public static readonly Dictionary<TimeSpeed, Rect> Speeds = new Dictionary<TimeSpeed, Rect>();

		private static Color On => Glyphs.Literal("Blue", "2C3C82");
		private static Color Off => Glyphs.Sixteen ? (Color)Glyphs.Literal("Black", "000000") : new Color(0.12f, 0.12f, 0.12f, 1f);

		public static bool GlobalControlsPrefix(GlobalControls __instance)
		{
			if (!GridText.On)
				return true;
			if (Event.current.type != EventType.Layout)
				Layout(rowVisibility(__instance), world: false, __instance);
			return false;
		}

		public static bool WorldGlobalControlsPrefix(WorldGlobalControls __instance)
		{
			if (!GridText.On)
				return true;
			if (Event.current.type != EventType.Layout)
				Layout(worldRowVisibility(__instance), world: true, null);
			return false;
		}

		private static void Layout(WidgetRow row, bool world, GlobalControls map)
		{
			float cell = Cell;
			bool playing = Current.ProgramState == ProgramState.Playing;
			right = Mathf.Floor(UI.screenWidth / cell) * cell;
			// A grid row (UiGlyphs.OriginY): the top of the main-button bar, or the screen's
			// bottom when there is no bar.
			bottom = playing ? UI.screenHeight - 35f : UiGlyphs.SnapY(UI.screenHeight - cell / 2f);
			float left = right - Columns * cell;
			if (lastTop < 0f)
				lastTop = bottom - 10f * cell;
			UiGlyphs.Fill(new Rect(left, lastTop, right - left, bottom - lastTop), Glyphs.BackgroundColor);
			EdgeDeadZones.Add(new Rect(left, lastTop, UI.screenWidth - left, bottom - lastTop));

			// Play settings, from the bottom up in rows of buttons ToggleSize cells square.
			cellIndex = 0;
			if (Event.current.type == EventType.Repaint)
				Toggles.Clear();
			laying = true;
			try
			{
				Find.PlaySettings.DoPlaySettingsGlobalControls(row, world);
			}
			finally
			{
				laying = false;
			}
			float y = bottom - Mathf.CeilToInt(cellIndex / (float)PerRow) * ToggleSize * cell;
			Map currentMap = Find.CurrentMap;
			if (playing)
			{
				y -= cell;
				TimeSpeeds(new Rect(right - 8f * cell, y, 8f * cell, cell));
				if (!world || currentMap != null || Find.WorldSelector.AnyObjectOrTileSelected)
				{
					// The date's lines, drawn by vanilla's DateReadout for its tooltip and highlight.
					float dateRows = DateReadout.Height > 60f ? 3f : 2f;
					float dateTop = y - dateRows * cell;
					List<string> lines = Captured(() => DateReadout.DateOnGUI(new Rect(left, dateTop, right - left, dateRows * cell)));
					for (int i = lines.Count - 1; i >= 0; i--)
					{
						y -= cell;
						GridText.Row(right - cell / 2f, y, lines[i], Color.white);
					}
				}
				if (!world)
				{
					if (!currentMap.IsPocketMap)
					{
						y -= cell;
						Rect weather = new Rect(left, y, right - left, cell);
						foreach (string l in Captured(() => currentMap.weatherManager.DoWeatherGUI(weather)))
							GridText.Row(right - cell / 2f, y, l, Color.white);
					}
					y -= cell;
					GridText.Row(right - cell / 2f, y, temperatureString(), Color.white);
				}
				// The alerts listed above, counted on the status line.
				var alerts = (List<Alert>)activeAlerts.GetValue(Find.Alerts);
				if (alerts != null && alerts.Count > 0)
				{
					int critical = alerts.Count(al => al.Priority == AlertPriority.Critical);
					y -= cell;
					string text = critical > 0 ? $"! {alerts.Count} alerts, {critical} critical" : $"! {alerts.Count} alerts";
					GridText.Row(right - cell / 2f, y, text, critical > 0 ? (Color)Glyphs.Literal("LightRed", "FF5050") : (Color)Glyphs.Literal("Yellow", "F0DC50"));
				}
				// Game conditions keep vanilla's drawing, stacked above on whole rows.
				GameConditionManager conditions = world ? Find.World.gameConditionManager : currentMap.gameConditionManager;
				float condWidth = 154f;
				float condHeight = conditions.TotalHeightAt(condWidth);
				conditions.DoConditionsUI(new Rect(UI.screenWidth - condWidth, y - condHeight, condWidth, condHeight));
				if (condHeight > 0f)
					y = UiGlyphs.SnapY(y - condHeight - cell / 2f);
			}
			float vx = UI.screenWidth - 200f;
			if (DebugViewSettings.showMemoryInfo)
				GlobalControlsUtility.DrawMemoryInfo(vx, 200f, ref y);
			if (DebugViewSettings.showTpsCounter)
				GlobalControlsUtility.DrawTpsCounter(vx, 200f, ref y);
			if (DebugViewSettings.showFpsCounter)
				GlobalControlsUtility.DrawFpsCounter(vx, 200f, ref y);
			if (Prefs.ShowRealtimeClock)
				GlobalControlsUtility.DoRealtimeClock(vx, 200f, ref y);
			if (world)
			{
				if (!Find.WorldTargeter.IsTargeting)
					Find.WorldRoutePlanner.DoRoutePlannerButton(ref y);
				if (!Find.PlaySettings.lockNorthUp)
					CompassWidget.CompassOnGUI(ref y);
			}
			else
			{
				TimedDetectionRaids raids = currentMap.Parent?.GetComponent<TimedDetectionRaids>();
				if (raids != null && raids.NextRaidCountdownActiveAndVisible)
				{
					Rect r = new Rect(vx, y - 26f, 193f, 26f);
					Text.Anchor = TextAnchor.MiddleRight;
					doCountdownTimer.Invoke(map, new object[] { r, raids });
					Text.Anchor = TextAnchor.UpperLeft;
					y -= 26f;
				}
			}
			y = UiGlyphs.SnapY(y - cell / 2f);
			lastTop = y;
			if (playing)
				Find.LetterStack.LettersOnGUI(y);
		}

		private static List<string> Captured(Action draw)
		{
			var lines = new List<string>();
			GridText.Capture = lines;
			try
			{
				draw();
			}
			finally
			{
				GridText.Capture = null;
			}
			return lines;
		}

		// Play settings buttons: ToggleSize cells square, PerRow to a row, filling from the right.
		private const int ToggleSize = 2;
		private const int PerRow = Columns / ToggleSize;

		private static Rect NextCell()
		{
			int col = cellIndex % PerRow, row = cellIndex / PerRow;
			cellIndex++;
			float size = ToggleSize * Cell;
			return new Rect(right - (col + 1) * size, bottom - (row + 1) * size, size, size);
		}

		private static void Button(Rect r, bool on, Texture2D tex)
		{
			if (Event.current.type == EventType.Repaint)
				Toggles.Add((tex, r));
			Color bg = on ? On : Off;
			if (Mouse.IsOver(r))
				bg = Input.GetMouseButton(0) ? Theme.ButtonDown : Color.Lerp(bg, Color.white, 0.18f);
			UiGlyphs.Fill(r, bg);
			if (!Icons.TryDraw(r, tex, dim: !on))
				GUI.DrawTexture(r, tex);
		}

		public static bool ToggleableIconPrefix(ref bool toggleable, Texture2D tex, string tooltip, SoundDef mouseoverSound, string tutorTag)
		{
			if (!laying)
				return true;
			Rect r = NextCell();
			Button(r, toggleable, tex);
			if (!tooltip.NullOrEmpty())
				TooltipHandler.TipRegion(r, tooltip);
			if (mouseoverSound != null)
				MouseoverSounds.DoRegion(r, mouseoverSound);
			if (Widgets.ButtonInvisible(r))
			{
				toggleable = !toggleable;
				(toggleable ? SoundDefOf.Tick_High : SoundDefOf.Tick_Low).PlayOneShotOnCamera();
			}
			if (tutorTag != null)
				UIHighlighter.HighlightOpportunity(r, tutorTag);
			return false;
		}

		public static bool ButtonIconPrefix(Texture2D tex, string tooltip, bool doMouseoverSound, ref bool __result)
		{
			if (!laying)
				return true;
			Rect r = NextCell();
			if (doMouseoverSound)
				MouseoverSounds.DoRegion(r);
			Button(r, false, tex);
			__result = Widgets.ButtonInvisible(r);
			if (!tooltip.NullOrEmpty())
				TooltipHandler.TipRegion(r, tooltip);
			return false;
		}

		private static readonly TimeSpeed[] speeds = { TimeSpeed.Paused, TimeSpeed.Normal, TimeSpeed.Fast, TimeSpeed.Superfast };

		// The time speeds, two cells each, the current one lit. Clicks and key bindings as in
		// vanilla's TimeControls.DoTimeControlsGUI.
		private static void TimeSpeeds(Rect rect)
		{
			TickManager tm = Find.TickManager;
			TimeSpeed current = tm.ForcePaused ? TimeSpeed.Paused : tm.CurTimeSpeed;
			bool box = UiGlyphs.LineDrawing;
			string[] labels = box ? new[] { "║", "►", "►►", "►►►" } : new[] { "|", ">", ">>", ">>>" };
			float cell = Cell, w = cell / 2f;
			for (int i = 0; i < speeds.Length; i++)
			{
				TimeSpeed s = speeds[i];
				Rect r = new Rect(rect.x + i * 2f * cell, rect.y, 2f * cell, cell);
				Speeds[s] = r;
				bool lit = current == s;
				bool blocked = tm.ForcePaused && s != TimeSpeed.Paused || tm.slower.ForcedNormalSpeed && (s == TimeSpeed.Fast || s == TimeSpeed.Superfast);
				Color bg = lit ? Theme.ButtonDown : Off;
				if (!blocked && Mouse.IsOver(r))
					bg = Color.Lerp(bg, Color.white, 0.18f);
				UiGlyphs.Fill(r, bg);
				Color fg = blocked ? Glyphs.Literal("DarkGray", "6E6E6E") : lit ? Glyphs.Literal("White", "FFFFFF") : Glyphs.Literal("LightGray", "B4B4B4");
				string label = labels[i];
				UiGlyphs.Text(r.x + Mathf.Floor((4 - label.Length) / 2f) * w, r.y, label, fg);
				string key = KeyPrefs.KeyPrefsData.GetBoundKeyCode(BindingFor(s), KeyPrefs.BindingSlot.A).ToStringReadable();
				TooltipHandler.TipRegion(r, $"{"HotKeyTip".Translate()}: {key}");
				MouseoverSounds.DoRegion(r);
				if (Widgets.ButtonInvisible(r) && !tm.ForcePaused)
				{
					if (s == TimeSpeed.Paused)
					{
						tm.TogglePaused();
						PlayerKnowledgeDatabase.KnowledgeDemonstrated(ConceptDefOf.Pause, KnowledgeAmount.SpecificInteraction);
					}
					else
					{
						tm.CurTimeSpeed = s;
						PlayerKnowledgeDatabase.KnowledgeDemonstrated(ConceptDefOf.TimeControls, KnowledgeAmount.SpecificInteraction);
					}
					playSoundOf(tm.CurTimeSpeed);
				}
			}
			GenUI.AbsorbClicksInRect(rect);
			UIHighlighter.HighlightOpportunity(rect, "TimeControls");
			if (Event.current.type == EventType.KeyDown)
				TimeKeys(tm);
		}

		private static KeyBindingDef BindingFor(TimeSpeed s) =>
			s == TimeSpeed.Paused ? KeyBindingDefOf.TogglePause
			: s == TimeSpeed.Normal ? KeyBindingDefOf.TimeSpeed_Normal
			: s == TimeSpeed.Fast ? KeyBindingDefOf.TimeSpeed_Fast
			: s == TimeSpeed.Superfast ? KeyBindingDefOf.TimeSpeed_Superfast
			: KeyBindingDefOf.TimeSpeed_Ultrafast;

		// Vanilla's time key bindings, from TimeControls.DoTimeControlsGUI.
		private static void TimeKeys(TickManager tm)
		{
			void Set(TimeSpeed s, ConceptDef concept)
			{
				tm.CurTimeSpeed = s;
				playSoundOf(tm.CurTimeSpeed);
				if (concept != null)
					PlayerKnowledgeDatabase.KnowledgeDemonstrated(concept, KnowledgeAmount.SpecificInteraction);
				Event.current.Use();
			}
			if (KeyBindingDefOf.TogglePause.KeyDownEvent)
			{
				tm.TogglePaused();
				playSoundOf(tm.CurTimeSpeed);
				PlayerKnowledgeDatabase.KnowledgeDemonstrated(ConceptDefOf.Pause, KnowledgeAmount.SpecificInteraction);
				Event.current.Use();
			}
			if (!Find.WindowStack.WindowsForcePause)
			{
				if (KeyBindingDefOf.TimeSpeed_Normal.KeyDownEvent)
					Set(TimeSpeed.Normal, ConceptDefOf.TimeControls);
				if (KeyBindingDefOf.TimeSpeed_Fast.KeyDownEvent)
					Set(TimeSpeed.Fast, ConceptDefOf.TimeControls);
				if (KeyBindingDefOf.TimeSpeed_Superfast.KeyDownEvent)
					Set(TimeSpeed.Superfast, ConceptDefOf.TimeControls);
				if (KeyBindingDefOf.TimeSpeed_Slower.KeyDownEvent && tm.CurTimeSpeed != TimeSpeed.Paused)
					Set(tm.CurTimeSpeed - 1, ConceptDefOf.TimeControls);
				if (KeyBindingDefOf.TimeSpeed_Faster.KeyDownEvent && (int)tm.CurTimeSpeed < 3)
					Set(tm.CurTimeSpeed + 1, ConceptDefOf.TimeControls);
			}
			if (Prefs.DevMode)
			{
				if (KeyBindingDefOf.TimeSpeed_Ultrafast.KeyDownEvent)
					Set(TimeSpeed.Ultrafast, null);
				if (KeyBindingDefOf.Dev_TickOnce.KeyDownEvent && tm.CurTimeSpeed == TimeSpeed.Paused)
				{
					tm.DoSingleTick();
					SoundDefOf.Clock_Stop.PlayOneShotOnCamera();
				}
			}
		}
	}
}
