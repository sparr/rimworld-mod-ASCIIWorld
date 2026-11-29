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
			GUI.DrawTextureWithTexCoords(r, text, Uv(Cp437.CodeOrQuestion(c)));
			GUI.color = was;
		}

		// A box-drawn frame just inside r, in half-width text glyphs (a cell wide by two tall), so
		// horizontal and vertical lines come from the same font at the same scale. The frame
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
