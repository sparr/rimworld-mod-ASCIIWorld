using System.IO;
using ASCIIWorld.Core;
using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// The interface's glyphs: square glyphs for
	// frames and icons, and half-width text glyphs, from the interface font set's atlases, drawn
	// in UI coordinates through IMGUI, so they clip and order like vanilla's GUI. A cell is
	// CellSize UI units square; a text glyph is half a cell wide.
	public static class UiGlyphs
	{
		private static Texture2D square, text;
		private static FontSetDef loadedFor;
		private static SquareVariant loadedVariant;

		// UI units per cell: 16 screen pixels at UI scale 1, times the whole-number scale nearest
		// the UI scale, so bitmap glyphs stay pixel perfect.
		public static float CellSize => 16f * Mathf.Max(1f, Mathf.Round(Prefs.UIScale)) / Prefs.UIScale;

		// The grid's rows start where they meet the top of vanilla's main-button bar (35 units
		// above the screen's bottom), so that windows, panels, and readouts resting on the bar
		// line up with the rest of the grid. Columns start at the screen's left edge.
		public static float OriginY => Mathf.Repeat(UI.screenHeight - 35f, CellSize);

		// y rounded to a grid row.
		public static float SnapY(float y) => Mathf.Round((y - OriginY) / CellSize) * CellSize + OriginY;

		public static Texture2D SquareAtlas => Ready ? square : null;

		public static bool LineDrawing => ASCIIWorldMod.Settings.display.cp437 != Cp437Level.Off;

		public static bool Ready
		{
			get
			{
				EnsureLoaded();
				return square != null && text != null;
			}
		}

		private static void EnsureLoaded()
		{
			DisplayOptions o = ASCIIWorldMod.Settings.display;
			FontSetDef set = o.InterfaceFontSetDef;
			SquareVariant v = o.EffectiveSquareVariantFor(set);
			if (set == loadedFor && v == loadedVariant && square != null)
				return;
			loadedFor = set;
			loadedVariant = v;
			square = Load(set, set?.Square(v)?.path, set?.Bitmap ?? true);
			text = Load(set, set?.text?.path, set?.Bitmap ?? true);
		}

		private static Texture2D Load(FontSetDef set, string relative, bool bitmap)
		{
			string path = relative != null ? set.ResolvePath(relative) : null;
			if (path == null)
				return null;
			var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			tex.LoadImage(File.ReadAllBytes(path));
			tex.filterMode = bitmap ? FilterMode.Point : FilterMode.Bilinear;
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.Apply(false, false);
			return tex;
		}

		private static Rect Uv(int code) =>
			new Rect((code & 15) / 16f, 1f - ((code >> 4) + 1) / 16f, 1f / 16f, 1f / 16f);

		// One square glyph filling r.
		public static void Square(Rect r, char c, Color color)
		{
			if (!Ready)
				return;
			Color was = GUI.color;
			GUI.color = color;
			if (!DrawEnlarged(r, square, Cp437.CodeOrQuestion(c), color))
				GUI.DrawTextureWithTexCoords(r, square, Uv(Cp437.CodeOrQuestion(c)));
			GUI.color = was;
		}

		// One square glyph by CP437 code, filling r.
		public static void SquareCode(Rect r, int code, Color color)
		{
			if (!Ready)
				return;
			Color was = GUI.color;
			GUI.color = color;
			if (!DrawEnlarged(r, square, code, color))
				GUI.DrawTextureWithTexCoords(r, square, Uv(code));
			GUI.color = was;
		}

		// A run of half-width text glyphs from (x, y), each half a cell wide and a cell tall.
		public static void Text(float x, float y, string s, Color color)
		{
			if (!Ready || s == null)
				return;
			float w = CellSize / 2f, h = CellSize;
			Color was = GUI.color;
			GUI.color = color;
			for (int i = 0; i < s.Length; i++)
				GUI.DrawTextureWithTexCoords(new Rect(x + i * w, y, w, h), text, Uv(Cp437.CodeOrQuestion(s[i])));
			GUI.color = was;
		}

		public static void Fill(Rect r, Color color)
		{
			Color was = GUI.color;
			GUI.color = color;
			GUI.DrawTexture(r, BaseContent.WhiteTex);
			GUI.color = was;
		}

		// Fills r, and the background out to any screen edge less than a cell away, so that
		// panels on the grid along an edge leave no strip of the map between them and the edge
		// (the grid's rows meet the main-button bar, so the top row rarely starts at 0).
		public static void FillToEdges(Rect r, Color color)
		{
			float c = CellSize;
			float left = r.x > 0f && r.x < c ? 0f : r.x;
			float top = r.y > 0f && r.y < c ? 0f : r.y;
			float right = UI.screenWidth - r.xMax is float dr && dr > 0f && dr < c ? UI.screenWidth : r.xMax;
			float bottom = UI.screenHeight - r.yMax is float db && db > 0f && db < c ? UI.screenHeight : r.yMax;
			if (left != r.x || top != r.y || right != r.xMax || bottom != r.yMax)
				Fill(Rect.MinMaxRect(left, top, right, bottom), Glyphs.BackgroundColor);
			Fill(r, color);
		}

		public enum Lines { Single, Double }

		// The nearest UI coordinate on a whole screen pixel. Runs of glyphs with their edges on
		// pixel boundaries leave no gaps between point-sampled cells.
		public static float Pixel(float ui) => Mathf.Round(ui * Prefs.UIScale) / Prefs.UIScale;

		// One half-width text glyph filling r.
		public static void TextGlyph(Rect r, char c, Color color)
		{
			if (!Ready)
				return;
			Color was = GUI.color;
			GUI.color = color;
			if (!DrawEnlarged(r, text, Cp437.CodeOrQuestion(c), color))
				GUI.DrawTextureWithTexCoords(r, text, Uv(Cp437.CodeOrQuestion(c)));
			GUI.color = was;
		}

		private static readonly System.Collections.Generic.Dictionary<(Texture2D, int), System.Collections.Generic.List<RectInt>> inkRuns =
			new System.Collections.Generic.Dictionary<(Texture2D, int), System.Collections.Generic.List<RectInt>>();
		private static readonly System.Collections.Generic.Dictionary<Texture2D, Color32[]> atlasPixels =
			new System.Collections.Generic.Dictionary<Texture2D, Color32[]>();

		// A bitmap glyph drawn larger than its atlas cell, as solid rectangles: one per run of
		// ink texels in a row, with edges on whole pixels. 1.7's interface drawing samples every
		// texture bilinearly whatever its filter mode, which blurs an enlarged glyph and lets
		// the neighboring cells' ink bleed into its edges. False when the glyph is not enlarged.
		private static bool DrawEnlarged(Rect r, Texture2D tex, int code, Color color)
		{
			if (tex == null || !(loadedFor?.Bitmap ?? false))
				return false;
			int cw = tex.width / 16, ch = tex.height / 16;
			if (r.width * Prefs.UIScale <= cw * 1.01f && r.height * Prefs.UIScale <= ch * 1.01f)
				return false;
			if (!inkRuns.TryGetValue((tex, code), out var runs))
			{
				if (!atlasPixels.TryGetValue(tex, out Color32[] px))
				{
					try
					{
						px = tex.GetPixels32();
					}
					catch (System.Exception)
					{
						px = null;
					}
					atlasPixels[tex] = px;
				}
				runs = new System.Collections.Generic.List<RectInt>();
				if (px != null)
				{
					for (int y = 0; y < ch; y++)
					{
						int row = ((15 - (code >> 4)) * ch + (ch - 1 - y)) * tex.width + (code & 15) * cw;
						int start = -1;
						for (int x = 0; x <= cw; x++)
						{
							bool ink = x < cw && px[row + x].a >= 128;
							if (ink && start < 0)
								start = x;
							else if (!ink && start >= 0)
							{
								runs.Add(new RectInt(start, y, x - start, 1));
								start = -1;
							}
						}
					}
				}
				inkRuns[(tex, code)] = runs;
			}
			float sx = r.width / cw, sy = r.height / ch;
			foreach (RectInt run in runs)
			{
				float x0 = Pixel(r.x + run.x * sx), x1 = Pixel(r.x + run.xMax * sx);
				float y0 = Pixel(r.y + run.y * sy), y1 = Pixel(r.y + (run.y + 1) * sy);
				if (x1 > x0 && y1 > y0)
					Fill(new Rect(x0, y0, x1 - x0, y1 - y0), color);
			}
			return true;
		}

		private static readonly System.Collections.Generic.Dictionary<(Texture2D, char, char), Vector4> inkMargins =
			new System.Collections.Generic.Dictionary<(Texture2D, char, char), Vector4>();

		// The blank margins, in UI units, between a text glyph cell's edges and the ink of a
		// horizontal line glyph (top and bottom) and of a vertical one (left and right): x left,
		// y top, z right, w bottom.
		private static Vector4 InkMargins(char hz, char vt)
		{
			if (inkMargins.TryGetValue((text, hz, vt), out Vector4 v))
				return v;
			v = Vector4.zero;
			try
			{
				int cw = text.width / 16, chh = text.height / 16;
				Color32[] px = text.GetPixels32();
				bool Ink(int code, int x, int y) => px[((15 - (code >> 4)) * chh + y) * text.width + (code & 15) * cw + x].a >= 128;
				int hc = Cp437.CodeOrQuestion(hz), vc = Cp437.CodeOrQuestion(vt);
				// Texture rows count up from the bottom of the cell.
				int top = -1, bottom = -1, left = -1, right = -1;
				for (int y = chh - 1; y >= 0 && top < 0; y--)
					for (int x = 0; x < cw; x++)
						if (Ink(hc, x, y)) { top = chh - 1 - y; break; }
				for (int y = 0; y < chh && bottom < 0; y++)
					for (int x = 0; x < cw; x++)
						if (Ink(hc, x, y)) { bottom = y; break; }
				for (int x = 0; x < cw && left < 0; x++)
					for (int y = 0; y < chh; y++)
						if (Ink(vc, x, y)) { left = x; break; }
				for (int x = cw - 1; x >= 0 && right < 0; x--)
					for (int y = 0; y < chh; y++)
						if (Ink(vc, x, y)) { right = cw - 1 - x; break; }
				float sx = CellSize / 2f / cw, sy = CellSize / chh;
				v = new Vector4(Pixel(Mathf.Max(0, left) * sx), Pixel(Mathf.Max(0, top) * sy), Pixel(Mathf.Max(0, right) * sx), Pixel(Mathf.Max(0, bottom) * sy));
			}
			catch (UnityException)
			{
				// An unreadable atlas keeps the frame inside r.
			}
			inkMargins[(text, hz, vt)] = v;
			return v;
		}

		// A box-drawn frame along r's edges, in half-width text glyphs (a cell wide by two tall), so
		// horizontal and vertical lines come from the same font at the same scale. Its ink
		// stays within r (windows clip their backgrounds to their own rect). Edge cells stretch a
		// little along their line's length, never across it, so that each edge holds a whole
		// number of them and the lines stay unbroken. A topGap leaves that much of the top edge
		// open from the left, as for a title or a hotkey, with the corner turned into a side.
		public static void Frame(Rect r, Lines lines, Color color, float topGap = 0f)
		{
			if (!Ready)
				return;
			float w = CellSize / 2f, h = CellSize;
			bool box = LineDrawing;
			bool dbl = lines == Lines.Double;
			char hz = box ? (dbl ? '═' : '─') : '-';
			char vt = box ? (dbl ? '║' : '│') : '|';
			char tl = box ? (dbl ? '╔' : '┌') : '+', tr = box ? (dbl ? '╗' : '┐') : '+';
			char bl = box ? (dbl ? '╚' : '└') : '+', br = box ? (dbl ? '╝' : '┘') : '+';
			if (r.width < 2f * w || r.height < 2f * h)
				return;
			// Line glyphs keep their ink in the middle of the cell. Moving the frame out by the
			// blank margin puts its outermost ink on r's edge, as vanilla's 1-pixel border is,
			// and leaves the content inside r clear; only blank pixels fall outside r, where a
			// group may clip them.
			Vector4 m = InkMargins(hz, vt);
			r = new Rect(r.x - m.x, r.y - m.y, r.width + m.x + m.z, r.height + m.y + m.w);
			float innerW = r.width - 2f * w, innerH = r.height - 2f * h;
			if (innerW > 0.5f)
			{
				int n = Mathf.Max(1, Mathf.RoundToInt(innerW / w));
				float cw = innerW / n;
				for (int i = 0; i < n; i++)
				{
					float x = Pixel(r.x + w + i * cw), x2 = Pixel(r.x + w + (i + 1) * cw);
					if (x >= r.x + topGap)
						TextGlyph(new Rect(x, r.y, x2 - x, h), hz, color);
					TextGlyph(new Rect(x, r.yMax - h, x2 - x, h), hz, color);
				}
			}
			if (innerH > 0.5f)
			{
				int n = Mathf.Max(1, Mathf.RoundToInt(innerH / h));
				float ch = innerH / n;
				for (int j = 0; j < n; j++)
				{
					float y = Pixel(r.y + h + j * ch), y2 = Pixel(r.y + h + (j + 1) * ch);
					TextGlyph(new Rect(r.x, y, w, y2 - y), vt, color);
					TextGlyph(new Rect(r.xMax - w, y, w, y2 - y), vt, color);
				}
			}
			TextGlyph(new Rect(r.x, r.y, w, h), topGap > 0f ? vt : tl, color);
			TextGlyph(new Rect(r.xMax - w, r.y, w, h), tr, color);
			TextGlyph(new Rect(r.x, r.yMax - h, w, h), bl, color);
			TextGlyph(new Rect(r.xMax - w, r.yMax - h, w, h), br, color);
		}
	}
}
