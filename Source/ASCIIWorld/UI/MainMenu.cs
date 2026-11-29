using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// The main menu's background and title as glyphs: a starfield with a planet shaded in block
	// characters in place of the painted planet, and the title in square glyphs. The scene is
	// composed once per screen size and font into one texture, so drawing it costs one draw.
	public static class MainMenu
	{
		private static Texture2D bgPlanet, title;
		private static Texture2D composed;
		private static int composedCols, composedRows, composedFor = -1;
		private static Texture2D composedAtlas;

		public static void Register(System.Collections.Generic.Dictionary<Texture, System.Action<Rect>> painters)
		{
			bgPlanet = ContentFinder<Texture2D>.Get("UI/HeroArt/BGPlanet", reportFailure: false);
			title = ContentFinder<Texture2D>.Get("UI/HeroArt/GameTitle", reportFailure: false);
			if (bgPlanet != null)
				painters[bgPlanet] = _ => Background();
			if (title != null)
				painters[title] = Title;
		}

		private static void Background()
		{
			float cell = UiGlyphs.CellSize;
			int cols = Mathf.CeilToInt(UI.screenWidth / cell), rows = Mathf.CeilToInt(UI.screenHeight / cell);
			UiGlyphs.Fill(new Rect(0f, 0f, UI.screenWidth, UI.screenHeight), Glyphs.BackgroundColor);
			Texture2D atlas = UiGlyphs.SquareAtlas;
			if (atlas == null)
				return;
			if (composed == null || cols != composedCols || rows != composedRows || composedFor != Glyphs.Generation || composedAtlas != atlas)
				Compose(cols, rows, atlas);
			GUI.DrawTexture(new Rect(0f, 0f, cols * cell, rows * cell), composed);
		}

		// Integer hash of a cell, for stars and land.
		private static uint Hash(int x, int y, uint seed)
		{
			uint h = (uint)x * 374761393u + (uint)y * 668265263u + seed * 2246822519u;
			h = (h ^ (h >> 13)) * 1274126177u;
			return h ^ (h >> 16);
		}

		private static float Noise(float x, float y, uint seed)
		{
			int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
			float fx = x - x0, fy = y - y0;
			float v(int a, int b) => (Hash(a, b, seed) & 0xFFFF) / 65535f;
			fx = fx * fx * (3f - 2f * fx);
			fy = fy * fy * (3f - 2f * fy);
			return Mathf.Lerp(Mathf.Lerp(v(x0, y0), v(x0 + 1, y0), fx), Mathf.Lerp(v(x0, y0 + 1), v(x0 + 1, y0 + 1), fx), fy);
		}

		private static void Compose(int cols, int rows, Texture2D atlas)
		{
			int px = atlas.width / 16;
			Color32[] glyphs = atlas.GetPixels32();
			Color32 ground = Glyphs.BackgroundColor;
			var pixels = new Color32[cols * px * rows * px];
			for (int i = 0; i < pixels.Length; i++)
				pixels[i] = ground;

			// Rows count down from the top of the screen; textures count up from the bottom.
			void Put(int cx, int cy, char c, Color32 fg)
			{
				int code = Cp437Code(c);
				int gx = (code & 15) * px, gy = (15 - (code >> 4)) * px;
				int ox = cx * px, oy = (rows - 1 - cy) * px;
				for (int y = 0; y < px; y++)
					for (int x = 0; x < px; x++)
					{
						byte a = glyphs[(gy + y) * atlas.width + gx + x].a;
						if (a < 128)
							continue;
						pixels[(oy + y) * cols * px + ox + x] = fg;
					}
			}

			float pcx = cols * 0.36f, pcy = rows * 0.55f, radius = rows * 0.36f;
			Vector3 light = new Vector3(-0.55f, 0.5f, 0.67f).normalized;
			Color32 ocean = Glyphs.Literal("Blue", "2850B4"), oceanLit = Glyphs.Literal("LightBlue", "5A82E6");
			Color32 land = Glyphs.Literal("Green", "3C8C3C"), landLit = Glyphs.Literal("LightGreen", "78C850");
			Color32 desert = Glyphs.Literal("Brown", "B4823C"), ice = Glyphs.Literal("White", "F0F0F0");
			Color32 dim = Glyphs.Literal("DarkGray", "505050"), mid = Glyphs.Literal("LightGray", "A0A0A0"), bright = Glyphs.Literal("White", "FFFFFF");
			for (int y = 0; y < rows; y++)
			{
				for (int x = 0; x < cols; x++)
				{
					float dx = (x + 0.5f - pcx) / radius, dy = (y + 0.5f - pcy) / radius;
					float d2 = dx * dx + dy * dy;
					if (d2 < 1f)
					{
						// Screen y grows downward; the sphere's normal has y up.
						Vector3 n = new Vector3(dx, -dy, Mathf.Sqrt(1f - d2));
						float lit = Vector3.Dot(n, light);
						char shade = lit > 0.7f ? '█' : lit > 0.45f ? '▓' : lit > 0.2f ? '▒' : lit > 0.04f ? '░' : ' ';
						if (shade == ' ')
							continue;
						// Land from noise over the sphere's surface, ice near the poles.
						float lon = Mathf.Atan2(n.x, n.z), lat = Mathf.Asin(n.y);
						float h = Noise(lon * 2.2f + 9f, lat * 3.4f + 4f, 1u) * 0.65f + Noise(lon * 6f, lat * 7f, 2u) * 0.35f;
						bool brightSide = lit > 0.45f;
						Color32 c = Mathf.Abs(lat) > 1.15f ? ice
							: h > 0.56f ? (h > 0.7f ? desert : brightSide ? landLit : land)
							: brightSide ? oceanLit : ocean;
						Put(x, y, shade, c);
						continue;
					}
					if (d2 < 1.06f)
						continue;
					uint s = Hash(x, y, 7u) % 1000u;
					if (s < 4)
						Put(x, y, '*', bright);
					else if (s < 14)
						Put(x, y, '·', mid);
					else if (s < 34)
						Put(x, y, '.', dim);
				}
			}
			if (composed != null)
				Object.Destroy(composed);
			composed = new Texture2D(cols * px, rows * px, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
			composed.SetPixels32(pixels);
			composed.Apply(false, false);
			composedCols = cols;
			composedRows = rows;
			composedFor = Glyphs.Generation;
			composedAtlas = atlas;
		}

		private static int Cp437Code(char c) => Glyphs.Code(c);

		// The title in square glyphs, as large as fits the title's rect in whole cells.
		private static void Title(Rect r)
		{
			const string text = "RIMWORLD";
			float cell = UiGlyphs.CellSize;
			// Vanilla's title art has margins; the glyphs keep clear of the corner logo above.
			float size = Mathf.Max(cell, Mathf.Floor(Mathf.Min(r.width * 0.8f / text.Length, r.height * 0.6f) / cell) * cell);
			float x = UiGlyphs.Pixel(r.xMax - size * text.Length), y = UiGlyphs.Pixel(r.yMax - size);
			Color fg = Glyphs.Literal("White", "FFFFFF");
			fg.a = GUI.color.a;
			for (int i = 0; i < text.Length; i++)
				UiGlyphs.Square(new Rect(x + i * size, y, size, size), text[i], fg);
		}
	}
}
