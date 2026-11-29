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
		// Degrees per cell at each zoom step. The finest is fine enough that every tile shows in
		// some cell (a tile is about 0.3 degrees across), except near the poles in the equal-area
		// projection, which flattens tiles there below any practical cell (WorldTests).
		public static readonly double[] Levels = { 3.0, 2.0, 1.5, 1.0, 0.75, 0.5, 0.35, 0.25, 0.15, 0.08 };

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
				featured = layer == null ? null : Featured(v, layer);
			}
			(long, long) plane = v.PlaneCell(dc, dr);
			if (!tileCache.TryGetValue(plane, out int tile))
			{
				var ll = v.LongLatAt(dc, dr);
				tile = ll == null || layer == null ? -1 : TileAt(v, layer, featured, ll.Value.lon, ll.Value.lat);
				tileCache[plane] = tile;
			}
			return tile;
		}

		// The tile a cell centered at lon, lat shows: the most featured tile whose center is in
		// the cell (a road, then a river), or else the tile nearest the cell's center.
		// Settlements and other world objects are drawn over the terrain in their own tile's cell.
		private static int TileAt(WorldView v, PlanetLayer layer, Dictionary<(long, long), (int tile, int score, double dist)> best, double lon, double lat)
		{
			if (best != null && best.TryGetValue(PlaneKey(v, lon, lat), out var b))
				return b.tile;
			return TileLookup.For(layer).Nearest(lon, lat);
		}

		private static Dictionary<(long, long), (int tile, int score, double dist)> featured;

		// A point's cell in the projected plane, wrapped as WorldView.LongLatAt wraps.
		private static (long, long) PlaneKey(WorldView v, double lon, double lat)
		{
			double l = lon - v.CentralMeridian;
			l = ((l + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
			(double x, double y) = WorldProjection.Forward(v.Projection, l, lat);
			return ((long)System.Math.Round(x / v.DegreesPerCell), (long)System.Math.Round(y / v.DegreesPerCell));
		}

		// Roads rank above rivers, and larger ones above smaller, so that zoomed out, when one
		// cell covers several tiles, roads and rivers stay unbroken.
		private static int FeatureScore(Tile tile)
		{
			if (!(tile is SurfaceTile s))
				return 0;
			int score = 0;
			if (s.Roads != null)
				foreach (SurfaceTile.RoadLink link in s.Roads)
					if (link.road != null)
						score = Mathf.Max(score, 2000 + link.road.priority);
			if (score == 0 && s.Rivers != null)
				foreach (SurfaceTile.RiverLink link in s.Rivers)
					if (link.river != null)
						score = Mathf.Max(score, 1000 + Mathf.RoundToInt(link.river.widthOnWorld * 100f));
			return score;
		}

		// The best featured tile of each cell that holds one, nearest the cell's center among equals.
		private static Dictionary<(long, long), (int tile, int score, double dist)> Featured(WorldView v, PlanetLayer layer)
		{
			var best = new Dictionary<(long, long), (int, int, double)>();
			double dpc = v.DegreesPerCell;
			for (int t = 0; t < layer.TilesCount; t++)
			{
				int score = FeatureScore(layer[t]);
				if (score == 0)
					continue;
				Vector2 ll = layer.LongLatOf(t);
				double l = ll.x - v.CentralMeridian;
				l = ((l + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
				(double x, double y) = WorldProjection.Forward(v.Projection, l, ll.y);
				var key = ((long)System.Math.Round(x / dpc), (long)System.Math.Round(y / dpc));
				double dx = x / dpc - key.Item1, dy = y / dpc - key.Item2, dist = dx * dx + dy * dy;
				if (!best.TryGetValue(key, out var b) || score > b.Item2 || score == b.Item2 && dist < b.Item3)
					best[key] = (t, score, dist);
			}
			return best;
		}

		// For the tests: the layer's tiles no cell shows, at the given zoom (degrees per cell) and
		// projection, by band of latitude (0-30, 30-60, 60-75, 75-90). A tile is shown when a cell
		// near its center (the cell holding the center, or one of the eight around it) shows it;
		// a cell farther away cannot, since cells show the tile nearest their center.
		public static int[] TilesWithNoCellByLatitude(PlanetLayer layer, Projection p, double degreesPerCell)
		{
			WorldView v = WorldView.Centered(p, 0, degreesPerCell, 0, 0);
			var best = Featured(v, layer);
			var bands = new int[4];
			for (int t = 0; t < layer.TilesCount; t++)
			{
				Vector2 ll = layer.LongLatOf(t);
				(double c, double r) = v.CellOf(ll.x, ll.y);
				int dc = (int)System.Math.Round(c), dr = (int)System.Math.Round(r);
				bool shown = false;
				for (int i = 0; i < 9 && !shown; i++)
				{
					// The center cell first, then its neighbors.
					int k = (i + 4) % 9;
					var cell = v.LongLatAt(dc + k % 3 - 1, dr + k / 3 - 1);
					shown = cell != null && TileAt(v, layer, best, cell.Value.lon, cell.Value.lat) == t;
				}
				if (!shown)
				{
					float lat = Mathf.Abs(ll.y);
					bands[lat < 30f ? 0 : lat < 60f ? 1 : lat < 75f ? 2 : 3]++;
				}
			}
			return bands;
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
			// The selected tile and the tile under the mouse are highlighted in every cell that
			// shows them, so the projection's stretching of a tile's neighborhood is visible.
			PlanetTile selected = Find.WorldSelector.SelectedTile;
			int selectedId = selected.Valid && selected.Layer == layer ? selected.tileId : -1;
			PlanetTile mouse = TileAtUI(UI.MousePositionOnUIInverted);
			int mouseId = mouse.Valid && mouse.Layer == layer && mouse != selected ? mouse.tileId : -1;
			DrawTerrainCells(layer, selectedId, mouseId);
			DrawPaths(layer);
			DrawWorldObjects(layer);
			if (ASCIIWorldMod.Settings.worldLabels)
				DrawLabels(layer);
		}

		// The zoom (degrees per cell) from which world objects' names show: the fourth level in
		// from the closest, where settlements are far enough apart for their names.
		public const double ObjectLabelDegrees = 0.35;

		private static readonly List<Rect> placedLabels = new List<Rect>();

		// Labels drawn in the last repaint, for the tests.
		public static int LabelsDrawn { get; private set; }

		// Labels on the grid, in text glyphs over a backdrop, none overlapping another or a world
		// object: the names of settlements and other labeled world objects beside their glyphs,
		// zoomed in from ObjectLabelDegrees a cell, and then the names of world features (seas, mountain
		// ranges, regions) centered on them, while the feature spans at least the name's width
		// and less than about two screens.
		private static void DrawLabels(PlanetLayer layer)
		{
			placedLabels.Clear();
			LabelsDrawn = 0;
			float cell = Cell, w = cell / 2f;
			WorldView v = View;
			var objects = new List<(WorldObject o, int dc, int dr)>();
			foreach (WorldObject o in Find.WorldObjects.AllWorldObjects)
			{
				if (!o.Tile.Valid || o.Tile.Layer != layer || !o.SelectableNow)
					continue;
				(int dc, int dr) = CellOfTile(o.Tile);
				if (!OnScreen(dc, dr))
					continue;
				objects.Add((o, dc, dr));
				placedLabels.Add(CellRect(dc, dr));
			}
			if (v.DegreesPerCell <= ObjectLabelDegrees)
			{
				foreach ((WorldObject o, int dc, int dr) in objects)
				{
					string label = o.LabelCap;
					if (label.NullOrEmpty() || o is Caravan)
						continue;
					Rect r = CellRect(dc, dr);
					var rect = new Rect(r.xMax, r.y, label.Length * w, cell);
					if (Overlaps(rect))
						continue;
					placedLabels.Add(rect);
					LabelsDrawn++;
					GridText.Row(rect.xMax, rect.y, label, o.Faction != null ? (Color)Glyphs.FromGame(o.Faction.Color) : Color.white);
				}
			}
			float degreesPerTile = layer.AverageTileSize / Mathf.Max(1f, layer.Radius) * Mathf.Rad2Deg;
			foreach (WorldFeature f in Find.WorldFeatures.features)
			{
				if (f.layer != layer || f.name.NullOrEmpty())
					continue;
				float span = (float)(f.maxDrawSizeInTiles * degreesPerTile / v.DegreesPerCell);
				string label = f.name;
				if (span < label.Length / 2f || span > 2f * cols)
					continue;
				Vector2 ll = TileLookup.LongLat(f.drawCenter);
				(double c, double r0) = v.CellOf(ll.x, ll.y);
				int dc = (int)System.Math.Round(c), dr = (int)System.Math.Round(r0);
				if (!OnScreen(dc, dr))
					continue;
				Rect at = CellRect(dc, dr);
				float x = Mathf.Round((at.center.x - label.Length * w / 2f) / w) * w;
				var rect = new Rect(x, at.y, label.Length * w, cell);
				if (Overlaps(rect))
					continue;
				placedLabels.Add(rect);
				LabelsDrawn++;
				GridText.Row(rect.xMax, rect.y, label, Glyphs.Literal("LightGray", "BEBEBE"));
			}
		}

		private static bool Overlaps(Rect r)
		{
			if (r.x < 0f || r.xMax > UI.screenWidth)
				return true;
			foreach (Rect p in placedLabels)
				if (p.Overlaps(r))
					return true;
			// A label partly under a window (the inspect pane, a page's panels) would show only
			// the letters beyond its edge, so it is left out. Windows with no background (the
			// full-screen pages) do not hide the map.
			foreach (Window win in Find.WindowStack.Windows)
				if (win.doWindowBackground && !(win is ImmediateWindow) && win.windowRect.Overlaps(r))
					return true;
			return false;
		}

		// The terrain in cached chunk textures (WorldChunks), one draw per visible chunk; cells
		// of chunks not built yet draw one by one. The selected and hovered tiles are then drawn
		// over the chunks in every cell that shows them.
		private static void DrawTerrainCells(PlanetLayer layer, int selectedId, int mouseId)
		{
			UiGlyphs.Fill(new Rect(0f, 0f, UI.screenWidth, UI.screenHeight), Glyphs.BackgroundColor);
			WorldView v = View;
			float cell = Cell;
			int pixelsPerCell = Mathf.RoundToInt(cell * Prefs.UIScale);
			var key = (v.Projection, v.CentralMeridian, v.DegreesPerCell, layer, Glyphs.Generation, UiGlyphs.SquareAtlas, pixelsPerCell);
			(long x0, long y0) = v.PlaneCell(0, 0);
			(long left, long top) = v.PlaneCell(-col0, -row0);
			(long right, long bottom) = v.PlaneCell(cols - col0 - 1, rows - row0);
			(long cxFirst, long cyTop) = WorldChunks.ChunkOf(left, top);
			(long cxLast, long cyBottom) = WorldChunks.ChunkOf(right, bottom);
			Color was = GUI.color;
			GUI.color = Color.white;
			for (long cy = cyTop; cy >= cyBottom; cy--)
				for (long cx = cxFirst; cx <= cxLast; cx++)
				{
					Texture2D tex = WorldChunks.Get(key, (cx, cy), pixelsPerCell, (px, py) =>
					{
						int t = TileIn((int)(px - x0), (int)(y0 - py));
						return t < 0 ? (Look?)null : WorldGlyphs.For(layer, t);
					});
					int dc = (int)(cx * WorldChunks.Size - x0), dr = (int)(y0 - (cy * WorldChunks.Size + WorldChunks.Size - 1));
					if (tex != null)
					{
						Rect r = CellRect(dc, dr);
						GUI.DrawTexture(new Rect(r.x, r.y, WorldChunks.Size * cell, WorldChunks.Size * cell), tex);
					}
					else
					{
						GUI.color = was;
						for (int row = 0; row < WorldChunks.Size; row++)
							for (int col = 0; col < WorldChunks.Size; col++)
								DrawCell(layer, dc + col, dr + row, null);
						GUI.color = Color.white;
					}
				}
			GUI.color = was;
			if (selectedId < 0 && mouseId < 0)
				return;
			for (int dr = -row0; dr <= rows - row0; dr++)
				for (int dc = -col0; dc < cols - col0; dc++)
				{
					int t = TileIn(dc, dr);
					if (t >= 0 && (t == selectedId || t == mouseId))
						DrawCell(layer, dc, dr, t == selectedId ? Theme.ButtonDown : Theme.ButtonOver);
				}
		}

		// One cell drawn through IMGUI, over bg when given.
		private static void DrawCell(PlanetLayer layer, int dc, int dr, Color? bg)
		{
			if (!OnScreen(dc, dr))
				return;
			int t = TileIn(dc, dr);
			if (t < 0)
				return;
			Rect r = CellRect(dc, dr);
			Look look = WorldGlyphs.For(layer, t);
			Color32 ground = Glyphs.BackgroundColor;
			if (bg.HasValue)
				UiGlyphs.Fill(r, bg.Value);
			else if (look.Bg.r != ground.r || look.Bg.g != ground.g || look.Bg.b != ground.b)
				UiGlyphs.Fill(r, look.Bg);
			UiGlyphs.SquareCode(r, look.Code, look.Fg);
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
