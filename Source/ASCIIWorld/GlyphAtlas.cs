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

		public static GlyphAtlas Load(FontSetDef set, SquareVariant variant)
		{
			FontSquareRef square = set?.Square(variant);
			string path = square != null ? set.ResolvePath(square.path) : null;
			if (path == null)
			{
				Log.Error($"[ASCIIWorld] no square atlas for font set {set?.defName} ({variant})");
				return null;
			}
			var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			tex.LoadImage(File.ReadAllBytes(path));
			tex.name = "ASCIIWorld " + set.defName + " " + square.variant;
			tex.filterMode = set.Bitmap ? FilterMode.Point : FilterMode.Bilinear;
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.Apply(false, false);
			return new GlyphAtlas(tex, square.cell, set.Bitmap, path, new Vector2(square.inkOffsetX, square.inkOffsetY), square.texelsPerPixel);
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
}
