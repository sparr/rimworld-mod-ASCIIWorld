using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ASCIIWorld.Interface
{
	// The command bar: the selection's gizmos as a framed text list
	// beside the inspect pane, one row per command with its hotkey and label, in place of
	// vanilla's grid of buttons. Vanilla's GizmoGridDrawer.DrawGizmoGrid still groups the gizmos
	// of a multiple selection, picks each group's representative, and dispatches clicks, right
	// clicks, and group input; a transpiler only swaps each gizmo's drawing for a row, and the
	// click-absorbing areas at vanilla's button positions for the list's own. Gizmos that draw
	// themselves (status bars, sliders, abilities with cooldowns) keep their drawing, in slots
	// to the right of the list.
	public static class CommandBar
	{
		private const int MaxRows = 8;

		private static readonly MethodInfo gizmoOnGUI = AccessTools.Method(typeof(Gizmo), nameof(Gizmo.GizmoOnGUI), new[] { typeof(Vector2), typeof(float), typeof(GizmoRenderParms) });
		private static readonly MethodInfo gizmoOnGUIShrunk = AccessTools.Method(typeof(Command), nameof(Command.GizmoOnGUIShrunk), new[] { typeof(Vector2), typeof(float), typeof(GizmoRenderParms) });
		private static readonly MethodInfo absorbClicks = AccessTools.Method(typeof(GenUI), nameof(GenUI.AbsorbClicksInRect));

		// Gizmo classes whose GizmoOnGUI only adds to Command's button: these become rows.
		private static readonly HashSet<Type> rowDrawers = new HashSet<Type> { typeof(Command), typeof(Command_Toggle), typeof(Designator) };
		private static readonly Dictionary<Type, bool> isRow = new Dictionary<Type, bool>();

		// Layout of the current pass, and the previous pass's totals, which place this pass's rows.
		private static float startX;
		private static int rowIndex, lastRows = 1, lastColumns = 1;
		private static float slotX, labelWidth = 12f, lastColumnWidth = 160f;
		private static bool drawing;

		public static bool On => Theme.On && ASCIIWorldMod.Settings.commandBar;

		// The rows drawn in the last repaint, for the in-game tests to click.
		public static readonly List<(Command command, Rect rect)> Rows = new List<(Command, Rect)>();

		public static void Apply(Harmony harmony)
		{
			MethodInfo draw = AccessTools.Method(typeof(GizmoGridDrawer), nameof(GizmoGridDrawer.DrawGizmoGrid));
			harmony.Patch(draw,
				prefix: new HarmonyMethod(typeof(CommandBar), nameof(DrawGizmoGridPrefix)),
				postfix: new HarmonyMethod(typeof(CommandBar), nameof(DrawGizmoGridPostfix)),
				transpiler: new HarmonyMethod(typeof(CommandBar), nameof(Transpiler)));
		}

		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			foreach (CodeInstruction i in instructions)
			{
				if (i.Calls(gizmoOnGUI))
				{
					i.opcode = System.Reflection.Emit.OpCodes.Call;
					i.operand = AccessTools.Method(typeof(CommandBar), nameof(OnGUI));
				}
				else if (i.Calls(gizmoOnGUIShrunk))
				{
					i.opcode = System.Reflection.Emit.OpCodes.Call;
					i.operand = AccessTools.Method(typeof(CommandBar), nameof(OnGUIShrunk));
				}
				else if (i.Calls(absorbClicks))
				{
					i.operand = AccessTools.Method(typeof(CommandBar), nameof(Absorb));
				}
				yield return i;
			}
		}

		private static float Cell => UiGlyphs.CellSize;
		private static float Bottom => UI.screenHeight - 35f;

		private static bool IsRow(Gizmo g)
		{
			if (!(g is Command))
				return false;
			Type t = g.GetType();
			if (!isRow.TryGetValue(t, out bool row))
			{
				MethodInfo m = t.GetMethod(nameof(Gizmo.GizmoOnGUI), new[] { typeof(Vector2), typeof(float), typeof(GizmoRenderParms) });
				row = m != null && rowDrawers.Contains(m.DeclaringType);
				isRow[t] = row;
			}
			return row;
		}

		public static void DrawGizmoGridPrefix(IEnumerable<Gizmo> gizmos, float startX)
		{
			drawing = On && Event.current.type != EventType.Layout;
			if (!drawing)
				return;
			float w = Cell / 2f;
			CommandBar.startX = Mathf.Ceil(startX / w) * w;
			rowIndex = 0;
			if (Event.current.type == EventType.Repaint)
				Rows.Clear();
			// Column width from every gizmo's label, before grouping, so it is known up front.
			int longest = 8;
			foreach (Gizmo g in gizmos)
				if (g is Command c && IsRow(c))
					longest = Mathf.Max(longest, RowText(c).Length);
			labelWidth = longest;
			int keyWidth = 3;
			lastColumnWidth = (keyWidth + 1 + longest + 2) * w;
			slotX = CommandBar.startX + lastColumns * lastColumnWidth + 2f * w + w;
			// The panel's background, from the previous pass's size; rows fill their own cells.
			if (lastRows > 0)
				UiGlyphs.Fill(Panel(lastRows, lastColumns), Theme.WindowBg);
		}

		public static void DrawGizmoGridPostfix()
		{
			if (!drawing)
				return;
			drawing = false;
			int rows = Mathf.Max(1, Mathf.Min(rowIndex, MaxRows)), cols = Mathf.Max(1, Mathf.CeilToInt(rowIndex / (float)MaxRows));
			if (rowIndex > 0 && lastRows > 0)
				UiGlyphs.Frame(Panel(lastRows, lastColumns), UiGlyphs.Lines.Single, Theme.WindowFrame);
			// No rows (nothing selected, or only custom gizmos): no panel next pass.
			lastRows = rowIndex > 0 ? rows : 0;
			lastColumns = cols;
		}

		private static Rect Panel(int rows, int cols)
		{
			float cell = Cell, w = cell / 2f;
			return new Rect(startX, Bottom - (rows + 2) * cell, cols * lastColumnWidth + 2f * w, (rows + 2) * cell);
		}

		public static void Absorb(Rect r)
		{
			if (drawing)
				return;
			GenUI.AbsorbClicksInRect(r);
		}

		private static string RowText(Command c)
		{
			string label = c.LabelCap ?? "";
			if (c is Command_Toggle t)
				label = (t.isActive() ? "[x] " : "[ ] ") + label;
			string extra = c.TopRightLabel;
			if (!extra.NullOrEmpty())
				label += " (" + extra + ")";
			return label;
		}

		public static GizmoResult OnGUIShrunk(Command c, Vector2 topLeft, float size, GizmoRenderParms parms)
		{
			if (!drawing || !IsRow(c))
				return c.GizmoOnGUIShrunk(topLeft, size, parms);
			return Row(c, parms);
		}

		public static GizmoResult OnGUI(Gizmo g, Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
		{
			if (!drawing)
				return g.GizmoOnGUI(topLeft, maxWidth, parms);
			if (IsRow(g))
				return Row((Command)g, parms);
			// A gizmo that draws itself: its own drawing in the next slot to the right.
			float width = g.GetWidth(maxWidth);
			var pos = new Vector2(slotX, Bottom - 75f);
			slotX += width + Cell / 2f;
			GizmoResult result = g.GizmoOnGUI(pos, maxWidth, parms);
			GenUI.AbsorbClicksInRect(new Rect(pos.x, pos.y, width, 75f));
			return result;
		}

		private static GizmoResult Row(Command c, GizmoRenderParms parms)
		{
			float cell = Cell, w = cell / 2f;
			int i = rowIndex++;
			int rows = lastRows;
			int col = i / MaxRows, row = i % MaxRows;
			Rect panel = Panel(lastRows, lastColumns);
			var r = new Rect(startX + w + col * lastColumnWidth, panel.y + cell + row * cell, lastColumnWidth, cell);
			if (row >= rows || col >= lastColumns)
			{
				// More rows than last pass: hidden this pass, laid out on the next.
				return new GizmoResult(GizmoState.Clear, null);
			}
			if (Event.current.type == EventType.Repaint)
				Rows.Add((c, r));
			bool over = Mouse.IsOver(r);
			bool disabled = c.Disabled;
			if (parms.highLight)
				UiGlyphs.Fill(r, Glyphs.Literal("Blue", "283C78"));
			else if (over && !disabled)
				UiGlyphs.Fill(r, Theme.ButtonOver);
			bool dim = disabled || parms.lowLight;

			// The hotkey, once per key as vanilla shows it.
			KeyCode key = c.hotKey?.MainKey ?? KeyCode.None;
			string keyText = "";
			bool keyPressed = false;
			if (key != KeyCode.None && !GizmoGridDrawer.drawnHotKeys.Contains(key))
			{
				GizmoGridDrawer.drawnHotKeys.Add(key);
				keyText = key.ToStringReadable();
				if (keyText.Length > 3)
					keyText = keyText.Substring(0, 3);
				if (c.hotKey.KeyDownEvent)
				{
					keyPressed = true;
					Event.current.Use();
				}
			}
			Color keyColor = dim ? Glyphs.Literal("DarkGray", "6E6E6E") : Glyphs.Literal("Yellow", "F0DC50");
			Color labelColor = dim ? Glyphs.Literal("DarkGray", "6E6E6E") : Glyphs.Literal("White", "FFFFFF");
			UiGlyphs.Text(r.x + (3 - keyText.Length) * w, r.y, keyText, keyColor);
			string text = RowText(c);
			if (text.Length > labelWidth)
				text = text.Substring(0, (int)labelWidth);
			UiGlyphs.Text(r.x + 4f * w, r.y, text, labelColor);

			if (over)
			{
				MouseoverSounds.DoRegion(r, SoundDefOf.Mouseover_Command);
				TipSignal tip = c.Desc;
				if (disabled && !c.disabledReason.NullOrEmpty())
					tip.text += ("\n\n" + "DisabledCommand".Translate() + ": " + c.disabledReason).Colorize(ColorLibrary.RedReadable);
				tip.text += c.DescPostfix;
				TooltipHandler.TipRegion(r, tip);
			}
			if (!c.HighlightTag.NullOrEmpty())
				UIHighlighter.HighlightOpportunity(r, c.HighlightTag);

			bool clicked = keyPressed;
			if (GizmoGridDrawer.customActivator != null && GizmoGridDrawer.customActivator(c))
				clicked = true;
			bool rightClick = false;
			if (over && Event.current.type == EventType.MouseDown)
			{
				clicked = true;
				rightClick = Event.current.button == 1;
			}
			if (clicked)
			{
				if (disabled)
				{
					if (!c.disabledReason.NullOrEmpty())
						Messages.Message("DisabledCommand".Translate() + ": " + c.disabledReason, MessageTypeDefOf.RejectInput, historical: false);
					if (Event.current.type == EventType.MouseDown)
						Event.current.Use();
					return new GizmoResult(GizmoState.Mouseover, null);
				}
				if (rightClick)
					return new GizmoResult(GizmoState.OpenedFloatMenu, Event.current);
				if (!TutorSystem.AllowAction(c.TutorTagSelect))
					return new GizmoResult(GizmoState.Mouseover, null);
				TutorSystem.Notify_Event(c.TutorTagSelect);
				return new GizmoResult(GizmoState.Interacted, Event.current);
			}
			return new GizmoResult(over ? GizmoState.Mouseover : GizmoState.Clear, null);
		}
	}
}
