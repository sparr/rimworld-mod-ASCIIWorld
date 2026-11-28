using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;

namespace ASCIIWorld.GameTests
{
	public class TestFailure : Exception
	{
		public TestFailure(string message) : base(message) { }
	}

	public static class Check
	{
		public static void True(bool condition, string message)
		{
			if (!condition)
				throw new TestFailure(message);
		}

		public static void Equal<T>(T expected, T actual, string what)
		{
			if (!EqualityComparer<T>.Default.Equals(expected, actual))
				throw new TestFailure($"{what}: expected {expected}, got {actual}");
		}
	}

	// Collects results and writes the report. Enabled only by -asciiworldtest=<report path>.
	public static class Runner
	{
		public const string LogPrefix = "[ASCIIWorld.GameTests]";

		public static readonly string ReportPath;

		private static readonly List<(string stage, string name, bool passed, string message)> results =
			new List<(string, string, bool, string)>();

		private static bool finished;

		public static bool Enabled => ReportPath != null;

		static Runner()
		{
			if (GenCommandLine.TryGetCommandLineArg("asciiworldtest", out string path) && !path.NullOrEmpty())
				ReportPath = path;
		}

		public static void Run(string stage, string name, Action test)
		{
			bool passed = false;
			string message = null;
			try
			{
				test();
				passed = true;
			}
			catch (TestFailure e)
			{
				message = e.Message;
			}
			catch (Exception e)
			{
				message = e.ToString();
			}
			results.Add((stage, name, passed, message));
			Log.Message($"{LogPrefix} {(passed ? "PASS" : "FAIL")} {stage} {name}{(passed ? "" : ": " + message)}");
		}

		// Errors and warnings in the game log that mention the mod.
		public static List<string> ModLogProblems()
		{
			return Log.Messages
				.Where(m => m.type == LogMessageType.Error || m.type == LogMessageType.Warning)
				.Where(m => m.text != null && m.text.IndexOf("asciiworld", StringComparison.OrdinalIgnoreCase) >= 0)
				.Where(m => !m.text.StartsWith(LogPrefix))
				.Select(m => $"{m.type}: {m.text}")
				.ToList();
		}

		public static void Finish(string reason)
		{
			if (finished)
				return;
			finished = true;
			int failed = results.Count(r => !r.passed);
			StringBuilder sb = new StringBuilder();
			sb.Append("{\n");
			sb.Append($"  \"gameVersion\": {Json(VersionControl.CurrentVersionStringWithRev)},\n");
			sb.Append($"  \"finishedBy\": {Json(reason)},\n");
			sb.Append($"  \"total\": {results.Count},\n");
			sb.Append($"  \"failed\": {failed},\n");
			sb.Append($"  \"passed\": {(results.Count > 0 && failed == 0 ? "true" : "false")},\n");
			sb.Append("  \"results\": [\n");
			for (int i = 0; i < results.Count; i++)
			{
				var r = results[i];
				sb.Append($"    {{\"stage\": {Json(r.stage)}, \"name\": {Json(r.name)}, \"passed\": {(r.passed ? "true" : "false")}, \"message\": {Json(r.message)}}}");
				sb.Append(i + 1 < results.Count ? ",\n" : "\n");
			}
			sb.Append("  ]\n}\n");
			File.WriteAllText(ReportPath, sb.ToString());
			Log.Message($"{LogPrefix} report written to {ReportPath}: {results.Count - failed}/{results.Count} passed");
			Root.Shutdown();
		}

		private static string Json(string s)
		{
			if (s == null)
				return "null";
			StringBuilder sb = new StringBuilder("\"");
			foreach (char c in s)
			{
				switch (c)
				{
					case '"': sb.Append("\\\""); break;
					case '\\': sb.Append("\\\\"); break;
					case '\n': sb.Append("\\n"); break;
					case '\r': sb.Append("\\r"); break;
					case '\t': sb.Append("\\t"); break;
					default:
						if (c < ' ')
							sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
						else
							sb.Append(c);
						break;
				}
			}
			return sb.Append('"').ToString();
		}
	}
}
