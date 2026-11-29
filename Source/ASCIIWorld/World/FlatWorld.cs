using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ASCIIWorld.Core;
using ASCIIWorld.Interface;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// The flat world map: the selected planet layer projected onto the
	// interface's cell grid, one tile glyph per cell, with world objects, paths, the selection,
	// and the mouse tile over it. The view follows vanilla's world camera: its center is the
	// point the camera looks at, and its zoom level comes from the camera's altitude, so
	// vanilla's panning, zoom, and jumps all move the flat map. Vanilla's hit tests go through
	// the two conversions patched here (tile under a screen point, and screen point of a world
	// position), so selection, box selection, targeting, and the inspect pane work on it.
	public static class FlatWorld
	{
		// Degrees of projected map per cell, from zoomed out to zoomed in.
		public static readonly double[] Levels = { 3.0, 2.0, 1.5, 1.0, 0.75, 0.5, 0.35 };

		private static readonly FieldInfo routePaths = AccessTools.Field(typeof(WorldRoutePlanner), "paths");

		public static bool Active =>
			GlyphsState.Active && ASCIIWorldMod.Settings.worldView == WorldViewMode.Flat
			&& (Current.ProgramState == ProgramState.Playing || Current.ProgramState == ProgramState.Entry && Find.World != null)
			&& WorldRendererUtility.WorldSelected && UiGlyphs.Ready;

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(WorldInterface), nameof(WorldInterface.WorldInterfaceOnGUI)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(WorldInterfaceOnGUIPrefix)));
			harmony.Patch(AccessTools.Method(typeof(WorldRenderer), nameof(WorldRenderer.DrawWorldLayers)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(SkipWhenActive)));
			harmony.Patch(AccessTools.Method(typeof(ExpandableWorldObjectsUtility), nameof(ExpandableWorldObjectsUtility.ExpandableWorldObjectsOnGUI)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(SkipWhenActive)));
			harmony.Patch(AccessTools.Method(typeof(GenWorldUI), nameof(GenWorldUI.WorldToUIPosition)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(WorldToUIPositionPrefix)));
			harmony.Patch(AccessTools.Method(typeof(GenWorldUI), nameof(GenWorldUI.CurUITileSize)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(CurUITileSizePrefix)));
			harmony.Patch(AccessTools.Method(typeof(GenWorld), nameof(GenWorld.TileAt)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(TileAtPrefix)));
			harmony.Patch(AccessTools.Method(typeof(WorldRendererUtility), nameof(WorldRendererUtility.HiddenBehindTerrainNow)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(HiddenBehindTerrainPrefix)));
			harmony.Patch(AccessTools.Method(typeof(GenWorldUI), nameof(GenWorldUI.WorldObjectsUnderMouse)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(WorldObjectsUnderMousePrefix)));
			harmony.Patch(AccessTools.Method(typeof(WorldObjectSelectionUtility), nameof(WorldObjectSelectionUtility.DistanceToMouse)),
				prefix: new HarmonyMethod(typeof(FlatWorld), nameof(DistanceToMousePrefix)));
		}

		private static float Cell => UiGlyphs.CellSize;

		public static bool SkipWhenActive() => !Active;

		// The current view, computed once per frame.
		private static int viewFrame = -1;
		private static WorldView view;
		private static int cols, rows, col0, row0;
		public static int Level { get; private set; }

		public static WorldView View
		{
			get
			{
				if (viewFrame != Time.frameCount)
				{
					viewFrame = Time.frameCount;
					WorldCameraDriver cam = Find.WorldCameraDriver;
					Vector2 look = TileLookup.LongLat(cam.CurrentlyLookingAtPointOnSphere);
					Level = Mathf.Clamp(Mathf.RoundToInt((1f - cam.AltitudePercent) * (Levels.Length - 1)), 0, Levels.Length - 1);
					double meridian = 0;
					if (ASCIIWorldMod.Settings.worldCentering == WorldCentering.Selection)
					{
						PlanetTile t = Find.WorldSelector.FirstSelectedObject?.Tile ?? Find.WorldSelector.SelectedTile;
						if (t.Valid)
							meridian = t.Layer.LongLatOf(t).x;
					}
					view = WorldView.Centered(ASCIIWorldMod.Settings.worldProjection, meridian, Levels[Level], look.x, look.y);
					float cell = Cell;
					cols = Mathf.CeilToInt(UI.screenWidth / cell);
					rows = Mathf.CeilToInt((UI.screenHeight - UiGlyphs.OriginY) / cell) + 1;
					col0 = cols / 2;
					row0 = rows / 2;
				}
				return view;
			}
		}

		// A cell's screen rect, from its offset to the center cell.
		private static Rect CellRect(int dc, int dr)
		{
			float cell = Cell;
			return new Rect((col0 + dc) * cell, UiGlyphs.OriginY + (row0 + dr) * cell - cell, cell, cell);
		}

		// The cell offset under a UI position (top left origin).
		private static (int dc, int dr) CellAt(Vector2 ui)
		{
			float cell = Cell;
			return (Mathf.FloorToInt(ui.x / cell) - col0, Mathf.FloorToInt((ui.y - UiGlyphs.OriginY + cell) / cell) - row0);
		}

		// Tiles per projected cell, cached by the cell's place in the plane, so panning only
		// looks up the cells it uncovers.
		private static readonly Dictionary<(long, long), int> tileCache = new Dictionary<(long, long), int>();
		private static (Projection, double, double, PlanetLayer) cacheKey;

		private static int TileIn(int dc, int dr)
		{
			WorldView v = View;
			PlanetLayer layer = PlanetLayer.Selected;
			var key = (v.Projection, v.CentralMeridian, v.DegreesPerCell, layer);
			if (!cacheKey.Equals(key))
			{
				tileCache.Clear();
				cacheKey = key;
			}
			(long, long) plane = v.PlaneCell(dc, dr);
			if (!tileCache.TryGetValue(plane, out int tile))
			{
				var ll = v.LongLatAt(dc, dr);
				tile = ll == null || layer == null ? -1 : TileLookup.For(layer).Nearest(ll.Value.lon, ll.Value.lat);
				tileCache[plane] = tile;
			}
			return tile;
		}

		// A cell covers several tiles when zoomed out; one holding a world object stands for the
		// object's tile, since that is what it shows.
		public static PlanetTile TileAtUI(Vector2 ui)
		{
			(int dc, int dr) = CellAt(ui);
			List<WorldObject> here = ObjectsIn(dc, dr);
			if (here != null && here.Count > 0)
				return here[0].Tile;
			int t = TileIn(dc, dr);
			return t < 0 ? PlanetTile.Invalid : new PlanetTile(t, PlanetLayer.Selected);
		}

		// The selected layer's selectable world objects by cell, rebuilt each frame.
		private static readonly Dictionary<(int, int), List<WorldObject>> objectCells = new Dictionary<(int, int), List<WorldObject>>();
		private static int objectsFrame = -1;

		private static List<WorldObject> ObjectsIn(int dc, int dr)
		{
			if (objectsFrame != Time.frameCount)
			{
				objectsFrame = Time.frameCount;
				foreach (List<WorldObject> l in objectCells.Values)
					l.Clear();
				PlanetLayer layer = PlanetLayer.Selected;
				foreach (WorldObject o in Find.WorldObjects.AllWorldObjects)
				{
					if (!o.Tile.Valid || o.Tile.Layer != layer || !o.SelectableNow)
						continue;
					(int, int) c = CellOfTile(o.Tile);
					if (!objectCells.TryGetValue(c, out List<WorldObject> l))
						objectCells[c] = l = new List<WorldObject>();
					// Caravans first, as vanilla prefers them under the mouse.
					if (o is Caravan)
						l.Insert(0, o);
					else
						l.Add(o);
				}
			}
			return objectCells.TryGetValue((dc, dr), out List<WorldObject> list) ? list : null;
		}

		public static bool WorldObjectsUnderMousePrefix(Vector2 mousePos, ref List<WorldObject> __result)
		{
			if (!Active)
				return true;
			(int dc, int dr) = CellAt(new Vector2(mousePos.x, UI.screenHeight - mousePos.y));
			List<WorldObject> here = ObjectsIn(dc, dr);
			__result = here != null ? new List<WorldObject>(here) : new List<WorldObject>();
			return false;
		}

		private static (int dc, int dr) CellOfTile(PlanetTile tile)
		{
			Vector2 ll = tile.Layer.LongLatOf(tile);
			(double c, double r) = View.CellOf(ll.x, ll.y);
			return ((int)System.Math.Round(c), (int)System.Math.Round(r));
		}

		private static bool OnScreen(int dc, int dr) =>
			col0 + dc >= 0 && col0 + dc < cols && row0 + dr >= 0 && row0 + dr <= rows;

		public static bool WorldInterfaceOnGUIPrefix()
		{
			if (Active && Event.current.type == EventType.Repaint)
				Draw();
			return true;
		}

		private static void Draw()
		{
			WorldView v = View;
			PlanetLayer layer = PlanetLayer.Selected;
			if (layer == null)
			{
				UiGlyphs.Fill(new Rect(0f, 0f, UI.screenWidth, UI.screenHeight), Glyphs.BackgroundColor);
				return;
			}
			DrawTerrainCells(layer);
			// The selected tile and the tile under the mouse, over the terrain.
			PlanetTile selected = Find.WorldSelector.SelectedTile;
			if (selected.Valid && selected.Layer == layer)
				Highlight(CellOfTile(selected), layer, Theme.ButtonDown);
			PlanetTile mouse = TileAtUI(UI.MousePositionOnUIInverted);
			if (mouse.Valid && mouse != selected)
				Highlight(CellAt(UI.MousePositionOnUIInverted), layer, Theme.ButtonOver);
			DrawPaths(layer);
			DrawWorldObjects(layer);
		}

		private static void Highlight((int dc, int dr) cell, PlanetLayer layer, Color bg)
		{
			if (!OnScreen(cell.dc, cell.dr))
				return;
			int t = TileIn(cell.dc, cell.dr);
			if (t < 0)
				return;
			Rect r = CellRect(cell.dc, cell.dr);
			Look look = WorldGlyphs.For(layer, t);
			UiGlyphs.Fill(r, bg);
			UiGlyphs.SquareCode(r, look.Code, look.Fg);
		}

		// One glyph per cell through IMGUI, about 3 ms of CPU a frame for a 1920 by 1080 screen
		// (one mesh for the whole terrain drew wrong colors and no glyphs in Waylith's IMGUI pass).
		private static void DrawTerrainCells(PlanetLayer layer)
		{
			UiGlyphs.Fill(new Rect(0f, 0f, UI.screenWidth, UI.screenHeight), Glyphs.BackgroundColor);
			Color32 ground = Glyphs.BackgroundColor;
			for (int dr = -row0; dr <= rows - row0; dr++)
				for (int dc = -col0; dc < cols - col0; dc++)
				{
					int t = TileIn(dc, dr);
					if (t < 0)
						continue;
					Rect r = CellRect(dc, dr);
					Look look = WorldGlyphs.For(layer, t);
					if (look.Bg.r != ground.r || look.Bg.g != ground.g || look.Bg.b != ground.b)
						UiGlyphs.Fill(r, look.Bg);
					UiGlyphs.SquareCode(r, look.Code, look.Fg);
				}
		}

		private static void Trail(WorldPath path, PlanetLayer layer, Color color)
		{
			if (path == null || !path.Found)
				return;
			char dot = UiGlyphs.LineDrawing ? '·' : '.';
			foreach (PlanetTile t in path.NodesReversed)
			{
				if (t.Layer != layer)
					continue;
				(int dc, int dr) = CellOfTile(t);
				if (!OnScreen(dc, dr))
					continue;
				Rect r = CellRect(dc, dr);
				UiGlyphs.Fill(r, Glyphs.BackgroundColor);
				UiGlyphs.Square(r, dot, color);
			}
		}

		private static void DrawPaths(PlanetLayer layer)
		{
			Color yellow = Glyphs.Literal("Yellow", "F0DC50");
			foreach (WorldObject o in Find.WorldSelector.SelectedObjects)
				if (o is Caravan c && c.pather != null && c.pather.Moving)
					Trail(c.pather.curPath, layer, yellow);
			WorldRoutePlanner planner = Find.WorldRoutePlanner;
			if (planner.Active && routePaths.GetValue(planner) is List<WorldPath> paths)
			{
				Color cyan = Glyphs.Literal("LightCyan", "64DCDC");
				foreach (WorldPath p in paths)
					Trail(p, layer, cyan);
				foreach (RoutePlannerWaypoint w in planner.waypoints)
				{
					(int dc, int dr) = CellOfTile(w.Tile);
					if (OnScreen(dc, dr))
						UiGlyphs.Square(CellRect(dc, dr), 'X', cyan);
				}
			}
		}

		// Settlements are @ in their faction's color, caravans &, sites ?, and other
		// objects their label's initial.
		public static (char glyph, Color color) GlyphFor(WorldObject o)
		{
			Color color = o.Faction == null ? (Color)Glyphs.Literal("LightGray", "B4B4B4")
				: o.Faction.IsPlayer ? (Color)Glyphs.Literal("White", "FFFFFF")
				: Glyphs.FromGame(o.Faction.Color);
			switch (o)
			{
				case Settlement _:
					return ('@', color);
				case Caravan _:
					return ('&', color);
				case DestroyedSettlement _:
					return ('%', Glyphs.Literal("DarkGray", "6E6E6E"));
				case Site _:
					return ('?', Glyphs.Literal("Yellow", "F0DC50"));
			}
			string label = o.LabelShortCap ?? o.def?.label ?? "?";
			return (label.Length > 0 ? label[0] : '?', color);
		}

		private static void DrawWorldObjects(PlanetLayer layer)
		{
			foreach (WorldObject o in Find.WorldObjects.AllWorldObjects)
			{
				if (!o.Tile.Valid || o.Tile.Layer != layer || !o.SelectableNow)
					continue;
				(int dc, int dr) = CellOfTile(o.Tile);
				if (!OnScreen(dc, dr))
					continue;
				Rect r = CellRect(dc, dr);
				(char glyph, Color color) = GlyphFor(o);
				UiGlyphs.Fill(r, Find.WorldSelector.IsSelected(o) ? Theme.ButtonDown : (Color)Glyphs.BackgroundColor);
				UiGlyphs.Square(r, glyph, color);
			}
		}

		public static bool WorldToUIPositionPrefix(Vector3 worldLoc, ref Vector2 __result)
		{
			if (!Active)
				return true;
			Vector2 ll = TileLookup.LongLat(worldLoc);
			(double c, double r) = View.CellOf(ll.x, ll.y);
			Rect cell = CellRect((int)System.Math.Round(c), (int)System.Math.Round(r));
			__result = cell.center;
			return false;
		}

		public static bool CurUITileSizePrefix(ref float __result)
		{
			if (!Active)
				return true;
			__result = Cell;
			return false;
		}

		// Clicks: the tile in the cell under the point (vanilla passes UI coordinates with the
		// origin at the bottom left), or the world object drawn there.
		public static bool TileAtPrefix(Vector2 clickPos, bool snapToExpandableWorldObjects, ref PlanetTile __result)
		{
			if (!Active)
				return true;
			var ui = new Vector2(clickPos.x, UI.screenHeight - clickPos.y);
			__result = TileAtUI(ui);
			return false;
		}

		public static bool HiddenBehindTerrainPrefix(ref bool __result)
		{
			if (!Active)
				return true;
			__result = false;
			return false;
		}

		// Vanilla measures how close a world object is to the mouse on the globe; here, none for
		// an object in the cell under the mouse, and otherwise from the center of that cell.
		public static bool DistanceToMousePrefix(WorldObject o, Vector2 mousePos, ref float __result)
		{
			if (!Active)
				return true;
			(int dc, int dr) = CellAt(new Vector2(mousePos.x, UI.screenHeight - mousePos.y));
			if (o.Tile.Valid && o.Tile.Layer == PlanetLayer.Selected && CellOfTile(o.Tile) == (dc, dr))
			{
				__result = 0f;
				return false;
			}
			var ll = View.LongLatAt(dc, dr);
			__result = ll == null ? float.MaxValue : Vector3.Distance(o.DrawPos.magnitude * TileLookup.Direction(ll.Value.lon, ll.Value.lat), o.DrawPos);
			return false;
		}
	}
}
