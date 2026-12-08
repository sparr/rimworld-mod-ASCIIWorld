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
	// Synthetic mouse and keyboard input that reaches the game through its own input path. On
	// 1.7 it is fed in where Waylith's window bridge feeds real input (UnityStubs'
	// InputRuntime). On 1.6, which runs on a private X display in the tests, it is sent to the
	// game's window as X events by xdotool.
	public static class InputDriver
	{
		private static readonly Type runtime = AccessTools.TypeByName("UnityEngine.InputSystem.InputRuntime");
		private static readonly Type keyType = AccessTools.TypeByName("UnityEngine.InputSystem.Key");
		private static readonly MethodInfo move = runtime == null ? null : AccessTools.Method(runtime, "QueueMouseMove");
		private static readonly MethodInfo button = runtime == null ? null : AccessTools.Method(runtime, "QueueMouseButton");
		private static readonly MethodInfo key = runtime == null ? null : AccessTools.Method(runtime, "QueueKeyChange");

		private static bool Stubs => move != null && button != null && key != null && keyType != null;

		private static readonly string xdotool = FindXdotool();

		private static string FindXdotool()
		{
			if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
				return null;
			foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
				if (dir.Length > 0 && System.IO.File.Exists(System.IO.Path.Combine(dir, "xdotool")))
					return System.IO.Path.Combine(dir, "xdotool");
			return null;
		}

		public static bool Available => Stubs || xdotool != null && Window != null;

		public static string Mode => Stubs ? "InputRuntime" : xdotool != null ? "xdotool" : "none";

		// The game's X window, found once by the game's process ID.
		private static string window;
		private static bool focused;

		private static string Window
		{
			get
			{
				if (window == null && xdotool != null)
				{
					string found = Xdotool($"search --pid {System.Diagnostics.Process.GetCurrentProcess().Id}");
					window = found?.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
				}
				return window;
			}
		}

		private static string Xdotool(string args)
		{
			var info = new System.Diagnostics.ProcessStartInfo(xdotool, args)
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				CreateNoWindow = true,
			};
			using (var p = System.Diagnostics.Process.Start(info))
			{
				string output = p.StandardOutput.ReadToEnd();
				p.WaitForExit(3000);
				return output.Trim();
			}
		}

		// UI coordinates (top left origin, UI units) to the input system's (bottom left, pixels).
		private static Vector2 ToScreen(Vector2 ui) => new Vector2(ui.x * Prefs.UIScale, Screen.height - ui.y * Prefs.UIScale);

		// UI coordinates to the window's pixels (top left origin), for xdotool. The pointer is
		// placed relative to the window; buttons and keys go through XTEST (as real devices do),
		// not to the window directly, which sends synthetic events that games may ignore. With
		// no window manager on the test display, keyboard focus follows the pointer.
		private static string ToWindow(Vector2 ui)
		{
			int x = Mathf.RoundToInt(ui.x * Prefs.UIScale), y = Mathf.RoundToInt(ui.y * Prefs.UIScale);
			if (x < 0 || y < 0 || x >= Screen.width || y >= Screen.height)
				throw new InvalidOperationException($"({x}, {y}) is outside the {Screen.width}x{Screen.height} window");
			return $"{x} {y}";
		}

		// X key names for UnityStubs' Key names used by the tests (letters).
		// A KeyCode name as UnityStubs' input system names the key (Alpha3 is Digit3).
		private static string StubKey(string name) => name.Length == 6 && name.StartsWith("Alpha") ? "Digit" + name.Substring(5) : name;

		private static string XKey(string name) =>
			name.Length == 1 ? name.ToLowerInvariant() : name.Length == 6 && name.StartsWith("Alpha") ? name.Substring(5) : name;

		// Waylith runs a frame as: end-of-frame coroutines, IMGUI input dispatch, the game's
		// update and drawing, then a clear of the frame's presses. Input queued from a test step
		// (in the update) would be cleared before the next dispatch saw it, so it is held here
		// and fed in by a coroutine waiting on WaitForEndOfFrame, which resumes just before the
		// next dispatch: where the window bridge's input lands.
		private static readonly List<Action> pending = new List<Action>();
		private static bool pumping;
		public static string PumpError;

		public static void StartPump()
		{
			if (pumping)
				return;
			pumping = true;
			Find.CameraDriver.StartCoroutine(Pump());
		}

		private static System.Collections.IEnumerator Pump()
		{
			while (true)
			{
				yield return new WaitForEndOfFrame();
				foreach (Action a in pending)
				{
					try
					{
						a();
					}
					catch (Exception e)
					{
						PumpError = e.InnerException?.Message ?? e.Message;
					}
				}
				pending.Clear();
			}
		}

		public static void Move(Vector2 ui) => pending.Add(() =>
		{
			if (Stubs)
				move.Invoke(null, new object[] { ToScreen(ui) });
			else
				Xdotool($"mousemove --window {Window} {ToWindow(ui)}");
		});

		public static void Button(Vector2 ui, bool down, int index = 0) => pending.Add(() =>
		{
			if (Stubs)
				button.Invoke(null, new object[] { index, down, ToScreen(ui) });
			else
				Xdotool($"mousemove --window {Window} {ToWindow(ui)} {(down ? "mousedown" : "mouseup")} {index + 1}");
		});

		public static void Key(string name, bool down) => pending.Add(() =>
		{
			if (Stubs)
				key.Invoke(null, new object[] { Enum.Parse(keyType, StubKey(name)), down });
			else
			{
				// Unity takes keys only after its window has been given the input focus, which no
				// window manager does on the test display.
				if (!focused)
				{
					Xdotool($"windowfocus --sync {Window}");
					focused = true;
				}
				Xdotool($"{(down ? "keydown" : "keyup")} {XKey(name)}");
			}
		});
	}

	// Stage 4c: clicks on the reworked interface, checked against the game's state.
	public static class ClickTests
	{
		private static Vector2 target;
		private static string missing;

		// A click: the mouse moves to the rect target() gives and presses on one frame, releases
		// on the next, and check runs a few frames later.
		// Real seconds between one click's release and the next press, longer than the double-click
		// interval, so consecutive clicks are not read as a double click.
		private const float ClickGap = 0.7f;
		private static float lastRelease = -10f;

		// skipWhenMissing: when there is nothing to click, a reason to skip the test rather than
		// fail it (null to fail).
		public static void Click(List<(string, Action, int)> steps, string name, Func<Rect?> where, Action check, int button = 0, Func<string> skipWhenMissing = null)
		{
			steps.Add((null, () =>
			{
				MapTests.WaitUntilRealtime = Mathf.Max(MapTests.WaitUntilRealtime, lastRelease + ClickGap);
				missing = null;
				Rect? r = where();
				if (r == null)
				{
					missing = $"{name}: nothing to click";
					return;
				}
				target = r.Value.center;
				InputDriver.Move(target);
			}, 2));
			steps.Add((null, () =>
			{
				if (missing == null)
					InputDriver.Button(target, true, button);
			}, 1));
			steps.Add((null, () =>
			{
				if (missing == null)
					InputDriver.Button(target, false, button);
				lastRelease = Time.realtimeSinceStartup;
			}, 4));
			steps.Add((name, () =>
			{
				string skip = missing != null ? skipWhenMissing?.Invoke() : null;
				if (skip != null)
					Check.Skip(skip);
				Check.True(missing == null, missing);
				check();
			}, 2));
		}

		// Another mod's prefix on the architect panel's drawing (Better Architect Menu draws its own
		// panel), which leaves ASCIIWorld's architect list nothing to show; null if none.
		private static string ArchitectPanelReplacedBy()
		{
			HarmonyLib.Patches info = Harmony.GetPatchInfo(AccessTools.Method(typeof(ArchitectCategoryTab), nameof(ArchitectCategoryTab.DesignationTabOnGUI)));
			List<string> owners = info?.Prefixes.Select(p => p.owner).Where(o => o != "sparr.asciiworld").Distinct().ToList();
			return owners != null && owners.Count > 0 ? "the architect panel is drawn by another mod's prefix: " + string.Join(", ", owners) : null;
		}

		public static string KeyProbe = "";

		private static void Key(List<(string, Action, int)> steps, string name, string key, Action check)
		{
			steps.Add((null, () => InputDriver.Key(key, true), 2));
			steps.Add((null, () =>
			{
				KeyProbe = $"held {Input.GetKey((KeyCode)Enum.Parse(typeof(KeyCode), key))}, menu open {Find.WindowStack.FloatMenu != null}, pump error {InputDriver.PumpError ?? "none"}";
				InputDriver.Key(key, false);
			}, 4));
			steps.Add((name, check, 2));
		}

		private static Vector2 Neutral => new Vector2(UI.screenWidth * 0.55f, UI.screenHeight * 0.45f);

		public static void Add(List<(string, Action, int)> steps, Dictionary<string, Thing> spawned)
		{
			steps.Add(("InputDriverAvailable", () => Check.True(InputDriver.Available, $"no input driver (mode {InputDriver.Mode})"), 0));
			if (!InputDriver.Available)
				return;
			steps.Add((null, InputDriver.StartPump, 1));
			// The scene is built by an earlier step, so its things are looked up when each step runs.
			Pawn colonist = null;

			steps.Add((null, () =>
			{
				colonist = (Pawn)spawned["colonist"];
				Find.WindowStack.TryRemove(typeof(FloatMenu), doCloseSound: false);
				Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
				Find.Selector.ClearSelection();
				Find.Selector.Select(colonist, playSound: false, forceDesignatorDeselect: false);
				if (colonist.Drafted)
					colonist.drafter.Drafted = false;
				// The run's first pointer move, beside the target: on 1.6 the game can miss the
				// first warp of the pointer into its window (seen with other mods loaded).
				InputDriver.Move(Neutral + new Vector2(8f, 8f));
			}, 4));
			steps.Add((null, () => InputDriver.Move(Neutral), 4));
			steps.Add(("MouseLandsWhereMoved", () =>
			{
				Vector2 at = UI.MousePositionOnUIInverted;
				Check.True((at - Neutral).magnitude < 1.5f, $"the mouse is at {at}, not {Neutral}");
			}, 1));

			// Command bar: the draft toggle's row drafts and undrafts.
			Rect? DraftRow() => Interface.CommandBar.Rows.Where(r => r.command.hotKey == KeyBindingDefOf.Command_ColonistDraft).Select(r => (Rect?)r.rect).FirstOrDefault();
			Click(steps, "CommandBarRowDrafts", DraftRow, () => Check.True(colonist.Drafted, "clicking the draft row did not draft the colonist"));
			Click(steps, "CommandBarRowUndrafts", DraftRow, () => Check.True(!colonist.Drafted, "clicking the draft row again did not undraft the colonist"));

			// Colonist list: another colonist's line selects that colonist alone.
			Pawn other = null;
			Click(steps, "ColonistListLineSelects", () =>
			{
				List<ColonistBar.Entry> entries = Find.ColonistBar.Entries;
				List<Vector2> locs = Find.ColonistBar.DrawLocs;
				for (int i = 0; i < entries.Count && i < locs.Count; i++)
				{
					if (entries[i].pawn != null && entries[i].pawn != colonist)
					{
						other = entries[i].pawn;
						return new Rect(locs[i], Find.ColonistBar.Size);
					}
				}
				return null;
			}, () => Check.True(other != null && Find.Selector.IsSelected(other) && Find.Selector.NumSelected == 1, $"selected: {string.Join(", ", Find.Selector.SelectedObjects)}"));

			// Edge scrolling: the mouse over the top colonist line, at the screen's top edge, is
			// over the interface, not in the map's scroll-up band.
			steps.Add((null, () =>
			{
				List<Vector2> locs = Find.ColonistBar.DrawLocs;
				if (locs.Count > 0)
				{
					// Near the line's top, the part that overlaps the band wherever the grid puts it.
					var line = new Rect(locs[0], Find.ColonistBar.Size);
					InputDriver.Move(new Vector2(line.center.x, Mathf.Clamp(line.y + 2f, 1f, line.yMax - 1f)));
				}
			}, 4));
			steps.Add(("TopColonistLineIsNoScrollZone", () =>
			{
				Check.True(Find.ColonistBar.DrawLocs.Count > 0, "no colonist lines");
				Check.True(UI.MousePositionOnUIInverted.y < 20f, $"the top colonist line is at {UI.MousePositionOnUIInverted.y}, not in the scroll-up band");
				Check.True(Interface.EdgeDeadZones.Contains(UI.MousePositionOnUIInverted), "the top colonist line is not a dead zone");
				AccessTools.Method(typeof(CameraDriver), "CalculateCurInputDollyVect").Invoke(Find.CameraDriver, null);
				Check.True((bool)AccessTools.Field(typeof(CameraDriver), "mouseCoveredByUI").GetValue(Find.CameraDriver), "the camera does not see the mouse as over the interface");
				Check.True(!Interface.EdgeDeadZones.Contains(Neutral), "the middle of the map is a dead zone");
			}, 1));

			// The corner: a play setting toggles, and a time speed applies.
			bool zonesBefore = false;
			steps.Add((null, () => zonesBefore = Find.PlaySettings.showZones, 0));
			Rect? ZonesCell() => Interface.Corner.Toggles.Where(t => t.tex == TexButton.ShowZones).Select(t => (Rect?)t.rect).FirstOrDefault();
			Click(steps, "CornerToggleSwitches", ZonesCell, () => Check.True(Find.PlaySettings.showZones != zonesBefore, "the zones toggle did not switch"));
			Click(steps, "CornerToggleSwitchesBack", ZonesCell, () => Check.True(Find.PlaySettings.showZones == zonesBefore, "the zones toggle did not switch back"));
			Click(steps, "TimeSpeedApplies", () => Interface.Corner.Speeds.TryGetValue(TimeSpeed.Fast, out Rect r) ? r : (Rect?)null,
				() => Check.Equal(TimeSpeed.Fast, Find.TickManager.CurTimeSpeed, "time speed"));
			Key(steps, "TimeSpeedKeyApplies", "Alpha3", () => Check.Equal(TimeSpeed.Superfast, Find.TickManager.CurTimeSpeed, $"time speed after its key ({KeyProbe})"));
			steps.Add((null, () => Find.TickManager.CurTimeSpeed = TimeSpeed.Paused, 2));

			// Architect: a designator's row selects it.
			Designator picked = null;
			steps.Add((null, () =>
			{
				Find.Selector.ClearSelection();
				Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Architect"), playSound: false);
			}, 4));
			steps.Add((null, () =>
			{
				var arch = (MainTabWindow_Architect)Find.MainTabsRoot.OpenTab.TabWindow;
				var panels = (List<ArchitectCategoryTab>)AccessTools.Field(typeof(MainTabWindow_Architect), "desPanelsCached").GetValue(arch);
				arch.selectedDesPanel = panels.First(p => p.def.defName == "Structure");
			}, 4));
			Click(steps, "ArchitectRowSelects", () =>
			{
				foreach ((Designator d, Rect r) in Interface.ArchitectList.Rows)
					if (d is Designator_Build && !d.Disabled)
					{
						picked = d;
						return r;
					}
				return null;
			}, () => Check.True(picked != null && Find.DesignatorManager.SelectedDesignator == picked, $"selected designator: {Find.DesignatorManager.SelectedDesignator?.Label ?? "none"}, clicked {picked?.Label}"),
				skipWhenMissing: ArchitectPanelReplacedBy);
			steps.Add((null, () =>
			{
				Find.DesignatorManager.Deselect();
				Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
			}, 3));

			// Research: a project's row selects it for the info panel.
			ResearchProjectDef clickedProject = null;
			steps.Add((null, () => Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Research"), playSound: false), 6));
			Click(steps, "ResearchRowSelects", () =>
			{
				foreach ((ResearchProjectDef p, Rect r) in Interface.ResearchList.Rows)
					if (p.CanStartNow)
					{
						clickedProject = p;
						return r;
					}
				return null;
			}, () =>
			{
				var window = (MainTabWindow_Research)MainButtonDefOf.Research.TabWindow;
				object selected = AccessTools.Field(typeof(MainTabWindow_Research), "selectedProject").GetValue(window);
				Check.True(clickedProject != null && selected == clickedProject, $"selected {selected}, clicked {clickedProject}");
			});
			steps.Add((null, () => Find.MainTabsRoot.EscapeCurrentTab(playSound: false), 3));

			// Message log: a message's line jumps to and selects what it is about.
			Thing about = null;
			Message message = null;
			steps.Add((null, () =>
			{
				about = spawned.Values.FirstOrDefault(t => !(t is Pawn) && t.Spawned && t.def.selectable);
				message = new Message("A message about a thing, to click.", MessageTypeDefOf.NeutralEvent, new LookTargets(about));
				Messages.Message(message, historical: false);
			}, 4));
			Click(steps, "MessageLogLineSelects", () => Interface.MessageLog.Lines.Where(l => l.source == message).Select(l => (Rect?)l.rect).FirstOrDefault(),
				() => Check.True(about != null && Find.Selector.IsSelected(about), $"selected: {string.Join(", ", Find.Selector.SelectedObjects)}"));

			// Letters: a letter's row opens it.
			Letter letter = null;
			steps.Add((null, () =>
			{
				letter = LetterMaker.MakeLetter("Click me", "A letter opened by a click.", LetterDefOf.NeutralEvent);
				Find.LetterStack.ReceiveLetter(letter);
			}, 4));
			Click(steps, "LetterRowOpens", () => Interface.Notifications.LetterRows.Where(l => l.letter == letter).Select(l => (Rect?)l.rect).FirstOrDefault(),
				() => Check.True(Find.WindowStack.WindowOfType<Dialog_NodeTree>() != null, "no letter dialog opened"));
			steps.Add((null, () => Find.WindowStack.TryRemoveAssignableFromType(typeof(Dialog_NodeTree), doCloseSound: false), 3));

			// Lettered menus: the second option's key picks it.
			bool first = false, second = false;
			// The mouse first, so the menu opens under it and stays (float menus vanish when the
			// mouse moves away).
			steps.Add((null, () => InputDriver.Move(Neutral), 3));
			steps.Add((null, () =>
			{
				Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
				{
					new FloatMenuOption("First", () => first = true),
					new FloatMenuOption("Second", () => second = true),
				}));
			}, 4));
			Key(steps, "FloatMenuLetterPicks", "B", () =>
			{
				Check.True(second && !first, $"first {first}, second {second}; {KeyProbe}");
				Check.True(Find.WindowStack.FloatMenu == null, "the float menu stayed open");
			});
			steps.Add((null, () =>
			{
				Find.WindowStack.TryRemove(typeof(FloatMenu), doCloseSound: false);
				InputDriver.Move(Neutral);
			}, 2));

			// A main button's tooltip stays above the button wherever the mouse is on it.
			Rect? tipAtFirst = null;
			Rect regionAtFirst = default;
			steps.Add((null, () => InputDriver.Move(new Vector2(UI.screenWidth * 0.135f, UI.screenHeight - 8f)), 60));
			steps.Add((null, () =>
			{
				tipAtFirst = Interface.Tooltips.LastPinned;
				regionAtFirst = Interface.Tooltips.LastRegion;
				InputDriver.Move(new Vector2(UI.screenWidth * 0.145f, UI.screenHeight - 8f));
			}, 60));
			steps.Add(("TooltipPinnedAboveButton", () =>
			{
				Rect? tip = Interface.Tooltips.LastPinned;
				Check.True(tipAtFirst.HasValue && tip.HasValue, $"no pinned tooltip (first {tipAtFirst}, second {tip})");
				Check.True(Interface.Tooltips.LastRegion == regionAtFirst, $"the two points were over different regions: {regionAtFirst}, {Interface.Tooltips.LastRegion}");
				Check.True(tip.Value == tipAtFirst.Value, $"the tooltip moved from {tipAtFirst} to {tip}");
				Check.True(tip.Value.yMax <= regionAtFirst.y, $"the tooltip {tip} is not above the button {regionAtFirst}");
			}, 0));
			steps.Add((null, () => InputDriver.Move(Neutral), 2));

			// A forbid drag over the scene: the things it would forbid and the dragged
			// rectangle's edge as cell backgrounds (DragHighlights), in a screenshot mid-drag.
			Vector2 CellUI(IntVec3 c) => c.ToVector3Shifted().MapToUIPosition();
			IntVec3 from = IntVec3.Invalid, to = IntVec3.Invalid;
			steps.Add((null, () =>
			{
				IntVec3 at = spawned["colonist"].Position;
				from = at + new IntVec3(-5, 0, -3);
				to = at + new IntVec3(5, 0, 3);
				// Nothing selected, so the inspect pane does not cover the mouseover readout.
				Find.Selector.ClearSelection();
				// Both ends on screen, wherever earlier steps or other mods left the camera.
				Find.CameraDriver.SetRootPosAndSize(at.ToVector3Shifted(), 7f);
				Find.DesignatorManager.Select(DesignatorUtility.FindAllowedDesignator<Designator_Forbid>());
			}, 4));
			steps.Add((null, () => InputDriver.Move(CellUI(from)), 3));
			// The designator's icon is in the hardware cursor, not in vanilla's window beside it.
			steps.Add(("AttachmentInCursor", () =>
			{
				Check.True(Interface.MouseAttachment.InCursor, "the cursor does not carry the designator's glyph");
				Check.True(!Find.WindowStack.Windows.Any(w => w.ID == -34003428), "vanilla's mouse attachment window is open");
				Texture2D cursor = Interface.MouseAttachment.LastCursor;
				System.IO.Directory.CreateDirectory(MapTests.ShotDir);
				System.IO.File.WriteAllBytes(System.IO.Path.Combine(MapTests.ShotDir, "m9-cursor-forbid.png"), cursor.EncodeToPNG());
			}, 0));
			steps.Add((null, () => InputDriver.Button(CellUI(from), true), 3));
			steps.Add((null, () => InputDriver.Move(CellUI(to)), 4));
			steps.Add(("DragShowsCells", () =>
				Check.True(Find.DesignatorManager.Dragger.Dragging, $"the forbid drag did not start; pump error {InputDriver.PumpError ?? "none"}"), 0));
			steps.Add(("Screenshot_m6-drag-forbid", () => MapTests.Screenshot("m6-drag-forbid"), 3));
			steps.Add((null, () => InputDriver.Button(CellUI(to), false), 3));
			steps.Add((null, () =>
			{
				Find.DesignatorManager.Deselect();
				InputDriver.Move(Neutral);
			}, 2));
		}
	}
}
