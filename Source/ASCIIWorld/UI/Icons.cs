using System;
using System.Linq;
using System.Collections.Generic;
using ASCIIWorld.Core;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// One icon from Common/Defs/UiIcons.xml: a texture at a vanilla path, drawn as a glyph
	// instead. One character draws as a square glyph; more than one, as a run of text glyphs.
	public class UiIcon
	{
		public string tex;
		public string glyph = "";
		public string ascii = "";
		public ColorSpec fg = new ColorSpec();
		// Text glyphs even for one character, to match neighbors drawn as text.
		public bool text;
		// The color comes from GUI.color, as for textures vanilla tints (letters by their kind).
		public bool tint;
		// A block of the color, darkened, filling the whole rect, with the glyph in its top left
		// cell, for icons vanilla draws labels over (letters).
		public bool block;
	}

	public class UiIconDef : Def
	{
		public List<UiIcon> icons = new List<UiIcon>();
	}

	// Vanilla's icons as glyphs: things and terrain show the glyph they have on the map, pawn
	// portraits show the pawn's glyph, and the textures in UiIconDefs show their glyphs. Icons
	// with no glyph keep vanilla's texture.
	public static class Icons
	{
		private struct Entry
		{
			public string Text;
			public Look Look;
			public bool Tint, Block;
			public char Glyph;
		}

		private static readonly Dictionary<Texture, Entry> byTexture = new Dictionary<Texture, Entry>();
		private static readonly Dictionary<Texture, Pawn> portraits = Caches.Track(new Dictionary<Texture, Pawn>());
		private static int builtFor = -1;
		private static bool builtLineDrawing;


		// Whether tex draws as a glyph (or text) while the theme is on.
		public static bool Has(Texture tex)
		{
			if (tex == null)
				return false;
			EnsureBuilt();
			return byTexture.ContainsKey(tex);
		}

		// The table's state for one texture, for a failing test's message.
		public static string Describe(Texture tex, string path)
		{
			EnsureBuilt();
			Texture2D found = ContentFinder<Texture2D>.Get(path, reportFailure: false);
			int defs = DefDatabase<UiIconDef>.AllDefsListForReading.Count;
			bool listed = DefDatabase<UiIconDef>.AllDefsListForReading.Any(d => d.icons.Any(i => i.tex == path));
			return $"theme {Theme.On}, {byTexture.Count} textures mapped, {defs} UiIconDefs, {path} listed {listed}, "
				+ $"ContentFinder gives {(found == null ? "null" : found == tex ? "the same texture" : "another texture " + found.name)}, "
				+ $"mapped {byTexture.ContainsKey(tex)}, portrait {portraits.ContainsKey(tex)}";
		}

		// Named textures that reached the hook with no glyph, for the test report.
		public static readonly HashSet<string> Unmapped = new HashSet<string>();

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(Icons));
			p.Patch(typeof(Widgets), nameof(Widgets.ThingIcon), new[] { typeof(Rect), typeof(Thing), typeof(float), typeof(Rot4?), typeof(bool), typeof(float), typeof(bool) }, prefix: nameof(ThingIconPrefix));
			p.Patch(typeof(Widgets), nameof(Widgets.ThingIcon), new[] { typeof(Rect), typeof(ThingDef), typeof(ThingDef), typeof(ThingStyleDef), typeof(float), typeof(Color?), typeof(int?), typeof(float) }, prefix: nameof(ThingDefIconPrefix));
			p.Patch(typeof(Widgets), nameof(Widgets.DefIcon), prefix: nameof(DefIconPrefix));
			p.Patch(typeof(PortraitsCache), nameof(PortraitsCache.Get), postfix: nameof(PortraitPostfix));
		}

		private static void EnsureBuilt()
		{
			if (builtFor == Glyphs.Generation && builtLineDrawing == UiGlyphs.LineDrawing)
				return;
			builtFor = Glyphs.Generation;
			builtLineDrawing = UiGlyphs.LineDrawing;
			byTexture.Clear();
			// A def that throws here (another mod's, such as a stuff-made def with no stuff to make
			// it from) is skipped with a warning, so the rest of the table still builds.
			foreach (ThingDef d in DefDatabase<ThingDef>.AllDefsListForReading)
			{
				if (d.uiIcon == null || d.uiIcon == BaseContent.BadTex || byTexture.ContainsKey(d.uiIcon))
					continue;
				Look l;
				try
				{
					l = Glyphs.ForDef(d, d.MadeFromStuff ? GenStuff.DefaultStuffFor(d) : null);
				}
				catch (Exception e)
				{
					Log.Warning($"[ASCIIWorld] no icon glyph for {d.defName} ({d.modContentPack?.Name}): {e.GetType().Name}: {e.Message}");
					continue;
				}
				if (!l.Hidden)
					byTexture[d.uiIcon] = new Entry { Look = l };
			}
			foreach (TerrainDef d in DefDatabase<TerrainDef>.AllDefsListForReading)
			{
				if (d.uiIcon == null || byTexture.ContainsKey(d.uiIcon))
					continue;
				Look l;
				try
				{
					l = Glyphs.ForTerrain(d);
				}
				catch (Exception e)
				{
					Log.Warning($"[ASCIIWorld] no icon glyph for {d.defName} ({d.modContentPack?.Name}): {e.GetType().Name}: {e.Message}");
					continue;
				}
				if (!l.Hidden)
					byTexture[d.uiIcon] = new Entry { Look = l };
			}
			// Faction icons: @ in the color vanilla tints them with, as settlements are on the
			// world map.
			foreach (FactionDef f in DefDatabase<FactionDef>.AllDefsListForReading)
			{
				Texture2D icon;
				try
				{
					icon = f.FactionIcon;
				}
				catch
				{
					continue;
				}
				if (icon != null && icon != BaseContent.BadTex && !byTexture.ContainsKey(icon))
					byTexture[icon] = new Entry { Glyph = '@', Tint = true, Look = new Look { Code = Glyphs.Code('@'), Fg = Ink.White, Bg = Glyphs.BackgroundColor } };
			}
			// Storytellers: their initial, in a color for each of vanilla's three.
			foreach (StorytellerDef st in DefDatabase<StorytellerDef>.AllDefsListForReading)
			{
				string label = st.LabelCap.RawText ?? st.defName;
				char initial = label.Length > 0 ? label[0] : '?';
				Color32 color = st.defName == "Cassandra" ? Glyphs.Literal("LightRed", "FF6450")
					: st.defName == "Phoebe" ? Ink.LightGreen
					: st.defName == "Randy" ? Ink.Yellow
					: Ink.White;
				foreach (Texture2D tex in new[] { st.portraitTinyTex, st.portraitLargeTex })
					if (tex != null && !byTexture.ContainsKey(tex))
						byTexture[tex] = new Entry { Glyph = initial, Look = new Look { Code = Glyphs.Code(initial), Fg = color, Bg = Glyphs.BackgroundColor } };
			}
			// The authored icons win over a thing's icon at the same texture.
			foreach (UiIconDef def in DefDatabase<UiIconDef>.AllDefsListForReading)
			{
				foreach (UiIcon icon in def.icons)
				{
					try
					{
						Texture2D tex = ContentFinder<Texture2D>.Get(icon.tex, reportFailure: false);
						if (tex == null)
							continue;
						string s = !UiGlyphs.LineDrawing && !icon.ascii.NullOrEmpty() ? icon.ascii : icon.glyph;
						if (s.NullOrEmpty())
							continue;
						byTexture[tex] = new Entry
						{
							Text = s.Length > 1 || icon.text ? s : null,
							Tint = icon.tint,
							Block = icon.block,
							Glyph = s[0],
							Look = new Look { Code = Glyphs.Code(s[0]), Fg = Glyphs.Resolve(icon.fg, null, null, false), Bg = Glyphs.BackgroundColor },
						};
					}
					catch (Exception e)
					{
						Log.Warning($"[ASCIIWorld] icon {icon.tex} in {def.defName} skipped: {e.GetType().Name}: {e.Message}");
					}
				}
			}
		}

		public static void PortraitPostfix(Pawn pawn, RenderTexture __result)
		{
			if (__result != null && pawn != null)
				portraits[__result] = pawn;
		}

		// The single glyph tex draws as, with tint as GUI.color for textures vanilla tints, or false
		// for a texture with none, or one drawn as text or a block.
		public static bool TryLook(Texture tex, Color tint, out Look look)
		{
			look = default;
			if (tex == null || !Theme.On || portraits.ContainsKey(tex))
				return false;
			EnsureBuilt();
			if (!byTexture.TryGetValue(tex, out Entry e) || e.Text != null || e.Block)
				return false;
			look = e.Look;
			if (e.Tint)
				look.Fg = (Color32)new Color(tint.r, tint.g, tint.b, 1f);
			return true;
		}

		// The rect inside r an icon's square glyph fills.

		// Draws tex's glyph in r, or returns false for a texture with none.
		public static bool TryDraw(Rect r, Texture tex, bool dim = false)
		{
			if (tex == null || !Theme.On)
				return false;
			if (portraits.TryGetValue(tex, out Pawn p))
			{
				if (p.Destroyed && !p.Dead)
				{
					portraits.Remove(tex);
					return false;
				}
				// Portraits stand in rects taller than the box they belong to (the colonist bar's
				// extends above its box), so the glyph goes in the bottom square.
				float side = Mathf.Min(r.width, r.height);
				Draw(new Rect(r.center.x - side / 2f, r.yMax - side, side, side), Glyphs.ForPawn(p), dim);
				return true;
			}
			EnsureBuilt();
			if (!byTexture.TryGetValue(tex, out Entry e))
			{
				if (Unmapped.Count < 500 && !tex.name.NullOrEmpty() && !tex.name.StartsWith("SolidColorTex"))
					Unmapped.Add(tex.name);
				return false;
			}
			if (e.Tint)
				e.Look.Fg = (Color32)new Color(GUI.color.r, GUI.color.g, GUI.color.b, 1f);
			if (e.Block)
			{
				Color fill = (Color)e.Look.Fg * 0.45f;
				fill.a = GUI.color.a;
				UiGlyphs.Fill(r, fill);
				float w = UiGlyphs.TextWidth;
				UiGlyphs.TextGlyph(new Rect(UiGlyphs.Pixel(r.x + 2f), UiGlyphs.Pixel(r.y), w, UiGlyphs.CellSize), e.Glyph, Tinted(e.Look.Fg, dim));
			}
			else if (e.Text != null)
				DrawText(r, e.Text, e.Look.Fg, dim);
			else
				Draw(r, e.Look, dim);
			return true;
		}

		// The largest whole number of cells that fits r with room to spare, or r itself when it is
		// smaller than a cell, centered in r.
		public static Rect GlyphRect(Rect r)
		{
			float cell = UiGlyphs.CellSize;
			float side = Mathf.Min(r.width, r.height);
			float size = side >= cell ? cell * Mathf.Max(1f, Mathf.Floor(side * 0.7f / cell)) : side;
			return new Rect(UiGlyphs.Pixel(r.center.x - size / 2f), UiGlyphs.Pixel(r.center.y - size / 2f), size, size);
		}

		private static Color Tinted(Color32 c, bool dim)
		{
			Color col = c;
			if (dim)
				col = Color.Lerp(col, Color.gray, 0.6f) * 0.7f;
			col.a = GUI.color.a;
			return col;
		}

		public static void Draw(Rect r, Look look, bool dim = false)
		{
			Rect g = GlyphRect(r);
			Color32 bg = look.Bg, ground = Glyphs.BackgroundColor;
			if (!Glyphs.SameRgb(bg, ground))
				UiGlyphs.Fill(g, Tinted(bg, dim));
			UiGlyphs.SquareCode(g, look.Code, Tinted(look.Fg, dim));
		}

		private static void DrawText(Rect r, string s, Color32 fg, bool dim)
		{
			float cell = UiGlyphs.CellSize;
			float scale = Mathf.Max(1f, Mathf.Floor(Mathf.Min(r.height * 0.7f / cell, r.width * 0.8f / (s.Length * cell / 2f))));
			float w = cell / 2f * scale, h = cell * scale;
			if (s.Length * w > r.width || h > r.height)
			{
				float fit = Mathf.Min(r.width / (s.Length * w), r.height / h);
				w *= fit;
				h *= fit;
			}
			float x = UiGlyphs.Pixel(r.center.x - s.Length * w / 2f), y = UiGlyphs.Pixel(r.center.y - h / 2f);
			Color c = Tinted(fg, dim);
			for (int i = 0; i < s.Length; i++)
				UiGlyphs.TextGlyph(new Rect(x + i * w, y, w, h), s[i], c);
		}

		public static bool ThingIconPrefix(Rect rect, Thing thing, bool grayscale)
		{
			if (!Theme.On || thing == null)
				return true;
			Look l = Glyphs.For(thing.GetInnerIfMinified());
			if (l.Hidden)
				return true;
			Draw(rect, l, grayscale);
			return false;
		}

		public static bool ThingDefIconPrefix(Rect rect, ThingDef thingDef, ThingDef stuffDef)
		{
			if (!Theme.On || thingDef == null)
				return true;
			Look l = Glyphs.ForDef(thingDef, stuffDef ?? (thingDef.MadeFromStuff ? GenStuff.DefaultStuffFor(thingDef) : null));
			if (l.Hidden)
				return true;
			Draw(rect, l);
			return false;
		}

		public static bool DefIconPrefix(Rect rect, Def def)
		{
			if (!Theme.On || !(def is TerrainDef t))
				return true;
			Look l = Glyphs.ForTerrain(t);
			if (l.Hidden)
				return true;
			Draw(rect, l);
			return false;
		}
	}
}
