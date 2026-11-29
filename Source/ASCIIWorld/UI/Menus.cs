using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using RimWorld;
using Verse;

namespace ASCIIWorld.Interface
{
	// Lettered menus: each float menu option shows a letter at its right
	// end, a for the first option, and pressing that letter's key picks it.
	public static class Menus
	{
		private static readonly FieldInfo options = AccessTools.Field(typeof(FloatMenu), "options");
		private static readonly AccessTools.FieldRef<FloatMenuOption, float> requiredWidth = AccessTools.FieldRefAccess<FloatMenuOption, float>("cachedRequiredWidth");
		private static int drawing = -1;

		public static bool On => Theme.On && ASCIIWorldMod.Settings.letteredMenus;

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(FloatMenu), nameof(FloatMenu.DoWindowContents)),
				prefix: new HarmonyMethod(typeof(Menus), nameof(DoWindowContentsPrefix)),
				postfix: new HarmonyMethod(typeof(Menus), nameof(DoWindowContentsPostfix)));
			harmony.Patch(AccessTools.Method(typeof(FloatMenuOption), nameof(FloatMenuOption.SetSizeMode)),
				postfix: new HarmonyMethod(typeof(Menus), nameof(SetSizeModePostfix)));
			// The open float menu's letters come before everything else that reads keys (command
			// hotkeys draw before windows, and Misc1 is B), so the roots offer them to it first.
			var root = new HarmonyMethod(typeof(Menus), nameof(UIRootPrefix));
			harmony.Patch(AccessTools.Method(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI)), prefix: root);
			harmony.Patch(AccessTools.Method(typeof(UIRoot_Entry), nameof(UIRoot_Entry.UIRootOnGUI)), prefix: root);
		}

		// Vanilla sizes an option to its label; the letter needs its own text cell and a gap of one.
		public static void SetSizeModePostfix(FloatMenuOption __instance)
		{
			if (On)
				requiredWidth(__instance) += UiGlyphs.CellSize;
		}

		public static void UIRootPrefix()
		{
			if (On && Event.current.type == EventType.KeyDown && Find.WindowStack?.FloatMenu is FloatMenu menu)
				TryPick(menu);
		}

		public static bool DoWindowContentsPrefix(FloatMenu __instance)
		{
			drawing = On ? 0 : -1;
			if (!On || Event.current.type != EventType.KeyDown)
				return true;
			return !TryPick(__instance);
		}

		// Picks the option for the pressed letter key, if any, and uses the event.
		private static bool TryPick(FloatMenu __instance)
		{
			KeyCode key = Event.current.keyCode;
			if (key < KeyCode.A || key > KeyCode.Z || Event.current.control || Event.current.alt || Event.current.command)
				return false;
			var list = (List<FloatMenuOption>)options.GetValue(__instance);
			int index = key - KeyCode.A;
			if (list == null || index >= list.Count)
				return false;
			FloatMenuOption opt = list[index];
			Event.current.Use();
			if (opt.Disabled)
				return true;
			__instance.PreOptionChosen(opt);
			opt.Chosen(__instance.givesColonistOrders, __instance);
			Find.WindowStack.TryRemove(__instance);
			return true;
		}

		public static void DoWindowContentsPostfix() => drawing = -1;

		// Called for each option as its background is drawn, in order.
		public static void OptionLetter(Rect rect, bool disabled)
		{
			if (drawing < 0)
				return;
			int i = drawing++;
			if (i >= 26)
				return;
			float w = UiGlyphs.CellSize / 2f;
			Color c = disabled ? Glyphs.Literal("DarkGray", "6E6E6E") : Glyphs.Literal("Yellow", "F0DC50");
			UiGlyphs.TextGlyph(new Rect(UiGlyphs.Pixel(rect.xMax - 1.5f * w), UiGlyphs.Pixel(rect.center.y - UiGlyphs.CellSize / 2f), w, UiGlyphs.CellSize), (char)('a' + i), c);
		}
	}
}
