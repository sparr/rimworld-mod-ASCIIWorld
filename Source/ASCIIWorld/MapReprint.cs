using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ASCIIWorld
{
	// Reprinting the map's glyph layers when something they show changes.
	public static class MapReprint
	{
		// The layers glyphs are printed into: things, buildings, and terrain.
		public static ulong Flags => (ulong)MapMeshFlagDefOf.Things | (ulong)MapMeshFlagDefOf.Buildings | (ulong)MapMeshFlagDefOf.Terrain;

		public static void AllMaps()
		{
			if (Current.ProgramState == ProgramState.Playing && Find.Maps != null)
				foreach (Map m in Find.Maps)
					m.mapDrawer.WholeMapChanged(Flags);
		}

		// One condition per map that the glyphs depend on, checked each frame: the map is
		// reprinted when it changes, but not when it is first seen.
		public sealed class Tracker
		{
			private readonly Dictionary<Map, bool> values = new Dictionary<Map, bool>();

			public Tracker()
			{
				Caches.Register(values.Clear);
			}

			public bool TryGetValue(Map map, out bool value) => values.TryGetValue(map, out value);

			// Off forgets the map, so turning back on does not reprint it.
			public void Update(Map map, bool on, bool value)
			{
				if (!on)
				{
					values.Remove(map);
					return;
				}
				bool seen = values.TryGetValue(map, out bool was);
				if (seen && was == value)
					return;
				values[map] = value;
				if (seen)
					map.mapDrawer.WholeMapChanged(Flags);
			}
		}
	}
}
