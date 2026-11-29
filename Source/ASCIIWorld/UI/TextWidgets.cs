using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// Vanilla's widgets as text-grid elements: checkboxes [x] [ ] [-], radio buttons (*) ( ), the
	// slider's rail and handle, the small close button, fillable bars, and IMGUI's text fields
	// and scroll bars. Vanilla keeps all of their behavior; only the drawing changes.
	public static class TextWidgets
	{
		// Every GUI.DrawTexture(Rect, Texture) call in Verse.Widgets goes through Draw, which draws
		// the textures listed here as glyphs and passes every other texture to vanilla.
		private static readonly Dictionary<Texture, Action<Rect>> painters = new Dictionary<Texture, Action<Rect>>();
		private static Texture2D sliderRail;

		private static readonly MethodInfo guiDrawTexture = AccessTools.Method(typeof(GUI), nameof(GUI.DrawTexture), new[] { typeof(Rect), typeof(Texture) });

		public static int PatchedMethods;

		public static void Apply(Harmony harmony)
		{
			var transpiler = new HarmonyMethod(typeof(TextWidgets), nameof(Transpiler));
			foreach (MethodInfo m in typeof(Widgets).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
			{
				if (m.IsGenericMethodDefinition || m.GetMethodBody() == null)
					continue;
				if (!PatchProcessor.GetCurrentInstructions(m).Any(i => i.Calls(guiDrawTexture)))
					continue;
				harmony.Patch(m, transpiler: transpiler);
				PatchedMethods++;
			}
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawAtlas), new[] { typeof(Rect), typeof(Texture2D) }),
				prefix: new HarmonyMethod(typeof(TextWidgets), nameof(DrawAtlasPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.FillableBar), new[] { typeof(Rect), typeof(float), typeof(Texture2D), typeof(Texture2D), typeof(bool) }),
				prefix: new HarmonyMethod(typeof(TextWidgets), nameof(FillableBarPrefix)));
		}

		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			MethodInfo draw = AccessTools.Method(typeof(TextWidgets), nameof(Draw));
			foreach (CodeInstruction i in instructions)
			{
				if (i.Calls(guiDrawTexture))
					i.operand = draw;
				yield return i;
			}
		}

		private static void EnsurePainters()
		{
			if (painters.Count > 0)
				return;
			Texture2D Field(string name) => (Texture2D)AccessTools.Field(typeof(Widgets), name).GetValue(null);
			painters[Widgets.CheckboxOnTex] = r => Boxed(r, '[', 'x', ']', Glyphs.Literal("LightGreen", "64DC64"));
			painters[Widgets.CheckboxOffTex] = r => Boxed(r, '[', ' ', ']', Color.clear);
			painters[Widgets.CheckboxPartialTex] = r => Boxed(r, '[', '-', ']', Glyphs.Literal("Yellow", "E6D25A"));
			painters[Widgets.RadioButOnTex] = r => Boxed(r, '(', '*', ')', Glyphs.Literal("LightGreen", "64DC64"));
			painters[Field("RadioButOffTex")] = r => Boxed(r, '(', ' ', ')', Color.clear);
			painters[Field("SliderHandle")] = r => Centered(r, '█', 1, GUI.color);
			painters[TexButton.CloseXSmall] = r => Centered(r, 'X', 1, Mouse.IsOver(r) ? Glyphs.Literal("LightRed", "FF6464") : GUI.color);
			sliderRail = Field("SliderRailAtlas");
		}

		// Unity allows GUI drawing only inside OnGUI; Verse.Widgets is only called there.
		public static void Draw(Rect position, Texture image)
		{
			if (Theme.On && image != null)
			{
				EnsurePainters();
				if (painters.TryGetValue(image, out Action<Rect> paint))
				{
					paint(position);
					return;
				}
			}
			GUI.DrawTexture(position, image);
		}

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

		// The slider's rail, a line of ─ along its middle, and the subtle buttons (Chrome).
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
