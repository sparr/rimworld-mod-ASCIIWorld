using System.Collections.Generic;
using System.Linq;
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
			var p = new Patcher(harmony, typeof(Chrome));
			tabAtlas = (Texture2D)AccessTools.Field(typeof(TabRecord), "TabAtlas").GetValue(null);
			gizmoBackgrounds.Add(Command.BGTex);
			gizmoBackgrounds.Add(Command.BGTexShrunk);
			gizmoBackgrounds.Add(Command_Ability.BGTex);

			p.Patch(typeof(Command), "GizmoOnGUIInt", prefix: nameof(GizmoPrefix));
			p.Patch(typeof(MainButtonWorker), nameof(MainButtonWorker.DoButton), transpiler: nameof(MainButtonTranspiler));
			p.Patch(typeof(GenUI), nameof(GenUI.DrawTextureWithMaterial), prefix: nameof(DrawTextureWithMaterialPrefix));
			p.Patch(typeof(WidgetsWork), "DrawWorkBoxBackground", prefix: nameof(WorkBoxPrefix));
			p.Patch(typeof(MainTabWindow_Work), nameof(MainTabWindow_Work.DoWindowContents), transpiler: nameof(WorkHeaderTranspiler));
			p.Patch(typeof(MainTabWindow_Work), "DoManualPrioritiesCheckbox", transpiler: nameof(WorkHeaderTranspiler));
			p.Patch(typeof(TabRecord), nameof(TabRecord.Draw), prefix: nameof(TabPrefix), transpiler: nameof(TabTranspiler));
		}

		// Main-button bar buttons and Widgets.ButtonTextSubtle, which stand in rows: a flat fill
		// with a │ at the right edge, so a row reads as one menu bar.
		public static bool IsSubtleButton(Texture2D atlas) => atlas == Widgets.ButtonSubtleAtlas;

		// Subtle buttons drawn this frame and the last, in UI coordinates from the screen's top
		// left (GUI units scaled by Prefs.UIScale, as the rects are), for telling a row from a
		// button standing alone.
		private static List<Rect> subtleNow = new List<Rect>(), subtleLast = new List<Rect>();
		private static int subtleFrame = -1;

		// Subtle buttons drawn standing alone this frame and the last, for the tests.
		private static List<Rect> loneNow = new List<Rect>(), loneLast = new List<Rect>();
		public static IEnumerable<Rect> LoneSubtleButtons => loneLast.Concat(loneNow).Distinct();

		// Whether another subtle button touches r at either end, at its height: a row, such as
		// the main-button bar.
		private static bool InRow(Rect r)
		{
			bool Touches(Rect o) => Mathf.Abs(o.y - r.y) < 1f && Mathf.Abs(o.height - r.height) < 1f
				&& (Mathf.Abs(o.x - r.xMax) <= 2f || Mathf.Abs(o.xMax - r.x) <= 2f);
			return subtleNow.Any(Touches) || subtleLast.Any(Touches);
		}

		// A subtle button standing alone (one a mod draws as a disabled button, say) is drawn as a
		// button, with brackets; in a row, as below.
		public static void SubtleButton(Rect rect)
		{
			if (subtleFrame != Time.frameCount)
			{
				(subtleLast, subtleNow) = (subtleNow, subtleLast);
				subtleNow.Clear();
				(loneLast, loneNow) = (loneNow, loneLast);
				loneNow.Clear();
				subtleFrame = Time.frameCount;
			}
			var screen = new Rect(GUIUtility.GUIToScreenPoint(rect.position) / Prefs.UIScale, rect.size);
			if (!subtleNow.Contains(screen))
				subtleNow.Add(screen);
			if (!InRow(screen))
			{
				if (!loneNow.Contains(screen))
					loneNow.Add(screen);
				Theme.Button(rect);
				return;
			}
			UiGlyphs.Fill(rect, Theme.ButtonFill(rect));
			float w = UiGlyphs.TextWidth, h = UiGlyphs.CellSize;
			if (rect.width >= 2f * w && rect.height >= h * 0.75f)
				UiGlyphs.TextGlyph(new Rect(UiGlyphs.Pixel(rect.xMax - w), UiGlyphs.Pixel(rect.center.y - h / 2f), w, h),
					UiGlyphs.LineDrawing ? '│' : '|', Theme.SectionFrame);
		}

		// A main button whose def has an icon with no glyph (another mod's, such as Vanilla
		// Textures Expanded's for vanilla's buttons) shows its label instead: DoButton reads
		// def.Icon both to leave the label out and to draw the icon.
		public static IEnumerable<CodeInstruction> MainButtonTranspiler(IEnumerable<CodeInstruction> instructions) =>
			Patcher.Reroute(instructions, (AccessTools.PropertyGetter(typeof(MainButtonDef), nameof(MainButtonDef.Icon)), AccessTools.Method(typeof(Chrome), nameof(MainButtonIcon))));

		public static Texture2D MainButtonIcon(MainButtonDef def)
		{
			Texture2D icon = def.Icon;
			return icon != null && Theme.On && !Icons.Has(icon) ? null : icon;
		}

		// The command whose background is about to be drawn, so the frame can leave room for the
		// hotkey vanilla prints in its top left corner.
		public static void GizmoPrefix(Command __instance) => drawingCommand = __instance;

		public static bool DrawTextureWithMaterialPrefix(Rect rect, Texture texture, Material material)
		{
			Command cmd = drawingCommand;
			drawingCommand = null;
			if (!Theme.On || texture == null)
				return true;
			if (gizmoBackgrounds.Contains(texture))
			{
				Gizmo(rect, material != null, HotkeyLabel(cmd));
				return false;
			}
			// Gizmo icons and every other icon drawn fitted (Widgets.DrawTextureFitted).
			return !Icons.TryDraw(rect, texture, dim: material != null);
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
		public static void Gizmo(Rect rect, bool lowLight, string hotkey)
		{
			Color tint = GUI.color;
			bool over = !lowLight && Mouse.IsOver(rect);
			UiGlyphs.Fill(rect, Theme.ButtonFill(over, Theme.ButtonBg, Theme.ButtonOver));
			Color frame = lowLight ? Theme.SectionFrame * new Color(0.6f, 0.6f, 0.6f, 1f) : over ? Theme.WindowFrame : Theme.SectionFrame;
			float gap = 0f;
			if (hotkey != null)
				gap = 5f + Text.CalcSize(hotkey).x + 1f;
			UiGlyphs.Frame(rect, UiGlyphs.Lines.Single, frame, gap);
			GUI.color = tint;
		}

		// The Work tab's boxes: [ ] around vanilla's check or priority number, colored by the
		// pawn's skill in the work (vanilla shades the box from dark to light), and light red
		// where vanilla warns that a pawn with almost no skill is assigned.
		public static bool WorkBoxPrefix(Rect rect, Pawn p, WorkTypeDef workDef)
		{
			if (!Theme.On)
				return true;
			float skill = p.skills.AverageOfRelevantSkillsFor(workDef);
			Color c = skill < 4f ? Glyphs.Literal("Red", "B43C3C")
				: skill <= 9f ? Ink.Brown
				: skill <= 14f ? Ink.LightGray
				: Ink.White;
			if (workDef.relevantSkills.Any() && skill <= 2f && p.workSettings.WorkIsActive(workDef))
				c = Ink.LightRed;
			UiGlyphs.Fill(rect, Theme.ButtonBg);
			Theme.Brackets(rect, '[', ']', c, inset: 0f);
			float w = UiGlyphs.TextWidth, h = UiGlyphs.CellSize;
			if (p.Ideo != null && p.Ideo.IsWorkTypeConsideredDangerous(workDef))
				UiGlyphs.TextGlyph(new Rect(UiGlyphs.Pixel(rect.xMax - w), UiGlyphs.Pixel(rect.y - h / 4f), w / 2f, h / 2f), '!', Ink.Yellow);
			return false;
		}

		// The Work tab's header. With manual priorities on, the line the column order hints
		// ("<= higher priority", "lower priority =>") take holds the priority description
		// instead, which vanilla puts under the checkbox, where it is cut off.
		public static IEnumerable<CodeInstruction> WorkHeaderTranspiler(IEnumerable<CodeInstruction> instructions)
		{
			MethodInfo label = AccessTools.Method(typeof(Widgets), nameof(Widgets.Label), new[] { typeof(Rect), typeof(string) });
			MethodInfo tagged = AccessTools.Method(typeof(Widgets), nameof(Widgets.Label), new[] { typeof(Rect), typeof(TaggedString) });
			return Patcher.Reroute(instructions, (label, AccessTools.Method(typeof(Chrome), nameof(WorkHeaderLabel))),
				(tagged, AccessTools.Method(typeof(Chrome), nameof(WorkHeaderLabelTagged))));
		}

		public static void WorkHeaderLabelTagged(Rect rect, TaggedString text) => WorkHeaderLabel(rect, text.Resolve());

		public static void WorkHeaderLabel(Rect rect, string text)
		{
			if (!Theme.On || !Current.Game.playSettings.useWorkPriorities)
			{
				Widgets.Label(rect, text);
				return;
			}
			if (text == "PriorityOneDoneFirst".Translate().Resolve())
				return;
			if (text.StartsWith("<= "))
			{
				GameFont font = Text.Font;
				TextAnchor anchor = Text.Anchor;
				Text.Font = GameFont.Small;
				Text.Anchor = TextAnchor.UpperLeft;
				Widgets.Label(new Rect(160f, rect.y, 700f, 30f), "PriorityOneDoneFirst".Translate().Replace("\n", " "));
				Text.Font = font;
				Text.Anchor = anchor;
			}
			// The lower priority hint is left out with it.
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
			Theme.Brackets(r, selected ? '[' : '(', selected ? ']' : ')', bracket);
		}

		public static IEnumerable<CodeInstruction> TabTranspiler(IEnumerable<CodeInstruction> instructions) =>
			Patcher.Reroute(instructions, (AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawTexturePart)), AccessTools.Method(typeof(Chrome), nameof(TabPart))));

		public static void TabPart(Rect drawRect, Rect uvRect, Texture2D tex)
		{
			if (Theme.On && tex == tabAtlas)
				return;
			Widgets.DrawTexturePart(drawRect, uvRect, tex);
		}
	}
}
