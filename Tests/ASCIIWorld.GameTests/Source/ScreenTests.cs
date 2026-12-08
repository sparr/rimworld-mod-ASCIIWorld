using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld.GameTests
{
	// Stage 4b: screenshots of the other main tabs and of the dialogs, so
	// their text and widgets can be checked by eye. Each opens with vanilla's own constructors.
	public static class ScreenTests
	{
		private static void Shot(List<(string, Action, int)> steps, string name, Action open, Action close, int wait = 8)
		{
			steps.Add(("Open_" + name, open, wait));
			steps.Add(("Screenshot_" + name, () => MapTests.Screenshot(name), 3));
			steps.Add((null, close, 3));
		}

		private static void Tab(List<(string, Action, int)> steps, string name, string button) =>
			Shot(steps, name, () => Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed(button), playSound: false),
				() => Find.MainTabsRoot.EscapeCurrentTab(playSound: false));

		private static void Dialog(List<(string, Action, int)> steps, string name, Func<Window> make) =>
			Shot(steps, name, () => Find.WindowStack.Add(make()), () =>
			{
				foreach (Window w in Find.WindowStack.Windows.Where(w => !(w is ImmediateWindow) && w.layer == WindowLayer.Dialog).ToList())
					Find.WindowStack.TryRemove(w, doCloseSound: false);
				// Caravan formation can open the world's route planner; back to the colony.
				if (Find.WorldRoutePlanner.Active)
					Find.WorldRoutePlanner.Stop();
				if (WorldRendererUtility.WorldSelected)
					CameraJumper.TryHideWorld();
			}, 10);

		public static void Add(List<(string, Action, int)> steps, Dictionary<string, Thing> spawned, Func<Map> map)
		{
			Pawn Colonist() => (Pawn)spawned["colonist"];
			// The icon table built through to the authored icons: a vanilla play setting's icon is a
			// glyph (another mod's def that throws must not stop the build).
			// A main button's icon is a glyph or gives way to the button's label (Vanilla Textures
			// Expanded gives vanilla's buttons icons); none reached the screen as a picture.
			steps.Add(("MainButtonIconsAreNotPictures", () =>
			{
				List<string> pictures = DefDatabase<MainButtonDef>.AllDefsListForReading
					.Where(d => d.Icon != null && Interface.Icons.Unmapped.Contains(d.Icon.name)).Select(d => $"{d.defName} ({d.Icon.name})").ToList();
				Check.True(pictures.Count == 0, "main buttons drawn with a picture: " + string.Join(", ", pictures));
			}, 0));
			steps.Add(("VanillaIconsAreGlyphs", () =>
				Check.True(Interface.Icons.TryLook(TexButton.ShowZones, Color.white, out _), "the zones toggle's icon has no glyph: " + Interface.Icons.Describe(TexButton.ShowZones, "UI/Buttons/ShowZones")), 0));
			Tab(steps, "m6-tab-quests", "Quests");
			Tab(steps, "m6-tab-factions", "Factions");
			Tab(steps, "m6-tab-menu", "Menu");

			Dialog(steps, "m6-dialog-caravan", () => new Dialog_FormCaravan(map()));
			Dialog(steps, "m6-dialog-trade", () =>
			{
				// An orbital trader passing the colony's map, as one arrives in play.
				TraderKindDef kind = DefDatabase<TraderKindDef>.AllDefsListForReading.First(t => t.orbital);
				var ship = new TradeShip(kind);
				map().passingShipManager.AddShip(ship);
				ship.GenerateThings();
				return new Dialog_Trade(Colonist(), ship);
			});
			Dialog(steps, "m6-dialog-infocard", () => new Dialog_InfoCard(spawned["rifle"]));
			// Tiny, small, and medium text in one window, all one size (Settings.oneTextSize).
			Dialog(steps, "m6-dialog-apparel", () => new Dialog_ManageApparelPolicies(Current.Game.outfitDatabase.DefaultOutfit()));

			// A crafting spot with a bill on it: its bills tab, then the bill's own dialog.
			Building_WorkTable bench = null;
			steps.Add(("Open_m6-tab-bills", () =>
			{
				IntVec3 at = CellFinder.RandomClosewalkCellNear(Colonist().Position + new IntVec3(4, 0, 0), map(), 4,
					c => c.Standable(map()) && c.GetFirstBuilding(map()) == null && c.GetFirstItem(map()) == null);
				bench = (Building_WorkTable)GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("CraftingSpot")), at, map());
				bench.SetFaction(Faction.OfPlayer);
				RecipeDef recipe = bench.def.AllRecipes.First(r => r.AvailableNow);
				bench.BillStack.AddBill(recipe.MakeNewBill());
				Find.Selector.ClearSelection();
				Find.Selector.Select(bench, playSound: false, forceDesignatorDeselect: false);
				Check.True(InspectPaneUtility.OpenTab(typeof(ITab_Bills)) != null, "the bills tab did not open");
			}, 8));
			steps.Add(("Screenshot_m6-tab-bills", () => MapTests.Screenshot("m6-tab-bills"), 3));
			Dialog(steps, "m6-dialog-bill", () => new Dialog_BillConfig((Bill_Production)bench.BillStack.Bills[0], bench.Position));

			// A shelf's storage settings.
			steps.Add(("Open_m6-tab-storage", () =>
			{
				IntVec3 at = CellFinder.RandomClosewalkCellNear(Colonist().Position + new IntVec3(-4, 0, 0), map(), 4,
					c => c.Standable(map()) && (c + IntVec3.East).Standable(map()) && c.GetFirstBuilding(map()) == null && (c + IntVec3.East).GetFirstBuilding(map()) == null);
				Thing shelf = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Shelf"), ThingDefOf.WoodLog), at, map(), Rot4.North);
				shelf.SetFaction(Faction.OfPlayer);
				Find.Selector.ClearSelection();
				Find.Selector.Select(shelf, playSound: false, forceDesignatorDeselect: false);
				Check.True(InspectPaneUtility.OpenTab(typeof(ITab_Storage)) != null, "the storage tab did not open");
			}, 8));
			steps.Add(("Screenshot_m6-tab-storage", () => MapTests.Screenshot("m6-tab-storage"), 3));
			steps.Add((null, () => Find.Selector.ClearSelection(), 3));

			// Many colonists: the colonist list stays within vanilla's widest bar.
			var crowd = new List<Pawn>();
			steps.Add(("Open_m6-colonists-many", () =>
			{
				for (int i = 0; i < 40; i++)
				{
					Pawn p = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
					GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(Colonist().Position, map(), 8), map());
					crowd.Add(p);
				}
				Find.ColonistBar.MarkColonistsDirty();
			}, 8));
			steps.Add(("ColonistListFitsManyColonists", () =>
			{
				List<Vector2> locs = Find.ColonistBar.DrawLocs;
				Vector2 size = Find.ColonistBar.Size;
				Check.True(locs.Count >= 41, $"{locs.Count} colonist lines");
				float min = locs.Min(l => l.x), max = locs.Max(l => l.x) + size.x;
				Check.True(min >= 260f - size.y && max <= UI.screenWidth - 260f + size.y, $"the colonist list spans {min} to {max} of {UI.screenWidth}");
			}, 1));
			steps.Add(("Screenshot_m6-colonists-many", () => MapTests.Screenshot("m6-colonists-many"), 3));
			steps.Add((null, () =>
			{
				foreach (Pawn p in crowd)
					p.Destroy();
				Find.ColonistBar.MarkColonistsDirty();
			}, 3));

			// Dev mode: its toolbar at the top center, with the colonist list below it.
			bool devWas = false;
			steps.Add(("Open_m4-devmode", () =>
			{
				devWas = Prefs.DevMode;
				Prefs.DevMode = true;
			}, 8));
			steps.Add(("ColonistListBelowDevToolbar", () =>
			{
				List<Vector2> locs = Find.ColonistBar.DrawLocs;
				Check.True(locs.Count > 0, "no colonist lines");
				float top = locs.Min(l => l.y);
				Check.True(top >= 28f, $"the colonist list starts at {top}, over dev mode's toolbar (3 to 28)");
			}, 1));
			steps.Add(("Screenshot_m4-devmode", () => MapTests.Screenshot("m4-devmode"), 3));
			steps.Add((null, () => Prefs.DevMode = devWas, 4));

			// A UI scale other than 1 (the main-button bar's buttons stay a row).
			float scaleWas = 1f;
			steps.Add(("Open_m4-uiscale-175", () =>
			{
				scaleWas = Prefs.UIScale;
				Prefs.UIScale = 1.75f;
			}, 8));
			steps.Add(("MainButtonsStayARowAtUiScale", () =>
			{
				List<Rect> lone = Interface.Chrome.LoneSubtleButtons.Where(r => r.y > UI.screenHeight - 40f).ToList();
				Check.True(lone.Count == 0, $"main-bar buttons drawn standing alone at UI scale {Prefs.UIScale}: {string.Join(", ", lone)}");
			}, 1));
			steps.Add(("Screenshot_m4-uiscale-175", () => MapTests.Screenshot("m4-uiscale-175"), 3));
			steps.Add((null, () => Prefs.UIScale = scaleWas, 8));
		}
	}
}
