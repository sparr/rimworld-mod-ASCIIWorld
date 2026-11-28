using System;
using System.Collections.Generic;
using System.Linq;
using ASCIIWorld.Core;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	// DefFacts from loaded defs. Tests/ASCIIWorld.Tests/VanillaData.cs builds the same facts
	// from vanilla XML; keep the two in step.
	public static class FactsBuilder
	{
		public static Rgb? ToRgb(Color c)
		{
			if (c.r >= 0.999f && c.g >= 0.999f && c.b >= 0.999f)
				return null;
			return Rgb.FromFloats(c.r, c.g, c.b);
		}

		public static Color ToColor(Rgb c) => new Color(c.R / 255f, c.G / 255f, c.B / 255f, 1f);

		public static Color32 ToColor32(Rgb c) => new Color32(c.R, c.G, c.B, 255);

		private static List<string> Ancestry(Type t)
		{
			var list = new List<string>();
			for (; t != null && t != typeof(object); t = t.BaseType)
				list.Add(t.Name);
			return list;
		}

		public static DefFacts For(TerrainDef d)
		{
			var tags = d.tags ?? new List<string>();
			return new DefFacts
			{
				Kind = "Terrain",
				DefName = d.defName,
				Label = d.label ?? "",
				TerrainTags = tags.ToList(),
				Passability = d.passability.ToString(),
				IsWater = tags.Any(t => t.Contains("Water") || t == "Ocean" || t == "River"),
				IsBridge = d.bridge,
				Layerable = d.layerable,
				DefColor = ToRgb(d.color),
			};
		}

		public static DefFacts For(ThingDef d)
		{
			var f = new DefFacts
			{
				Kind = "Thing",
				DefName = d.defName,
				Label = d.label ?? "",
				Category = d.category.ToString(),
				ThingClasses = Ancestry(d.thingClass),
				Passability = d.passability.ToString(),
				IsStuff = d.stuffProps != null,
				MadeFromStuff = d.MadeFromStuff,
				IsApparel = d.IsApparel,
				IsWeapon = d.IsWeapon,
			};
			if (d.thingCategories != null)
				foreach (ThingCategoryDef c in d.thingCategories)
					for (ThingCategoryDef x = c; x != null && !f.ThingCategories.Contains(x.defName); x = x.parent)
						f.ThingCategories.Add(x.defName);
			if (d.comps != null)
				f.Comps = d.comps.Select(c => c.GetType().Name).ToList();
			if (d.stuffProps?.categories != null)
				f.StuffCategories = d.stuffProps.categories.Select(c => c.defName).ToList();

			if (d.race != null)
			{
				f.HasRace = true;
				f.Intelligence = d.race.intelligence.ToString();
				f.FleshType = d.race.FleshType?.defName ?? "Normal";
				f.Body = d.race.body?.defName ?? "";
				f.BodySize = d.race.baseBodySize;
			}
			if (d.building != null)
			{
				f.IsNaturalRock = d.building.isNaturalRock;
				f.IsResourceRock = d.building.isResourceRock;
				f.IsSittable = d.building.isSittable;
			}
			if (d.graphicData != null)
			{
				LinkFlags flags = d.graphicData.linkFlags;
				foreach (LinkFlags v in Enum.GetValues(typeof(LinkFlags)))
					if (v != LinkFlags.None && (flags & v) == v)
						f.LinkFlags.Add(v.ToString());
			}
			if (d.plant != null)
			{
				f.HasPlant = true;
				f.TreeCategory = d.plant.treeCategory.ToString();
				f.Sowable = d.plant.sowTags != null && d.plant.sowTags.Count > 0;
			}
			if (d.ingestible != null)
			{
				f.HasIngestible = true;
				f.DrugCategory = d.ingestible.drugCategory.ToString();
				f.FoodTypes = d.ingestible.foodType.ToString().Split(',').Select(s => s.Trim()).ToList();
			}
			f.DefColor = d.stuffProps != null ? ToRgb(d.stuffProps.color) : d.graphicData != null ? ToRgb(d.graphicData.color) : null;
			return f;
		}
	}
}
