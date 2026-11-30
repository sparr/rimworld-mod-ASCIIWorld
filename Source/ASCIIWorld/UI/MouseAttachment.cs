using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// The icon vanilla draws beside the mouse while a designator is selected (GenUI's mouse
	// attachment), as part of the hardware cursor: vanilla's cursor with the icon's glyph where
	// vanilla puts the icon. Vanilla draws the icon in a window placed from the mouse's position,
	// which reaches the screen frames after the hardware cursor has moved on, so it trails the
	// cursor. With vanilla's custom cursor switched off (the system's arrow cannot be drawn into
	// an image), with the mod's "icon in cursor" setting off, or for icons with no single glyph,
	// the icon stays in vanilla's window.
	public static class MouseAttachment
	{
		// GenUI.DrawMouseAttachment's immediate window.
		private const int WindowId = 34003428;
		private static readonly Vector2 Hotspot = new Vector2(3f, 3f);

		private static bool suppressWindow;
		private static int lastFrame = -10;
		private static readonly Dictionary<(int, Color32, Color32, float), Texture2D> cursors = new Dictionary<(int, Color32, Color32, float), Texture2D>();
		private static Texture2D cursorsFor;
		private static Color32[] basePixels;
		private static int baseWidth, baseHeight;
		private static bool baseTried;

		// Whether the cursor shows an attachment now, and the cursor last set, for the in-game tests.
		public static bool InCursor { get; private set; }
		public static Texture2D LastCursor { get; private set; }

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(GenUI), nameof(GenUI.DrawMouseAttachment),
					new[] { typeof(Texture), typeof(string), typeof(float), typeof(Vector2), typeof(Rect?), typeof(Color?), typeof(bool), typeof(Color), typeof(Color?), typeof(System.Action<Rect>) }),
				prefix: new HarmonyMethod(typeof(MouseAttachment), nameof(DrawPrefix)),
				finalizer: new HarmonyMethod(typeof(MouseAttachment), nameof(DrawFinalizer)));
			harmony.Patch(AccessTools.Method(typeof(GenUI), nameof(GenUI.DrawMouseAttachment), new[] { typeof(Texture2D) }),
				prefix: new HarmonyMethod(typeof(MouseAttachment), nameof(DrawSimplePrefix)),
				finalizer: new HarmonyMethod(typeof(MouseAttachment), nameof(DrawFinalizer)));
			harmony.Patch(AccessTools.Method(typeof(WindowStack), nameof(WindowStack.ImmediateWindow)),
				prefix: new HarmonyMethod(typeof(MouseAttachment), nameof(ImmediateWindowPrefix)));
		}

		public static void DrawPrefix(Texture iconTex, float angle, Rect? customRect, Color? iconColor, System.Action<Rect> postDrawAction)
		{
			if (angle == 0f && !customRect.HasValue && postDrawAction == null)
				TryShow(iconTex, iconColor ?? Color.white);
		}

		public static void DrawSimplePrefix(Texture2D icon) => TryShow(icon, Color.white);

		public static System.Exception DrawFinalizer(System.Exception __exception)
		{
			suppressWindow = false;
			return __exception;
		}

		public static bool ImmediateWindowPrefix(int ID) => !(suppressWindow && ID == WindowId);

		private static void TryShow(Texture tex, Color tint)
		{
			if (!Theme.On || !ASCIIWorldMod.Settings.iconInCursor || !Prefs.CustomCursorEnabled || !Icons.TryLook(tex, tint, out Look look))
				return;
			Texture2D cursor = CursorFor(look);
			if (cursor == null)
				return;
			Cursor.SetCursor(cursor, Hotspot, CursorMode.Auto);
			LastCursor = cursor;
			InCursor = true;
			lastFrame = Time.frameCount;
			suppressWindow = true;
		}

		// Called from the UI root each OnGUI: vanilla's cursor again once no attachment has been
		// drawn for a frame.
		public static void Update()
		{
			if (!InCursor || Time.frameCount <= lastFrame + 1)
				return;
			InCursor = false;
			if (Prefs.CustomCursorEnabled)
				CustomCursor.Activate();
			else
				CustomCursor.Deactivate();
		}

		private static Texture2D CursorFor(Look look)
		{
			Texture2D atlas = UiGlyphs.SquareAtlas;
			if (atlas == null || !EnsureBase())
				return null;
			if (atlas != cursorsFor)
			{
				foreach (Texture2D t in cursors.Values)
					Object.Destroy(t);
				cursors.Clear();
				cursorsFor = atlas;
			}
			var key = (look.Code, look.Fg, look.Bg, Prefs.UIScale);
			if (cursors.TryGetValue(key, out Texture2D tex))
				return tex;
			tex = Compose(look, atlas);
			cursors[key] = tex;
			return tex;
		}

		// Vanilla's cursor texture as pixels. A texture that cannot be read is copied through a
		// render texture.
		private static bool EnsureBase()
		{
			if (baseTried)
				return basePixels != null;
			baseTried = true;
			var src = AccessTools.Field(typeof(CustomCursor), "CursorTex").GetValue(null) as Texture2D;
			if (src == null)
				return false;
			try
			{
				basePixels = src.GetPixels32();
			}
			catch (System.Exception)
			{
				basePixels = null;
			}
			if (basePixels == null || basePixels.Length != src.width * src.height)
			{
				try
				{
					RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
					RenderTexture was = RenderTexture.active;
					Graphics.Blit(src, rt);
					RenderTexture.active = rt;
					var copy = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
					copy.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
					copy.Apply(false, false);
					RenderTexture.active = was;
					RenderTexture.ReleaseTemporary(rt);
					basePixels = copy.GetPixels32();
					Object.Destroy(copy);
				}
				catch (System.Exception e)
				{
					Log.Warning($"[ASCIIWorld] the cursor texture cannot be read, so the designator icon stays beside it: {e.Message}");
					basePixels = null;
					return false;
				}
			}
			baseWidth = src.width;
			baseHeight = src.height;
			return true;
		}

		// Vanilla's cursor in the top left, and the glyph where GenUI.DrawMouseAttachment draws its
		// icon (a 32-unit square 8 units right of and 20 below the mouse), at the size Icons draws
		// it there.
		private static Texture2D Compose(Look look, Texture2D atlas)
		{
			float s = Prefs.UIScale;
			Rect icon = Icons.GlyphRectIn(new Rect(8f, 20f, 32f, 32f));
			int gx = Mathf.RoundToInt(Hotspot.x + icon.x * s), gy = Mathf.RoundToInt(Hotspot.y + icon.y * s);
			int gs = Mathf.Max(1, Mathf.RoundToInt(icon.width * s));
			int w = Mathf.Max(baseWidth, gx + gs), h = Mathf.Max(baseHeight, gy + gs);
			var px = new Color32[w * h];
			// Rows here count from the top; textures store them from the bottom.
			int Index(int x, int yTop) => (h - 1 - yTop) * w + x;
			for (int y = 0; y < baseHeight; y++)
				for (int x = 0; x < baseWidth; x++)
					px[Index(x, y)] = basePixels[(baseHeight - 1 - y) * baseWidth + x];
			Color32[] atlasPx = AtlasPixels(atlas);
			int cell = atlas.width / 16;
			int ax = (look.Code & 15) * cell, ay = (15 - (look.Code >> 4)) * cell;
			Color32 ground = Glyphs.BackgroundColor;
			bool fillBg = look.Bg.r != ground.r || look.Bg.g != ground.g || look.Bg.b != ground.b;
			for (int y = 0; y < gs; y++)
			{
				int ty = Mathf.Min(cell - 1, (int)((y + 0.5f) * cell / gs));
				for (int x = 0; x < gs; x++)
				{
					int tx = Mathf.Min(cell - 1, (int)((x + 0.5f) * cell / gs));
					byte a = atlasPx[(ay + cell - 1 - ty) * atlas.width + ax + tx].a;
					Color32 c = look.Fg;
					if (a >= 128)
						c.a = 255;
					else if (fillBg)
						c = new Color32(look.Bg.r, look.Bg.g, look.Bg.b, 255);
					else
						continue;
					px[Index(gx + x, gy + y)] = c;
				}
			}
			var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "ASCIIWorld cursor", filterMode = FilterMode.Point };
			tex.SetPixels32(px);
			tex.Apply(false, false);
			return tex;
		}

		private static Texture2D atlasPixelsFor;
		private static Color32[] atlasPixels;

		private static Color32[] AtlasPixels(Texture2D atlas)
		{
			if (atlas != atlasPixelsFor)
			{
				atlasPixels = atlas.GetPixels32();
				atlasPixelsFor = atlas;
			}
			return atlasPixels;
		}
	}
}
