using System;
using System.Collections.Generic;
using System.Linq;
using ASCIIWorld.Core;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ASCIIWorld.GameTests")]

namespace ASCIIWorld
{
	public class ASCIIWorldMod : Mod
	{
		public static ASCIIWorldSettings Settings;
		public static ASCIIWorldMod Instance;

		private string newPresetName = "";
		private Vector2 scroll;
		// The settings' height in the last draw (the taller column), for the scroll view.
		private float contentHeight = 1000f;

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

		// A choice of one setting, saved when it changes; apply also rebuilds the glyphs.
		private static void Button<T>(Listing_Standard l, string label, T current, IEnumerable<(string text, T value)> options, Action<T> set, bool apply = true)
		{
			Rect row = l.GetRect(Text.LineHeight + 4f);
			Widgets.Label(row.LeftHalf(), label);
			string shown = options.FirstOrDefault(o => Equals(o.value, current)).text ?? current?.ToString() ?? "";
			if (Widgets.ButtonText(row.RightHalf(), shown))
				Find.WindowStack.Add(new FloatMenu(options.Select(o => new FloatMenuOption(o.text, () =>
				{
					set(o.value);
					if (apply)
						Changed();
					else
						Instance.WriteSettings();
				})).ToList()));
			l.Gap(2f);
		}

		private static IEnumerable<(string, T)> EnumOptions<T>() where T : struct, Enum =>
			((T[])Enum.GetValues(typeof(T))).Select(v => (v.ToString(), v));

		// A checkbox for one setting, saved when it changes; apply also rebuilds the glyphs.
		private static void Toggle(Listing_Standard l, string key, Func<bool> get, Action<bool> set, bool apply = false)
		{
			bool v = get();
			string tip = (key + "Tip").CanTranslate() ? (key + "Tip").Translate().ToString() : null;
			l.CheckboxLabeled(key.Translate(), ref v, tip);
			if (v == get())
				return;
			set(v);
			if (apply)
				Changed();
			else
				Instance.WriteSettings();
		}

		private static void Section(Listing_Standard l, string key)
		{
			l.Gap(6f);
			Text.Font = GameFont.Medium;
			l.Label(key.Translate());
			Text.Font = GameFont.Small;
			l.GapLine(4f);
		}

		public override void DoSettingsWindowContents(Rect inRect)
		{
			DisplayOptions o = Settings.display;
			Rect view = new Rect(0f, 0f, inRect.width - 20f, contentHeight);
			Widgets.BeginScrollView(inRect, ref scroll, view);
			var l = new Listing_Standard { ColumnWidth = (view.width - 34f) / 2f };
			l.Begin(view);

			Toggle(l, "ASCIIWorld_Enabled", () => Settings.enabled, v => Settings.enabled = v, apply: true);
			if (l.ButtonText("ASCIIWorld_ResetDefaults".Translate()))
				Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("ASCIIWorld_ResetDefaultsConfirm".Translate(), () =>
				{
					Settings.ResetToDefaults();
					Changed();
				}, destructive: true));

			Section(l, "ASCIIWorld_SectionDisplay");
			Button(l, "ASCIIWorld_FontSet".Translate(), o.fontSet, DefDatabase<FontSetDef>.AllDefsListForReading.Select(d => (d.LabelCap.ToString(), d.defName)), v => o.fontSet = v);
			Toggle(l, "ASCIIWorld_NativeSquare", () => o.squareVariantPerSet, v => o.squareVariantPerSet = v, apply: true);
			Button(l, "ASCIIWorld_SquareVariant".Translate(), o.squareVariant, EnumOptions<SquareVariant>().Where(p => p.Item2 != SquareVariant.Native), v => o.squareVariant = v);
			Button(l, "ASCIIWorld_PaletteMode".Translate(), o.paletteMode, new[] { ("Truecolor", PaletteMode.Truecolor), ("16-color", PaletteMode.Sixteen) }, v => o.paletteMode = v);
			Button(l, "ASCIIWorld_Palette".Translate(), o.palette, DefDatabase<PaletteDef>.AllDefsListForReading.Select(d => (d.LabelCap.ToString(), d.defName)), v => o.palette = v);
			Button(l, "ASCIIWorld_Background".Translate(), o.background, EnumOptions<BackgroundMode>(), v => o.background = v);
			Button(l, "ASCIIWorld_TruecolorSource".Translate(), o.truecolorSource, EnumOptions<TruecolorSource>(), v => o.truecolorSource = v);
			Toggle(l, "ASCIIWorld_BrightForegrounds", () => o.brightForegrounds, v => o.brightForegrounds = v, apply: true);
			Button(l, "ASCIIWorld_Cp437".Translate(), o.cp437, EnumOptions<Cp437Level>(), v => o.cp437 = v);

			Section(l, "ASCIIWorld_Presets");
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

			Section(l, "ASCIIWorld_SectionMap");
			Toggle(l, "ASCIIWorld_PixelPerfect", () => Settings.pixelPerfectZoom, v => Settings.pixelPerfectZoom = v);
			Toggle(l, "ASCIIWorld_SnapPawns", () => Settings.snapPawns, v => Settings.snapPawns = v);
			Toggle(l, "ASCIIWorld_ShowMapLabels", () => Settings.showMapLabels, v => Settings.showMapLabels = v);
			Toggle(l, "ASCIIWorld_CellCycling", () => Settings.cellCycling, v => Settings.cellCycling = v);
			Toggle(l, "ASCIIWorld_ShowMotes", () => Settings.showMotes, v => Settings.showMotes = v);
			l.Label("ASCIIWorld_SizeThreshold".Translate(Settings.creatureSizeThreshold.ToString("0.00")));
			float threshold = Mathf.Round(l.Slider(Settings.creatureSizeThreshold, 0.1f, 4f) * 20f) / 20f;
			l.Label("ASCIIWorld_BlinkPeriod".Translate(Settings.blinkPeriod.ToString("0.00")));
			float blink = Mathf.Round(l.Slider(Settings.blinkPeriod, 0.2f, 2f) * 20f) / 20f;
			l.Label("ASCIIWorld_CycleInterval".Translate(Settings.cycleInterval.ToString("0.00")));
			float interval = Mathf.Round(l.Slider(Settings.cycleInterval, 0.25f, 4f) * 20f) / 20f;
			if (blink != Settings.blinkPeriod || interval != Settings.cycleInterval)
			{
				Settings.blinkPeriod = blink;
				Settings.cycleInterval = interval;
				Instance.WriteSettings();
			}
			// The threshold is read as pawns and corpses are drawn; corpses may be printed.
			if (threshold != Settings.creatureSizeThreshold)
			{
				Settings.creatureSizeThreshold = threshold;
				MapReprint.AllMaps();
				Instance.WriteSettings();
			}

			float leftHeight = l.CurHeight;
			l.NewColumn();
			Section(l, "ASCIIWorld_SectionInterface");
			Toggle(l, "ASCIIWorld_ThemeWindows", () => Settings.themeWindows, v => Settings.themeWindows = v);
			Toggle(l, "ASCIIWorld_SnapWindows", () => Settings.snapWindows, v => Settings.snapWindows = v);
			Toggle(l, "ASCIIWorld_OneTextSize", () => Settings.oneTextSize, v => { Settings.oneTextSize = v; UiFonts.Apply(); });
			Toggle(l, "ASCIIWorld_IconInCursor", () => Settings.iconInCursor, v => Settings.iconInCursor = v);
			Toggle(l, "ASCIIWorld_StatusLine", () => Settings.statusLine, v => Settings.statusLine = v);
			Toggle(l, "ASCIIWorld_MessageLog", () => Settings.messageLog, v => Settings.messageLog = v);
			Toggle(l, "ASCIIWorld_ColonistList", () => Settings.colonistList, v => Settings.colonistList = v);
			Toggle(l, "ASCIIWorld_CommandBar", () => Settings.commandBar, v => Settings.commandBar = v);
			Toggle(l, "ASCIIWorld_WindowText", () => Settings.windowText, v => Settings.windowText = v);
			Toggle(l, "ASCIIWorld_ArchitectList", () => Settings.architectList, v => Settings.architectList = v);
			Toggle(l, "ASCIIWorld_ResearchList", () => Settings.researchList, v => Settings.researchList = v);
			Toggle(l, "ASCIIWorld_LetteredMenus", () => Settings.letteredMenus, v => Settings.letteredMenus = v);

			Section(l, "ASCIIWorld_SectionWorld");
			Button(l, "ASCIIWorld_WorldView".Translate(), Settings.worldView, EnumOptions<WorldViewMode>(), v => Settings.worldView = v, apply: false);
			Button(l, "ASCIIWorld_WorldProjection".Translate(), Settings.worldProjection, EnumOptions<Projection>(), v => Settings.worldProjection = v, apply: false);
			Button(l, "ASCIIWorld_WorldCentering".Translate(), Settings.worldCentering, EnumOptions<WorldCentering>(), v => Settings.worldCentering = v, apply: false);
			Toggle(l, "ASCIIWorld_WorldLabels", () => Settings.worldLabels, v => Settings.worldLabels = v);

			Section(l, "ASCIIWorld_SectionTools");
			if (l.ButtonText("ASCIIWorld_FallbackReport".Translate()))
				Log.Message(Glyphs.FallbackReport());
			contentHeight = Mathf.Max(leftHeight, l.CurHeight) + 12f;
			l.End();
			Widgets.EndScrollView();
		}


		[DebugAction("ASCIIWorld", "Glyph fallback report", allowedGameStates = AllowedGameStates.Entry | AllowedGameStates.Playing)]
		public static void DebugFallbackReport() => Log.Message(Glyphs.FallbackReport());

		// The experiment keys: each steps one option and reports the new value. A display option
		// stepped on its own no longer matches a preset; the world map's options print nothing.
		public static void HandleKeys()
		{
			if (Event.current == null || Event.current.type != EventType.KeyDown)
				return;
			DisplayOptions o = Settings.display;
			string changed = null;
			bool display = true, rebuild = true;
			if (ASCIIWorldDefOf.ASCIIWorld_Toggle.KeyDownEvent)
			{
				Settings.enabled = !Settings.enabled;
				changed = Settings.enabled ? "on" : "off";
				display = false;
			}
			else if (ASCIIWorldDefOf.ASCIIWorld_ToggleWorldView.KeyDownEvent)
			{
				changed = "world view " + (Settings.worldView = Cycle.Next(Settings.worldView));
				display = rebuild = false;
			}
			else if (ASCIIWorldDefOf.ASCIIWorld_CycleWorldProjection.KeyDownEvent)
			{
				changed = "world projection " + (Settings.worldProjection = Cycle.Next(Settings.worldProjection));
				display = rebuild = false;
			}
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
				display = false;
			}
			if (changed == null)
				return;
			Event.current.Use();
			if (display)
				Settings.display.name = "";
			if (rebuild)
				Changed();
			else
				Instance.WriteSettings();
			Messages.Message($"ASCIIWorld: {changed} ({Settings.display.Describe()})", MessageTypeDefOf.SilentInput, historical: false);
		}
	}
}
