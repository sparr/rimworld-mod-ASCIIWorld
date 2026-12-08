using System;
using System.Collections.Generic;
using System.Linq;
using ASCIIWorld.Core;
using Verse;

namespace ASCIIWorld
{
	// The display options that are experiments. A preset is
	// one of these under a name.
	public enum WorldViewMode { Flat, Globe }

	// The flat world map's central meridian: longitude 0, or the selected tile or world object's.
	public enum WorldCentering { PrimeMeridian, Selection }

	public class DisplayOptions : IExposable
	{
		public string name = "";
		public string fontSet = "VGA";
		public SquareVariant squareVariant = SquareVariant.Mixed;
		public bool squareVariantPerSet = true; // use the set's native square font when it has one
		public PaletteMode paletteMode = PaletteMode.Truecolor;
		public string palette = "VGA";
		public BackgroundMode background = BackgroundMode.Black;
		public TruecolorSource truecolorSource = TruecolorSource.GameColors;
		public bool brightForegrounds = true;
		public Cp437Level cp437 = Cp437Level.On;
		public string interfaceFontSet = ""; // empty: the map's font set
		public bool replaceVanillaText = true; // vanilla windows use the interface set's text fonts

		// The defaults, from the field initializers above, for loading settings that lack a value.
		private static readonly DisplayOptions Defaults = new DisplayOptions();

		public void ExposeData()
		{
			Scribe_Values.Look(ref name, "name", Defaults.name);
			Scribe_Values.Look(ref fontSet, "fontSet", Defaults.fontSet);
			Scribe_Values.Look(ref squareVariant, "squareVariant", Defaults.squareVariant);
			Scribe_Values.Look(ref squareVariantPerSet, "squareVariantPerSet", Defaults.squareVariantPerSet);
			Scribe_Values.Look(ref paletteMode, "paletteMode", Defaults.paletteMode);
			Scribe_Values.Look(ref palette, "palette", Defaults.palette);
			Scribe_Values.Look(ref background, "background", Defaults.background);
			Scribe_Values.Look(ref truecolorSource, "truecolorSource", Defaults.truecolorSource);
			Scribe_Values.Look(ref brightForegrounds, "brightForegrounds", Defaults.brightForegrounds);
			Scribe_Values.Look(ref cp437, "cp437", Defaults.cp437);
			Scribe_Values.Look(ref interfaceFontSet, "interfaceFontSet", Defaults.interfaceFontSet);
			Scribe_Values.Look(ref replaceVanillaText, "replaceVanillaText", Defaults.replaceVanillaText);
		}

		public DisplayOptions Copy(string newName = null)
		{
			var c = (DisplayOptions)MemberwiseClone();
			if (newName != null)
				c.name = newName;
			return c;
		}

		public FontSetDef FontSetDef =>
			DefDatabase<FontSetDef>.GetNamedSilentFail(fontSet) ?? DefDatabase<FontSetDef>.AllDefsListForReading.FirstOrDefault();

		public FontSetDef InterfaceFontSetDef =>
			(interfaceFontSet.NullOrEmpty() ? null : DefDatabase<FontSetDef>.GetNamedSilentFail(interfaceFontSet)) ?? FontSetDef;

		public PaletteDef PaletteDef =>
			DefDatabase<PaletteDef>.GetNamedSilentFail(palette) ?? DefDatabase<PaletteDef>.AllDefsListForReading.FirstOrDefault();

		// The variant actually drawn: the set's native square font when "per set" is on and it has one.
		public SquareVariant EffectiveSquareVariant => EffectiveSquareVariantFor(FontSetDef);

		public SquareVariant EffectiveSquareVariantFor(FontSetDef set)
		{
			if (squareVariantPerSet && set != null && set.squares.Any(s => s.variant == SquareVariant.Native))
				return SquareVariant.Native;
			return squareVariant;
		}

		public ColorOptions ColorOptions() => new ColorOptions
		{
			Mode = paletteMode,
			Palette = PaletteDef?.Palette ?? Core.Palette.Vga,
			Source = truecolorSource,
			BrightForegrounds = brightForegrounds,
			Background = background,
		};

		public string Describe() =>
			$"{FontSetDef?.LabelCap ?? fontSet}, square {EffectiveSquareVariant}, " +
			(paletteMode == PaletteMode.Sixteen ? $"16-color {PaletteDef?.LabelCap ?? palette}{(brightForegrounds ? "" : " (no bright)")}" : $"truecolor ({truecolorSource})") +
			$", background {background}, CP437 {cp437}";
	}

	public class ASCIIWorldSettings : ModSettings
	{
		public bool enabled = true;
		public DisplayOptions display = new DisplayOptions();
		public List<DisplayOptions> presets = new List<DisplayOptions>();
		public bool pixelPerfectZoom = true;
		public bool snapPawns = true;
		public float creatureSizeThreshold = 1f;
		public float blinkPeriod = 0.5f;
		public bool cellCycling = true;
		public bool showMotes = true; // the motes that have glyphs (speech, thoughts, danger) and skyfallers
		public float cycleInterval = 1f;
		public bool themeWindows = true; // vanilla windows, sections, and buttons in the text style
		public bool statusLine = true; // the date, weather, and temperature at the bottom right in text glyphs on the grid
		public bool windowText = true; // every window's text on the grid (GridText.LabelPrefix)
		public bool letteredMenus = true; // float menu options picked with letter keys
		public bool messageLog = true; // messages and letters as a log at the top left
		public bool colonistList = true; // the colonist bar as lines of text
		public bool commandBar = true; // the selection's commands as a text list instead of buttons
		public bool researchList = true; // the research tab as a text list instead of the tree
		public bool architectList = true; // the architect category's designators as a text list instead of buttons
		public bool snapWindows = true; // window positions and sizes on the interface's cell grid
		public bool oneTextSize = true; // vanilla's tiny, small, and medium text all in the small font, as on a terminal
		public bool iconInCursor = true; // a selected designator's icon drawn into the hardware cursor
		public WorldViewMode worldView = WorldViewMode.Flat; // the world as a flat glyph map, or vanilla's globe
		public Projection worldProjection = Projection.Equirectangular;
		public WorldCentering worldCentering = WorldCentering.PrimeMeridian;
		public bool worldLabels = true; // names of world objects and features on the flat world map
		public bool showMapLabels; // names under pawns, and stack counts and quality under things; off by default for a text-only map

		// Every setting back to its default, except the saved presets.
		public void ResetToDefaults()
		{
			var fresh = new ASCIIWorldSettings();
			foreach (System.Reflection.FieldInfo f in typeof(ASCIIWorldSettings).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
				if (f.Name != nameof(presets))
					f.SetValue(this, f.GetValue(fresh));
		}

		// The defaults, from the field initializers above, for loading settings that lack a value.
		private static readonly ASCIIWorldSettings Defaults = new ASCIIWorldSettings();

		public override void ExposeData()
		{
			base.ExposeData();
			Scribe_Values.Look(ref enabled, "enabled", Defaults.enabled);
			Scribe_Deep.Look(ref display, "display");
			Scribe_Collections.Look(ref presets, "presets", LookMode.Deep);
			Scribe_Values.Look(ref pixelPerfectZoom, "pixelPerfectZoom", Defaults.pixelPerfectZoom);
			Scribe_Values.Look(ref snapPawns, "snapPawns", Defaults.snapPawns);
			Scribe_Values.Look(ref creatureSizeThreshold, "creatureSizeThreshold", Defaults.creatureSizeThreshold);
			Scribe_Values.Look(ref blinkPeriod, "blinkPeriod", Defaults.blinkPeriod);
			Scribe_Values.Look(ref cellCycling, "cellCycling", Defaults.cellCycling);
			Scribe_Values.Look(ref showMotes, "showMotes", Defaults.showMotes);
			Scribe_Values.Look(ref cycleInterval, "cycleInterval", Defaults.cycleInterval);
			Scribe_Values.Look(ref showMapLabels, "showMapLabels", Defaults.showMapLabels);
			Scribe_Values.Look(ref themeWindows, "themeWindows", Defaults.themeWindows);
			Scribe_Values.Look(ref snapWindows, "snapWindows", Defaults.snapWindows);
			Scribe_Values.Look(ref oneTextSize, "oneTextSize", Defaults.oneTextSize);
			Scribe_Values.Look(ref iconInCursor, "iconInCursor", Defaults.iconInCursor);
			Scribe_Values.Look(ref statusLine, "statusLine", Defaults.statusLine);
			Scribe_Values.Look(ref architectList, "architectList", Defaults.architectList);
			Scribe_Values.Look(ref researchList, "researchList", Defaults.researchList);
			Scribe_Values.Look(ref commandBar, "commandBar", Defaults.commandBar);
			Scribe_Values.Look(ref colonistList, "colonistList", Defaults.colonistList);
			Scribe_Values.Look(ref messageLog, "messageLog", Defaults.messageLog);
			Scribe_Values.Look(ref worldView, "worldView", Defaults.worldView);
			Scribe_Values.Look(ref worldProjection, "worldProjection", Defaults.worldProjection);
			Scribe_Values.Look(ref worldCentering, "worldCentering", Defaults.worldCentering);
			Scribe_Values.Look(ref worldLabels, "worldLabels", Defaults.worldLabels);
			Scribe_Values.Look(ref windowText, "windowText", Defaults.windowText);
			Scribe_Values.Look(ref letteredMenus, "letteredMenus", Defaults.letteredMenus);
			if (Scribe.mode == LoadSaveMode.PostLoadInit)
			{
				display = display ?? new DisplayOptions();
				presets = presets ?? new List<DisplayOptions>();
			}
		}
	}

	// Steps an option through its values, for the cycling keys and the settings window.
	public static class Cycle
	{
		public static T Next<T>(T value) where T : struct, Enum
		{
			T[] values = (T[])Enum.GetValues(typeof(T));
			return values[(Array.IndexOf(values, value) + 1) % values.Length];
		}

		public static string NextDef<T>(string current) where T : Def
		{
			List<T> all = DefDatabase<T>.AllDefsListForReading;
			if (all.Count == 0)
				return current;
			int i = all.FindIndex(d => d.defName == current);
			return all[(i + 1) % all.Count].defName;
		}
	}
}
