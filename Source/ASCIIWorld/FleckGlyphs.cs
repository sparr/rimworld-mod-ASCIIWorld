using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Flecks that carry information (hearts, healing, music, the marks where an order was given)
	// as glyphs in their cell for their lifetime. Vanilla's fleck drawing stays off (Patches),
	// so flecks no FleckGlyphDef lists draw nothing. A fleck's age follows game time, as
	// vanilla's does: paused, it stays.
	public static class FleckGlyphs
	{
		private struct Shown
		{
			public Map Map;
			public IntVec3 Cell;
			public FleckGlyphDef Def;
			public int EndTick;
		}

		private static readonly List<Shown> shown = new List<Shown>();
		private static Dictionary<FleckDef, FleckGlyphDef> byFleck;
		private static readonly float Altitude = AltitudeLayer.MetaOverlays.AltitudeFor() + Altitudes.AltInc;

		public static int Count => shown.Count;

		public static void Apply(Harmony harmony)
		{
			var p = new Patcher(harmony, typeof(FleckGlyphs));
			p.Patch(typeof(FleckManager), nameof(FleckManager.CreateFleck), postfix: nameof(CreateFleckPostfix));
		}

		private static FleckGlyphDef For(FleckDef def)
		{
			if (byFleck == null)
			{
				byFleck = new Dictionary<FleckDef, FleckGlyphDef>();
				foreach (FleckGlyphDef g in DefDatabase<FleckGlyphDef>.AllDefsListForReading)
					foreach (string name in g.flecks)
						if (DefDatabase<FleckDef>.GetNamedSilentFail(name) is FleckDef f)
							byFleck[f] = g;
			}
			return def != null && byFleck.TryGetValue(def, out FleckGlyphDef found) ? found : null;
		}

		public static void CreateFleckPostfix(FleckManager __instance, FleckCreationData fleckData)
		{
			if (!GlyphsState.Active || Find.TickManager == null)
				return;
			FleckGlyphDef g = For(fleckData.def);
			Map map = __instance.parent;
			if (g == null || map == null)
				return;
			IntVec3 c = fleckData.spawnPosition.ToIntVec3();
			if (!c.InBounds(map))
				return;
			Show(map, c, g, Mathf.Max(1, Mathf.RoundToInt(fleckData.def.Lifetime * 60f)));
		}

		// Apart from the postfix, so the lambda's closure is made only for listed flecks.
		private static void Show(Map map, IntVec3 c, FleckGlyphDef g, int life)
		{
			shown.RemoveAll(s => s.Map == map && s.Cell == c && s.Def == g);
			shown.Add(new Shown { Map = map, Cell = c, Def = g, EndTick = Find.TickManager.TicksGame + life });
		}

		// Called each frame from the overlay pass.
		public static void Draw(Map map)
		{
			if (shown.Count == 0)
				return;
			int now = Find.TickManager.TicksGame;
			shown.RemoveAll(s => s.EndTick <= now || s.Map.Disposed);
			CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
			foreach (Shown s in shown)
			{
				if (s.Map != map || !view.Contains(s.Cell) || map.fogGrid.IsFogged(s.Cell))
					continue;
				string glyph = Glyphs.MapCp437 || s.Def.ascii.NullOrEmpty() ? s.Def.glyph : s.Def.ascii;
				if (glyph.NullOrEmpty())
					continue;
				var look = new Look
				{
					Code = Glyphs.Code(glyph[0]),
					Fg = Glyphs.Literal(s.Def.fg),
					Bg = Glyphs.BackgroundColor,
				};
				// Over the cell's mark (a zone, say), as other glyphs in the cell show.
				look = Marks.Mark(look, map, s.Cell, null);
				GlyphDrawer.DrawCell(Glyphs.Atlas, new Vector3(s.Cell.x + 0.5f, Altitude, s.Cell.z + 0.5f), Lighting.Band(look, map, s.Cell));
			}
		}
	}
}
