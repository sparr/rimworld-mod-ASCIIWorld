using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld.GameTests
{
	// With other mods loaded (test.sh's COMPAT runs): scenes for things those mods add that the
	// fixed scene lacks, each with screenshots for the compatibility notes.
	// - Vehicle Framework: a land vehicle on the map, selected, and in its info card, which
	//   draws it through Widgets.ThingIcon (where Vehicle Framework has its own prefixes).
	public static class CompatScenes
	{
		public static void Add(List<(string, Action, int)> steps, Dictionary<string, Thing> spawned)
		{
			MethodInfo generate = AccessTools.TypeByName("Vehicles.VehicleSpawner")?.GetMethods(BindingFlags.Public | BindingFlags.Static)
				.FirstOrDefault(m => m.Name == "GenerateVehicle" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(Faction));
			if (generate == null)
				return;
			Thing vehicle = null;
			steps.Add(("Open_compat-vehicle", () =>
			{
				Type defType = generate.GetParameters()[0].ParameterType;
				FieldInfo typeField = AccessTools.Field(defType, "type");
				ThingDef def = DefDatabase<ThingDef>.AllDefsListForReading
					.Where(d => defType.IsInstanceOfType(d) && (typeField == null || Convert.ToUInt32(typeField.GetValue(d)) == 2))
					.OrderBy(d => d.defName).FirstOrDefault();
				Check.True(def != null, "no land VehicleDef");
				vehicle = (Thing)generate.Invoke(null, new object[] { def, Faction.OfPlayer });
				Map map = Find.CurrentMap;
				IntVec3 at = CellFinder.RandomClosewalkCellNear(spawned["colonist"].Position + new IntVec3(0, 0, -6), map, 6);
				GenSpawn.Spawn(vehicle, at, map, Rot4.East);
				Find.Selector.ClearSelection();
				Find.Selector.Select(vehicle, playSound: false, forceDesignatorDeselect: false);
				Find.CameraDriver.SetRootPosAndSize(vehicle.TrueCenter(), 20f);
			}, 10));
			steps.Add(("Screenshot_compat-vehicle-map", () => MapTests.Screenshot("compat-vehicle-map"), 3));
			steps.Add(("Open_compat-vehicle-infocard", () => Find.WindowStack.Add(new Dialog_InfoCard(vehicle)), 8));
			steps.Add(("Screenshot_compat-vehicle-infocard", () => MapTests.Screenshot("compat-vehicle-infocard"), 3));
			steps.Add((null, () =>
			{
				Find.WindowStack.TryRemove(typeof(Dialog_InfoCard), doCloseSound: false);
				Find.Selector.ClearSelection();
				if (vehicle != null && !vehicle.Destroyed)
					vehicle.Destroy();
			}, 3));
		}
	}
}
