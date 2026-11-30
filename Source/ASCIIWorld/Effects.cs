using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Effects drawn as overlay glyphs (no background) each frame: explosions and weather.
	// Vanilla's flecks and motes stay hidden.
	public static class Effects
	{
		public static void Apply(Harmony harmony) =>
			new Patcher(harmony, typeof(Effects)).Patch(typeof(Explosion), nameof(Explosion.StartExplosion), postfix: nameof(StartExplosionPostfix));

		private static readonly float ExplosionAltitude = AltitudeLayer.MoteOverhead.AltitudeFor();
		private static readonly float WeatherAltitude = AltitudeLayer.Weather.AltitudeFor();

		// How many ticks a cell shows its explosion glyph after the blast reaches it.
		public const int ExplosionFlashTicks = 24;

		private sealed class Blast
		{
			public Map Map;
			public IntVec3 Center;
			public float Radius;
			public float Speed;
			public int Start;
			public List<IntVec3> Cells;
		}

		private static readonly List<Blast> blasts = new List<Blast>();

		public static int ActiveBlasts => blasts.Count;

		private static readonly AccessTools.FieldRef<Explosion, int> startTick = AccessTools.FieldRefAccess<Explosion, int>("startTick");

		// Postfix on Explosion.StartExplosion: remember the blast's schedule, which vanilla follows
		// cell by cell (Explosion.GetCellAffectTick), so the glyph ring spreads in step with it.
		public static void StartExplosionPostfix(Explosion __instance)
		{
			if (!__instance.Spawned)
				return;
			var cells = new List<IntVec3>();
			foreach (IntVec3 c in GenRadial.RadialCellsAround(__instance.Position, __instance.radius, useCenter: true))
				if (c.InBounds(__instance.Map))
					cells.Add(c);
			blasts.Add(new Blast
			{
				Map = __instance.Map,
				Center = __instance.Position,
				Radius = __instance.radius,
				Speed = Mathf.Max(0.01f, __instance.propagationSpeed),
				Start = startTick(__instance),
				Cells = cells,
			});
		}

		private static int ReachTick(Blast b, IntVec3 c) => b.Start + (int)((c - b.Center).LengthHorizontal * 1.5f / b.Speed);

		// The glyph for a cell the blast reached age ticks ago: bright at first, then cooling.
		public static (char glyph, string ansi, string rgb)? BlastGlyph(int age)
		{
			if (age < 0 || age > ExplosionFlashTicks)
				return null;
			if (age < ExplosionFlashTicks / 3)
				return ('*', "Yellow", "FFF05A");
			if (age < 2 * ExplosionFlashTicks / 3)
				return ('*', "LightRed", "FF8C32");
			return ('·', "Red", "B42828");
		}

		public static void DrawExplosions(Map map)
		{
			int now = Find.TickManager.TicksGame;
			for (int i = blasts.Count - 1; i >= 0; i--)
			{
				Blast b = blasts[i];
				if (b.Map != map)
				{
					if (b.Map == null || !Find.Maps.Contains(b.Map))
						blasts.RemoveAt(i);
					continue;
				}
				if (now > ReachTick(b, b.Center) + (int)(b.Radius * 1.5f / b.Speed) + ExplosionFlashTicks)
				{
					blasts.RemoveAt(i);
					continue;
				}
				foreach (IntVec3 c in b.Cells)
				{
					var g = BlastGlyph(now - ReachTick(b, c));
					if (g == null || map.fogGrid.IsFogged(c))
						continue;
					DrawOverlayGlyph(map, c, ExplosionAltitude, g.Value.glyph, g.Value.ansi, g.Value.rgb);
				}
			}
		}

		// Rain and snow: sparse glyphs on unroofed, unfogged cells in view, at a density from the
		// weather's rain and snow rates, changing a few times a second.
		public const float WeatherDensity = 0.04f;

		public static void DrawWeather(Map map)
		{
			WeatherDef w = map.weatherManager.curWeather;
			if (w == null)
				return;
			float rain = w.rainRate, snow = w.snowRate;
			if (rain <= 0f && snow <= 0f)
				return;
			bool snowing = snow >= rain;
			float density = WeatherDensity * Mathf.Clamp01(snowing ? snow : rain);
			int step = (int)(Time.realtimeSinceStartup * (snowing ? 2f : 8f));
			uint threshold = (uint)(density * 65536f);
			CellRect view = Find.CameraDriver.CurrentViewRect.ClipInsideMap(map);
			foreach (IntVec3 c in view)
			{
				uint h = (uint)(c.x * 73856093) ^ (uint)(c.z * 19349663) ^ (uint)(step * 83492791);
				h ^= h >> 13;
				h *= 0x5bd1e995;
				h ^= h >> 15;
				if ((h & 0xFFFF) >= threshold || map.roofGrid.Roofed(c) || map.fogGrid.IsFogged(c))
					continue;
				if (snowing)
					DrawOverlayGlyph(map, c, WeatherAltitude, '*', "White", "F0F0FF");
				else
					DrawOverlayGlyph(map, c, WeatherAltitude, '\'', "LightBlue", "8CAAFF");
			}
		}

		private static void DrawOverlayGlyph(Map map, IntVec3 c, float y, char glyph, string ansi, string rgb)
		{
			var look = new Look { Code = Glyphs.Code(Glyphs.MapCp437 || Core.Cp437.IsAscii(glyph) ? glyph : '*'), Fg = Glyphs.Literal(ansi, rgb) };
			look = Lighting.Band(look, map, c);
			GlyphDrawer.DrawCell(Glyphs.Atlas, new Vector3(c.x + 0.5f, y, c.z + 0.5f), look, background: false);
		}
	}
}
