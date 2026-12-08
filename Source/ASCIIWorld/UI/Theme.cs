using HarmonyLib;
using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// Step 1 of the interface rework for vanilla's own windows: box-drawn frames on window
	// backgrounds and menu sections, and flat [ ] buttons. Vanilla still draws the contents.
	public static class Theme
	{
		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(Theme));
			p.Patch(typeof(Widgets), nameof(Widgets.DrawWindowBackground), new[] { typeof(Rect) }, prefix: nameof(WindowBackgroundPrefix));
			p.Patch(typeof(Widgets), nameof(Widgets.DrawWindowBackground), new[] { typeof(Rect), typeof(Color) }, prefix: nameof(WindowBackgroundTintedPrefix));
			p.Patch(typeof(Widgets), nameof(Widgets.DrawMenuSection), prefix: nameof(MenuSectionPrefix));
			p.Patch(typeof(Widgets), nameof(Widgets.DrawButtonGraphic), prefix: nameof(ButtonGraphicPrefix));
			p.Patch(typeof(Window), nameof(Window.WindowOnGUI), prefix: nameof(WindowOnGUIPrefix));
			p.Patch(typeof(Widgets), nameof(Widgets.DrawBox), prefix: nameof(DrawBoxPrefix));
			p.Patch(typeof(Widgets), "ButtonTextWorker", prefix: nameof(ButtonTextWorkerPrefix));
			p.Patch(typeof(Widgets), nameof(Widgets.DrawWindowBackgroundTutor), prefix: nameof(WindowBackgroundTutorPrefix));
		}

		// GlyphsState first: windows are drawn on the loading screen, before Glyphs may initialize.
		public static bool On => GlyphsState.Active && ASCIIWorldMod.Settings.themeWindows && UiGlyphs.Ready;

		public static Color WindowBg => Glyphs.BackgroundColor;
		public static Color WindowFrame => Glyphs.Literal("LightGray", "A8A8A8");
		public static Color SectionBg => Glyphs.Sixteen ? (Color)Glyphs.BackgroundColor : new Color(0.07f, 0.07f, 0.07f, 1f);
		public static Color SectionFrame => Ink.DarkGray;
		public static Color ButtonBg => Glyphs.Sixteen ? (Color)Glyphs.BackgroundColor : new Color(0.1f, 0.1f, 0.1f, 1f);
		public static Color ButtonOver => Ink.Blue;
		public static Color ButtonDown => Glyphs.Literal("Cyan", "2C7C8C");
		public static Color ButtonBracket => Glyphs.Literal("LightGray", "A8A8A8");

		// A button's background: pressed or lit under the mouse, else normal.
		public static Color ButtonFill(bool over, Color normal, Color lit) =>
			over ? (Input.GetMouseButton(0) ? ButtonDown : lit) : normal;

		public static Color ButtonFill(Rect r) => ButtonFill(Mouse.IsOver(r), ButtonBg, ButtonOver);

		// Two text glyphs at r's ends, inset from its edges and centered on its middle row.
		public static void Brackets(Rect r, char open, char close, Color color, float inset = 2f)
		{
			float w = UiGlyphs.TextWidth, h = UiGlyphs.CellSize;
			float y = UiGlyphs.Pixel(r.center.y - h / 2f);
			UiGlyphs.TextGlyph(new Rect(UiGlyphs.Pixel(r.x + inset), y, w, h), open, color);
			UiGlyphs.TextGlyph(new Rect(UiGlyphs.Pixel(r.xMax - w - inset), y, w, h), close, color);
		}

		public static bool WindowBackgroundPrefix(Rect rect)
		{
			if (!On)
				return true;
			UiGlyphs.FillFramed(rect, WindowBg, UiGlyphs.Lines.Double, WindowFrame);
			return false;
		}

		public static bool WindowBackgroundTintedPrefix(Rect rect, Color colorFactor)
		{
			if (!On)
				return true;
			UiGlyphs.FillFramed(rect, WindowBg * colorFactor, UiGlyphs.Lines.Double, WindowFrame * colorFactor);
			return false;
		}

		// Windows on the cell grid: x down to half cells (as text glyphs are), sizes to the
		// nearest cell, and the bottom edge to the nearest grid row, so that windows resting on
		// the main-button bar keep touching it. Draggable windows are left alone while the mouse
		// button is down, so that a drag moves freely and snaps when it is let go.
		// GenUI.DrawMouseAttachment's immediate window ID, as WindowStack stores it (negated).
		private const int MouseAttachmentId = -MouseAttachment.WindowId;
		// LearningReadout's immediate window, likewise.
		private const int LearningReadoutId = -76136312;

		public static void WindowOnGUIPrefix(Window __instance)
		{
			if (!On || !ASCIIWorldMod.Settings.snapWindows || __instance.draggable && Input.GetMouseButton(0))
				return;
			// The icon and label following the mouse (GenUI.DrawMouseAttachment) follow it smoothly.
			if (__instance.ID == MouseAttachmentId)
				return;
			// The learning helper, vanilla's 8 units in from the top right corner: in the corner.
			// Its text snaps to the grid's rows inside it.
			if (__instance.ID == LearningReadoutId)
			{
				Rect lr = __instance.windowRect;
				__instance.windowRect = new Rect(UI.screenWidth - lr.width, 0f, lr.width, lr.height);
				return;
			}
			Rect r = __instance.windowRect;
			// A window with no area (the starting site page, a point at the screen's center) draws
			// no background; growing it to a cell would draw one there.
			if (r.width <= 0f || r.height <= 0f)
				return;
			float w = UiGlyphs.TextWidth, h = UiGlyphs.CellSize;
			// Immediate windows (the learning helper, info boxes) are re-placed by vanilla every
			// frame and drawn at vanilla's size, so only their position moves onto the grid;
			// resizing them would clip what vanilla draws at their edges.
			bool immediate = __instance is ImmediateWindow;
			float width = immediate ? r.width : Mathf.Max(w, Mathf.Round(r.width / w) * w);
			float height = immediate ? r.height : Mathf.Max(h, Mathf.Round(r.height / h) * h);
			float y = immediate ? UiGlyphs.SnapY(r.y) : UiGlyphs.SnapY(r.yMax) - height;
			var snapped = new Rect(Mathf.Floor(r.x / w) * w, y, width, height);
			if (snapped != r)
				__instance.windowRect = snapped;
		}

		// Vanilla's outline boxes (highlights, selection, borders) as a single-line frame when
		// one fits.
		public static bool DrawBoxPrefix(Rect rect)
		{
			if (DragHighlights.SuppressBox)
				return false;
			if (!On || rect.width < UiGlyphs.CellSize || rect.height < 2f * UiGlyphs.CellSize)
				return true;
			UiGlyphs.Frame(rect, UiGlyphs.Lines.Single, GUI.color);
			return false;
		}

		// The learning helper's and other tutor windows.
		public static bool WindowBackgroundTutorPrefix(Rect rect)
		{
			if (!On)
				return true;
			UiGlyphs.FillFramed(rect, WindowBg, UiGlyphs.Lines.Single, Ink.Brown);
			return false;
		}

		public static bool MenuSectionPrefix(Rect rect)
		{
			if (!On)
				return true;
			UiGlyphs.FillFramed(rect, SectionBg, UiGlyphs.Lines.Single, SectionFrame);
			return false;
		}

		// A flat button: its background color by state, with [ and ] at its ends.
		public static bool ButtonGraphicPrefix(Rect rect)
		{
			if (!On)
				return true;
			Button(rect);
			return false;
		}

		// The width of the label the next button graphic is drawn for (Widgets.ButtonTextWorker),
		// so that narrow buttons leave out brackets that would run into their text.
		private static float pendingLabelWidth = -1f;

		public static void ButtonTextWorkerPrefix(string label)
		{
			pendingLabelWidth = label.NullOrEmpty() ? 0f : Text.CalcSize(label).x;
		}

		public static void Button(Rect rect)
		{
			float labelWidth = pendingLabelWidth;
			pendingLabelWidth = -1f;
			UiGlyphs.Fill(rect, ButtonFill(rect));
			float s = UiGlyphs.CellSize;
			if (rect.width >= 2f * s && rect.height >= s * 0.75f && (labelWidth < 0f || rect.width >= labelWidth + 2f * (UiGlyphs.TextWidth + 2f) + 4f))
				Brackets(rect, '[', ']', ButtonBracket);
		}
	}
}
