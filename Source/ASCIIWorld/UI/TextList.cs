using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ASCIIWorld.Interface
{
	// What the text lists (the command bar, the architect list, and the research list) share:
	// a framed panel, rows laid out in columns, each row's background, its hotkey column, and
	// a command row's tooltip, mouseover sound, tutor highlight, and refusal when disabled.
	public static class TextList
	{
		public static void Panel(Rect r)
		{
			UiGlyphs.Fill(r, Theme.WindowBg);
			UiGlyphs.Frame(r, UiGlyphs.Lines.Single, Theme.WindowFrame);
		}

		// Row i of a list in columns of rows each, from (x, y): one cell tall, colWidth wide.
		public static Rect RowRect(float x, float y, int i, int rows, float colWidth) =>
			new Rect(x + i / rows * colWidth, y + i % rows * UiGlyphs.CellSize, colWidth, UiGlyphs.CellSize);

		// The selected row pressed, and the row under the mouse or a highlighted one (a search
		// match, say) lit.
		public static void Background(Rect r, bool selected, bool lit)
		{
			if (selected)
				UiGlyphs.Fill(r, Theme.ButtonDown);
			else if (lit)
				UiGlyphs.Fill(r, Theme.ButtonOver);
		}

		public static Color KeyColor(bool dim) => dim ? Ink.DarkGray : Ink.Yellow;

		public static Color LabelColor(bool dim) => dim ? Ink.DarkGray : Ink.White;

		// A command's hotkey label, cut to width, the first time its key is drawn this pass, as
		// vanilla's gizmo grid shows each key once (GizmoGridDrawer.drawnHotKeys); "" otherwise.
		// pressed is whether the key went down in this event, which is then used.
		public static string HotKey(Command c, int width, out bool pressed)
		{
			pressed = false;
			KeyCode key = c.hotKey?.MainKey ?? KeyCode.None;
			if (key == KeyCode.None || !GizmoGridDrawer.drawnHotKeys.Add(key))
				return "";
			if (c.hotKey.KeyDownEvent)
			{
				pressed = true;
				Event.current.Use();
			}
			return UiGlyphs.Fit(key.ToStringReadable(), width);
		}

		// The hotkey right-aligned in the first width text cells of r.
		public static void Key(Rect r, int width, string key, bool dim) =>
			UiGlyphs.Text(r.x + (width - key.Length) * UiGlyphs.TextWidth, r.y, key, KeyColor(dim));

		// A command row's tooltip and mouseover sound (as Command.GizmoOnGUIInt gives a button),
		// and its tutor highlight.
		public static void CommandRow(Rect r, Command c, bool over)
		{
			if (over)
			{
				MouseoverSounds.DoRegion(r, SoundDefOf.Mouseover_Command);
				TipSignal tip = c.Desc;
				if (c.Disabled && !c.disabledReason.NullOrEmpty())
					tip.text += ("\n\n" + "DisabledCommand".Translate() + ": " + c.disabledReason).Colorize(ColorLibrary.RedReadable);
				tip.text += c.DescPostfix;
				TooltipHandler.TipRegion(r, tip);
			}
			if (!c.HighlightTag.NullOrEmpty())
				UIHighlighter.HighlightOpportunity(r, c.HighlightTag);
		}

		// A click on a disabled command: vanilla's message saying why.
		public static void Refuse(Command c)
		{
			if (!c.disabledReason.NullOrEmpty())
				Messages.Message("DisabledCommand".Translate() + ": " + c.disabledReason, MessageTypeDefOf.RejectInput, historical: false);
		}
	}
}
