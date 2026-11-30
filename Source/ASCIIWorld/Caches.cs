using System;
using System.Collections.Generic;
using HarmonyLib;
using Verse;
using Verse.Profile;

namespace ASCIIWorld
{
	// Static caches that hold maps, pawns, tooltips, or world data, all cleared when the game's
	// maps and world go away (loading a save, returning to the main menu) and when a map is
	// removed, so none keeps what an earlier game or a destroyed map left. Each refills as it is
	// used.
	public static class Caches
	{
		private static readonly List<Action> clears = new List<Action>();

		public static void Register(Action clear) => clears.Add(clear);

		public static Dictionary<TKey, TValue> Track<TKey, TValue>(Dictionary<TKey, TValue> d)
		{
			Register(d.Clear);
			return d;
		}

		public static HashSet<T> Track<T>(HashSet<T> s)
		{
			Register(s.Clear);
			return s;
		}

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(Caches));
			p.Patch(typeof(MemoryUtility), nameof(MemoryUtility.ClearAllMapsAndWorld), postfix: nameof(Clear));
			p.Patch(typeof(Game), nameof(Game.DeinitAndRemoveMap), postfix: nameof(Clear));
		}

		public static void Clear()
		{
			foreach (Action clear in clears)
				clear();
		}
	}
}
