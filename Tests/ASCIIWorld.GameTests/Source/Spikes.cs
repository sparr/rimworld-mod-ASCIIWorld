using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld.GameTests
{
	// Spikes: throwaway experiments that answer one
	// question each and write what they found to spikes.txt next to the report. They live in
	// the test mod so that nothing here ships.
	public static class Spikes
	{
		private static readonly List<string> notes = new List<string>();

		public static void Note(string s)
		{
			notes.Add(s);
			Log.Message("[ASCIIWorld.Spikes] " + s);
			File.WriteAllLines(Path.Combine(Path.GetDirectoryName(Runner.ReportPath), "spikes.txt"), notes);
		}

		private static string ModRoot => LoadedModManager.RunningModsListForReading.First(m => m.PackageId == "sparr.asciiworld").RootDir;

		// 1. Can vanilla's UI text use a replacement font? 1.7: Font.SetFontData (internal) from
		// TTF bytes. 1.6: no byte loader; CreateDynamicFontFromOSFont shows the mechanism with an
		// installed font, which players will not all have.
		public static void ReplaceUIFont()
		{
			Font font;
#if RIMWORLD_1_7
			string path = Path.Combine(ModRoot, "tools", "fonts", "int10h", "Px437_IBM_VGA_8x16.ttf");
			font = new Font("ASCIIWorld VGA");
			MethodInfo set = AccessTools.Method(typeof(Font), "SetFontData");
			set.Invoke(font, new object[] { File.ReadAllBytes(path), 16f, 0 });
			string how = $"1.7: Font.SetFontData from {Path.GetFileName(path)}";
#else
			font = Font.CreateDynamicFontFromOSFont("DejaVu Sans Mono", 13);
			string how = "1.6: Font.CreateDynamicFontFromOSFont(\"DejaVu Sans Mono\")";
#endif
			var fonts = (Font[])AccessTools.Field(typeof(Text), "fonts").GetValue(null);
			fonts[1] = font;
			Text.fontStyles[1].font = font;
			foreach (string field in new[] { "textFieldStyles", "textAreaStyles", "textAreaReadOnlyStyles" })
				((GUIStyle[])AccessTools.Field(typeof(Text), field).GetValue(null))[1].font = font;
			GameFont was = Text.Font;
			Text.Font = GameFont.Small;
			var lineHeights = (float[])AccessTools.Field(typeof(Text), "lineHeights").GetValue(null);
			lineHeights[1] = Text.CalcHeight("W", 999f);
			Vector2 size = Text.CalcSize("ASCIIWorld");
			Text.Font = was;
			Note($"font: {how}: \"ASCIIWorld\" measures {size.x:0.0}x{size.y:0.0}, line height {lineHeights[1]:0.0}; see spike-font.png");
		}

		// 2. How fast does grid text draw through IMGUI? A full screen of 16x16 glyph cells drawn
		// each repaint, one GUI.DrawTextureWithTexCoords per glyph, against one mesh for the grid.
		public static int GridFrames;
		private static readonly Stopwatch perGlyph = new Stopwatch(), meshed = new Stopwatch();
		private static int perGlyphFrames, meshedFrames, glyphs;
		private static Mesh gridMesh;
		private static Material gridMaterial;
		private static string meshError;

		public static void OnGUI()
		{
			if (GridFrames <= 0 || Event.current.type != EventType.Repaint || Glyphs.Atlas == null)
				return;
			Texture2D tex = Glyphs.Atlas.Texture;
			int cols = UI.screenWidth / 16, rows = UI.screenHeight / 16;
			glyphs = cols * rows;
			bool first = GridFrames % 2 == 0;
			if (first)
			{
				perGlyph.Start();
				for (int r = 0; r < rows; r++)
					for (int c = 0; c < cols; c++)
					{
						int code = 33 + (r * cols + c) % 94;
						GUI.color = new Color(0.5f + 0.5f * (c % 2), 1f, 0.5f + 0.5f * (r % 2));
						GUI.DrawTextureWithTexCoords(new Rect(c * 16, r * 16, 16, 16), tex, new Rect((code % 16) / 16f, 1f - (code / 16 + 1) / 16f, 1 / 16f, 1 / 16f));
					}
				GUI.color = Color.white;
				perGlyph.Stop();
				perGlyphFrames++;
			}
			else if (meshError == null)
			{
				try
				{
					meshed.Start();
					if (gridMesh == null)
						BuildGridMesh(cols, rows);
					gridMaterial.SetPass(0);
					GL.PushMatrix();
					GL.LoadPixelMatrix(0, UI.screenWidth, UI.screenHeight, 0);
					Graphics.DrawMeshNow(gridMesh, Matrix4x4.identity);
					GL.PopMatrix();
					meshed.Stop();
					meshedFrames++;
				}
				catch (Exception e)
				{
					meshed.Stop();
					meshError = e.GetType().Name + ": " + e.Message;
				}
			}
			GridFrames--;
			if (GridFrames == 0)
				Note($"grid text: {glyphs} glyphs ({cols}x{rows} at 16 px): per-glyph GUI.DrawTextureWithTexCoords " +
					$"{perGlyph.Elapsed.TotalMilliseconds / Math.Max(1, perGlyphFrames):0.00} ms per frame over {perGlyphFrames} frames; " +
					(meshError != null ? $"one mesh with Graphics.DrawMeshNow failed: {meshError}" :
						$"one mesh with Graphics.DrawMeshNow {meshed.Elapsed.TotalMilliseconds / Math.Max(1, meshedFrames):0.00} ms per frame over {meshedFrames} frames (after a one-time build)") +
					"; times are CPU time to submit, not GPU time");
		}

		private static void BuildGridMesh(int cols, int rows)
		{
			var verts = new List<Vector3>();
			var uvs = new List<Vector2>();
			var colors = new List<Color32>();
			var tris = new List<int>();
			for (int r = 0; r < rows; r++)
				for (int c = 0; c < cols; c++)
				{
					int code = 33 + (r * cols + c) % 94, i = verts.Count;
					float u0 = (code % 16) / 16f, v0 = 1f - (code / 16 + 1) / 16f;
					verts.Add(new Vector3(c * 16, r * 16 + 16)); uvs.Add(new Vector2(u0, v0));
					verts.Add(new Vector3(c * 16, r * 16)); uvs.Add(new Vector2(u0, v0 + 1 / 16f));
					verts.Add(new Vector3(c * 16 + 16, r * 16)); uvs.Add(new Vector2(u0 + 1 / 16f, v0 + 1 / 16f));
					verts.Add(new Vector3(c * 16 + 16, r * 16 + 16)); uvs.Add(new Vector2(u0 + 1 / 16f, v0));
					var col = new Color32((byte)(c % 2 == 0 ? 128 : 255), 255, (byte)(r % 2 == 0 ? 128 : 255), 255);
					for (int k = 0; k < 4; k++)
						colors.Add(col);
					tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
				}
			gridMesh = new Mesh { vertices = verts.ToArray(), uv = uvs.ToArray(), colors32 = colors.ToArray(), triangles = tris.ToArray() };
			gridMaterial = new Material(ShaderDatabase.CutoutComplexUI ?? ShaderDatabase.Cutout) { mainTexture = Glyphs.Atlas.Texture };
		}

		// 3b. For the flat world map: from a longitude and latitude to the nearest tile,
		// through buckets of 2 by 2 degrees, checked against every tile's own center.
		public static void LatLongLookup()
		{
			PlanetLayer layer = Find.WorldGrid.Surface;
			var sw = Stopwatch.StartNew();
			var buckets = new Dictionary<int, List<int>>();
			int Key(Vector2 ll) => (int)((ll.y + 90f) / 2f) * 1000 + (int)((ll.x + 180f) / 2f);
			for (int t = 0; t < layer.TilesCount; t++)
			{
				int k = Key(layer.LongLatOf(t));
				if (!buckets.TryGetValue(k, out List<int> l))
					buckets[k] = l = new List<int>();
				l.Add(t);
			}
			long build = sw.ElapsedMilliseconds;
			int Nearest(Vector2 ll)
			{
				Vector3 dir = layer.GetTileCenter(0).magnitude * LongLatToDir(ll);
				int best = -1;
				float bestD = float.MaxValue;
				int lat = (int)((ll.y + 90f) / 2f), lon = (int)((ll.x + 180f) / 2f);
				for (int dl = -1; dl <= 1; dl++)
					for (int dn = -1; dn <= 1; dn++)
					{
						int k = (lat + dl) * 1000 + (lon + dn + 180) % 180;
						if (!buckets.TryGetValue(k, out List<int> l))
							continue;
						foreach (int t in l)
						{
							float d = (layer.GetTileCenter(t) - dir).sqrMagnitude;
							if (d < bestD)
							{
								bestD = d;
								best = t;
							}
						}
					}
				return best;
			}
			sw.Restart();
			int hits = 0, n = 0;
			for (int t = 0; t < layer.TilesCount; t += Math.Max(1, layer.TilesCount / 2000))
			{
				n++;
				if (Nearest(layer.LongLatOf(t)) == t)
					hits++;
			}
			double perLookup = sw.Elapsed.TotalMilliseconds / Math.Max(1, n);
			Note($"lat/long to tile: {layer.TilesCount} tiles in {buckets.Count} buckets, built in {build} ms; {hits}/{n} tile centers map back to their own tile; {perLookup * 1000:0} µs per lookup");
		}

		private static Vector3 LongLatToDir(Vector2 ll)
		{
			float lon = ll.x * Mathf.Deg2Rad, lat = ll.y * Mathf.Deg2Rad;
			// The inverse of PlanetLayer.LongLatOf: longitude = atan2(x, -z), latitude = asin(y / r).
			return new Vector3(Mathf.Cos(lat) * Mathf.Sin(lon), Mathf.Sin(lat), -Mathf.Cos(lat) * Mathf.Cos(lon));
		}

		// Checks LongLatToDir against the game's own tile centers, so the lookup's accuracy is not
		// an artifact of a wrong axis convention.
		public static float LongLatConventionError()
		{
			PlanetLayer layer = Find.WorldGrid.Surface;
			float worst = 0f;
			for (int t = 0; t < layer.TilesCount; t += Math.Max(1, layer.TilesCount / 200))
				worst = Mathf.Max(worst, Vector3.Angle(layer.GetTileCenter(t), LongLatToDir(layer.LongLatOf(t))));
			return worst;
		}
	}

	// 3a. Option A for the world map: a glyph per tile on the globe, by biome and hilliness,
	// added to the Surface layer by Patches/WorldGlyphs.xml. Spike only: background quads cover
	// most of vanilla's terrain, and world objects are still vanilla's.
	public class WorldDrawLayer_SpikeGlyphs : WorldDrawLayer
	{
		private static readonly Dictionary<Color32, Material> materials = new Dictionary<Color32, Material>();

		private static Material Mat(Color32 c)
		{
			if (!materials.TryGetValue(c, out Material m))
			{
				m = MaterialPool.MatFrom(new MaterialRequest(Glyphs.Atlas.Texture, ShaderDatabase.WorldOverlayCutout, c) { renderQueue = 3515 });
				materials[c] = m;
			}
			return m;
		}

		public static (char glyph, Color32 color) GlyphFor(Tile tile)
		{
			string biome = tile.PrimaryBiome?.defName ?? "";
			if (tile.hilliness == Hilliness.Impassable) return ('▲', new Color32(235, 235, 235, 255));
			if (tile.hilliness == Hilliness.Mountainous) return ('^', new Color32(170, 160, 150, 255));
			if (biome.Contains("Ocean") || biome.Contains("Lake")) return ('≈', new Color32(60, 90, 200, 255));
			if (biome.Contains("Ice")) return ('*', new Color32(230, 240, 255, 255));
			if (biome.Contains("Forest") || biome.Contains("Rainforest")) return ('♣', new Color32(60, 150, 60, 255));
			if (biome.Contains("Desert")) return ('.', new Color32(220, 200, 130, 255));
			if (biome.Contains("Swamp") || biome.Contains("Bog")) return ('░', new Color32(90, 120, 60, 255));
			if (biome.Contains("Tundra")) return (',', new Color32(150, 190, 190, 255));
			if (biome.Contains("Shrubland")) return ('"', new Color32(190, 170, 90, 255));
			return ('.', new Color32(150, 130, 100, 255));
		}

		public override IEnumerable Regenerate()
		{
			foreach (object item in base.Regenerate())
				yield return item;
			if (Glyphs.Atlas == null)
				yield break;
			for (int i = 0; i < planetLayer.TilesCount; i++)
			{
				Tile tile = planetLayer[i];
				(char glyph, Color32 color) = GlyphFor(tile);
				Vector3 center = planetLayer.GetTileCenter(new PlanetTile(i, planetLayer));
				float size = planetLayer.GetTileSize(tile.tile);
				LayerSubMesh bg = GetSubMesh(Mat(new Color32(0, 0, 0, 255)));
				WorldRendererUtility.PrintQuadTangentialToPlanet(center, center, size * 1.15f, 0.004f, bg, counterClockwise: false, 0f, printUVs: false);
				WorldRendererUtility.PrintTextureAtlasUVs(0, 15, 16, 16, bg);
				LayerSubMesh fg = GetSubMesh(Mat(color));
				int code = Glyphs.Code(glyph);
				WorldRendererUtility.PrintQuadTangentialToPlanet(center, center, size, 0.006f, fg, counterClockwise: false, 0f, printUVs: false);
				WorldRendererUtility.PrintTextureAtlasUVs(code % 16, 15 - code / 16, 16, 16, fg);
			}
			FinalizeMesh(MeshParts.All);
		}
	}
}
