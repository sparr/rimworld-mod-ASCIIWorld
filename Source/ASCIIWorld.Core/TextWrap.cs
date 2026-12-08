using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ASCIIWorld.Core
{
	// Word wrapping for labels drawn in text glyphs: runs of text, each with a payload (its
	// color), become lines of runs no wider than a given number of characters.
	public static class TextWrap
	{
		// Words with the spaces after them, so runs join without losing spaces.
		private static readonly Regex wordPattern = new Regex(@"\S+\s*|\s+");

		// The runs as lines, wrapped at word boundaries to width characters when multiline (a word
		// longer than a line is cut), or null when they cannot be drawn in text glyphs: characters
		// outside CP437, a width under one character, or a single-line label that does not fit.
		public static List<List<(string text, T payload)>> Wrap<T>(IEnumerable<(string text, T payload)> runs, int width, bool multiline)
		{
			if (width < 1)
				return null;
			var lines = new List<List<(string, T)>> { new List<(string, T)>() };
			int col = 0;
			foreach ((string text, T payload) in runs)
			{
				foreach (char ch in text)
					if (ch != '\n' && ch != '\r' && !Cp437.Contains(ch))
						return null;
				string[] paragraphs = text.Replace("\r", "").Split('\n');
				for (int p = 0; p < paragraphs.Length; p++)
				{
					if (p > 0)
					{
						if (!multiline)
							return null;
						lines.Add(new List<(string, T)>());
						col = 0;
					}
					foreach (Match word in wordPattern.Matches(paragraphs[p]))
					{
						string wd = word.Value;
						string bare = wd.TrimEnd();
						if (col + bare.Length > width && col > 0)
						{
							if (!multiline)
								return null;
							lines.Add(new List<(string, T)>());
							col = 0;
							wd = wd.TrimStart();
							bare = wd.TrimEnd();
						}
						while (bare.Length > width)
						{
							if (!multiline)
								return null;
							lines[lines.Count - 1].Add((bare.Substring(0, width), payload));
							lines.Add(new List<(string, T)>());
							bare = bare.Substring(width);
							wd = bare;
						}
						if (col + wd.Length > width)
							wd = wd.Substring(0, Math.Max(0, width - col));
						lines[lines.Count - 1].Add((wd, payload));
						col += wd.Length;
					}
				}
			}
			return lines;
		}
	}
}
