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

		private static readonly AccessTools.FieldRef<WorldRoutePlanner, List<WorldPath>> routePaths = AccessTools.FieldRefAccess<WorldRoutePlanner, List<WorldPath>>("paths");

		public static bool Active =>
			GlyphsState.Active && ASCIIWorldMod.Settings.worldView == WorldViewMode.Flat
			&& (Current.ProgramState == ProgramState.Playing || Current.ProgramState == ProgramState.Entry && Find.World != null)
			&& WorldRendererUtility.WorldSelected && UiGlyphs.Ready;

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(FlatWorld));
			p.Patch(typeof(WorldInterface), nameof(WorldInterface.WorldInterfaceOnGUI), prefix: nameof(WorldInterfaceOnGUIPrefix));
			p.Patch(typeof(WorldRenderer), nameof(WorldRenderer.DrawWorldLayers), prefix: nameof(SkipWhenActive));
			p.Patch(typeof(ExpandableWorldObjectsUtility), nameof(ExpandableWorldObjectsUtility.ExpandableWorldObjectsOnGUI), prefix: nameof(SkipWhenActive));
			p.Patch(typeof(GenWorldUI), nameof(GenWorldUI.WorldToUIPosition), prefix: nameof(WorldToUIPositionPrefix));
			p.Patch(typeof(GenWorldUI), nameof(GenWorldUI.CurUITileSize), prefix: nameof(CurUITileSizePrefix));
			p.Patch(typeof(GenWorld), nameof(GenWorld.TileAt), prefix: nameof(TileAtPrefix));
			p.Patch(typeof(WorldRendererUtility), nameof(WorldRendererUtility.HiddenBehindTerrainNow), prefix: nameof(HiddenBehindTerrainPrefix));
			p.Patch(typeof(GenWorldUI), nameof(GenWorldUI.WorldObjectsUnderMouse), prefix: nameof(WorldObjectsUnderMousePrefix));
			p.Patch(typeof(WorldObjectSelectionUtility), nameof(WorldObjectSelectionUtility.DistanceToMouse), prefix: nameof(DistanceToMousePrefix));
		}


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
					float cell = UiGlyphs.CellSize;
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
			float cell = UiGlyphs.CellSize;
			return new Rect((col0 + dc) * cell, UiGlyphs.OriginY + (row0 + dr) * cell - cell, cell, cell);
		}

		// The cell offset under a UI position (top left origin).
		private static (int dc, int dr) CellAt(Vector2 ui)
		{
			float cell = UiGlyphs.CellSize;
			return (Mathf.FloorToInt(ui.x / cell) - col0, Mathf.FloorToInt((ui.y - UiGlyphs.OriginY + cell) / cell) - row0);
		}

		// Tiles per projected cell, cached by the cell's place in the plane, so panning only
		// looks up the cells it uncovers.
		private static readonly Dictionary<(long, long), int> tileCache = new Dictionary<(long, long), int>();
		private static (Projection, double, double, PlanetLayer) cacheKey;

		static FlatWorld()
		{
			// The layers of an earlier world, and the chunks drawn from them.
			Caches.Register(() =>
			{
				tileCache.Clear();
				cacheKey = default;
				featured = null;
				WorldChunks.Clear();
			});
		}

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
		internal static int TileAt(WorldView v, PlanetLayer layer, Dictionary<(long, long), (int tile, int score, double dist)> best, double lon, double lat)
		{
			if (best != null && best.TryGetValue(PlaneKey(v, lon, lat), out var b))
				return b.tile;
			return TileLookup.For(layer).Nearest(lon, lat);
		}

		private static Dictionary<(long, long), (int tile, int score, double dist)> featured;

		// A point in the projected plane, in cells, and the cell holding it. Forward wraps the
		// longitude as WorldView.LongLatAt does.
		private static (double x, double y) PlanePoint(WorldView v, double lon, double lat)
		{
			(double x, double y) = WorldProjection.Forward(v.Projection, lon - v.CentralMeridian, lat);
			return (x / v.DegreesPerCell, y / v.DegreesPerCell);
		}

		private static (long, long) PlaneKey(WorldView v, double lon, double lat)
		{
			(double x, double y) = PlanePoint(v, lon, lat);
			return ((long)System.Math.Round(x), (long)System.Math.Round(y));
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
		internal static Dictionary<(long, long), (int tile, int score, double dist)> Featured(WorldView v, PlanetLayer layer)
		{
			var best = new Dictionary<(long, long), (int, int, double)>();
			for (int t = 0; t < layer.TilesCount; t++)
			{
				int score = FeatureScore(layer[t]);
				if (score == 0)
					continue;
				Vector2 ll = layer.LongLatOf(t);
				(double x, double y) = PlanePoint(v, ll.x, ll.y);
				var key = ((long)System.Math.Round(x), (long)System.Math.Round(y));
				double dx = x - key.Item1, dy = y - key.Item2, dist = dx * dx + dy * dy;
				if (!best.TryGetValue(key, out var b) || score > b.Item2 || score == b.Item2 && dist < b.Item3)
					best[key] = (t, score, dist);
			}
			return best;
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

		// The selected layer's selectable world objects, in vanilla's order, and by cell with
		// caravans first, as vanilla prefers them under the mouse. Rebuilt each frame.
		private static readonly List<(WorldObject o, int dc, int dr)> objects = new List<(WorldObject, int, int)>();
		private static readonly Dictionary<(int, int), List<WorldObject>> objectCells = new Dictionary<(int, int), List<WorldObject>>();
		private static readonly Stack<List<WorldObject>> spareLists = new Stack<List<WorldObject>>();
		private static int objectsFrame = -1;

		private static void EnsureObjects()
		{
			if (objectsFrame == Time.frameCount)
				return;
			objectsFrame = Time.frameCount;
			objects.Clear();
			foreach (List<WorldObject> l in objectCells.Values)
			{
				l.Clear();
				spareLists.Push(l);
			}
			objectCells.Clear();
			PlanetLayer layer = PlanetLayer.Selected;
			foreach (WorldObject o in Find.WorldObjects.AllWorldObjects)
			{
				if (!o.Tile.Valid || o.Tile.Layer != layer || !o.SelectableNow)
					continue;
				(int dc, int dr) = CellOfTile(o.Tile);
				objects.Add((o, dc, dr));
				if (!objectCells.TryGetValue((dc, dr), out List<WorldObject> l))
					objectCells[(dc, dr)] = l = spareLists.Count > 0 ? spareLists.Pop() : new List<WorldObject>();
				if (o is Caravan)
					l.Insert(0, o);
				else
					l.Add(o);
			}
		}

		private static List<WorldObject> ObjectsIn(int dc, int dr)
		{
			EnsureObjects();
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
			return View.NearestCell(ll.x, ll.y);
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
			DrawWorldObjects();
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
			float cell = UiGlyphs.CellSize, w = UiGlyphs.TextWidth;
			WorldView v = View;
			EnsureObjects();
			foreach ((WorldObject _, int dc, int dr) in objects)
				if (OnScreen(dc, dr))
					placedLabels.Add(CellRect(dc, dr));
			if (v.DegreesPerCell <= ObjectLabelDegrees)
			{
				foreach ((WorldObject o, int dc, int dr) in objects)
				{
					string label = o.LabelCap;
					if (label.NullOrEmpty() || o is Caravan || !OnScreen(dc, dr))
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
				(int dc, int dr) = v.NearestCell(ll.x, ll.y);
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
			float cell = UiGlyphs.CellSize;
			int pixelsPerCell = Mathf.RoundToInt(cell * Prefs.UIScale);
			var key = new WorldChunks.Key(v.Projection, v.CentralMeridian, v.DegreesPerCell, layer, Glyphs.Generation, UiGlyphs.SquareAtlas, pixelsPerCell);
			(long x0, long y0) = v.PlaneCell(0, 0);
			chunkLayer = layer;
			chunkX0 = x0;
			chunkY0 = y0;
			(long left, long top) = v.PlaneCell(-col0, -row0);
			(long right, long bottom) = v.PlaneCell(cols - col0 - 1, rows - row0);
			(long cxFirst, long cyTop) = WorldChunks.ChunkOf(left, top);
			(long cxLast, long cyBottom) = WorldChunks.ChunkOf(right, bottom);
			Color was = GUI.color;
			GUI.color = Color.white;
			for (long cy = cyTop; cy >= cyBottom; cy--)
				for (long cx = cxFirst; cx <= cxLast; cx++)
				{
					Texture2D tex = WorldChunks.Get(key, (cx, cy), pixelsPerCell, chunkLook);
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

		// The look of a plane cell, for the chunks this frame builds.
		private static PlanetLayer chunkLayer;
		private static long chunkX0, chunkY0;
		private static readonly System.Func<long, long, Look?> chunkLook = (px, py) =>
		{
			int t = TileIn((int)(px - chunkX0), (int)(chunkY0 - py));
			return t < 0 ? (Look?)null : WorldGlyphs.For(chunkLayer, t);
		};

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
			else if (!Glyphs.SameRgb(look.Bg, ground))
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
			Color yellow = Ink.Yellow;
			foreach (WorldObject o in Find.WorldSelector.SelectedObjects)
				if (o is Caravan c && c.pather != null && c.pather.Moving)
					Trail(c.pather.curPath, layer, yellow);
			WorldRoutePlanner planner = Find.WorldRoutePlanner;
			if (planner.Active && routePaths(planner) is List<WorldPath> paths)
			{
				Color cyan = Ink.LightCyan;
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
			Color color = o.Faction == null ? (Color)Ink.LightGray
				: o.Faction.IsPlayer ? (Color)Ink.White
				: Glyphs.FromGame(o.Faction.Color);
			switch (o)
			{
				case Settlement _:
					return ('@', color);
				case Caravan _:
					return ('&', color);
				case DestroyedSettlement _:
					return ('%', Ink.DarkGray);
				case Site _:
					return ('?', Ink.Yellow);
			}
			string label = o.LabelShortCap ?? o.def?.label ?? "?";
			return (label.Length > 0 ? label[0] : '?', color);
		}

		// The object a click there selects (ObjectsIn) shows in each cell.
		private static void DrawWorldObjects()
		{
			EnsureObjects();
			foreach (KeyValuePair<(int dc, int dr), List<WorldObject>> e in objectCells)
			{
				if (!OnScreen(e.Key.dc, e.Key.dr))
					continue;
				WorldObject o = e.Value[0];
				Rect r = CellRect(e.Key.dc, e.Key.dr);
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
			(int dc, int dr) = View.NearestCell(ll.x, ll.y);
			__result = CellRect(dc, dr).center;
			return false;
		}

		public static bool CurUITileSizePrefix(ref float __result)
		{
			if (!Active)
				return true;
			__result = UiGlyphs.CellSize;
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
