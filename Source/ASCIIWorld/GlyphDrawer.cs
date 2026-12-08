using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// Puts glyphs on the map: printed into section meshes for static things and terrain, or
	// drawn each frame for dynamic ones. Every glyph sits on an opaque background quad filling
	// its cell, so the highest thing in a cell hides those below it.
	public static class GlyphDrawer
	{
		// Height of the glyph above its own background, well under one altitude layer (Altitudes.AltInc).
		public const float GlyphLift = 0.004f;

		private static readonly Color32[] fgColors = new Color32[4];
		private static readonly Color32[] bgColors = new Color32[4];

		public static void Fill(Color32[] a, Color32 c)
		{
			a[0] = a[1] = a[2] = a[3] = c;
		}

		public static void PrintCell(SectionLayer layer, float x, float z, float y, Look look)
		{
			GlyphAtlas atlas = Glyphs.Atlas;
			Fill(bgColors, look.Bg);
			Fill(fgColors, look.Fg);
			var center = new Vector3(x, y, z);
			Printer_Plane.PrintPlane(layer, center, Vector2.one, atlas.Material, 0f, false, atlas.Uvs(Core.Cp437.Solid), bgColors, 0f);
			center.y += GlyphLift;
			center += atlas.OffsetFor(look.Code);
			Printer_Plane.PrintPlane(layer, center, Vector2.one, atlas.Material, 0f, false, atlas.Uvs(look.Code), fgColors, 0f);
		}

		// The height a thing's glyph prints at.
		public static float AltitudeOf(Thing t)
		{
			if (t is Plant && t.Spawned && t.Position.GetEdifice(t.Map) is Building_PlantGrower)
				return AltitudeLayer.BuildingOnTop.AltitudeFor() + 0.01f;
			return t.def.Altitude;
		}

		// The first item in a cell is the one shown there; the rest are not printed.
		private static bool HiddenByEarlierItem(Thing t)
		{
			if (t.def.category != ThingCategory.Item || !t.Spawned)
				return false;
			List<Thing> list = t.Map.thingGrid.ThingsListAtFast(t.Position);
			for (int i = 0; i < list.Count; i++)
			{
				if (list[i] == t)
					return false;
				if (list[i].def.category == ThingCategory.Item)
					return true;
			}
			return false;
		}

		// Printed glyphs carry no statuses; Overlays draws those each frame on top.
		public static void Print(Thing t, SectionLayer layer)
		{
			if (HiddenByEarlierItem(t) || Glyphs.For(t).Hidden)
				return;
			float y = AltitudeOf(t);
			foreach (IntVec3 c in t.OccupiedRect())
				PrintCell(layer, c.x + 0.5f, c.z + 0.5f, y, Lighting.Band(CellLooks.For(t, c, withStatuses: false), t.Map, c));
		}

		public static void DrawDynamic(Thing t, Vector3 drawLoc)
		{
			if (Glyphs.For(t).Hidden)
				return;
			bool falling = t is Skyfaller;
			if (!ASCIIWorldMod.Settings.showMotes && (falling || t is Mote && !(t is MoteProgressBar)))
				return;
			GlyphAtlas atlas = Glyphs.Atlas;
			// Projectiles draw as overlay glyphs: no background, over whatever the cell shows.
			bool background = !(t is Projectile);
			// Pawns arrive here at their snapped DrawPos (PawnSnapping); motes, which drift and
			// float above what they belong to, snap to the cell they are over.
			Vector3 at = drawLoc;
			if (t is Mote)
				at = new Vector3(Mathf.Floor(at.x) + 0.5f, at.y, Mathf.Floor(at.z) + 0.5f);
			// Things in the sky draw above the lighting overlay (truecolor), and below fog of war.
			if (falling)
				at.y = AltitudeLayer.VisEffects.AltitudeFor();
			if (t.def.size.x > 1 || t.def.size.z > 1)
			{
				foreach (IntVec3 c in t.OccupiedRect())
				{
					Look look = CellLooks.For(t, c, withStatuses: true);
					DrawCell(atlas, new Vector3(c.x + 0.5f, at.y, c.z + 0.5f), falling ? look : Lighting.Band(look, t.Map, c), background);
				}
			}
			else
			{
				IntVec3 c = t.Spawned ? t.Position : at.ToIntVec3();
				// Things in the sky keep their colors over dark cells; projectiles, near the ground,
				// are lit by the cell they are over.
				Look look = CellLooks.For(t, c, withStatuses: true);
				DrawCell(atlas, at, falling ? look : Lighting.Band(look, t.Map, c), background);
			}
		}

		public static void DrawCell(GlyphAtlas atlas, Vector3 at, Look look, bool background = true)
		{
			if (look.Hidden)
				return;
			if (background)
				Graphics.DrawMesh(atlas.Mesh(Core.Cp437.Solid), at, Quaternion.identity, atlas.MaterialFor(look.Bg), 0);
			at.y += GlyphLift;
			at += atlas.OffsetFor(look.Code);
			Graphics.DrawMesh(atlas.Mesh(look.Code), at, Quaternion.identity, atlas.MaterialFor(look.Fg), 0);
		}
	}

	// Terrain, one glyph per cell.
	public class SectionLayer_GlyphTerrain : SectionLayer
	{
		public SectionLayer_GlyphTerrain(Section section) : base(section)
		{
			relevantChangeTypes = (ulong)MapMeshFlagDefOf.Terrain | (ulong)MapMeshFlagDefOf.Snow | (ulong)MapMeshFlagDefOf.Sand |
				(ulong)MapMeshFlagDefOf.GroundGlow | (ulong)MapMeshFlagDefOf.Roofs;
		}

		// Snow and sand cover show on the terrain glyph: a light cover recolors it, a deep one
		// replaces it with a shade. Vanilla draws them as layers over the ground (SectionLayer_Snow,
		// SectionLayer_Sand), which ASCII mode hides.
		public const float LightCover = 0.1f, DeepCover = 0.4f;

		public static Look Covered(Look look, Map map, IntVec3 c)
		{
			float snow = map.snowGrid.GetDepth(c);
			float sand = c.GetSandDepth(map);
			bool isSnow = snow >= sand;
			float depth = isSnow ? snow : sand;
			if (depth < LightCover)
				return look;
			look.Fg = isSnow ? Glyphs.Literal("White", "EBF0FA") : Glyphs.Literal("Yellow", "DCC88C");
			if (depth >= DeepCover)
				look.Code = Glyphs.Code(Glyphs.MapCp437 ? '░' : ':');
			return look;
		}

		public override bool Visible => GlyphsState.Active;

		public override void Regenerate()
		{
			ClearSubMeshes(MeshParts.All);
			if (!GlyphsState.Active)
				return;
			TerrainGrid grid = Map.terrainGrid;
			float y = AltitudeLayer.Terrain.AltitudeFor();
			foreach (IntVec3 c in section.CellRect)
			{
				TerrainDef t = grid.TerrainAt(c);
				if (t == null)
					continue;
				Look look = Glyphs.ForTerrain(t);
				if (look.Hidden)
					continue;
				look = Lighting.Band(Marks.Mark(Covered(look, Map, c), Map, c, null), Map, c);
				GlyphDrawer.PrintCell(this, c.x + 0.5f, c.z + 0.5f, y, look);
			}
			FinalizeMesh(MeshParts.All);
		}
	}

	// Fog of war with hard edges: one opaque background-colored quad per fogged cell, in place
	// of vanilla's SectionLayer_FogOfWar, which blends partway into the unfogged cells next to it.
	public class SectionLayer_GlyphFog : SectionLayer
	{
		private static readonly Color32[] colors = new Color32[4];

		public SectionLayer_GlyphFog(Section section) : base(section)
		{
			relevantChangeTypes = MapMeshFlagDefOf.FogOfWar;
		}

		public override bool Visible => GlyphsState.Active && DebugViewSettings.drawFog;

		public override void Regenerate()
		{
			ClearSubMeshes(MeshParts.All);
			if (!GlyphsState.Active)
				return;
			GlyphAtlas atlas = Glyphs.Atlas;
			GlyphDrawer.Fill(colors, Glyphs.BackgroundColor);
			FogGrid fog = Map.fogGrid;
			float y = AltitudeLayer.FogOfWar.AltitudeFor();
			foreach (IntVec3 c in section.CellRect)
				if (fog.IsFogged(c))
					Printer_Plane.PrintPlane(this, new Vector3(c.x + 0.5f, y, c.z + 0.5f), Vector2.one, atlas.Material, 0f, false, atlas.Uvs(Core.Cp437.Solid), colors, 0f);
			FinalizeMesh(MeshParts.All);
		}
	}
}
