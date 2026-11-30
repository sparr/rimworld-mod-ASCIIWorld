using System;
using System.Collections.Generic;
using System.Linq;
using ASCIIWorld.Core;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld.GameTests
{
	// Stage 4b and 4c for the flat world map: screenshots at each end of the zoom
	// range and in each projection, the screen-to-tile conversions against each other, and
	// clicks on a settlement and on an empty tile.
	public static class WorldTests
	{
		private static readonly System.Reflection.FieldInfo desiredAltitude = AccessTools.Field(typeof(WorldCameraDriver), "desiredAltitude");

		// The layer's tiles no cell shows, at the given zoom (degrees per cell) and projection, by
		// band of latitude (0-30, 30-60, 60-75, 75-90). A tile is shown when a cell near its
		// center (the cell holding the center, or one of the eight around it) shows it; a cell
		// farther away cannot, since cells show the tile nearest their center.
		private static int[] TilesWithNoCellByLatitude(PlanetLayer layer, Projection p, double degreesPerCell)
		{
			WorldView v = WorldView.Centered(p, 0, degreesPerCell, 0, 0);
			var best = FlatWorld.Featured(v, layer);
			var bands = new int[4];
			for (int t = 0; t < layer.TilesCount; t++)
			{
				Vector2 ll = layer.LongLatOf(t);
				(int dc, int dr) = v.NearestCell(ll.x, ll.y);
				bool shown = false;
				for (int i = 0; i < 9 && !shown; i++)
				{
					// The center cell first, then its neighbors.
					int k = (i + 4) % 9;
					var cell = v.LongLatAt(dc + k % 3 - 1, dr + k / 3 - 1);
					shown = cell != null && FlatWorld.TileAt(v, layer, best, cell.Value.lon, cell.Value.lat) == t;
				}
				if (!shown)
				{
					float lat = Mathf.Abs(ll.y);
					bands[lat < 30f ? 0 : lat < 60f ? 1 : lat < 75f ? 2 : 3]++;
				}
			}
			return bands;
		}

		private static void Altitude(float percent)
		{
			WorldCameraDriver cam = Find.WorldCameraDriver;
			float a = Mathf.Lerp(WorldCameraDriver.MinAltitude, 1100f, percent);
			cam.altitude = a;
			desiredAltitude.SetValue(cam, a);
		}

		private static Settlement Home() => Find.WorldObjects.Settlements.FirstOrDefault(s => s.Faction == Faction.OfPlayer);

		public static void Add(List<(string, Action, int)> steps)
		{
			steps.Add(("FlatWorldShows", () =>
			{
				ASCIIWorldMod.Settings.worldView = WorldViewMode.Flat;
				ASCIIWorldMod.Settings.worldProjection = Projection.Equirectangular;
				Find.WorldSelector.ClearSelection();
				if (Home() is Settlement home)
					Find.WorldCameraDriver.JumpTo(home.Tile);
				Altitude(0.5f);
			}, 20));
			// Zoomed all the way in, every tile has a cell to click, in each projection (equal-area:
			// below 75 degrees).
			foreach (Projection p in new[] { Projection.Equirectangular, Projection.EqualArea, Projection.Mollweide })
				steps.Add(("EveryTileSelectable_" + p, () =>
				{
					PlanetLayer layer = PlanetLayer.Selected;
					double finest = FlatWorld.Levels[FlatWorld.Levels.Length - 1];
					int[] bands = TilesWithNoCellByLatitude(layer, p, finest);
					// The equal-area projection flattens tiles beyond 75 degrees below any cell.
					int missing = p == Projection.EqualArea ? bands[0] + bands[1] + bands[2] : bands.Sum();
					Check.True(missing == 0, $"{missing} of {layer.TilesCount} tiles have no cell at {finest} degrees per cell in {p} (by latitude band: {string.Join(" ", bands)})");
				}, 0));
			steps.Add(("FlatWorldIsActive", () => Check.True(FlatWorld.Active, "the flat world map is not active in the world view"), 0));
			steps.Add(("Screenshot_m5-flat-world", () => Screenshot("m5-flat-world"), 3));
			steps.Add(("SettlementMapsBackToItsTile", () =>
			{
				Settlement home = Home();
				Check.True(home != null, "no player settlement");
				Vector2 ui = GenWorldUI.WorldToUIPosition(home.DrawPos);
				PlanetTile t = GenWorld.TileAt(new Vector2(ui.x, UI.screenHeight - ui.y));
				Check.True(t == home.Tile, $"the settlement at {home.Tile} is drawn at {ui}, whose tile is {t}");
			}, 0));
			steps.Add((null, () => Altitude(0f), 20));
			steps.Add(("Screenshot_m5-flat-world-in", () => Screenshot("m5-flat-world-in"), 3));
			// The terrain from cached chunk textures, and labels on the grid zoomed in.
			steps.Add(("WorldTerrainInChunks", () =>
			{
				Check.True(WorldChunks.Cached > 0, "no world chunks cached");
				Check.True(FlatWorld.LabelsDrawn > 0, "no labels drawn zoomed in near the home settlement");
			}, 0));
			steps.Add((null, () => Altitude(1f), 20));
			steps.Add(("Screenshot_m5-flat-world-out", () => Screenshot("m5-flat-world-out"), 3));
			foreach (Projection p in new[] { Projection.EqualArea, Projection.Mollweide })
			{
				steps.Add((null, () => ASCIIWorldMod.Settings.worldProjection = p, 4));
				steps.Add(("Screenshot_m5-flat-world-" + p.ToString().ToLowerInvariant(), () => Screenshot("m5-flat-world-" + p.ToString().ToLowerInvariant()), 3));
			}

			// Clicks, at the middle zoom.
			steps.Add((null, () =>
			{
				ASCIIWorldMod.Settings.worldProjection = Projection.Equirectangular;
				if (Home() is Settlement home)
					Find.WorldCameraDriver.JumpTo(home.Tile);
				Altitude(0.5f);
			}, 20));
			ClickTests.Click(steps, "WorldClickSelectsSettlement", () =>
			{
				Settlement home = Home();
				if (home == null)
					return null;
				Vector2 c = GenWorldUI.WorldToUIPosition(home.DrawPos);
				return new Rect(c.x - 1f, c.y - 1f, 2f, 2f);
			}, () => Check.True(Find.WorldSelector.IsSelected(Home()), $"selected: {string.Join(", ", Find.WorldSelector.SelectedObjects)}"));
			PlanetTile expected = PlanetTile.Invalid;
			ClickTests.Click(steps, "WorldClickSelectsTile", () =>
			{
				// Five cells left of the settlement: a tile with no world object on it.
				Vector2 c = GenWorldUI.WorldToUIPosition(Home().DrawPos) + new Vector2(-5f * Interface.UiGlyphs.CellSize, 0f);
				expected = FlatWorld.TileAtUI(c);
				return new Rect(c.x - 1f, c.y - 1f, 2f, 2f);
			}, () => Check.True(expected.Valid && Find.WorldSelector.SelectedTile == expected && Find.WorldSelector.NumSelectedObjects == 0,
				$"selected tile {Find.WorldSelector.SelectedTile}, expected {expected}; objects: {string.Join(", ", Find.WorldSelector.SelectedObjects)}"));
			steps.Add((null, () =>
			{
				Find.WorldSelector.ClearSelection();
				ASCIIWorldMod.Settings.worldView = WorldViewMode.Globe;
			}, 2));
		}

		private static void Screenshot(string name) => MapTests.Screenshot(name);
	}
}
