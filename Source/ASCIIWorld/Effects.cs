using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Effects drawn as overlay glyphs (no background) each frame: weather.
	// Vanilla's flecks and motes stay hidden.
	public static class Effects
	{
		private static readonly float WeatherAltitude = AltitudeLayer.Weather.AltitudeFor();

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
