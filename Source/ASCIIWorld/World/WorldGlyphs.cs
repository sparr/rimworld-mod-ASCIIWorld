using System.Collections.Generic;
using System.Linq;
using ASCIIWorld.Core;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	public class WorldGlyphMatch
	{
		public string biome;
		public string hilliness;
		public bool river;
		public bool road;
		public List<string> roads;
	}

	// A rule for world map tiles (Common/Defs/WorldGlyphs/). The glyph and foreground come from
	// the highest-priority matching rule that sets them; the background from the highest one
	// that sets a background.
	public class WorldGlyphDef : Def
	{
		public int priority;
		public WorldGlyphMatch match = new WorldGlyphMatch();
		public string glyph = "";
		public string ascii = "";
		public ColorSpec fg;
		public ColorSpec bg;

		public bool Matches(string biome, string hilliness, bool river, List<string> roads)
		{
			WorldGlyphMatch m = match ?? new WorldGlyphMatch();
			if (!m.biome.NullOrEmpty() && m.biome != biome)
				return false;
			if (!m.hilliness.NullOrEmpty() && m.hilliness != hilliness)
				return false;
			if (m.river && !river)
				return false;
			if (m.road && roads.Count == 0)
				return false;
			if (m.roads != null && m.roads.Count > 0 && !roads.Any(r => m.roads.Contains(r)))
				return false;
			return true;
		}
	}

	// Tile looks for the flat world map, cached per planet layer and rebuilt when the palette or
	// font set changes.
	public static class WorldGlyphs
	{
		private static readonly Dictionary<PlanetLayer, Look[]> looks = new Dictionary<PlanetLayer, Look[]>();
		private static int builtFor = -1;
		private static List<WorldGlyphDef> rules;

		public static Look For(PlanetLayer layer, int tileId)
		{
			if (builtFor != Glyphs.Generation)
			{
				looks.Clear();
				rules = DefDatabase<WorldGlyphDef>.AllDefsListForReading.OrderByDescending(r => r.priority).ToList();
				builtFor = Glyphs.Generation;
			}
			if (!looks.TryGetValue(layer, out Look[] arr) || arr.Length != layer.TilesCount)
			{
				arr = new Look[layer.TilesCount];
				looks[layer] = arr;
			}
			if (arr[tileId].Code == 0)
				arr[tileId] = Classify(layer[tileId]);
			return arr[tileId];
		}

		private static readonly List<string> roads = new List<string>();

		private static Look Classify(Tile tile)
		{
			BiomeDef biome = tile.PrimaryBiome;
			string hilliness = tile.hilliness.ToString();
			bool river = false;
			roads.Clear();
			if (tile is SurfaceTile s)
			{
				river = s.Rivers != null && s.Rivers.Count > 0;
				if (s.Roads != null)
					foreach (SurfaceTile.RoadLink link in s.Roads)
						if (link.road != null)
							roads.Add(link.road.defName);
			}
			string glyph = null;
			ColorSpec fg = null, bg = null;
			foreach (WorldGlyphDef r in rules)
			{
				if (!r.Matches(biome?.defName ?? "", hilliness, river, roads))
					continue;
				if (glyph == null && !r.glyph.NullOrEmpty())
				{
					glyph = !Glyphs.MapCp437 && !r.ascii.NullOrEmpty() ? r.ascii : r.glyph;
					fg = r.fg;
				}
				if (bg == null && r.bg != null)
					bg = r.bg;
			}
			var look = new Look { Bg = bg != null ? Glyphs.Resolve(bg, null, null, true) : Glyphs.BackgroundColor };
			if (glyph == null)
			{
				string label = biome?.LabelCap ?? "?";
				look.Code = Glyphs.Code(label.Length > 0 ? label[0] : '?');
				look.Fg = Glyphs.Literal("LightGray", "B4B4B4");
			}
			else
			{
				look.Code = Glyphs.Code(glyph[0]);
				look.Fg = fg != null ? Glyphs.Resolve(fg, null, null, false) : Glyphs.Literal("LightGray", "B4B4B4");
			}
			// Code 0 marks an empty cache slot; no glyph rule uses CP437 code 0 (the solid cell).
			if (look.Code == 0)
				look.Code = Glyphs.Code('?');
			return look;
		}
	}

	// From a longitude and latitude to the nearest tile of a planet layer: tiles bucketed by 2
	// by 2 degrees, then the nearest center among the 3 by 3 buckets around the point (a spike
	// measured this as exact for every tile center).
	public sealed class TileLookup
	{
		private readonly PlanetLayer layer;
		private readonly Dictionary<int, List<int>> buckets = new Dictionary<int, List<int>>();
		private readonly float radius;

		private static readonly Dictionary<PlanetLayer, TileLookup> cache = new Dictionary<PlanetLayer, TileLookup>();

		public static TileLookup For(PlanetLayer layer)
		{
			if (!cache.TryGetValue(layer, out TileLookup l) || l.count != layer.TilesCount)
			{
				l = new TileLookup(layer);
				cache[layer] = l;
			}
			return l;
		}

		private readonly int count;

		private static int Key(int lat, int lon) => lat * 1000 + lon;

		private TileLookup(PlanetLayer layer)
		{
			this.layer = layer;
			count = layer.TilesCount;
			for (int t = 0; t < count; t++)
			{
				Vector2 ll = layer.LongLatOf(t);
				int k = Key(LatBucket(ll.y), LonBucket(ll.x));
				if (!buckets.TryGetValue(k, out List<int> list))
					buckets[k] = list = new List<int>();
				list.Add(t);
			}
			radius = count > 0 ? layer.GetTileCenter(0).magnitude : 1f;
			// Tiles cover only part of the sphere in a small world; a point farther than a few
			// tile spacings from every tile is outside the generated world.
			float spacing = count > 0 ? Mathf.Sqrt(4f * Mathf.PI * radius * radius / count) : 1f;
			maxDistanceSq = 3f * spacing * 3f * spacing;
		}

		private readonly float maxDistanceSq;

		private static int LatBucket(float lat) => Mathf.Clamp((int)((lat + 90f) / 2f), 0, 89);

		private static int LonBucket(float lon) => ((int)((lon + 180f) / 2f) % 180 + 180) % 180;

		// The inverse of PlanetLayer.LongLatOf: longitude = atan2(x, -z), latitude = asin(y / r).
		public static Vector3 Direction(double lon, double lat)
		{
			float lo = (float)lon * Mathf.Deg2Rad, la = (float)lat * Mathf.Deg2Rad;
			return new Vector3(Mathf.Cos(la) * Mathf.Sin(lo), Mathf.Sin(la), -Mathf.Cos(la) * Mathf.Cos(lo));
		}

		public static Vector2 LongLat(Vector3 pos)
		{
			Vector3 d = pos.normalized;
			return new Vector2(Mathf.Atan2(d.x, -d.z) * Mathf.Rad2Deg, Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg);
		}

		public int Nearest(double lon, double lat)
		{
			Vector3 dir = radius * Direction(lon, lat);
			int best = -1;
			float bestD = float.MaxValue;
			int la = LatBucket((float)lat), lo = LonBucket((float)lon);
			// Near the poles a bucket spans little distance, so search wider in longitude.
			int spread = Mathf.Abs((float)lat) > 80f ? 90 : Mathf.Abs((float)lat) > 60f ? 4 : 1;
			for (int dl = -1; dl <= 1; dl++)
			{
				int lat2 = la + dl;
				if (lat2 < 0 || lat2 > 89)
					continue;
				for (int dn = -spread; dn <= spread; dn++)
				{
					if (!buckets.TryGetValue(Key(lat2, ((lo + dn) % 180 + 180) % 180), out List<int> list))
						continue;
					foreach (int t in list)
					{
						float d = (layer.GetTileCenter(t) - dir).sqrMagnitude;
						if (d < bestD)
						{
							bestD = d;
							best = t;
						}
					}
				}
			}
			return bestD <= maxDistanceSq ? best : -1;
		}
	}
}
