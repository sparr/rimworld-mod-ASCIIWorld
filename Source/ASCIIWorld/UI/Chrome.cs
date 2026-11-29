using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Steam;

namespace ASCIIWorld.Interface
{
	// The game's own controls outside Verse.Widgets' plain textures: the subtle buttons of the
	// main-button bar, gizmo backgrounds, and tabs. Vanilla keeps their behavior and labels.
	public static class Chrome
	{
		private static Texture2D tabAtlas;
		private static readonly HashSet<Texture> gizmoBackgrounds = new HashSet<Texture>();
		private static Command drawingCommand;

		public static void Apply(Harmony harmony)
		{
			tabAtlas = (Texture2D)AccessTools.Field(typeof(TabRecord), "TabAtlas").GetValue(null);
			gizmoBackgrounds.Add(Command.BGTex);
			gizmoBackgrounds.Add(Command.BGTexShrunk);
			gizmoBackgrounds.Add(Command_Ability.BGTex);

			harmony.Patch(AccessTools.Method(typeof(Command), "GizmoOnGUIInt"),
				prefix: new HarmonyMethod(typeof(Chrome), nameof(GizmoPrefix)));
			harmony.Patch(AccessTools.Method(typeof(GenUI), nameof(GenUI.DrawTextureWithMaterial)),
				prefix: new HarmonyMethod(typeof(Chrome), nameof(DrawTextureWithMaterialPrefix)));
			harmony.Patch(AccessTools.Method(typeof(TabRecord), nameof(TabRecord.Draw)),
				prefix: new HarmonyMethod(typeof(Chrome), nameof(TabPrefix)),
				transpiler: new HarmonyMethod(typeof(Chrome), nameof(TabTranspiler)));
		}

		// Main-button bar buttons and Widgets.ButtonTextSubtle, which stand in rows: a flat fill
		// with a │ at the right edge, so a row reads as one menu bar.
		public static bool IsSubtleButton(Texture2D atlas) => atlas == Widgets.ButtonSubtleAtlas;

		public static void SubtleButton(Rect rect)
		{
			Color bg = Theme.ButtonBg;
			if (Mouse.IsOver(rect))
				bg = Input.GetMouseButton(0) ? Theme.ButtonDown : Theme.ButtonOver;
			UiGlyphs.Fill(rect, bg);
			float w = UiGlyphs.CellSize / 2f, h = UiGlyphs.CellSize;
			if (rect.width >= 2f * w && rect.height >= h * 0.75f)
				UiGlyphs.TextGlyph(new Rect(UiGlyphs.Pixel(rect.xMax - w), UiGlyphs.Pixel(rect.center.y - h / 2f), w, h),
					UiGlyphs.LineDrawing ? '│' : '|', Theme.SectionFrame);
		}

		// The command whose background is about to be drawn, so the frame can leave room for the
		// hotkey vanilla prints in its top left corner.
		public static void GizmoPrefix(Command __instance) => drawingCommand = __instance;

		public static bool DrawTextureWithMaterialPrefix(Rect rect, Texture texture, Material material)
		{
			Command cmd = drawingCommand;
			drawingCommand = null;
			if (!Theme.On || texture == null || !gizmoBackgrounds.Contains(texture))
				return true;
			Gizmo(rect, material != null, HotkeyLabel(cmd));
			return false;
		}

		private static string HotkeyLabel(Command cmd)
		{
			KeyCode key = cmd?.hotKey?.MainKey ?? KeyCode.None;
			if (key == KeyCode.None || GizmoGridDrawer.drawnHotKeys.Contains(key) || SteamDeck.IsSteamDeckInNonKeyboardMode)
				return null;
			return key.ToStringReadable();
		}

		// A gizmo's background: a flat fill in a single-line frame, lighter under the mouse and
		// darker while disabled. When the gizmo shows a hotkey, the frame's top edge opens for it.
		private static void Gizmo(Rect rect, bool lowLight, string hotkey)
		{
			Color tint = GUI.color;
			bool over = !lowLight && Mouse.IsOver(rect);
			Color bg = over ? (Input.GetMouseButton(0) ? Theme.ButtonDown : Theme.ButtonOver) : Theme.ButtonBg;
			UiGlyphs.Fill(rect, bg);
			Color frame = lowLight ? Theme.SectionFrame * new Color(0.6f, 0.6f, 0.6f, 1f) : over ? Theme.WindowFrame : Theme.SectionFrame;
			float gap = 0f;
			if (hotkey != null)
				gap = 5f + Text.CalcSize(hotkey).x + 1f;
			UiGlyphs.Frame(rect, UiGlyphs.Lines.Single, frame, gap);
			GUI.color = tint;
		}

		// Tabs: a flat tab with [ and ] at its ends. The selected one takes the section's
		// background and bright brackets, so it reads as the front tab.
		public static void TabPrefix(TabRecord __instance, Rect rect)
		{
			if (!Theme.On)
				return;
			// Neighboring tabs overlap by TabDrawer.TabHoriztonalOverlap; draw each tab in its own
			// share so they abut.
			float overlap = TabDrawer.TabHoriztonalOverlap / 2f;
			Rect r = new Rect(rect.x + overlap, rect.y, rect.width - 2f * overlap, rect.height);
			bool selected = __instance.Selected;
			Color bg = selected ? Theme.SectionBg : Mouse.IsOver(r) ? Theme.ButtonOver : Theme.ButtonBg;
			Color bracket = selected ? Theme.WindowFrame : Theme.SectionFrame;
			UiGlyphs.Fill(r, bg);
			float s = UiGlyphs.CellSize;
			float y = r.center.y - s / 2f;
			UiGlyphs.Text(r.x + 2f, y, selected ? "[" : "(", bracket);
			UiGlyphs.Text(r.xMax - s / 2f - 2f, y, selected ? "]" : ")", bracket);
		}

		public static IEnumerable<CodeInstruction> TabTranspiler(IEnumerable<CodeInstruction> instructions)
		{
			MethodInfo part = AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawTexturePart));
			MethodInfo ours = AccessTools.Method(typeof(Chrome), nameof(TabPart));
			foreach (CodeInstruction i in instructions)
			{
				if (i.Calls(part))
					i.operand = ours;
				yield return i;
			}
		}

		public static void TabPart(Rect drawRect, Rect uvRect, Texture2D tex)
		{
			if (Theme.On && tex == tabAtlas)
				return;
			Widgets.DrawTexturePart(drawRect, uvRect, tex);
		}
	}
}
