using System.Collections.Generic;
using System.IO;
using System.Linq;
using ASCIIWorld.Core;
using RimWorld;
using Verse;

namespace ASCIIWorld.GameTests
{
	// Stage 4a: the mod is loaded, checked once all startup work is done.
	[StaticConstructorOnStartup]
	public static class StartupTests
	{
		static StartupTests()
		{
			if (!Runner.Enabled)
				return;
			LongEventHandler.ExecuteWhenFinished(RunAll);
		}

		public static bool OnlyOutsideErrors;

		private const string DuplicatePrefix = "Tried loading mod with the same packageId multiple times: ";

		// A duplicate the test launch did not make: another installed copy of the mod is a real
		// folder in the game's Mods/, where the launch only adds links (the game ignores the
		// second copy). Copies of a game install can carry mods installed there for play.
		private static bool DuplicateFromOutside(string error)
		{
			if (!error.StartsWith(DuplicatePrefix))
				return false;
			string id = error.Substring(DuplicatePrefix.Length).Split(' ')[0].TrimEnd('.').ToLowerInvariant();
			return ModLister.AllInstalledMods.Any(m => m.PackageIdNonUnique == id && m.RootDir != null
				&& (m.RootDir.Attributes & FileAttributes.ReparsePoint) == 0
				&& m.RootDir.Parent != null && m.RootDir.Parent.Name == "Mods");
		}

		private static void RunAll()
		{
			// Nothing logged an error while the game loaded (with ASCIIWorld and Harmony active).
			Runner.Run("4a", "NoErrorsAtStartup", () =>
			{
				List<string> all = Log.Messages.Where(m => m.type == LogMessageType.Error).Select(m => m.text.Split('\n')[0]).Distinct().ToList();
				List<string> errors = all.Where(e => !DuplicateFromOutside(e)).Take(5).ToList();
				// The debug log opens on the errors this leaves out; the map tests close it so it does
				// not cover their screenshots (there is no window stack yet here).
				OnlyOutsideErrors = errors.Count == 0 && all.Count > 0;
				Check.True(errors.Count == 0, "errors: " + string.Join(" | ", errors));
			});
			Runner.Run("4a", "GlyphsReady", () =>
			{
				Check.True(Glyphs.Ready, "Glyphs not ready (atlas or classifier missing)");
				Check.True(Glyphs.Atlas.Texture.width == Glyphs.Atlas.CellPixels * 16, $"atlas is {Glyphs.Atlas.Texture.width} px wide for {Glyphs.Atlas.CellPixels} px cells");
			});
			Runner.Run("4a", "PatchesApplied", () =>
			{
				Check.True(Patches.PatchedPrint > 0, "no Print methods patched");
				Check.True(Patches.PatchedDynamic > 0, "no DynamicDrawPhaseAt methods patched");
				Check.True(Patches.PatchedLayers > 0, "no DrawLayer methods patched");
				Check.True(Patcher.Failures.Count == 0, "not patched: " + string.Join(", ", Patcher.Failures));
			});
			Runner.Run("4a", "RuleDefsLoaded", () =>
			{
				Check.True(DefDatabase<GlyphRuleDef>.DefCount > 100, $"{DefDatabase<GlyphRuleDef>.DefCount} glyph rules");
				Check.True(DefDatabase<ColorRuleDef>.DefCount > 10, $"{DefDatabase<ColorRuleDef>.DefCount} color rules");
				Check.True(DefDatabase<PaletteDef>.DefCount >= 4, $"{DefDatabase<PaletteDef>.DefCount} palettes");
			});
			Runner.Run("4a", "EveryFontSetAtlasExists", () =>
			{
				foreach (FontSetDef set in DefDatabase<FontSetDef>.AllDefsListForReading)
				{
					Check.True(set.ResolvePath(set.text.path) != null, $"{set.defName}: {set.text.path} not found");
					foreach (FontSquareRef s in set.squares)
						Check.True(set.ResolvePath(s.path) != null, $"{set.defName}: {s.path} not found");
				}
			});
			Runner.Run("4a", "NoCoreDefFallsBack", () =>
			{
				var fallbacks = DefDatabase<ThingDef>.AllDefsListForReading.Cast<Def>()
					.Concat(DefDatabase<TerrainDef>.AllDefsListForReading)
					.Where(d => d.modContentPack != null && d.modContentPack.IsCoreMod)
					.Where(d => Glyphs.SpecFor(d).Fallback)
					.Select(d => d.defName)
					.ToList();
				Check.True(fallbacks.Count == 0, "fallbacks: " + string.Join(", ", fallbacks));
			});
			Runner.Run("4a", "GeneratedDefsClassified", () =>
			{
				// Blueprints, frames, corpses, and minified things are generated at runtime, not in XML.
				foreach (string prefix in new[] { "Blueprint_", "Frame_", "Corpse_" })
				{
					ThingDef d = DefDatabase<ThingDef>.AllDefsListForReading.FirstOrDefault(x => x.defName.StartsWith(prefix));
					Check.True(d != null, $"no {prefix} def");
					Check.True(!Glyphs.SpecFor(d).Fallback, $"{d.defName} falls back");
				}
			});
			Runner.Run("4a", "UiFontsReplaced", () =>
			{
				// The default font set's UI fonts, from the AssetBundle (1.6 needs it; 1.7 may fall back to the TTFs).
				var fonts = (UnityEngine.Font[])HarmonyLib.AccessTools.Field(typeof(Text), "fonts").GetValue(null);
				Check.Equal(ASCIIWorld.ASCIIWorldMod.Settings.oneTextSize ? "VGA_Small|VGA_Small|VGA_Small" : "VGA_Tiny|VGA_Small|VGA_Medium", string.Join("|", fonts.Select(f => f?.name)), "Verse.Text fonts");
				Check.True(Text.fontStyles[1].font == fonts[1], "the Small label style does not use the Small font");
				Log.Message($"[ASCIIWorld.GameTests] UI fonts loaded from: {UiFonts.LastSource}");
#if !RIMWORLD_1_7
				Check.Equal("AssetBundle", UiFonts.LastSource, "1.6 UI font source");
#endif
			});
			Runner.Run("4a", "GlyphExtensionWins", () =>
			{
				GlyphSpec beer = Glyphs.SpecFor(DefDatabase<ThingDef>.GetNamed("Beer"));
				Check.Equal('Ω', beer.Glyph, "beer's glyph, from Patches/GlyphExtension.xml");
				Check.Equal('O', beer.Ascii, "beer's ASCII glyph");
				Check.Equal("GlyphExtension", beer.FgRule, "the rule beer's color comes from");
			});
			Runner.Run("4a", "NoModLogProblemsAtStartup", () =>
			{
				var problems = Runner.ModLogProblems();
				Check.True(problems.Count == 0, string.Join("\n", problems));
			});
			if (!GenCommandLine.CommandLineArgPassed("quicktest"))
				MainMenuShot.Begin();
		}
	}
}
