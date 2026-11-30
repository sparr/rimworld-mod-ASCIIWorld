using System;
using System.Collections.Generic;
using ASCIIWorld.Core;
using ASCIIWorld.Interface;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// The flat world map's terrain in cached textures, each a square of Size by Size cells of the
	// projected plane, composited on the CPU from the square glyph atlas at the screen's pixels
	// per cell. Cells are fixed in the plane, so panning reuses chunks; a change of zoom,
	// projection, central meridian, layer, or display options starts a new cache. A frame
	// draws one texture per visible chunk instead of a glyph and a background per cell.
	public static class WorldChunks
	{
		public const int Size = 16;

		// Chunks built per frame at most; the rest of the screen draws cell by cell until built.
		private const int BuildsPerFrame = 6;
		private const int MaxCached = 160;

		public static int Built { get; private set; }
		public static int Cached => chunks.Count;

		private static readonly Dictionary<(long, long), Texture2D> chunks = new Dictionary<(long, long), Texture2D>();
		// What a chunk's texture depends on besides its place: the view's projection, central
		// meridian, and zoom, the layer, the glyphs' generation, the atlas, and the pixels per cell.
		public readonly struct Key : IEquatable<Key>
		{
			private readonly Projection projection;
			private readonly double meridian, degreesPerCell;
			private readonly RimWorld.Planet.PlanetLayer layer;
			private readonly int generation, pixelsPerCell;
			private readonly Texture2D atlas;

			public Key(Projection projection, double meridian, double degreesPerCell, RimWorld.Planet.PlanetLayer layer, int generation, Texture2D atlas, int pixelsPerCell)
			{
				this.projection = projection;
				this.meridian = meridian;
				this.degreesPerCell = degreesPerCell;
				this.layer = layer;
				this.generation = generation;
				this.atlas = atlas;
				this.pixelsPerCell = pixelsPerCell;
			}

			public bool Equals(Key o) => projection == o.projection && meridian == o.meridian && degreesPerCell == o.degreesPerCell
				&& layer == o.layer && generation == o.generation && atlas == o.atlas && pixelsPerCell == o.pixelsPerCell;
		}

		private static Key cacheKey;
		private static bool hasKey;
		private static int builtThisFrame, frame = -1;

		private static Texture2D atlas;
		private static Color32[] atlasPixels;

		public static void Clear()
		{
			foreach (Texture2D t in chunks.Values)
				UnityEngine.Object.Destroy(t);
			chunks.Clear();
		}

		// The chunk holding plane cell (px, py): its column, and its row counted downward from the
		// top (chunks run from py = top down to top - Size + 1).
		public static (long, long) ChunkOf(long px, long py) => (FloorDiv(px, Size), FloorDiv(py, Size));

		private static long FloorDiv(long a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

		// The chunk's texture, or null when it is not built yet and this frame's budget is spent.
		// look(px, py) gives the look of a plane cell, or null outside the world.
		public static Texture2D Get(Key key, (long cx, long cy) chunk, int pixelsPerCell, Func<long, long, Look?> look)
		{
			if (!hasKey || !key.Equals(cacheKey))
			{
				Clear();
				cacheKey = key;
				hasKey = true;
			}
			if (frame != Time.frameCount)
			{
				frame = Time.frameCount;
				builtThisFrame = 0;
			}
			if (chunks.TryGetValue(chunk, out Texture2D tex))
				return tex;
			if (builtThisFrame >= BuildsPerFrame)
				return null;
			if (chunks.Count >= MaxCached)
				Clear();
			builtThisFrame++;
			tex = Build(chunk, pixelsPerCell, look);
			if (tex != null)
			{
				chunks[chunk] = tex;
				Built++;
			}
			return tex;
		}

		private static bool EnsureAtlas()
		{
			atlas = UiGlyphs.SquareAtlas;
			atlasPixels = atlas != null ? AtlasTextures.Pixels(atlas) : null;
			return atlasPixels != null;
		}

		private static Texture2D Build((long cx, long cy) chunk, int p, Func<long, long, Look?> lookAt)
		{
			if (!EnsureAtlas() || p <= 0)
				return null;
			int size = Size * p;
			var pixels = new Color32[size * size];
			Color32 ground = Glyphs.BackgroundColor;
			long x0 = chunk.cx * Size, top = chunk.cy * Size + Size - 1;
			for (int row = 0; row < Size; row++)
			{
				for (int col = 0; col < Size; col++)
				{
					Look? found = lookAt(x0 + col, top - row);
					Look l = found ?? new Look { Code = 0, Bg = ground, Fg = ground };
					int destX = col * p, destY = (Size - 1 - row) * p;
					int code = found.HasValue ? l.Code : 0;
					for (int gy = 0; gy < p; gy++)
					{
						int dest = (destY + gy) * size + destX;
						for (int gx = 0; gx < p; gx++)
						{
							int a = code == 0 ? 0 : AtlasTextures.Coverage(atlasPixels, atlas, code, gx, gy, p);
							pixels[dest + gx] = a == 0 ? l.Bg : Blend(l.Bg, l.Fg, a);
						}
					}
				}
			}
			var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
			{
				filterMode = FilterMode.Point,
				wrapMode = TextureWrapMode.Clamp,
			};
			tex.SetPixels32(pixels);
			tex.Apply(false, true);
			return tex;
		}

		private static Color32 Blend(Color32 bg, Color32 fg, int a)
		{
			int b = 255 - a;
			return new Color32((byte)((bg.r * b + fg.r * a) / 255), (byte)((bg.g * b + fg.g * a) / 255), (byte)((bg.b * b + fg.b * a) / 255), 255);
		}
	}
}
