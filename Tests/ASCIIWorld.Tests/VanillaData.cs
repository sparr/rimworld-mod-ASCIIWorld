using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using ASCIIWorld.Core;

namespace ASCIIWorld.Tests;

// Paths to the mod and to the game copies.
public static class Paths
{
	public static string ModRoot
	{
		get
		{
			string dir = AppContext.BaseDirectory;
			while (dir != null && !File.Exists(Path.Combine(dir, "About", "About.xml")))
				dir = Path.GetDirectoryName(dir);
			return dir ?? throw new InvalidOperationException("mod root not found above " + AppContext.BaseDirectory);
		}
	}

	// Runnable game copies, one directory per version (1.7.5028/, 1.6.4871/), as test.sh
	// and play.sh use them.
	public static string Copies =>
		Environment.GetEnvironmentVariable("RIMWORLD_COPIES")
		?? throw new InvalidOperationException("Set RIMWORLD_COPIES to a directory of game copies, one per version (test.sh reads it from local.env)");

	public static string Copy(string version) => Path.Combine(Copies, version);

	// The newest copy of each target version, e.g. 1.7.5028.
	public static IEnumerable<string> VersionDirs()
	{
		if (!Directory.Exists(Copies))
			yield break;
		foreach (string v in new[] { "1.7", "1.6" })
		{
			string best = Directory.GetDirectories(Copies, v + ".*")
				.Where(d => Version.TryParse(Path.GetFileName(d), out _))
				.OrderBy(d => Version.Parse(Path.GetFileName(d)))
				.LastOrDefault();
			if (best != null)
				yield return best;
		}
	}

	// The game's Data/ folder: Core, and any expansions, each with its Defs/.
	public static string GameData(string copy) => Path.Combine(copy, "Data");

	// Assembly-CSharp.dll: in the game root on 1.7, under <player>_Data/Managed/ on 1.6.
	public static string GameAssembly(string copy)
	{
		string root = Path.Combine(copy, "Assembly-CSharp.dll");
		if (File.Exists(root))
			return root;
		return Directory.GetDirectories(copy, "*_Data")
			.Select(d => Path.Combine(d, "Managed", "Assembly-CSharp.dll"))
			.FirstOrDefault(File.Exists)
			?? throw new FileNotFoundException("Assembly-CSharp.dll not found in " + copy);
	}
}

// Vanilla Defs from a game copy's Data/ folder, with ParentName inheritance resolved the way
// the game resolves it, turned into DefFacts the way the mod's DefFactsBuilder does in game.
public sealed class VanillaData
{
	public readonly string VersionDir;
	private readonly Dictionary<(string tag, string name), XElement> named = new();
	private readonly Dictionary<string, List<string>> ancestors = new();
	private readonly Dictionary<string, string> categoryParents = new();
	public readonly List<XElement> Defs = new();

	private static readonly Dictionary<string, VanillaData> cache = new();

	public static VanillaData Load(string versionDir)
	{
		lock (cache)
		{
			if (!cache.TryGetValue(versionDir, out VanillaData d))
				cache[versionDir] = d = new VanillaData(versionDir);
			return d;
		}
	}

	private VanillaData(string versionDir)
	{
		VersionDir = versionDir;
		var raw = new List<XElement>();
		foreach (string pkg in Directory.GetDirectories(Paths.GameData(versionDir)))
		{
			string defs = Path.Combine(pkg, "Defs");
			if (!Directory.Exists(defs))
				continue;
			foreach (string file in Directory.GetFiles(defs, "*.xml", SearchOption.AllDirectories))
			{
				XElement root = XDocument.Load(file).Root;
				foreach (XElement e in root.Elements())
				{
					raw.Add(e);
					string name = (string)e.Attribute("Name");
					if (name != null)
						named[(e.Name.LocalName, name)] = e;
				}
			}
		}
		foreach (XElement e in raw)
		{
			if ((string)e.Attribute("Abstract") == "True")
				continue;
			XElement resolved = Resolve(e);
			Defs.Add(resolved);
			if (e.Name.LocalName == "ThingCategoryDef")
				categoryParents[(string)resolved.Element("defName")] = (string)resolved.Element("parent");
		}

		foreach ((string name, List<string> list) in GameTypes.Ancestry(Paths.GameAssembly(versionDir)))
			ancestors.TryAdd(name, list);
	}

	private XElement Resolve(XElement e)
	{
		string parent = (string)e.Attribute("ParentName");
		if (parent == null || !named.TryGetValue((e.Name.LocalName, parent), out XElement p))
			return new XElement(e);
		XElement merged = new XElement(Resolve(p));
		merged.SetAttributeValue("Abstract", null);
		merged.SetAttributeValue("Name", (string)e.Attribute("Name"));
		merged.SetAttributeValue("ParentName", parent);
		merged.SetAttributeValue("ParentChain", parent + ((string)merged.Attribute("ParentChain") is string c ? "," + c : ""));
		Merge(merged, e);
		return merged;
	}

	// The game's XmlInheritance: child text replaces, child elements merge, and lists
	// (li children) append unless the child says Inherit="False".
	private static void Merge(XElement into, XElement child)
	{
		foreach (XElement c in child.Elements())
		{
			XElement existing = c.Name.LocalName == "li" ? null : into.Element(c.Name);
			if (existing == null || (string)c.Attribute("Inherit") == "False" || !c.HasElements || !existing.HasElements)
			{
				existing?.Remove();
				into.Add(new XElement(c));
			}
			else
			{
				Merge(existing, c);
			}
		}
	}

	public IEnumerable<XElement> OfType(string tag) => Defs.Where(d => d.Name.LocalName == tag);

	public XElement Find(string tag, string defName) =>
		Defs.FirstOrDefault(d => d.Name.LocalName == tag && (string)d.Element("defName") == defName);

	private List<string> Ancestry(string className)
	{
		className = className.Split('.').Last();
		return ancestors.TryGetValue(className, out List<string> l) ? l : new List<string> { className };
	}

	private static string Text(XElement e, string path)
	{
		foreach (string part in path.Split('/'))
		{
			e = e?.Element(part);
			if (e == null)
				return null;
		}
		return e.Value.Trim();
	}

	private static List<string> List(XElement e, string path)
	{
		foreach (string part in path.Split('/'))
		{
			e = e?.Element(part);
			if (e == null)
				return new List<string>();
		}
		if (!e.HasElements)
			return e.Value.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
		return e.Elements("li").Select(li => li.Value.Trim()).ToList();
	}

	private static bool Bool(XElement e, string path) => string.Equals(Text(e, path), "true", StringComparison.OrdinalIgnoreCase);

	// "(0.5, 0.4, 0.3)" or "(128, 100, 80)" or "(r,g,b,a)"; white is treated as no color.
	public static Rgb? ParseColor(string s)
	{
		if (string.IsNullOrWhiteSpace(s))
			return null;
		string[] p = s.Trim().Trim('(', ')', 'R', 'G', 'B', 'A', ' ').Split(',');
		if (p.Length < 3)
			return null;
		float[] v = p.Take(3).Select(x => float.Parse(x.Trim(), CultureInfo.InvariantCulture)).ToArray();
		if (v.Any(x => x > 1f))
			v = v.Select(x => x / 255f).ToArray();
		Rgb c = Rgb.FromFloats(v[0], v[1], v[2]);
		return c.R == 255 && c.G == 255 && c.B == 255 ? null : c;
	}

	public DefFacts Facts(XElement d)
	{
		var f = new DefFacts
		{
			Kind = d.Name.LocalName == "TerrainDef" ? "Terrain" : "Thing",
			DefName = Text(d, "defName") ?? "",
			Label = Text(d, "label") ?? "",
		};
		string chain = (string)d.Attribute("ParentChain");
		if (chain != null)
			f.Parents.AddRange(chain.Split(','));
		f.Passability = Text(d, "passability") ?? "Standable";

		if (f.Kind == "Terrain")
		{
			f.TerrainTags = List(d, "tags");
			f.IsWater = f.TerrainTags.Any(t => t.Contains("Water") || t == "Ocean" || t == "River");
			f.IsBridge = Bool(d, "bridge");
			f.Layerable = Bool(d, "layerable");
			f.DefColor = ParseColor(Text(d, "color"));
			return f;
		}

		f.Category = Text(d, "category") ?? "None";
		f.ThingClasses = Ancestry(Text(d, "thingClass") ?? "Thing");
		foreach (string c in List(d, "thingCategories"))
			for (string x = c; x != null && !f.ThingCategories.Contains(x); categoryParents.TryGetValue(x, out x))
				f.ThingCategories.Add(x);
		f.Comps = d.Element("comps")?.Elements("li").Select(li => ((string)li.Attribute("Class") ?? "CompProperties").Split('.').Last()).ToList() ?? new List<string>();
		f.IsStuff = d.Element("stuffProps") != null;
		f.StuffCategories = List(d, "stuffProps/categories");
		f.MadeFromStuff = d.Element("stuffCategories") != null;

		XElement race = d.Element("race");
		if (race != null)
		{
			f.HasRace = true;
			f.Intelligence = Text(race, "intelligence") ?? "Animal";
			f.FleshType = Text(race, "fleshType") ?? "Normal";
			f.Body = Text(race, "body") ?? "";
			f.BodySize = float.Parse(Text(race, "baseBodySize") ?? "1", CultureInfo.InvariantCulture);
			f.ThingClasses = Ancestry(Text(d, "thingClass") ?? "Pawn");
		}

		XElement b = d.Element("building");
		if (b != null)
		{
			f.IsNaturalRock = Bool(b, "isNaturalRock");
			f.IsResourceRock = Bool(b, "isResourceRock");
			f.IsSittable = Bool(b, "isSittable");
		}
		f.LinkFlags = List(d, "graphicData/linkFlags");

		XElement plant = d.Element("plant");
		if (plant != null)
		{
			f.HasPlant = true;
			f.TreeCategory = Text(plant, "treeCategory") ?? "";
			f.Sowable = List(plant, "sowTags").Count > 0;
		}

		f.IsApparel = d.Element("apparel") != null;
		f.IsWeapon = Text(d, "equipmentType") == "Primary" || f.ThingCategories.Contains("Weapons");
		XElement ing = d.Element("ingestible");
		if (ing != null)
		{
			f.HasIngestible = true;
			f.DrugCategory = Text(ing, "drugCategory") ?? "";
		}
		f.DefColor = f.IsStuff ? ParseColor(Text(d, "stuffProps/color")) : ParseColor(Text(d, "graphicData/color"));
		return f;
	}

	public IEnumerable<DefFacts> AllFacts() =>
		Defs.Where(d => d.Name.LocalName == "ThingDef" || d.Name.LocalName == "TerrainDef").Select(Facts);
}

// The mod's own rule Defs, read into Core types with the field names the game's XML loader uses.
public static class ModRules
{
	public static List<GlyphRule> GlyphRules(string modRoot) => Load<GlyphRule>(modRoot, "ASCIIWorld.GlyphRuleDef");

	public static List<ColorRule> ColorRules(string modRoot) => Load<ColorRule>(modRoot, "ASCIIWorld.ColorRuleDef");

	public static List<XElement> DefsOfType(string modRoot, string tag)
	{
		var list = new List<XElement>();
		foreach (string file in Directory.GetFiles(Path.Combine(modRoot, "Common", "Defs"), "*.xml", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
			list.AddRange(XDocument.Load(file).Root.Elements(tag));
		return list;
	}

	private static List<T> Load<T>(string modRoot, string tag) where T : new()
	{
		var list = new List<T>();
		foreach (XElement e in DefsOfType(modRoot, tag))
		{
			T rule = (T)Read(typeof(T), e);
			typeof(T).GetField("name")!.SetValue(rule, (string)e.Element("defName"));
			list.Add(rule);
		}
		return list;
	}

	private static object Read(Type type, XElement e)
	{
		if (type == typeof(string))
			return e.Value;
		if (type == typeof(int))
			return int.Parse(e.Value.Trim(), CultureInfo.InvariantCulture);
		if (type == typeof(bool))
			return bool.Parse(e.Value.Trim());
		if (type.IsEnum)
			return Enum.Parse(type, e.Value.Trim());
		if (type == typeof(List<string>))
			return e.Elements("li").Select(li => li.Value).ToList();
		object o = Activator.CreateInstance(type)!;
		foreach (XElement c in e.Elements())
		{
			FieldInfo field = type.GetField(c.Name.LocalName, BindingFlags.Public | BindingFlags.Instance);
			if (field == null)
			{
				if (c.Name.LocalName is "defName" or "label" or "description")
					continue;
				throw new InvalidDataException($"{type.Name} has no field '{c.Name.LocalName}' (in {e})");
			}
			field.SetValue(o, Read(field.FieldType, c));
		}
		return o;
	}
}
