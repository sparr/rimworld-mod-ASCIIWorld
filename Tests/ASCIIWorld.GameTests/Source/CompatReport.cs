using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ASCIIWorld.GameTests
{
	// With other mods loaded (test.sh's COMPAT runs): what each of them needs from ASCIIWorld,
	// grouped by mod, in compat.txt beside the report. Not checked, since each finding is a
	// candidate for a compatibility patch rather than a failure:
	// - their defs whose glyph falls back to the label's initial, and biomes with no world rule;
	// - their textures drawn without a glyph during the run;
	// - methods ASCIIWorld patches that they patch too.
	public static class CompatReport
	{
		private const string OurHarmonyId = "sparr.asciiworld";

		private static string Name(ModContentPack p) => p == null ? "(unknown)" : $"{p.Name} [{p.PackageId}]";

		public static void Write()
		{
			var found = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
			void Add(string mod, string line)
			{
				if (!found.TryGetValue(mod, out List<string> lines))
					found[mod] = lines = new List<string>();
				lines.Add(line);
			}
			bool Skip(ModContentPack p) => p != null && (p.PackageId.StartsWith("sparr.asciiworld") || p.PackageId == "brrainz.harmony");

			foreach (Def d in DefDatabase<ThingDef>.AllDefsListForReading.Cast<Def>().Concat(DefDatabase<TerrainDef>.AllDefsListForReading))
			{
				if (Skip(d.modContentPack))
					continue;
				Core.GlyphSpec s = Glyphs.SpecFor(d);
				if (s.Fallback && !s.Hidden)
					Add(Name(d.modContentPack), $"glyph falls back to the label's initial: {d.GetType().Name} {d.defName} ({d.label}) -> {s.Glyph}");
			}
			var noRoads = new List<string>();
			List<WorldGlyphDef> worldRules = DefDatabase<WorldGlyphDef>.AllDefsListForReading;
			foreach (BiomeDef b in DefDatabase<BiomeDef>.AllDefsListForReading)
				if (!Skip(b.modContentPack) && !worldRules.Any(r => !r.glyph.NullOrEmpty() && !r.match.biome.NullOrEmpty() && r.Matches(b.defName, "Flat", false, noRoads)))
					Add(Name(b.modContentPack), $"biome with no world glyph rule: {b.defName} ({b.label})");

			// Texture names (file names) to the mods that hold a texture of that name.
			var owners = new Dictionary<string, List<ModContentPack>>();
			foreach (ModContentPack p in LoadedModManager.RunningModsListForReading)
				foreach (string path in p.GetContentHolder<Texture2D>().contentList.Keys)
				{
					string file = path.Substring(path.LastIndexOf('/') + 1);
					if (!owners.TryGetValue(file, out List<ModContentPack> list))
						owners[file] = list = new List<ModContentPack>();
					if (!list.Contains(p))
						list.Add(p);
				}
			foreach (string tex in Interface.Icons.Unmapped.OrderBy(n => n))
			{
				List<ModContentPack> mods = owners.TryGetValue(tex, out List<ModContentPack> l) ? l : null;
				if (mods == null)
					// On 1.7 the game's own textures load from Assets.zip, outside every mod's folder.
					Add("(the game's own textures)", $"texture drawn without a glyph: {tex}");
				else if (!mods.All(Skip))
					// The last mod in load order is the one whose texture is used.
					Add(Name(mods.Last()), $"texture drawn without a glyph: {tex}");
			}

			var byAssembly = new Dictionary<Assembly, ModContentPack>();
			foreach (ModContentPack p in LoadedModManager.RunningModsListForReading)
				foreach (Assembly a in p.assemblies.loadedAssemblies)
					byAssembly[a] = p;
			foreach (MethodBase m in Harmony.GetAllPatchedMethods())
			{
				HarmonyLib.Patches info = Harmony.GetPatchInfo(m);
				if (info == null || !info.Owners.Contains(OurHarmonyId))
					continue;
				string target = $"{m.DeclaringType?.FullName}.{m.Name}";
				void Others(IEnumerable<Patch> patches, string kind)
				{
					foreach (Patch p in patches.Where(p => p.owner != OurHarmonyId))
					{
						byAssembly.TryGetValue(p.PatchMethod.DeclaringType?.Assembly, out ModContentPack mod);
						if (Skip(mod))
							continue;
						Add(Name(mod), $"also patches {target}: {kind} {p.PatchMethod.DeclaringType?.Name}.{p.PatchMethod.Name}, priority {p.priority}, owner {p.owner}");
					}
				}
				Others(info.Prefixes, "prefix");
				Others(info.Postfixes, "postfix");
				Others(info.Transpilers, "transpiler");
				Others(info.Finalizers, "finalizer");
			}

			var lines = new List<string>();
			foreach (KeyValuePair<string, List<string>> kv in found)
			{
				lines.Add($"== {kv.Key} ({kv.Value.Count})");
				lines.AddRange(kv.Value.Distinct().Select(s => "  " + s));
			}
			File.WriteAllLines(Path.Combine(Path.GetDirectoryName(Runner.ReportPath), "compat.txt"), lines);
		}
	}
}
