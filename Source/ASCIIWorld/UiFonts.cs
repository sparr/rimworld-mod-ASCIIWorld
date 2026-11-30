using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Vanilla's UI text in the interface font set's fonts.
	// The fonts come from the mod's AssetBundle (tools/unity-fonts), which 1.6 needs;
	// on 1.7, a font the bundle does not supply is loaded from its TTF in Fonts/<set>/ui/.
	public static class UiFonts
	{
		private static Font[] vanilla;
		public static string LastSource = "";

		// Text's font and line metric arrays, each made once by its static constructor.
		private static Font[] Fonts => fonts ?? (fonts = (Font[])AccessTools.Field(typeof(Text), "fonts").GetValue(null));
		private static Font[] fonts;
		private static readonly float[] lineHeights = (float[])AccessTools.Field(typeof(Text), "lineHeights").GetValue(null);
		private static readonly float[] spacing = (float[])AccessTools.Field(typeof(Text), "spaceBetweenLines").GetValue(null);

		public static void Apply()
		{
			Font[] fonts = Fonts;
			if (vanilla == null)
				vanilla = (Font[])fonts.Clone();
			Font[] use = vanilla;
			DisplayOptions o = ASCIIWorldMod.Settings?.display;
			if (GlyphsState.Active && o != null && o.replaceVanillaText && o.InterfaceFontSetDef?.uiFonts != null)
			{
				UiFontRefs refs = o.InterfaceFontSetDef.uiFonts;
				FontSetDef set = o.InterfaceFontSetDef;
				Font[] loaded = { Load(set, refs.Tiny, refs.TinySize), Load(set, refs.Small, refs.SmallSize), Load(set, refs.Medium, refs.MediumSize) };
				if (loaded.All(f => f != null))
					use = OneSize ? new[] { loaded[1], loaded[1], loaded[1] } : loaded;
				else
					Log.Warning($"[ASCIIWorld] UI fonts for {set.defName} not found ({LastSource}); keeping vanilla's");
			}
			Set(use);
		}

		// Every size in the small font (Settings.oneTextSize), as GridText draws it on the grid.
		public static bool OneSize => GlyphsState.Active && ASCIIWorldMod.Settings != null && ASCIIWorldMod.Settings.oneTextSize;

		private static Font Load(FontSetDef set, string asset, float size)
		{
			if (asset.NullOrEmpty())
				return null;
			ModContentPack mod = ASCIIWorldMod.Instance.Content;
			foreach (AssetBundle bundle in mod.assetBundles.loadedAssetBundles)
			{
				Font f = bundle.LoadAsset<Font>(asset);
				if (f != null)
				{
					LastSource = "AssetBundle";
					return f;
				}
			}
#if RIMWORLD_1_7
			string path = set.ResolvePath(Path.Combine("Fonts", set.defName, "ui", asset + ".ttf"));
			if (path != null)
			{
				var font = new Font(asset);
				AccessTools.Method(typeof(Font), "SetFontData").Invoke(font, new object[] { File.ReadAllBytes(path), size, 0 });
				LastSource = "TTF";
				return font;
			}
#endif
			LastSource = "none";
			return null;
		}

		private static void Set(Font[] use)
		{
			Font[] fonts = Fonts;
			for (int i = 0; i < 3; i++)
			{
				fonts[i] = use[i];
				Text.fontStyles[i].font = use[i];
				Text.textFieldStyles[i].font = use[i];
				Text.textAreaStyles[i].font = use[i];
				Text.textAreaReadOnlyStyles[i].font = use[i];
			}
			// Line heights and spacing, as Text's static constructor computes them.
			GameFont was = Text.Font;
			foreach (GameFont g in Enum.GetValues(typeof(GameFont)))
			{
				Text.Font = g;
				lineHeights[(int)g] = Text.CalcHeight("W", 999f);
				spacing[(int)g] = Text.CalcHeight("W\nW", 999f) - Text.CalcHeight("W", 999f) * 2f;
			}
			Text.Font = was;
		}
	}
}
