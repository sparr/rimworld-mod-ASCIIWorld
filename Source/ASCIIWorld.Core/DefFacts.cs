using System;
using System.Collections.Generic;
using System.Linq;

namespace ASCIIWorld.Core
{
	// What the classifier knows about a def. The game glue fills it from loaded defs,
	// and the tests fill it from vanilla XML, so it holds only plain values.
	public sealed class DefFacts
	{
		public string Kind = "Thing"; // "Thing" or "Terrain"
		public string DefName = "";
		public string Label = "";
		public List<string> Parents = new List<string>(); // ParentName chain, nearest first; known only to the tests, for reports
		public string Category = "None"; // ThingCategory: Item, Building, Pawn, Plant, Projectile, Filth, Mote, Ethereal, Gas, ...
		public List<string> ThingClasses = new List<string>(); // thingClass and its ancestors, simple names
		public List<string> ThingCategories = new List<string>(); // with their parents
		public List<string> Comps = new List<string>(); // CompProperties class names
		public List<string> StuffCategories = new List<string>(); // for stuff: the categories it belongs to
		public bool IsStuff;
		public bool MadeFromStuff;

		// Race
		public bool HasRace;
		public string Intelligence = ""; // Animal, ToolUser, Humanlike
		public string FleshType = "";
		public string Body = "";
		public float BodySize = 1f;

		// Building
		public bool IsNaturalRock;
		public bool IsResourceRock;
		public bool IsSittable;
		public string Passability = "Standable"; // Standable, PassThroughOnly, Impassable
		public List<string> LinkFlags = new List<string>();

		// Plant
		public bool HasPlant;
		public string TreeCategory = "";
		public bool Sowable;

		// Item
		public bool IsApparel;
		public bool IsWeapon;
		public bool HasIngestible;
		public string DrugCategory = "";
		public List<string> FoodTypes = new List<string>();

		// Terrain
		public List<string> TerrainTags = new List<string>();
		public bool IsWater;
		public bool IsBridge;
		public bool Layerable; // constructed floors

		// The def's own color (graphicData.color, a terrain's color, or a stuff's color), if not white.
		public Rgb? DefColor;

		private List<string> tokens;
		private HashSet<string> tags;

		public IReadOnlyList<string> Tokens => tokens ?? (tokens = Tokenize(DefName));

		public HashSet<string> Tags => tags ?? (tags = DefTags.Compute(this));

		public bool HasClass(string simpleName) => ThingClasses.Contains(simpleName);

		// "Wolf_Timber" -> Wolf, Timber; "YorkshireTerrier" -> Yorkshire, Terrier; "Mech_CentipedeBlaster" -> Mech, Centipede, Blaster.
		public static List<string> Tokenize(string name)
		{
			var list = new List<string>();
			int start = 0;
			for (int i = 1; i <= name.Length; i++)
			{
				bool boundary = i == name.Length || name[i] == '_' || name[i] == ' ' ||
					(char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) ||
					(char.IsDigit(name[i]) != char.IsDigit(name[i - 1]));
				if (!boundary)
					continue;
				string t = name.Substring(start, i - start).Trim('_', ' ');
				if (t.Length > 0)
					list.Add(t);
				start = i;
			}
			return list;
		}

		// True when a contiguous run of tokens spells the keyword (case-insensitive), so that
		// "Pig" matches "Pig" and "GuineaPig" matches "GuineaPig", but "Cat" does not match "Caterpillar".
		public bool HasKeyword(string keyword)
		{
			IReadOnlyList<string> t = Tokens;
			for (int i = 0; i < t.Count; i++)
			{
				string joined = "";
				for (int j = i; j < t.Count && joined.Length < keyword.Length; j++)
				{
					joined += t[j];
					if (joined.Length == keyword.Length && string.Equals(joined, keyword, StringComparison.OrdinalIgnoreCase))
						return true;
				}
			}
			return false;
		}
	}

	// Coarse tags derived from facts. Rules match these, so the meaning of "door" or
	// "food" is defined once, here.
	public static class DefTags
	{
		public static HashSet<string> Compute(DefFacts f)
		{
			var t = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			if (f.Kind == "Terrain")
			{
				t.Add("terrain");
				if (f.IsWater) t.Add("water");
				if (f.IsWater && f.Passability == "Impassable") t.Add("deepWater");
				if (f.IsBridge) t.Add("bridge");
				if (f.Layerable || f.TerrainTags.Contains("Floor") || f.TerrainTags.Contains("FineFloor")) t.Add("floor");
				foreach (string tag in f.TerrainTags) t.Add("terrain:" + tag);
				return t;
			}

			t.Add("thing");
			// Every category as category:<name>, and the common ones also by a short tag, which
			// most rules use.
			t.Add("category:" + f.Category);
			switch (f.Category)
			{
				case "Item": t.Add("item"); break;
				case "Building": t.Add("building"); break;
				case "Plant": t.Add("plant"); break;
				case "Pawn": t.Add("pawn"); break;
				case "Projectile": t.Add("projectile"); break;
				case "Filth": t.Add("filth"); break;
				case "Mote": t.Add("mote"); break;
				case "Gas": t.Add("gas"); break;
			}
			if (f.IsStuff) t.Add("stuff");
			if (f.MadeFromStuff) t.Add("madeFromStuff");
			foreach (string c in f.StuffCategories) t.Add("stuff:" + c);

			if (f.HasRace)
			{
				t.Add("creature");
				if (f.Intelligence == "Humanlike") t.Add("humanlike");
				else if (f.FleshType == "Mechanoid") t.Add("mechanoid");
				else if (f.FleshType == "Insectoid") t.Add("insect");
				// Not HasClass("Entity"): Verse.Entity is the base class of every Thing.
				else if (f.FleshType == "Fleshbeast" || f.FleshType.StartsWith("Entity")) t.Add("entity");
				else t.Add("animal");
			}

			if (f.HasClass("Corpse")) t.Add("corpse");
			if (f.HasClass("MinifiedThing")) t.Add("minified");
			if (f.HasClass("Blueprint")) t.Add("blueprint");
			if (f.HasClass("Frame")) t.Add("frame");
			if (f.HasClass("Fire")) t.Add("fire");
			if (f.HasClass("Mote")) t.Add("mote");

			if (f.HasClass("Building_Door")) t.Add("door");
			if (f.HasClass("Building_Bed")) t.Add("bed");
			if (f.HasClass("Building_Trap") || f.HasClass("Building_TrapDamager") || f.HasClass("Building_TrapExplosive")) t.Add("trap");
			if (f.HasClass("Building_WorkTable")) t.Add("workbench");
			if (f.HasClass("Building_Storage")) t.Add("storage");
			if (f.HasClass("Building_Turret")) t.Add("turret");
			if (f.IsSittable) t.Add("seat");
			if (f.IsNaturalRock) t.Add("naturalRock");
			if (f.IsResourceRock) t.Add("ore");
			if (f.LinkFlags.Contains("Wall") && f.Category == "Building" && !f.HasClass("Building_Door")) t.Add("wall");
			if (f.LinkFlags.Contains("Fences")) t.Add("fence");
			if (f.LinkFlags.Contains("PowerConduit")) t.Add("conduit");
			if (f.Comps.Contains("CompProperties_Glower")) t.Add("light");
			if (f.Comps.Any(c => c.StartsWith("CompProperties_Power"))) t.Add("powered");

			if (f.HasPlant)
			{
				if (!string.IsNullOrEmpty(f.TreeCategory) && f.TreeCategory != "None") t.Add("tree");
				if (f.Sowable) t.Add("crop");
			}

			if (f.IsApparel) t.Add("apparel");
			if (f.IsWeapon) t.Add("weapon");
			if (f.HasIngestible && !f.HasRace && f.Category == "Item")
			{
				if (!string.IsNullOrEmpty(f.DrugCategory) && f.DrugCategory != "None") t.Add("drug");
				else t.Add("food");
			}
			foreach (string c in f.ThingCategories) t.Add("tc:" + c);
			if (f.ThingCategories.Contains("Medicine")) t.Add("medicine");
			if (f.ThingCategories.Contains("Chunks") || f.ThingCategories.Contains("StoneChunks")) t.Add("chunk");
			return t;
		}
	}
}
