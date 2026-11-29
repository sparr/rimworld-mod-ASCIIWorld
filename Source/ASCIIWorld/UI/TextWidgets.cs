using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using RimWorld;
using Verse;

namespace ASCIIWorld.Interface
{
	// Vanilla's widgets as text-grid elements: checkboxes [x] [ ] [-], radio buttons (*) ( ), the
	// slider's rail and handle, the small close button, fillable bars, and IMGUI's text fields
	// and scroll bars. Vanilla keeps all of their behavior; only the drawing changes.
	public static class TextWidgets
	{
		private static readonly Dictionary<Texture, Action<Rect>> painters = new Dictionary<Texture, Action<Rect>>();
		private static Texture2D sliderRail;

		// The method every GUI.DrawTexture overload ends in: UnityStubs' DrawTextureImpl on 1.7,
		// and on 1.6 Unity's internal overload with the most parameters. Both are too large to
		// be inlined into the overloads that call them, so one prefix sees every call, from the
		// game and from other mods.
		public static MethodInfo DrawTextureTarget()
		{
			MethodInfo impl = AccessTools.Method(typeof(GUI), "DrawTextureImpl");
			if (impl != null)
				return impl;
			return typeof(GUI).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
				.Where(m => m.Name == nameof(GUI.DrawTexture))
				.OrderByDescending(m => m.GetParameters().Length)
				.First();
		}

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.BeginScrollView)),
				transpiler: new HarmonyMethod(typeof(TextWidgets), nameof(ScrollViewTranspiler)));
			harmony.Patch(DrawTextureTarget(), prefix: new HarmonyMethod(typeof(TextWidgets), nameof(DrawTexturePrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawAtlas), new[] { typeof(Rect), typeof(Texture2D) }),
				prefix: new HarmonyMethod(typeof(TextWidgets), nameof(DrawAtlasPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.FillableBar), new[] { typeof(Rect), typeof(float), typeof(Texture2D), typeof(Texture2D), typeof(bool) }),
				prefix: new HarmonyMethod(typeof(TextWidgets), nameof(FillableBarPrefix)));
		}

		// Scroll views in whole rows of the grid: the wheel already moves in steps, and dragging
		// the scroll bar is drawn at the nearest row too. The exact position is kept, so a drag
		// of less than a row still adds up.
		public static IEnumerable<CodeInstruction> ScrollViewTranspiler(IEnumerable<CodeInstruction> instructions)
		{
			MethodInfo plain = AccessTools.Method(typeof(GUI), nameof(GUI.BeginScrollView), new[] { typeof(Rect), typeof(Vector2), typeof(Rect) });
			MethodInfo styled = AccessTools.Method(typeof(GUI), nameof(GUI.BeginScrollView), new[] { typeof(Rect), typeof(Vector2), typeof(Rect), typeof(GUIStyle), typeof(GUIStyle) });
			foreach (CodeInstruction i in instructions)
			{
				if (i.Calls(plain))
					i.operand = AccessTools.Method(typeof(TextWidgets), nameof(BeginScrollViewRows));
				else if (i.Calls(styled))
					i.operand = AccessTools.Method(typeof(TextWidgets), nameof(BeginScrollViewRowsStyled));
				yield return i;
			}
		}

		public static Vector2 BeginScrollViewRows(Rect outRect, Vector2 pos, Rect viewRect)
		{
			if (!Theme.On)
				return GUI.BeginScrollView(outRect, pos, viewRect);
			bool wheel = Event.current.type == EventType.ScrollWheel;
			Vector2 shown = RowPosition(pos, outRect, viewRect);
			Vector2 result = GUI.BeginScrollView(outRect, shown, viewRect);
			return Scrolled(pos, shown, result, wheel);
		}

		public static Vector2 BeginScrollViewRowsStyled(Rect outRect, Vector2 pos, Rect viewRect, GUIStyle h, GUIStyle v)
		{
			if (!Theme.On)
				return GUI.BeginScrollView(outRect, pos, viewRect, h, v);
			bool wheel = Event.current.type == EventType.ScrollWheel;
			Vector2 shown = RowPosition(pos, outRect, viewRect);
			Vector2 result = GUI.BeginScrollView(outRect, shown, viewRect, h, v);
			return Scrolled(pos, shown, result, wheel);
		}

		// A wheel step moves the exact position by its amount, so steps smaller than a row still
		// add up; a drag of the scroll bar sets the position.
		private static Vector2 Scrolled(Vector2 pos, Vector2 shown, Vector2 result, bool wheel) =>
			result == shown ? pos : wheel ? pos + (result - shown) : result;

		// The vertical position rounded to a whole cell, except at the bottom, which stays
		// reachable when the content's height is not a whole number of cells.
		private static Vector2 RowPosition(Vector2 pos, Rect outRect, Rect viewRect)
		{
			float cell = UiGlyphs.CellSize;
			float max = Mathf.Max(0f, viewRect.height - outRect.height);
			if (pos.y >= max - 0.5f)
				return pos;
			return new Vector2(pos.x, Mathf.Min(Mathf.Round(pos.y / cell) * cell, max));
		}

		private static void EnsurePainters()
		{
			if (painters.Count > 0)
				return;
			Texture2D Field(string name) => (Texture2D)AccessTools.Field(typeof(Widgets), name).GetValue(null);
			painters[Widgets.CheckboxOnTex] = r =>
			{
				if (Small(r))
					Centered(r, UiGlyphs.LineDrawing ? '√' : 'v', 1, Glyphs.Literal("LightGreen", "64DC64") * GUI.color);
				else
					Boxed(r, '[', 'x', ']', Glyphs.Literal("LightGreen", "64DC64"));
			};
			painters[Widgets.CheckboxOffTex] = r =>
			{
				if (Small(r))
					Centered(r, 'x', 1, Glyphs.Literal("Red", "B43C3C") * GUI.color);
				else
					Boxed(r, '[', ' ', ']', Color.clear);
			};
			// The soft dark backdrop behind labels on the map and gizmos: flat.
			Texture2D grayTextBg = ContentFinder<Texture2D>.Get("UI/Overlays/GrayTextBG", reportFailure: false);
			if (grayTextBg != null)
				painters[grayTextBg] = r =>
				{
					Color bg = Glyphs.BackgroundColor;
					bg.a = 0.75f * GUI.color.a;
					UiGlyphs.Fill(r, bg);
				};
			MainMenu.Register(painters);
			// The chosen storyteller's highlight: a frame.
			Texture2D storytellerHighlight = ContentFinder<Texture2D>.Get("UI/HeroArt/Storytellers/Highlight", reportFailure: false);
			if (storytellerHighlight != null)
				painters[storytellerHighlight] = r => UiGlyphs.Frame(r, UiGlyphs.Lines.Double, Glyphs.Literal("White", "FFFFFF"));
			// Schedule hours: the assignment's color with its initial, as the plan's one letter
			// per hour. Wide rects (the assignment selector's buttons) keep only the color, since
			// vanilla labels them.
			foreach (TimeAssignmentDef ta in DefDatabase<TimeAssignmentDef>.AllDefsListForReading)
			{
				TimeAssignmentDef def = ta;
				painters[def.ColorTexture] = r =>
				{
					Color c = def.color;
					c.a *= GUI.color.a;
					UiGlyphs.Fill(r, c * new Color(0.55f, 0.55f, 0.55f, 1f));
					if (r.width < 1.5f * UiGlyphs.CellSize && !def.LabelCap.NullOrEmpty())
						Centered(r, char.ToUpperInvariant(def.LabelCap.RawText[0]), 1, Glyphs.Literal("White", "FFFFFF"));
				};
			}
			// The colonist bar's background, the same texture as a gizmo's.
			painters[ColonistBar.BGTex] = r => Chrome.Gizmo(r, false, null);
			painters[Widgets.CheckboxPartialTex] = r => Boxed(r, '[', '-', ']', Glyphs.Literal("Yellow", "E6D25A"));
			painters[Widgets.RadioButOnTex] = r => Boxed(r, '(', '*', ')', Glyphs.Literal("LightGreen", "64DC64"));
			painters[Field("RadioButOffTex")] = r => Boxed(r, '(', ' ', ')', Color.clear);
			painters[Field("SliderHandle")] = r => Centered(r, '█', 1, GUI.color);
			painters[TexButton.CloseXSmall] = r => Centered(r, 'X', 1, Mouse.IsOver(r) ? Glyphs.Literal("LightRed", "FF6464") : GUI.color);
			sliderRail = Field("SliderRailAtlas");
		}

		// Draws the textures listed here, and the icons in Icons, as glyphs; every other texture
		// goes on to vanilla. GUI.DrawTexture runs only inside OnGUI, as these draws need.
		public static bool DrawTexturePrefix(Rect position, Texture image)
		{
			if (image == null || !Theme.On)
				return true;
			EnsurePainters();
			if (painters.TryGetValue(image, out Action<Rect> paint))
			{
				paint(position);
				return false;
			}
			return !Icons.TryDraw(position, image);
		}

		// Too small for three text glyphs at half size, as the marks on WidgetRow's toggle icons.
		private static bool Small(Rect r) => r.width < 1.5f * UiGlyphs.CellSize * 0.75f;

		// Three text glyphs centered in r, like [x]: the outer two in the bracket color, the middle
		// one in mark's color.
		private static void Boxed(Rect r, char open, char mark, char close, Color markColor)
		{
			float w = UiGlyphs.CellSize / 2f, h = UiGlyphs.CellSize;
			float scale = Mathf.Min(1f, r.width / (3f * w), r.height / h);
			w *= scale;
			h *= scale;
			float x = r.center.x - 1.5f * w, y = r.center.y - h / 2f;
			Color tint = GUI.color;
			Color bracket = Theme.ButtonBracket * tint;
			UiGlyphs.TextGlyph(new Rect(x, y, w, h), open, bracket);
			if (mark != ' ')
				UiGlyphs.TextGlyph(new Rect(x + w, y, w, h), mark, markColor * tint);
			UiGlyphs.TextGlyph(new Rect(x + 2f * w, y, w, h), close, bracket);
		}

		// n text glyphs of c, centered in r and scaled down to fit it.
		private static void Centered(Rect r, char c, int n, Color color)
		{
			float w = UiGlyphs.CellSize / 2f, h = UiGlyphs.CellSize;
			float scale = Mathf.Min(1f, r.width / (n * w), r.height / h);
			w *= scale;
			h *= scale;
			float x = r.center.x - n * w / 2f, y = r.center.y - h / 2f;
			for (int i = 0; i < n; i++)
				UiGlyphs.TextGlyph(new Rect(x + i * w, y, w, h), c, color);
		}

		// The slider's rail, a line of ─ along its middle; the subtle buttons (Chrome); tooltips;
		// and float menu options.
		public static bool DrawAtlasPrefix(Rect rect, Texture2D atlas)
		{
			if (!Theme.On)
				return true;
			EnsurePainters();
			if (Chrome.IsSubtleButton(atlas))
			{
				Chrome.SubtleButton(rect);
				return false;
			}
			if (atlas == ActiveTip.TooltipBGAtlas)
			{
				UiGlyphs.Fill(rect, Theme.WindowBg);
				UiGlyphs.Frame(rect, UiGlyphs.Lines.Single, Theme.WindowFrame);
				return false;
			}
			if (atlas == TexUI.FloatMenuOptionBG)
			{
				// Drawn over vanilla's fill, before the label: flat, by state. Vanilla dims the
				// text color of disabled options, which is set by now.
				Color c = GUI.color;
				bool disabled = c.r < 0.95f || c.g < 0.95f;
				Color bg = disabled ? Theme.WindowBg : Mouse.IsOver(rect) ? Theme.ButtonOver : Theme.ButtonBg;
				bg.a = c.a;
				UiGlyphs.Fill(rect, bg);
				Menus.OptionLetter(rect, disabled);
				return false;
			}
			if (atlas != sliderRail)
				return true;
			float w = UiGlyphs.CellSize / 2f, h = UiGlyphs.CellSize;
			int n = Mathf.Max(1, Mathf.RoundToInt(rect.width / w));
			float cw = rect.width / n;
			char line = UiGlyphs.LineDrawing ? '─' : '-';
			for (int i = 0; i < n; i++)
				UiGlyphs.TextGlyph(new Rect(rect.x + i * cw, rect.center.y - h / 2f, cw, h), line, GUI.color);
			return false;
		}

		// A bar as text: the filled part in whole half-cells of the bar's own color, the rest as ░
		// when the bar has a background (without one, as on the main buttons, vanilla draws
		// only the fill).
		public static bool FillableBarPrefix(Rect rect, float fillPercent, Texture2D fillTex, Texture2D bgTex, bool doBorder, ref Rect __result)
		{
			if (!Theme.On)
				return true;
			if (doBorder)
			{
				GUI.DrawTexture(rect, BaseContent.BlackTex);
				rect = rect.ContractedBy(3f);
			}
			__result = rect;
			float w = UiGlyphs.CellSize / 2f;
			int cells = Mathf.Max(1, Mathf.RoundToInt(rect.width / w));
			float cw = rect.width / cells;
			int filled = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(fillPercent) * cells), 0, cells);
			if (filled > 0)
				GUI.DrawTexture(new Rect(rect.x, rect.y, filled * cw, rect.height), fillTex);
			if (bgTex == null)
				return false;
			Color empty = Glyphs.Literal("DarkGray", "505050") * GUI.color;
			for (int i = filled; i < cells; i++)
				UiGlyphs.TextGlyph(new Rect(rect.x + i * cw, rect.y, cw, rect.height), UiGlyphs.LineDrawing ? '░' : '.', empty);
			return false;
		}

		// IMGUI's own text fields and scroll bars, from its skin: flat while the theme is on.
		private static readonly List<(GUIStyleState state, Texture2D vanilla)> skinStates = new List<(GUIStyleState, Texture2D)>();
		private static bool skinThemed;

		public static void UpdateSkin()
		{
			bool want = Theme.On;
			if (want == skinThemed)
				return;
			if (skinStates.Count == 0)
				CollectSkin();
			if (want)
			{
				foreach ((GUIStyleState state, Texture2D _) in skinStates)
					state.background = Flat(state);
			}
			else
			{
				foreach ((GUIStyleState state, Texture2D vanilla) in skinStates)
					state.background = vanilla;
			}
			skinThemed = want;
		}

		private static readonly Dictionary<GUIStyleState, Texture2D> flats = new Dictionary<GUIStyleState, Texture2D>();
		private static readonly HashSet<GUIStyleState> thumbs = new HashSet<GUIStyleState>();

		private static Texture2D Flat(GUIStyleState state)
		{
			if (!flats.TryGetValue(state, out Texture2D t))
			{
				Color c = thumbs.Contains(state) ? new Color(0.45f, 0.45f, 0.45f, 1f) : new Color(0.08f, 0.08f, 0.08f, 1f);
				t = SolidColorMaterials.NewSolidColorTexture(c);
				flats[state] = t;
			}
			return t;
		}

		private static void CollectSkin()
		{
			var styles = new List<(GUIStyle style, bool thumb)>
			{
				(GUI.skin.textField, false), (GUI.skin.textArea, false),
				(GUI.skin.verticalScrollbar, false), (GUI.skin.verticalScrollbarThumb, true),
				(GUI.skin.horizontalScrollbar, false), (GUI.skin.horizontalScrollbarThumb, true),
			};
			// Verse.Text made its own copies of the text field styles at startup.
			foreach (string field in new[] { "textFieldStyles", "textAreaStyles" })
				foreach (GUIStyle s in (GUIStyle[])AccessTools.Field(typeof(Text), field).GetValue(null))
					styles.Add((s, false));
			foreach ((GUIStyle style, bool thumb) in styles)
			{
				if (style == null)
					continue;
				foreach (GUIStyleState st in new[] { style.normal, style.hover, style.active, style.focused, style.onNormal, style.onHover, style.onActive, style.onFocused })
				{
					if (st == null || st.background == null || skinStates.Any(p => p.state == st))
						continue;
					skinStates.Add((st, st.background));
					if (thumb)
						thumbs.Add(st);
				}
			}
		}
	}
}
