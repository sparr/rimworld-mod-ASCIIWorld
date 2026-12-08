using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ASCIIWorld.Interface
{
	// The message log: vanilla's messages as lines of text at the
	// top left, newest at the bottom, with the history above them. Letters appear as lines in
	// their letter's color. Lines stay bright while vanilla would still show the message and dim
	// after; the mouse wheel over the log scrolls back through the history. Clicking a line
	// jumps to what it is about, or opens its letter.
	public static class MessageLog
	{
		private const int VisibleLines = 6;
		private const int HistoryLimit = 200;

		private class Entry
		{
			public string Text;
			public Message Message;
			public Letter Letter;
			public Color Color;
			public float RealTime;
		}

		private static readonly List<Entry> history = new List<Entry>();
		// Vanilla's live messages: a list made once, never replaced (1.7.5021 and 1.6.4871).
		private static readonly List<Message> liveMessages = (List<Message>)AccessTools.Field(typeof(Messages), "liveMessages").GetValue(null);
		private static int scroll;

		public static bool On => Theme.On && ASCIIWorldMod.Settings.messageLog;

		// The lines drawn in the last repaint (a Message or a Letter each), for the in-game tests.
		public static readonly List<(object source, Rect rect)> Lines = new List<(object, Rect)>();

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(MessageLog));
			p.Patch(typeof(Messages), nameof(Messages.MessagesDoGUI), prefix: nameof(MessagesDoGUIPrefix));
			p.Patch(typeof(Messages), nameof(Messages.Message), new[] { typeof(Message), typeof(bool) }, postfix: nameof(MessagePostfix));
			p.Patch(typeof(LetterStack), nameof(LetterStack.ReceiveLetter), new[] { typeof(Letter), typeof(string), typeof(int), typeof(bool) }, postfix: nameof(ReceiveLetterPostfix));
		}

		private static void Add(Entry e)
		{
			history.Add(e);
			if (history.Count > HistoryLimit)
				history.RemoveAt(0);
			scroll = 0;
		}

		public static void MessagePostfix(Message msg)
		{
			List<Message> live = liveMessages;
			if (msg == null || !live.Contains(msg) || history.Any(e => e.Message == msg))
				return;
			Add(new Entry { Text = msg.text, Message = msg, Color = Color.white, RealTime = Time.realtimeSinceStartup });
		}

		public static void ReceiveLetterPostfix(Letter let, int delayTicks)
		{
			if (let == null || delayTicks > 0)
				return;
			Color c = let.def?.color ?? Color.white;
			c.a = 1f;
			Add(new Entry { Text = let.Label, Letter = let, Color = c, RealTime = Time.realtimeSinceStartup });
		}


		public static bool MessagesDoGUIPrefix()
		{
			if (!On || Current.ProgramState != ProgramState.Playing)
				return true;
			// The escape menu shows the game's version in the same corner, as vanilla hides the
			// resource readout there for.
			if (history.Count == 0 || Find.MainTabsRoot.OpenTab == MainButtonDefOf.Menu)
				return false;
			float cell = UiGlyphs.CellSize, w = UiGlyphs.TextWidth;
			float x0 = Mathf.Ceil(Messages.MessagesTopLeftStandard.x / w) * w;
			float y0 = UiGlyphs.OriginY;
			if (Find.ActiveLesson.ActiveLessonVisible)
				y0 = UiGlyphs.SnapY(y0 + Find.ActiveLesson.Current.MessagesYOffset);
			// Up to the colonist list's left edge, or 60 characters.
			float limit = x0 + 60f * w;
			foreach (Vector2 loc in Find.ColonistBar.DrawLocs)
				if (loc.y < y0 + VisibleLines * cell)
					limit = Mathf.Min(limit, loc.x - cell);
			int chars = Mathf.Max(20, (int)((limit - x0) / w));

			int lines = Mathf.Min(VisibleLines, history.Count);
			scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, history.Count - lines));
			var panel = new Rect(x0, y0, chars * w, lines * cell);
			EdgeDeadZones.Add(panel);
			if (Mouse.IsOver(panel) && Event.current.type == EventType.ScrollWheel)
			{
				scroll = Mathf.Clamp(scroll + (Event.current.delta.y < 0f ? 1 : -1), 0, Mathf.Max(0, history.Count - lines));
				Event.current.Use();
			}
			List<Message> live = liveMessages;
			int last = history.Count - 1 - scroll;
			if (Event.current.type == EventType.Repaint)
				Lines.Clear();
			for (int k = 0; k < lines; k++)
			{
				Entry e = history[last - (lines - 1 - k)];
				var r = new Rect(x0, y0 + k * cell, chars * w, cell);
				bool current = e.Message != null ? live.Contains(e.Message) : e.Letter != null && Find.LetterStack.LettersListForReading.Contains(e.Letter);
				if (Event.current.type == EventType.Repaint)
					Lines.Add(((object)e.Message ?? e.Letter, UiGlyphs.OnScreen(r)));
				bool over = Mouse.IsOver(r);
				UiGlyphs.FillToEdges(r, over ? Theme.ButtonOver : (Color)Glyphs.BackgroundColor);
				float age = Time.realtimeSinceStartup - e.RealTime;
				if (age < 0.6f)
					UiGlyphs.Fill(r, new Color(0.94f, 0.86f, 0.31f, 0.5f * (1f - age / 0.6f)));
				string prefix = e.Letter != null ? (UiGlyphs.LineDrawing ? "≡ " : "= ") : "";
				string text = UiGlyphs.Ellipsis(prefix + (e.Text ?? "").Replace('\n', ' '), chars - 1);
				Color color = e.Color;
				if (!current)
					color = Color.Lerp(color, (Color)Glyphs.BackgroundColor, 0.5f);
				UiGlyphs.Text(r.x + w / 2f, r.y, text, color);
				if (!over)
					continue;
				TooltipHandler.TipRegion(r, e.Text);
				if (e.Message != null && current)
					Messages.Notify_Mouseover(e.Message);
				if (Widgets.ButtonInvisible(r))
					Click(e);
			}
			if (scroll > 0)
				UiGlyphs.Text(x0 + (chars - 2) * w, y0 + (lines - 1) * cell, UiGlyphs.LineDrawing ? "↓" : "v", Ink.Yellow);
			GenUI.AbsorbClicksInRect(panel);
			return false;
		}

		private static void Click(Entry e)
		{
			if (e.Letter != null)
			{
				if (Find.LetterStack.LettersListForReading.Contains(e.Letter))
					e.Letter.OpenLetter();
				return;
			}
			Message m = e.Message;
			if (m == null)
				return;
			GlobalTargetInfo target = m.lookTargets?.TryGetPrimaryTarget() ?? GlobalTargetInfo.Invalid;
			if (CameraJumper.CanJump(target))
			{
				CameraJumper.TryJumpAndSelect(target);
				PlayerKnowledgeDatabase.KnowledgeDemonstrated(ConceptDefOf.ClickingMessages, KnowledgeAmount.Total);
			}
			else if (m.quest != null && !m.quest.hidden)
			{
				SoundDefOf.Click.PlayOneShotOnCamera();
				Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests);
				((MainTabWindow_Quests)MainButtonDefOf.Quests.TabWindow).Select(m.quest);
			}
		}
	}
}
