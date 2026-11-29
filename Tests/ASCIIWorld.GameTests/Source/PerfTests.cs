using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld.GameTests
{
	// The interface's CPU time per frame (UIRoot_Play.UIRootOnGUI,
	// all of a frame's events), with ASCIIWorld on and off, on the colony map and on the world
	// map. Recorded in spikes.txt rather than checked, since it depends on the machine.
	public static class PerfTests
	{
		private static readonly Stopwatch watch = new Stopwatch();
		private static double total;
		private static int frames, lastFrame = -1;
		private static bool patched, measuring;

		public static void Prefix()
		{
			if (measuring)
				watch.Restart();
		}

		public static void Postfix()
		{
			if (!measuring)
				return;
			total += watch.Elapsed.TotalMilliseconds;
			if (Time.frameCount != lastFrame)
			{
				lastFrame = Time.frameCount;
				frames++;
			}
		}

		private static void Start()
		{
			if (!patched)
			{
				patched = true;
				new Harmony("sparr.asciiworld.tests.perf").Patch(AccessTools.Method(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI)),
					prefix: new HarmonyMethod(typeof(PerfTests), nameof(Prefix)), postfix: new HarmonyMethod(typeof(PerfTests), nameof(Postfix)));
			}
			total = 0;
			frames = 0;
			measuring = true;
		}

		private static double Stop()
		{
			measuring = false;
			return frames > 0 ? total / frames : 0;
		}

		private static void Measure(List<(string, Action, int)> steps, string what, Action setup)
		{
			double on = 0, off = 0;
			steps.Add((null, () =>
			{
				ASCIIWorldMod.Settings.enabled = true;
				Glyphs.Apply();
				setup();
			}, 30));
			steps.Add((null, Start, 120));
			steps.Add((null, () =>
			{
				on = Stop();
				ASCIIWorldMod.Settings.enabled = false;
				Glyphs.Apply();
			}, 30));
			steps.Add((null, Start, 120));
			steps.Add(("Perf_" + what, () =>
			{
				off = Stop();
				ASCIIWorldMod.Settings.enabled = true;
				Glyphs.Apply();
				Spikes.Note($"interface CPU time per frame, {what}: {on:0.00} ms with ASCIIWorld, {off:0.00} ms without");
			}, 10));
		}

		public static void Add(List<(string, Action, int)> steps, Dictionary<string, Thing> spawned)
		{
			Measure(steps, "colony map, a colonist selected", () =>
			{
				Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
				Find.Selector.ClearSelection();
				Find.Selector.Select(spawned["colonist"], playSound: false, forceDesignatorDeselect: false);
			});
			Measure(steps, "colony map, the work tab open", () => Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Work"), playSound: false));
			Measure(steps, "world map, flat", () =>
			{
				Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
				ASCIIWorldMod.Settings.worldView = WorldViewMode.Flat;
				CameraJumper.TryShowWorld();
			});
			steps.Add((null, () => CameraJumper.TryHideWorld(), 10));
		}
	}
}
