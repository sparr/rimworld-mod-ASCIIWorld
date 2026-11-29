using System;
using System.Collections.Generic;
using System.Linq;
using ASCIIWorld.Core;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	public class ASCIIWorldMod : Mod
	{
		public static ASCIIWorldSettings Settings;
		public static ASCIIWorldMod Instance;

		private string newPresetName = "";
		private Vector2 scroll;

		public ASCIIWorldMod(ModContentPack content) : base(content)
		{
			Instance = this;
			Settings = GetSettings<ASCIIWorldSettings>();
			var harmony = new Harmony("sparr.asciiworld");
			Patches.Apply(harmony);
			Log.Message($"[ASCIIWorld] patched {Patches.PatchedPrint} Print, {Patches.PatchedDynamic} DynamicDrawPhaseAt, and {Patches.PatchedLayers} DrawLayer methods");
		}

		public override string SettingsCategory() => "ASCIIWorld";

		private static void Changed()
		{
			Glyphs.Apply();
			Instance.WriteSettings();
		}

		private static void Button<T>(Listing_Standard l, string label, T current, IEnumerable<(string text, T value)> options, Action<T> set)
		{
			Rect row = l.GetRect(Text.LineHeight + 4f);
			Widgets.Label(row.LeftHalf(), label);
			string shown = options.FirstOrDefault(o => Equals(o.value, current)).text ?? current?.ToString() ?? "";
			if (Widgets.ButtonText(row.RightHalf(), shown))
				Find.WindowStack.Add(new FloatMenu(options.Select(o => new FloatMenuOption(o.text, () =>
				{
					set(o.value);
					Changed();
				})).ToList()));
			l.Gap(2f);
		}

		private static IEnumerable<(string, T)> EnumOptions<T>() where T : struct, Enum =>
			((T[])Enum.GetValues(typeof(T))).Select(v => (v.ToString(), v));

		public override void DoSettingsWindowContents(Rect inRect)
		{
			DisplayOptions o = Settings.display;
			Rect view = new Rect(0f, 0f, inRect.width - 20f, 1050f);
			Widgets.BeginScrollView(inRect, ref scroll, view);
			var l = new Listing_Standard();
			l.Begin(view);

			bool enabled = Settings.enabled;
			l.CheckboxLabeled("ASCIIWorld_Enabled".Translate(), ref enabled);
			if (enabled != Settings.enabled)
			{
				Settings.enabled = enabled;
				Changed();
			}
			l.GapLine();
			l.Label("ASCIIWorld_Display".Translate() + ": " + o.Describe());
			Button(l, "ASCIIWorld_FontSet".Translate(), o.fontSet, DefDatabase<FontSetDef>.AllDefsListForReading.Select(d => (d.LabelCap.ToString(), d.defName)), v => o.fontSet = v);
			bool perSet = o.squareVariantPerSet;
			l.CheckboxLabeled("ASCIIWorld_NativeSquare".Translate(), ref perSet, "ASCIIWorld_NativeSquareTip".Translate());
			if (perSet != o.squareVariantPerSet)
			{
				o.squareVariantPerSet = perSet;
				Changed();
			}
			Button(l, "ASCIIWorld_SquareVariant".Translate(), o.squareVariant, EnumOptions<SquareVariant>().Where(p => p.Item2 != SquareVariant.Native), v => o.squareVariant = v);
			Button(l, "ASCIIWorld_PaletteMode".Translate(), o.paletteMode, new[] { ("Truecolor", PaletteMode.Truecolor), ("16-color", PaletteMode.Sixteen) }, v => o.paletteMode = v);
			Button(l, "ASCIIWorld_Palette".Translate(), o.palette, DefDatabase<PaletteDef>.AllDefsListForReading.Select(d => (d.LabelCap.ToString(), d.defName)), v => o.palette = v);
			Button(l, "ASCIIWorld_Background".Translate(), o.background, EnumOptions<BackgroundMode>(), v => o.background = v);
			Button(l, "ASCIIWorld_TruecolorSource".Translate(), o.truecolorSource, EnumOptions<TruecolorSource>(), v => o.truecolorSource = v);
			bool bright = o.brightForegrounds;
			l.CheckboxLabeled("ASCIIWorld_BrightForegrounds".Translate(), ref bright);
			if (bright != o.brightForegrounds)
			{
				o.brightForegrounds = bright;
				Changed();
			}
			Button(l, "ASCIIWorld_Cp437".Translate(), o.cp437, EnumOptions<Cp437Level>(), v => o.cp437 = v);

			l.GapLine();
			bool pixel = Settings.pixelPerfectZoom, snap = Settings.snapPawns;
			l.CheckboxLabeled("ASCIIWorld_PixelPerfect".Translate(), ref pixel, "ASCIIWorld_PixelPerfectTip".Translate());
			l.CheckboxLabeled("ASCIIWorld_SnapPawns".Translate(), ref snap);
			float threshold = Settings.creatureSizeThreshold;
			l.Label("ASCIIWorld_SizeThreshold".Translate(threshold.ToString("0.00")));
			threshold = Mathf.Round(l.Slider(threshold, 0.1f, 4f) * 20f) / 20f;
			l.Label("ASCIIWorld_BlinkPeriod".Translate(Settings.blinkPeriod.ToString("0.00")));
			float blink = Mathf.Round(l.Slider(Settings.blinkPeriod, 0.2f, 2f) * 20f) / 20f;
			bool theme = Settings.themeWindows;
			l.CheckboxLabeled("ASCIIWorld_ThemeWindows".Translate(), ref theme, "ASCIIWorld_ThemeWindowsTip".Translate());
			if (theme != Settings.themeWindows)
			{
				Settings.themeWindows = theme;
				Instance.WriteSettings();
			}
			bool snapWin = Settings.snapWindows;
			l.CheckboxLabeled("ASCIIWorld_SnapWindows".Translate(), ref snapWin, "ASCIIWorld_SnapWindowsTip".Translate());
			if (snapWin != Settings.snapWindows)
			{
				Settings.snapWindows = snapWin;
				Instance.WriteSettings();
			}
			bool status = Settings.statusLine;
			l.CheckboxLabeled("ASCIIWorld_StatusLine".Translate(), ref status, "ASCIIWorld_StatusLineTip".Translate());
			if (status != Settings.statusLine)
			{
				Settings.statusLine = status;
				Instance.WriteSettings();
			}
			bool archList = Settings.architectList;
			l.CheckboxLabeled("ASCIIWorld_ArchitectList".Translate(), ref archList, "ASCIIWorld_ArchitectListTip".Translate());
			if (archList != Settings.architectList)
			{
				Settings.architectList = archList;
				Instance.WriteSettings();
			}
			bool cmdBar = Settings.commandBar;
			l.CheckboxLabeled("ASCIIWorld_CommandBar".Translate(), ref cmdBar, "ASCIIWorld_CommandBarTip".Translate());
			if (cmdBar != Settings.commandBar)
			{
				Settings.commandBar = cmdBar;
				Instance.WriteSettings();
			}
			bool colList = Settings.colonistList;
			l.CheckboxLabeled("ASCIIWorld_ColonistList".Translate(), ref colList, "ASCIIWorld_ColonistListTip".Translate());
			if (colList != Settings.colonistList)
			{
				Settings.colonistList = colList;
				Instance.WriteSettings();
			}
			bool msgLog = Settings.messageLog;
			l.CheckboxLabeled("ASCIIWorld_MessageLog".Translate(), ref msgLog, "ASCIIWorld_MessageLogTip".Translate());
			if (msgLog != Settings.messageLog)
			{
				Settings.messageLog = msgLog;
				Instance.WriteSettings();
			}
			bool panel = Settings.sidePanel, lettered = Settings.letteredMenus;
			l.CheckboxLabeled("ASCIIWorld_SidePanel".Translate(), ref panel, "ASCIIWorld_SidePanelTip".Translate());
			l.CheckboxLabeled("ASCIIWorld_LetteredMenus".Translate(), ref lettered, "ASCIIWorld_LetteredMenusTip".Translate());
			if (panel != Settings.sidePanel || lettered != Settings.letteredMenus)
			{
				Settings.sidePanel = panel;
				Settings.letteredMenus = lettered;
				Instance.WriteSettings();
			}
			Button(l, "ASCIIWorld_WorldView".Translate(), Settings.worldView, EnumOptions<WorldViewMode>(), v => Settings.worldView = v);
			Button(l, "ASCIIWorld_WorldProjection".Translate(), Settings.worldProjection, EnumOptions<Projection>(), v => Settings.worldProjection = v);
			Button(l, "ASCIIWorld_WorldCentering".Translate(), Settings.worldCentering, EnumOptions<WorldCentering>(), v => Settings.worldCentering = v);
			bool resList = Settings.researchList;
			l.CheckboxLabeled("ASCIIWorld_ResearchList".Translate(), ref resList, "ASCIIWorld_ResearchListTip".Translate());
			if (resList != Settings.researchList)
			{
				Settings.researchList = resList;
				Instance.WriteSettings();
			}
			bool labels = Settings.showMapLabels;
			l.CheckboxLabeled("ASCIIWorld_ShowMapLabels".Translate(), ref labels, "ASCIIWorld_ShowMapLabelsTip".Translate());
			if (labels != Settings.showMapLabels)
			{
				Settings.showMapLabels = labels;
				Instance.WriteSettings();
			}
			bool cycling = Settings.cellCycling;
			l.CheckboxLabeled("ASCIIWorld_CellCycling".Translate(), ref cycling, "ASCIIWorld_CellCyclingTip".Translate());
			l.Label("ASCIIWorld_CycleInterval".Translate(Settings.cycleInterval.ToString("0.00")));
			float interval = Mathf.Round(l.Slider(Settings.cycleInterval, 0.25f, 4f) * 20f) / 20f;
			if (blink != Settings.blinkPeriod || cycling != Settings.cellCycling || interval != Settings.cycleInterval)
			{
				Settings.blinkPeriod = blink;
				Settings.cellCycling = cycling;
				Settings.cycleInterval = interval;
				Instance.WriteSettings();
			}
			if (pixel != Settings.pixelPerfectZoom || snap != Settings.snapPawns || threshold != Settings.creatureSizeThreshold)
			{
				Settings.pixelPerfectZoom = pixel;
				Settings.snapPawns = snap;
				Settings.creatureSizeThreshold = threshold;
				Changed();
			}

			l.GapLine();
			l.Label("ASCIIWorld_Presets".Translate());
			Rect save = l.GetRect(Text.LineHeight + 6f);
			newPresetName = Widgets.TextField(save.LeftPart(0.7f), newPresetName);
			if (Widgets.ButtonText(save.RightPart(0.28f), "ASCIIWorld_SavePreset".Translate()) && !newPresetName.NullOrEmpty())
			{
				Settings.presets.RemoveAll(p => p.name == newPresetName);
				Settings.presets.Add(o.Copy(newPresetName));
				newPresetName = "";
				Instance.WriteSettings();
			}
			foreach (DisplayOptions p in Settings.presets.ToList())
			{
				Rect row = l.GetRect(Text.LineHeight + 4f);
				Widgets.Label(row.LeftPart(0.6f), p.name + ": " + p.Describe());
				if (Widgets.ButtonText(new Rect(row.x + row.width * 0.62f, row.y, row.width * 0.18f, row.height), "ASCIIWorld_LoadPreset".Translate()))
				{
					Settings.display = p.Copy();
					Changed();
				}
				if (Widgets.ButtonText(new Rect(row.x + row.width * 0.82f, row.y, row.width * 0.18f, row.height), "ASCIIWorld_DeletePreset".Translate()))
				{
					Settings.presets.Remove(p);
					Instance.WriteSettings();
				}
			}
			l.GapLine();
			if (l.ButtonText("ASCIIWorld_FallbackReport".Translate()))
				Log.Message(Glyphs.FallbackReport());
			l.End();
			Widgets.EndScrollView();
		}

		[DebugAction("ASCIIWorld", "Glyph fallback report", allowedGameStates = AllowedGameStates.Entry | AllowedGameStates.Playing)]
		public static void DebugFallbackReport() => Log.Message(Glyphs.FallbackReport());

		// The experiment keys: each steps one option and reports the new value.
		public static void HandleKeys()
		{
			if (Event.current == null || Event.current.type != EventType.KeyDown)
				return;
			DisplayOptions o = Settings.display;
			string changed = null;
			if (ASCIIWorldDefOf.ASCIIWorld_Toggle.KeyDownEvent)
			{
				Settings.enabled = !Settings.enabled;
				changed = Settings.enabled ? "on" : "off";
			}
			else if (ASCIIWorldDefOf.ASCIIWorld_ToggleWorldView.KeyDownEvent)
				changed = "world view " + (Settings.worldView = Cycle.Next(Settings.worldView));
			else if (ASCIIWorldDefOf.ASCIIWorld_CycleWorldProjection.KeyDownEvent)
				changed = "world projection " + (Settings.worldProjection = Cycle.Next(Settings.worldProjection));
			else if (ASCIIWorldDefOf.ASCIIWorld_CycleFontSet.KeyDownEvent)
				changed = "font set " + (o.fontSet = Cycle.NextDef<FontSetDef>(o.fontSet));
			else if (ASCIIWorldDefOf.ASCIIWorld_CycleSquareVariant.KeyDownEvent)
			{
				// Native (per set), then each made-from-text variant.
				if (o.squareVariantPerSet)
				{
					o.squareVariantPerSet = false;
					o.squareVariant = SquareVariant.Centered;
				}
				else if (o.squareVariant == SquareVariant.Mixed)
					o.squareVariantPerSet = true;
				else
					o.squareVariant = Cycle.Next(o.squareVariant);
				changed = "square glyphs " + o.EffectiveSquareVariant;
			}
			else if (ASCIIWorldDefOf.ASCIIWorld_CyclePaletteMode.KeyDownEvent)
				changed = "palette mode " + (o.paletteMode = Cycle.Next(o.paletteMode));
			else if (ASCIIWorldDefOf.ASCIIWorld_CyclePalette.KeyDownEvent)
				changed = "palette " + (o.palette = Cycle.NextDef<PaletteDef>(o.palette));
			else if (ASCIIWorldDefOf.ASCIIWorld_CycleBackground.KeyDownEvent)
				changed = "background " + (o.background = Cycle.Next(o.background));
			else if (ASCIIWorldDefOf.ASCIIWorld_CycleTruecolorSource.KeyDownEvent)
				changed = "truecolor source " + (o.truecolorSource = Cycle.Next(o.truecolorSource));
			else if (ASCIIWorldDefOf.ASCIIWorld_ToggleBrightForegrounds.KeyDownEvent)
				changed = "bright foregrounds " + ((o.brightForegrounds = !o.brightForegrounds) ? "on" : "off");
			else if (ASCIIWorldDefOf.ASCIIWorld_CycleCp437.KeyDownEvent)
				changed = "code page 437 " + (o.cp437 = Cycle.Next(o.cp437));
			else if (ASCIIWorldDefOf.ASCIIWorld_CyclePreset.KeyDownEvent && Settings.presets.Count > 0)
			{
				int i = Settings.presets.FindIndex(p => p.name == o.name);
				DisplayOptions next = Settings.presets[(i + 1) % Settings.presets.Count];
				Settings.display = next.Copy();
				changed = "preset " + next.name;
			}
			if (changed == null)
				return;
			Event.current.Use();
			if (!changed.StartsWith("preset") && !changed.StartsWith("world"))
				Settings.display.name = "";
			Changed();
			Messages.Message($"ASCIIWorld: {changed} ({Settings.display.Describe()})", MessageTypeDefOf.SilentInput, historical: false);
		}
	}

	// Polls the experiment keys during play.
	public class ExperimentKeys : GameComponent
	{
		public ExperimentKeys(Game game) { }

		public override void GameComponentOnGUI() => ASCIIWorldMod.HandleKeys();
	}
}
