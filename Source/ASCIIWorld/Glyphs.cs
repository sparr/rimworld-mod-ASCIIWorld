using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ASCIIWorld.Core;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Set once Glyphs has initialized. Code that can run before the game's StaticConstructorOnStartup
	// phase (such as UI drawn on the loading screen) checks this instead of touching Glyphs, whose
	// static constructor would otherwise run then, with no defs loaded.
	public static class GlyphsState
	{
		public static bool Initialized;

		// Counts Glyphs.Rebuild calls: what depends on the display options rebuilds when it changes.
		public static int Generation;

		// Glyphs.Active, without initializing Glyphs early.
		public static bool Active => Initialized && Glyphs.Active;
	}

	// What to draw for one thing or cell: a glyph code and two colors.
	public struct Look
	{
		public bool Hidden;
		public int Code;
		public Color32 Fg;
		public Color32 Bg;
		// Bg is a mark's (a designation, plan, or zone; Marks), which lighting bands keep.
		public bool Marked;
	}

	// The colors code uses most, each a palette name and a truecolor value.
	public static class Ink
	{
		private static readonly ColorSpec white = new ColorSpec("White", "FFFFFF"), yellow = new ColorSpec("Yellow", "F0DC50"),
			darkGray = new ColorSpec("DarkGray", "6E6E6E"), lightGray = new ColorSpec("LightGray", "B4B4B4"),
			lightGreen = new ColorSpec("LightGreen", "64DC64"), blue = new ColorSpec("Blue", "283C78"),
			lightRed = new ColorSpec("LightRed", "FF5050"), lightCyan = new ColorSpec("LightCyan", "64DCDC"),
			brown = new ColorSpec("Brown", "B4823C");

		public static Color32 White => Glyphs.Literal(white);
		public static Color32 Yellow => Glyphs.Literal(yellow);
		public static Color32 DarkGray => Glyphs.Literal(darkGray);
		public static Color32 LightGray => Glyphs.Literal(lightGray);
		public static Color32 LightGreen => Glyphs.Literal(lightGreen);
		public static Color32 Blue => Glyphs.Literal(blue);
		public static Color32 LightRed => Glyphs.Literal(lightRed);
		public static Color32 LightCyan => Glyphs.Literal(lightCyan);
		public static Color32 Brown => Glyphs.Literal(brown);
	}

	// Classification of every def, color resolution, and the current atlas. Rebuilt when
	// display options change.
	[StaticConstructorOnStartup]
	public static class Glyphs
	{
		private static Classifier classifier;
		private static ColorResolver colors;
		private static ColorOptions colorOptions;
		private static readonly Dictionary<Def, DefFacts> facts = new Dictionary<Def, DefFacts>();
		private static readonly Dictionary<Def, GlyphSpec> specs = new Dictionary<Def, GlyphSpec>();
		private static readonly Dictionary<(Def def, ThingDef stuff, ColorSpec spec, bool bg), Color32> colorCache = new Dictionary<(Def, ThingDef, ColorSpec, bool), Color32>();

		public static GlyphAtlas Atlas { get; private set; }
		public static bool MapCp437 { get; private set; }
		public static bool Ready => Atlas != null && classifier != null;
		public static int Generation => GlyphsState.Generation;

		private static ASCIIWorldSettings Settings => ASCIIWorldMod.Settings;

		public static bool Active => Settings != null && Settings.enabled && Ready;

		static Glyphs()
		{
			try
			{
				Rebuild();
				GlyphsState.Initialized = true;
				// Rebuild's UiFonts.Apply ran before Initialized was set, so apply them now.
				UiFonts.Apply();
			}
			catch (Exception e)
			{
				Log.Error("[ASCIIWorld] initialization failed: " + e);
			}
		}

		public static void Rebuild()
		{
			classifier = new Classifier(DefDatabase<GlyphRuleDef>.AllDefsListForReading.Select(d => d.ToRule()));
			colors = new ColorResolver(DefDatabase<ColorRuleDef>.AllDefsListForReading.Select(d => d.ToRule()));
			foreach (string e in classifier.RuleErrors.Concat(colors.RuleErrors))
				Log.Error("[ASCIIWorld] rule error: " + e);
			facts.Clear();
			specs.Clear();
			colorCache.Clear();
			DisplayOptions o = Settings?.display ?? new DisplayOptions();
			colorOptions = o.ColorOptions();
			MapCp437 = o.cp437 == Cp437Level.On;
			Atlas = GlyphAtlas.Load(o.FontSetDef, o.EffectiveSquareVariant);
			GlyphsState.Generation++;
			UiFonts.Apply();
		}

		// Rebuild and redraw every map.
		public static void Apply()
		{
			Rebuild();
			if (Current.ProgramState == ProgramState.Playing && Find.Maps != null)
				foreach (Map m in Find.Maps)
					m.mapDrawer.RegenerateEverythingNow();
		}

		public static DefFacts FactsFor(Def def)
		{
			if (def == null)
				return null;
			if (!facts.TryGetValue(def, out DefFacts f))
			{
				f = def is TerrainDef t ? FactsBuilder.For(t) : def is ThingDef td ? FactsBuilder.For(td) : new DefFacts { DefName = def.defName, Label = def.label ?? "" };
				facts[def] = f;
			}
			return f;
		}

		public static GlyphSpec SpecFor(Def def)
		{
			if (!specs.TryGetValue(def, out GlyphSpec s))
			{
				s = classifier.Classify(FactsFor(def));
				// A def's own GlyphExtension wins over the rules.
				GlyphExtension ext = def.GetModExtension<GlyphExtension>();
				if (ext != null)
					s = ext.Apply(s);
				specs[def] = s;
			}
			return s;
		}

		public static int Code(char c) => Cp437.CodeOrQuestion(c);

		public static int CodeFor(GlyphSpec spec, bool large) => Code(spec.Char(large, MapCp437));

		public static Color32 Resolve(ColorSpec spec, Def def, ThingDef stuff, bool background)
		{
			var key = (def, stuff, spec, background);
			if (colorCache.TryGetValue(key, out Color32 c))
				return c;
			Rgb? defColor = def is ThingDef td && td.graphicData != null ? FactsBuilder.ToRgb(td.graphicData.color) : def is TerrainDef ter ? FactsBuilder.ToRgb(ter.color) : null;
			var ctx = new ColorContext
			{
				Def = FactsFor(def),
				Stuff = stuff != null ? FactsFor(stuff) : null,
				DefColor = defColor,
				StuffColor = stuff?.stuffProps != null ? FactsBuilder.ToRgb(stuff.stuffProps.color) ?? Rgb.FromFloats(1, 1, 1) : (Rgb?)null,
			};
			ResolvedColor r = colors.Resolve(spec, ctx, colorOptions, background);
			c = FactsBuilder.ToColor32(r.Rgb);
			colorCache[key] = c;
			return c;
		}

		private static readonly Dictionary<(string ansi, string rgb), ColorSpec> literals = new Dictionary<(string, string), ColorSpec>();

		// A color written in code, resolved under the current options and cached like a def's.
		public static Color32 Literal(string ansi, string rgb, bool background = false)
		{
			if (!literals.TryGetValue((ansi, rgb), out ColorSpec spec))
				literals[(ansi, rgb)] = spec = new ColorSpec(ansi, rgb);
			return Resolve(spec, null, null, background);
		}

		public static Color32 Literal(ColorSpec spec) => Resolve(spec, null, null, false);

		// A color from the game (a faction's, say): itself in truecolor, the nearest palette color
		// in 16 colors.
		public static Color32 FromGame(Color c)
		{
			if (!Sixteen)
				return c;
			Palette pal = colorOptions.Palette ?? Palette.Vga;
			return FactsBuilder.ToColor32(pal[pal.Nearest(Rgb.FromFloats(c.r, c.g, c.b))]);
		}

		// A game color (a zone's or plan's) as a cell background under glyphs: mixed toward the
		// background in truecolor, so glyphs stay readable; in 16 colors, the nearest of the six
		// dark palette colors (red to cyan), since bright backgrounds would hide the glyphs.
		public static Color32 BackgroundFromGame(Color c)
		{
			Color32 ground = BackgroundColor;
			if (!Sixteen)
				return Color32.Lerp(ground, new Color(c.r, c.g, c.b, 1f), 0.4f);
			Palette pal = colorOptions.Palette ?? Palette.Vga;
			Rgb target = Rgb.FromFloats(c.r, c.g, c.b);
			int best = 1;
			long bestDistance = long.MaxValue;
			for (int i = 1; i <= 6; i++)
			{
				Rgb p = pal.Colors[i];
				long dr = p.R - target.R, dg = p.G - target.G, db = p.B - target.B;
				long d = dr * dr + dg * dg + db * db;
				if (d < bestDistance)
				{
					bestDistance = d;
					best = i;
				}
			}
			return FactsBuilder.ToColor32(pal.Colors[best]);
		}

		public static Color32 BackgroundColor => FactsBuilder.ToColor32(ColorResolver.BackgroundColor(colorOptions).Rgb);

		public static bool Sixteen => colorOptions.Mode == PaletteMode.Sixteen;

		// The same color, ignoring alpha.
		public static bool SameRgb(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;

		public static Color32 Dim(Color32 c, float f) => new Color32((byte)(c.r * f), (byte)(c.g * f), (byte)(c.b * f), 255);

		public static Look ForTerrain(TerrainDef t)
		{
			GlyphSpec s = SpecFor(t);
			if (s.Hidden)
				return new Look { Hidden = true };
			return new Look { Code = CodeFor(s, false), Fg = Resolve(s.Fg, t, null, false), Bg = Resolve(s.Bg, t, null, true) };
		}

		public static Look ForDef(ThingDef def, ThingDef stuff, bool large = false)
		{
			GlyphSpec s = SpecFor(def);
			if (s.Hidden)
				return new Look { Hidden = true };
			return new Look { Code = CodeFor(s, large), Fg = Resolve(s.Fg, def, stuff, false), Bg = Resolve(s.Bg, def, stuff, true) };
		}

		public static Look For(Thing t)
		{
			switch (t)
			{
				case Pawn p:
					return ForPawn(p);
				case Corpse c when c.InnerPawn != null:
				{
					Look inner = ForPawn(c.InnerPawn);
					Look l = ForDef(c.def, null);
					l.Fg = Sixteen ? inner.Fg : Dim(inner.Fg, 0.6f);
					return l;
				}
				case MinifiedThing m when m.InnerThing != null:
					return For(m.InnerThing);
				case Blueprint b:
					return ForBuilt(b.def.entityDefToBuild, b.EntityToBuildStuff(), blueprint: true);
				case Frame f:
					return ForBuilt(f.def.entityDefToBuild, f.EntityToBuildStuff(), blueprint: false);
			}
			Look look = ForDef(t.def, t.Stuff);
			if (look.Hidden)
				return look;
			switch (t)
			{
				case Building_Door door when door.Open:
					look.Code = Code('\'');
					break;
				case Plant plant when plant.def.plant != null && plant.def.plant.Sowable && plant.LifeStage != PlantLifeStage.Mature:
					look.Code = Code(',');
					break;
				case Fire _:
				{
					int phase = (int)((Time.realtimeSinceStartup * 6f) + t.thingIDNumber) % 3;
					look.Fg = phase == 0 ? Literal("LightRed", "FF5028") : phase == 1 ? Literal("Brown", "FF9628") : Literal("Yellow", "FFDC3C");
					break;
				}
				case Projectile proj when !proj.def.projectile.flyOverhead:
					look.Code = Code(DirectionChar(proj.ExactRotation.eulerAngles.y));
					break;
			}
			return look;
		}

		private static Look ForBuilt(BuildableDef built, ThingDef stuff, bool blueprint)
		{
			Look l = built is TerrainDef ter ? ForTerrain(ter) : built is ThingDef td ? ForDef(td, stuff) : new Look { Code = Code('?') };
			if (l.Hidden)
				return l;
			l.Fg = blueprint ? Literal("LightBlue", "5A8CFF") : Sixteen ? Literal("DarkGray", "") : Dim(l.Fg, 0.5f);
			l.Bg = BackgroundColor;
			return l;
		}

		// '-' for horizontal travel, '|' vertical, '/' and '\' diagonal. Rotation is around Y,
		// 0 pointing north (+Z), increasing clockwise.
		public static char DirectionChar(float yaw)
		{
			int octant = (int)Math.Round(((yaw % 180f) + 180f) % 180f / 45f) % 4;
			return octant == 0 ? '|' : octant == 1 ? '/' : octant == 2 ? '-' : '\\';
		}

		public static Look ForPawn(Pawn p)
		{
			bool large = p.BodySize >= Settings.creatureSizeThreshold;
			Look look = ForDef(p.def, null, large);
			if (look.Hidden || !p.RaceProps.Humanlike)
				return look;
			look.Fg = HumanlikeColor(p);
			return look;
		}

		private static Color32 HumanlikeColor(Pawn p)
		{
			Faction player = Faction.OfPlayer;
			if (p.IsPrisonerOfColony)
				return Literal("Brown", "FFA03C");
			if (p.IsSlaveOfColony)
				return Literal("LightMagenta", "C878F0");
			if (p.Faction == player)
				return Ink.White;
			if (p.HostileTo(player))
				return Ink.LightRed;
			if (p.Faction != null && p.Faction.PlayerRelationKind == FactionRelationKind.Ally || p.guest != null && p.guest.HostFaction == player)
				return Literal("LightGreen", "50DC50");
			return Ink.Yellow;
		}

		// Every classified def that fell back to its label's initial, for the dev-mode report.
		public static string FallbackReport()
		{
			var sb = new StringBuilder();
			int n = 0;
			foreach (Def d in DefDatabase<ThingDef>.AllDefsListForReading.Cast<Def>().Concat(DefDatabase<TerrainDef>.AllDefsListForReading))
			{
				GlyphSpec s = SpecFor(d);
				if (!s.Fallback)
					continue;
				n++;
				sb.AppendLine($"{d.defName} ({d.label}) from {d.modContentPack?.Name ?? "?"} -> {s.Glyph}");
			}
			return $"[ASCIIWorld] {n} defs fall back to their label's initial:\n{sb}";
		}
	}
}
