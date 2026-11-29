using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Light and darkness on the glyph map.
	//
	// Truecolor: vanilla's lighting overlay, with its material, shader, sky light, colored lights,
	// and roof handling, but flat per cell (SectionLayer_GlyphLighting), so light has hard cell
	// edges like everything else. Vanilla's own overlay averages each vertex over the four cells
	// around it, which blurs light across cell edges.
	//
	// 16-color: no overlay, since blending would make colors outside the palette. Cells vanilla
	// calls dark (GlowGrid.PsychGlowAtGlow: glow at most 0.3) show their glyphs in a remembered
	// color on the background, as roguelikes show remembered tiles; lit cells keep their colors.
	public static class Lighting
	{
		public static bool Banded => GlyphsState.Active && Glyphs.Sixteen;

		public static bool IsDark(Map map, IntVec3 c) => c.InBounds(map) && map.glowGrid.PsychGlowAt(c) == PsychGlow.Dark;

		public static Look Band(Look look, Map map, IntVec3 c)
		{
			if (look.Hidden || !Banded || map == null || !IsDark(map, c))
				return look;
			look.Fg = Glyphs.Literal("DarkGray", "");
			if (!look.Marked)
				look.Bg = Glyphs.BackgroundColor;
			return look;
		}

		private static readonly Dictionary<Map, bool> skyDark = new Dictionary<Map, bool>();

		// In 16-color mode, the bands of every unroofed cell change when the sky crosses vanilla's
		// dark threshold, so the map is reprinted then. Called each frame.
		public static void TrackSky(Map map)
		{
			if (!Banded)
			{
				skyDark.Remove(map);
				return;
			}
			bool dark = PsychGlowDark(map.skyManager.CurSkyGlow);
			if (skyDark.TryGetValue(map, out bool was) && was == dark)
				return;
			bool first = !skyDark.ContainsKey(map);
			skyDark[map] = dark;
			if (!first)
				map.mapDrawer.WholeMapChanged((ulong)MapMeshFlagDefOf.Things | (ulong)MapMeshFlagDefOf.Terrain | (ulong)MapMeshFlagDefOf.Buildings);
		}

		private static bool PsychGlowDark(float glow) => GlowGrid.PsychGlowAtGlow(glow) == PsychGlow.Dark;

		// In 16-color mode, a light change (GroundGlow) or roof change also reprints the things in
		// those cells, whose bands may have changed. Prefix on MapDrawer.MapMeshDirty.
		public static void MapMeshDirtyPrefix(ref ulong dirtyFlags)
		{
			if (Banded && (dirtyFlags & ((ulong)MapMeshFlagDefOf.GroundGlow | (ulong)MapMeshFlagDefOf.Roofs)) != 0)
				dirtyFlags |= (ulong)MapMeshFlagDefOf.Things | (ulong)MapMeshFlagDefOf.Buildings | (ulong)MapMeshFlagDefOf.Terrain;
		}
	}

	public class SectionLayer_GlyphLighting : SectionLayer
	{
		private static readonly Color32[] colors = new Color32[4];

		// Vanilla's minimum overlay alpha under a roof, which shuts out the sky's light.
		private const byte RoofedAreaMinSkyCover = 100;

		public SectionLayer_GlyphLighting(Section section) : base(section)
		{
			relevantChangeTypes = (ulong)MapMeshFlagDefOf.Roofs | (ulong)MapMeshFlagDefOf.GroundGlow;
		}

		public override bool Visible => GlyphsState.Active && !Glyphs.Sixteen && DebugViewSettings.drawLightingOverlay;

		public override void Regenerate()
		{
			ClearSubMeshes(MeshParts.All);
			if (!GlyphsState.Active || Glyphs.Sixteen)
				return;
			Map map = Map;
			float y = AltitudeLayer.LightingOverlay.AltitudeFor();
			foreach (IntVec3 c in section.CellRect)
			{
				Color32 light = CellLight(map, c);
				colors[0] = colors[1] = colors[2] = colors[3] = light;
				Printer_Plane.PrintPlane(this, new Vector3(c.x + 0.5f, y, c.z + 0.5f), Vector2.one, MatBases.LightOverlay, 0f, false, null, colors, 0f);
			}
			FinalizeMesh(MeshParts.All);
		}

		// A cell's light as vanilla's overlay encodes it: the glow color, with alpha raised to
		// RoofedAreaMinSkyCover under a roof (vanilla's rule, from SectionLayer_LightingOverlay).
		// A cell holding a light blocker (a wall) takes its brightest unblocked neighbor's glow, as
		// vanilla's averaging skips blockers.
		public static Color32 CellLight(Map map, IntVec3 c)
		{
			CellIndices idx = map.cellIndices;
			Thing edifice = map.edificeGrid[c];
			Color32 light;
			if (edifice != null && edifice.def.blockLight)
			{
				light = new Color32(0, 0, 0, 0);
				int best = -1;
				for (int i = 0; i < 8; i++)
				{
					IntVec3 n = c + GenAdj.AdjacentCells[i];
					if (!n.InBounds(map))
						continue;
					Thing e = map.edificeGrid[n];
					if (e != null && e.def.blockLight)
						continue;
					Color32 g = map.glowGrid.VisualGlowAt(idx.CellToIndex(n));
					int sum = g.r + g.g + g.b;
					if (sum > best)
					{
						best = sum;
						light = g;
					}
				}
			}
			else
			{
				light = map.glowGrid.VisualGlowAt(idx.CellToIndex(c));
			}
			RoofDef roof = map.roofGrid.RoofAt(c);
			if (roof != null && (roof.isThickRoof || edifice == null || !edifice.def.holdsRoof || edifice.def.altitudeLayer == AltitudeLayer.DoorMoveable) && light.a < RoofedAreaMinSkyCover)
				light.a = RoofedAreaMinSkyCover;
			return light;
		}
	}
}
