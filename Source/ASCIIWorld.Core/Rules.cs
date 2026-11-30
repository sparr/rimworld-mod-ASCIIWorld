using System;
using System.Collections.Generic;
using System.Linq;

namespace ASCIIWorld.Core
{
	// Which defs a rule applies to. Every non-empty list must match (AND); within a list,
	// any entry matches (OR), except allTags, which needs every tag.
	public class RuleMatch
	{
		public List<string> kinds = new List<string>();
		public List<string> defNames = new List<string>();
		public List<string> keywords = new List<string>(); // defName tokens, see DefFacts.HasKeyword
		public List<string> tags = new List<string>(); // any
		public List<string> allTags = new List<string>();
		public List<string> notTags = new List<string>();
		public List<string> bodies = new List<string>();
		public List<string> thingClasses = new List<string>();
		public List<string> stuffCategories = new List<string>(); // for stuff defs

		public bool IsEmpty =>
			kinds.Count + defNames.Count + keywords.Count + tags.Count + allTags.Count +
			notTags.Count + bodies.Count + thingClasses.Count + stuffCategories.Count == 0;

		public bool Matches(DefFacts f)
		{
			if (kinds.Count > 0 && !kinds.Contains(f.Kind)) return false;
			if (defNames.Count > 0 && !defNames.Contains(f.DefName)) return false;
			if (keywords.Count > 0 && !keywords.Any(f.HasKeyword)) return false;
			if (tags.Count > 0 && !tags.Any(t => f.Tags.Contains(t))) return false;
			if (allTags.Count > 0 && !allTags.All(t => f.Tags.Contains(t))) return false;
			if (notTags.Count > 0 && notTags.Any(t => f.Tags.Contains(t))) return false;
			if (bodies.Count > 0 && !bodies.Contains(f.Body)) return false;
			if (thingClasses.Count > 0 && !thingClasses.Any(f.HasClass)) return false;
			if (stuffCategories.Count > 0 && !stuffCategories.Any(c => f.StuffCategories.Contains(c))) return false;
			return true;
		}
	}

	// A color in both palette modes. ansi is a color name (Ansi), or "FromStuff" / "FromDef"
	// to use the 16-color index of the thing's stuff or of the def itself (from ColorRules).
	// rgb is "RRGGBB", or "FromStuff" / "FromDef" for the game's own color, or empty for the
	// palette color of the ansi value.
	public class ColorSpec
	{
		public string ansi = "";
		public string rgb = "";

		public ColorSpec() { }

		public ColorSpec(string ansi, string rgb = "")
		{
			this.ansi = ansi;
			this.rgb = rgb;
		}

		public const string FromStuff = "FromStuff", FromDef = "FromDef";

		public static bool IsSource(string s) => s == FromStuff || s == FromDef;

		public bool IsEmpty => string.IsNullOrEmpty(ansi) && string.IsNullOrEmpty(rgb);

		public override string ToString() => $"{ansi}/{rgb}";
	}

	// A glyph rule: the fields of GlyphRuleDef, which the game loads from XML.
	public class GlyphRule
	{
		public string name = "";
		public int priority;
		public RuleMatch match = new RuleMatch();
		public string glyph = ""; // one character; empty with hidden = true draws nothing
		public string ascii = ""; // required when glyph is not ASCII
		public string glyphLarge = ""; // for creatures at or above the size threshold
		public string asciiLarge = "";
		public ColorSpec fg = new ColorSpec();
		public ColorSpec bg = new ColorSpec();
		public bool hidden;
		public LinkStyle link; // walls and fences: box drawing joined to linked neighbors
		public PatternKind pattern; // multi-cell things: Auto, Repeat, or Border

		public override string ToString() => name;
	}

	// A color rule: the 16-color index (and optionally the authored truecolor) of a def,
	// usually a stuff, resolved by FromStuff and FromDef.
	public class ColorRule
	{
		public string name = "";
		public int priority;
		public RuleMatch match = new RuleMatch();
		public string ansi = "";
		public string rgb = "";

		public override string ToString() => name;
	}
}
