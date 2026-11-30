using System.Collections.Generic;
using System.IO;
using ASCIIWorld.Core;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// One 16x16 atlas of square glyphs, indexed by code page 437 code, with the material
	// printed map layers use and per-glyph UVs and meshes.
	public sealed class GlyphAtlas
	{
		public readonly Texture2D Texture;
		public readonly Material Material; // white, for printing with vertex colors
		public readonly int CellPixels;
		public readonly bool Bitmap;
		public readonly string Source;
		public readonly int TexelsPerPixel;

		// World-space shift that centers a glyph's ink on its cell (see FontSquareRef.inkOffsetX).
		public readonly Vector3 InkOffset;

		private readonly Vector2[][] uvs = new Vector2[256][];
		private readonly Mesh[] meshes = new Mesh[256];
		private readonly Dictionary<Color32, Material> colored = new Dictionary<Color32, Material>();

		private GlyphAtlas(Texture2D texture, int cellPixels, bool bitmap, string source, Vector2 inkOffset, int texelsPerPixel)
		{
			TexelsPerPixel = Mathf.Max(1, texelsPerPixel);
			InkOffset = new Vector3(inkOffset.x / cellPixels, 0f, -inkOffset.y / cellPixels);
			Texture = texture;
			CellPixels = cellPixels;
			Bitmap = bitmap;
			Source = source;
			Material = MaterialPool.MatFrom(new MaterialRequest(texture, ShaderDatabase.Cutout, Color.white));
			float inset = bitmap ? 0f : 0.5f / texture.width;
			for (int code = 0; code < 256; code++)
			{
				int col = code % 16, row = code / 16;
				float u0 = col / 16f + inset, u1 = (col + 1) / 16f - inset;
				float v1 = 1f - row / 16f - inset, v0 = 1f - (row + 1) / 16f + inset;
				// Printer_Plane's vertex order: bottom left, top left, top right, bottom right.
				uvs[code] = new[] { new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0) };
			}
		}

		private static readonly Dictionary<string, GlyphAtlas> loaded = new Dictionary<string, GlyphAtlas>();

		// The atlas for a font set's square variant, loaded once and kept, with its meshes and
		// materials, for as long as the game runs.
		public static GlyphAtlas Load(FontSetDef set, SquareVariant variant)
		{
			FontSquareRef square = set?.Square(variant);
			string path = square != null ? set.ResolvePath(square.path) : null;
			if (path == null)
			{
				Log.Error($"[ASCIIWorld] no square atlas for font set {set?.defName} ({variant})");
				return null;
			}
			if (!loaded.TryGetValue(path, out GlyphAtlas atlas))
			{
				Texture2D tex = AtlasTextures.Load(path, set.Bitmap);
				atlas = new GlyphAtlas(tex, square.cell, set.Bitmap, path, new Vector2(square.inkOffsetX, square.inkOffsetY), square.texelsPerPixel);
				loaded[path] = atlas;
			}
			return atlas;
		}

		public Vector2[] Uvs(int code) => uvs[code & 255];

		// Line drawing and blocks (176-223) and the solid cell fill their cells and stay on the grid.
		public static bool FillsCell(int code) => code == Core.Cp437.Solid || (code >= 176 && code <= 223);

		public Vector3 OffsetFor(int code) => FillsCell(code) ? Vector3.zero : InkOffset;

		// A 1x1 plane in the XZ plane, centered, showing one glyph.
		public Mesh Mesh(int code)
		{
			code &= 255;
			Mesh m = meshes[code];
			if (m != null)
				return m;
			Vector2[] uv = uvs[code];
			m = new Mesh
			{
				name = "ASCIIWorld glyph " + code,
				vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) },
				uv = uv,
				triangles = new[] { 0, 1, 2, 0, 2, 3 },
			};
			m.RecalculateBounds();
			meshes[code] = m;
			return m;
		}

		// For drawing dynamic things, whose color is in the material instead of the vertices.
		// MaterialPool.MatFrom caches too, but checks the thread and the request and hashes all
		// of it on every call; this runs for every dynamic glyph each frame. The colors are rule
		// colors and fixed dimmings of them, so the set stays small.
		public Material MaterialFor(Color32 c)
		{
			if (!colored.TryGetValue(c, out Material m))
			{
				m = MaterialPool.MatFrom(new MaterialRequest(Texture, ShaderDatabase.Cutout, c));
				colored[c] = m;
			}
			return m;
		}
	}

	// Atlas textures by file, each loaded once and shared by the map and the interface, and their
	// pixels, read once, for code that composes glyphs on the CPU.
	public static class AtlasTextures
	{
		private static readonly Dictionary<(string, bool), Texture2D> textures = new Dictionary<(string, bool), Texture2D>();
		private static readonly Dictionary<Texture2D, Color32[]> pixels = new Dictionary<Texture2D, Color32[]>();

		public static Texture2D Load(string path, bool bitmap)
		{
			if (textures.TryGetValue((path, bitmap), out Texture2D tex))
				return tex;
			tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			tex.LoadImage(File.ReadAllBytes(path));
			tex.name = "ASCIIWorld " + Path.GetFileNameWithoutExtension(path);
			tex.filterMode = bitmap ? FilterMode.Point : FilterMode.Bilinear;
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.Apply(false, false);
			textures[(path, bitmap)] = tex;
			return tex;
		}

		// The atlas's pixels, rows from the bottom as textures store them; null when unreadable.
		public static Color32[] Pixels(Texture2D atlas)
		{
			if (pixels.TryGetValue(atlas, out Color32[] px))
				return px;
			try
			{
				px = atlas.GetPixels32();
			}
			catch (System.Exception)
			{
				px = null;
			}
			pixels[atlas] = px;
			return px;
		}

		// The alpha of texel (x, y) of a glyph's cell, with y counted from the cell's bottom.
		// Cells are a sixteenth of the atlas each way.
		public static byte Texel(Color32[] px, Texture2D atlas, int code, int x, int y)
		{
			int cw = atlas.width / 16, ch = atlas.height / 16;
			return px[((15 - (code >> 4)) * ch + y) * atlas.width + (code & 15) * cw + x].a;
		}

		// A square glyph's coverage (0 to 255) at pixel (x, y) of the glyph drawn size pixels
		// square, y counted from the bottom: the mean of the texels under the pixel when the cell
		// is a whole multiple of size, else the nearest texel.
		public static int Coverage(Color32[] px, Texture2D atlas, int code, int x, int y, int size)
		{
			int cell = atlas.width / 16;
			int k = cell % size == 0 ? cell / size : 0;
			if (k == 1)
				return Texel(px, atlas, code, x, y);
			if (k > 1)
			{
				int sum = 0;
				for (int dy = 0; dy < k; dy++)
					for (int dx = 0; dx < k; dx++)
						sum += Texel(px, atlas, code, x * k + dx, y * k + dy);
				return sum / (k * k);
			}
			int tx = Mathf.Min(cell - 1, (int)((x + 0.5f) * cell / size));
			int ty = Mathf.Min(cell - 1, (int)((y + 0.5f) * cell / size));
			return Texel(px, atlas, code, tx, ty);
		}
	}
}
