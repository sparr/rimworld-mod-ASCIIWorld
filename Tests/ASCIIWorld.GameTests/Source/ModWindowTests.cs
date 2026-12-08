using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RimWorld;
using Verse;

namespace ASCIIWorld.GameTests
{
	// With other mods loaded (test.sh's COMPAT runs): every main tab, inspector tab on the
	// colonist and the shelf, and settings window that those mods add, each screenshotted with
	// ASCIIWorld on (mod-<kind>-<name>) and off (mod-<kind>-<name>-off), for comparing their
	// layout. A window that throws while opening fails its step; drawing errors show in the log.
	public static class ModWindowTests
	{
		private static bool Ours(ModContentPack p) =>
			p == null || p.IsOfficialMod || p.PackageId.StartsWith("sparr.asciiworld") || p.PackageId == "brrainz.harmony";

		private static bool OursType(Type t) =>
			t.Assembly == typeof(Pawn).Assembly || t.Assembly == typeof(ASCIIWorldMod).Assembly;

		public static bool Active => LoadedModManager.RunningMods.Any(p => !Ours(p));

		private static string Slug(string s) => Regex.Replace(s, "[^A-Za-z0-9]+", "-").Trim('-').ToLowerInvariant();

		private static void Close()
		{
			Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
			foreach (Window w in Find.WindowStack.Windows.Where(w => !(w is ImmediateWindow) && w.layer == WindowLayer.Dialog).ToList())
				Find.WindowStack.TryRemove(w, doCloseSound: false);
		}

		private static void SetEnabled(bool on)
		{
			ASCIIWorldMod.Settings.enabled = on;
			Glyphs.Apply();
		}

		// The window opened, its screenshot, then again with ASCIIWorld off. Every window the shot
		// opened is closed after it, whatever its layer: a mod's tab can open a free-standing
		// window (Facial Animation's editor) that would take later steps' clicks.
		private static void Shot(List<(string, Action, int)> steps, string name, Action open)
		{
			HashSet<Window> before = null;
			steps.Add(("ModWindow_" + name, () =>
			{
				Close();
				before = new HashSet<Window>(Find.WindowStack.Windows);
				open();
			}, 8));
			steps.Add((null, () => MapTests.Screenshot(name), 3));
			steps.Add((null, () => SetEnabled(false), 6));
			steps.Add((null, () => MapTests.Screenshot(name + "-off"), 3));
			steps.Add((null, () =>
			{
				SetEnabled(true);
				Close();
				foreach (Window w in Find.WindowStack.Windows.Where(w => !(w is ImmediateWindow) && !before.Contains(w)).ToList())
					Find.WindowStack.TryRemove(w, doCloseSound: false);
				// A tab can also leave a targeter, a designator, or a dev tool (Character Editor's
				// "select pawn" teleport tool) taking clicks on the map.
				Find.Targeter.StopTargeting();
				Find.DesignatorManager.Deselect();
				LudeonTK.DebugTools.curTool = null;
			}, 4));
		}

		public static void Add(List<(string, Action, int)> steps, Dictionary<string, Thing> spawned)
		{
			if (!Active)
				return;
			foreach (MainButtonDef b in DefDatabase<MainButtonDef>.AllDefs.Where(b => b.tabWindowClass != null && (!Ours(b.modContentPack) || !OursType(b.tabWindowClass))).ToList())
				Shot(steps, "mod-tab-" + Slug(b.defName), () => Find.MainTabsRoot.SetCurrentTab(b, playSound: false));
			// The scene is built after the steps are listed, so tabs come from the defs.
			foreach ((string key, ThingDef def) in new[] { ("colonist", ThingDefOf.Human), ("shelf", DefDatabase<ThingDef>.GetNamed("Shelf")) })
			{
				foreach (InspectTabBase tab in (def.inspectorTabsResolved ?? new List<InspectTabBase>()).Where(x => !OursType(x.GetType())).ToList())
				{
					Type type = tab.GetType();
					Shot(steps, "mod-itab-" + key + "-" + Slug(type.Name), () =>
					{
						Find.Selector.ClearSelection();
						Find.Selector.Select(spawned[key], playSound: false, forceDesignatorDeselect: false);
						Check.True(InspectPaneUtility.OpenTab(type) != null, type.Name + " did not open");
					});
				}
			}
			foreach (Mod m in LoadedModManager.ModHandles.Where(m => !Ours(m.Content) && !m.SettingsCategory().NullOrEmpty()).ToList())
				Shot(steps, "mod-settings-" + Slug(m.Content.PackageId), () => Find.WindowStack.Add(new Dialog_ModSettings(m)));
			steps.Add((null, () => { Find.Selector.ClearSelection(); Close(); }, 3));
		}
	}
}
