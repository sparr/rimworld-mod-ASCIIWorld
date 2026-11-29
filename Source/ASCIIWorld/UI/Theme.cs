using UnityEngine;
using Verse;

namespace ASCIIWorld.Interface
{
	// Step 1 of the interface rework for vanilla's own windows: box-drawn frames on window
	// backgrounds and menu sections, and flat [ ] buttons. Vanilla still draws the contents.
	public static class Theme
	{
		// GlyphsState first: windows are drawn on the loading screen, before Glyphs may initialize.
		public static bool On => GlyphsState.Active && ASCIIWorldMod.Settings.themeWindows && UiGlyphs.Ready;

		public static Color WindowBg => Glyphs.BackgroundColor;
		public static Color WindowFrame => Glyphs.Literal("LightGray", "A8A8A8");
		public static Color SectionBg => Glyphs.Sixteen ? (Color)Glyphs.BackgroundColor : new Color(0.07f, 0.07f, 0.07f, 1f);
		public static Color SectionFrame => Glyphs.Literal("DarkGray", "6E6E6E");
		public static Color ButtonBg => Glyphs.Sixteen ? (Color)Glyphs.BackgroundColor : new Color(0.1f, 0.1f, 0.1f, 1f);
		public static Color ButtonOver => Glyphs.Literal("Blue", "283C78");
		public static Color ButtonDown => Glyphs.Literal("Cyan", "2C7C8C");
		public static Color ButtonBracket => Glyphs.Literal("LightGray", "A8A8A8");

		public static bool WindowBackgroundPrefix(Rect rect)
		{
			if (!On)
				return true;
			UiGlyphs.Fill(rect, WindowBg);
			UiGlyphs.Frame(rect, UiGlyphs.Lines.Double, WindowFrame);
			return false;
		}

		public static bool WindowBackgroundTintedPrefix(Rect rect, Color colorFactor)
		{
			if (!On)
				return true;
			UiGlyphs.Fill(rect, WindowBg * colorFactor);
			UiGlyphs.Frame(rect, UiGlyphs.Lines.Double, WindowFrame * colorFactor);
			return false;
		}

		// The learning helper's and other tutor windows.
		public static bool WindowBackgroundTutorPrefix(Rect rect)
		{
			if (!On)
				return true;
			UiGlyphs.Fill(rect, WindowBg);
			UiGlyphs.Frame(rect, UiGlyphs.Lines.Single, Glyphs.Literal("Brown", "B4823C"));
			return false;
		}

		public static bool MenuSectionPrefix(Rect rect)
		{
			if (!On)
				return true;
			UiGlyphs.Fill(rect, SectionBg);
			UiGlyphs.Frame(rect, UiGlyphs.Lines.Single, SectionFrame);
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
			Color bg = ButtonBg;
			if (Mouse.IsOver(rect))
				bg = Input.GetMouseButton(0) ? ButtonDown : ButtonOver;
			UiGlyphs.Fill(rect, bg);
			float s = UiGlyphs.CellSize;
			if (rect.width >= 2f * s && rect.height >= s * 0.75f && (labelWidth < 0f || rect.width >= labelWidth + 2f * (s / 2f + 2f) + 4f))
			{
				float y = rect.center.y - s / 2f;
				UiGlyphs.Text(rect.x + 2f, y, "[", ButtonBracket);
				UiGlyphs.Text(rect.xMax - s / 2f - 2f, y, "]", ButtonBracket);
			}
		}
	}
}
