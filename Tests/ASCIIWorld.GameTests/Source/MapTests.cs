using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ASCIIWorld.Core;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ASCIIWorld.GameTests
{
	// Stage 4b: in a -quicktest colony, builds a fixed scene, checks the glyphs chosen for it,
	// takes a screenshot of it under several display options, and quits. Steps run on
	// successive frames so each screenshot shows a fully drawn frame.
	public class ASCIIWorldTestComponent : GameComponent
	{
		private int frame;
		private int step = -1;
		private int waitUntil;
		private List<(string name, Action action, int wait)> steps;

		public ASCIIWorldTestComponent(Game game) { }

		public override void GameComponentOnGUI()
		{
			if (Runner.Enabled)
				Spikes.OnGUI();
		}

		public override void GameComponentUpdate()
		{
			if (!Runner.Enabled || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
				return;
			frame++;
			if (frame < 3 || frame < waitUntil || Time.realtimeSinceStartup < MapTests.WaitUntilRealtime)
				return;
			try
			{
				if (steps == null)
					steps = MapTests.Steps(Find.CurrentMap);
				step++;
				if (step >= steps.Count)
				{
					Runner.Finish("map tests done");
					return;
				}
				(string name, Action action, int wait) s = steps[step];
				action(s);
				waitUntil = frame + s.wait;
			}
			catch (Exception e)
			{
				Runner.Run("4b", "Harness", () => throw e);
				Runner.Finish("harness error");
			}

			void action((string name, Action action, int wait) s)
			{
				if (s.name == null)
					s.action();
				else
					Runner.Run("4b", s.name, s.action);
			}
		}
	}

	// Without -quicktest the game stops at the main menu: a screenshot of it, then one of the
	// loading screen (status window and gameplay tip) during a long event queued for the
	// purpose, then finish. Without OnGUI (-Headless) there is nothing to draw, so it finishes
	// at once.
	public static class MainMenuShot
	{
		private static int phase, frames;
		private static float start;

		public static void Begin()
		{
			if (GenCommandLine.CommandLineArgPassed("Headless"))
			{
				Runner.Finish("startup tests only (headless, no main menu screenshot)");
				return;
			}
			var harmony = new Harmony("sparr.asciiworld.tests");
			// UIRoot_Entry draws the main menu only while no dialog is open, and a fresh profile
			// opens with one, so the postfix is on the root and closes dialogs first.
			harmony.Patch(AccessTools.Method(typeof(UIRoot_Entry), nameof(UIRoot_Entry.UIRootOnGUI)),
				postfix: new HarmonyMethod(typeof(MainMenuShot), nameof(MenuPostfix)));
			harmony.Patch(AccessTools.Method(typeof(LongEventHandler), nameof(LongEventHandler.LongEventsOnGUI)),
				postfix: new HarmonyMethod(typeof(MainMenuShot), nameof(LoadingPostfix)));
			start = Time.realtimeSinceStartup;
		}

		public static void MenuPostfix()
		{
			if (phase == 3 && Event.current.type == EventType.Repaint)
			{
				Flow();
				return;
			}
			if (phase != 0 || Event.current.type != EventType.Repaint || LongEventHandler.AnyEventNowOrWaiting)
				return;
			foreach (Window w in Find.WindowStack.Windows.ToList())
			{
				if (w.layer == WindowLayer.Dialog && !w.IsDebug)
				{
					Log.Message($"{Runner.LogPrefix} closing {w.GetType().Name} for the main menu screenshot");
					Find.WindowStack.TryRemove(w, doCloseSound: false);
					frames = 0;
				}
			}
			frames++;
			if (frames > 30 && Time.realtimeSinceStartup > start + 2f)
			{
				MapTests.Screenshot("m4-main-menu");
				phase = 1;
				frames = 0;
				start = Time.realtimeSinceStartup;
				LongEventHandler.QueueLongEvent(() => System.Threading.Thread.Sleep(6000), "LoadingLongEvent", doAsynchronously: true, null, showExtraUIInfo: true);
			}
		}

		public static void LoadingPostfix()
		{
			if (Event.current.type != EventType.Repaint)
				return;
			frames++;
			if (phase == 1 && frames == 2)
			{
				// The longest tip, which wraps to two lines.
				var tips = (List<string>)AccessTools.Field(typeof(GameplayTipWindow), "allTipsCached").GetValue(null);
				if (tips != null && tips.Count > 0)
				{
					AccessTools.Field(typeof(GameplayTipWindow), "currentTipIndex").SetValue(null, tips.IndexOf(tips.OrderByDescending(t => t.Length).First()));
					AccessTools.Field(typeof(GameplayTipWindow), "lastTimeUpdatedTooltip").SetValue(null, Time.realtimeSinceStartup);
				}
			}
			if (phase == 1 && frames > 10 && Time.realtimeSinceStartup > start + 2f)
			{
				MapTests.Screenshot("m4-loading");
				phase = 2;
				frames = 0;
			}
			else if (phase == 2 && frames > 10)
			{
				phase = 3;
				frames = 0;
			}
		}

		// The start of a new colony: each page in turn, through vanilla's own
		// next-page checks, with a screenshot of each; the world is generated on the way, and
		// the site page shows the flat world map.
		private static readonly MethodInfo canDoNext = AccessTools.Method(typeof(Page), "CanDoNext");
		private static readonly MethodInfo doNext = AccessTools.Method(typeof(Page), "DoNext");
		private static int flowStep;
		private static Type waitingFor;

		private static void Next()
		{
			Page page = Find.WindowStack.WindowOfType<Page>();
			if (page != null && (bool)canDoNext.Invoke(page, null))
				doNext.Invoke(page, null);
		}

		private static void Flow()
		{
			frames++;
			if (waitingFor != null)
			{
				if (LongEventHandler.AnyEventNowOrWaiting || Find.WindowStack.WindowOfType<Page>()?.GetType() != waitingFor)
				{
					// A confirmation on the way, such as settling near another faction's settlement
					// (which depends on the random site): confirm, as a player choosing it would.
					if (!LongEventHandler.AnyEventNowOrWaiting && Find.WindowStack.WindowOfType<Dialog_MessageBox>() is Dialog_MessageBox box)
					{
						box.buttonAAction?.Invoke();
						box.Close(doCloseSound: false);
					}
					if (frames > 3000)
					{
						var why = new System.Text.StringBuilder();
						PlanetTile site = Find.WorldInterface?.SelectedTile ?? PlanetTile.Invalid;
						bool valid = site.Valid && TileFinder.IsValidTileForNewSettlement(site, why);
						Runner.Run("4a", "NewColonyFlow", () => throw new TestFailure($"never reached {waitingFor.Name}; at {Find.WindowStack.WindowOfType<Page>()?.GetType().Name ?? "no page"}; selected tile {site}, valid {valid} {why}"));
						Runner.Finish("startup tests, the main menu, and part of the new colony flow");
					}
					return;
				}
				waitingFor = null;
				frames = 0;
			}
			if (frames < 40)
				return;
			frames = 0;
			switch (flowStep++)
			{
				case 0:
					Find.WindowStack.Add(new Page_SelectScenario());
					waitingFor = typeof(Page_SelectScenario);
					break;
				case 1:
					MapTests.Screenshot("m6-start-scenario");
					break;
				case 2:
					Next();
					waitingFor = typeof(Page_SelectStoryteller);
					break;
				case 3:
				{
					// What a player picks before the page lets them on: a difficulty and a save mode.
					Page page = Find.WindowStack.WindowOfType<Page_SelectStoryteller>();
					AccessTools.Field(typeof(Page_SelectStoryteller), "difficulty").SetValue(page, DifficultyDefOf.Rough);
					AccessTools.Field(typeof(Page_SelectStoryteller), "difficultyValues").SetValue(page, new Difficulty(DifficultyDefOf.Rough));
					Find.GameInitData.permadeathChosen = true;
					Find.GameInitData.permadeath = false;
					MapTests.Screenshot("m6-start-storyteller");
					break;
				}
				case 4:
					Next();
					waitingFor = typeof(Page_CreateWorldParams);
					break;
				case 5:
					MapTests.Screenshot("m6-start-world");
					break;
				case 6:
					Next();
					waitingFor = typeof(Page_SelectStartingSite);
					break;
				case 7:
					// As the page's "Select random site" button does, until vanilla accepts the tile.
					for (int i = 0; i < 50; i++)
					{
						Find.WorldInterface.SelectedTile = TileFinder.RandomStartingTile();
						if (TileFinder.IsValidTileForNewSettlement(Find.WorldInterface.SelectedTile, new System.Text.StringBuilder()))
							break;
					}
					Find.WorldCameraDriver.JumpTo(Find.WorldGrid.GetTileCenter(Find.WorldInterface.SelectedTile));
					Runner.Run("4a", "StartSiteUsesTheFlatMap", () => Check.True(FlatWorld.Active, "the site selection does not show the flat world map"));
					break;
				case 8:
					MapTests.Screenshot("m6-start-site");
					Runner.Run("4b", "StartSitePageHasNoArea", () =>
					{
						// The page is a window of no size at the screen's center; snapped to a cell, its
						// background showed there as a black half cell over the map.
						Rect r = Find.WindowStack.WindowOfType<Page_SelectStartingSite>().windowRect;
						Check.True(r.width <= 0f && r.height <= 0f, $"the starting site page's window is {r}");
					});
					break;
				case 9:
					Next();
					waitingFor = typeof(Page_ConfigureStartingPawns);
					break;
				case 10:
					MapTests.Screenshot("m6-start-pawns");
					break;
				default:
					Runner.Finish("startup tests, the main menu, the loading screen, and the new colony flow");
					break;
			}
		}
	}

	public static class MapTests
	{
		private static IntVec3 origin;

		// Steps can also wait for real time (blinks and cycling run on real time, paused or not).
		public static float WaitUntilRealtime;
		private static readonly Dictionary<string, Thing> spawned = new Dictionary<string, Thing>();
		// Next to the report, or for the main menu run (report in <run>/menu/), next to the map run's.
		public static string ShotDir
		{
			get
			{
				string dir = Path.GetDirectoryName(Runner.ReportPath);
				if (Path.GetFileName(dir) == "menu")
					dir = Path.GetDirectoryName(dir);
				return Path.Combine(dir, "screenshots");
			}
		}

		// The scene, top row at the highest z. Terrain: . soil, ~ shallow water, = deep water,
		// : sand, ; marsh, _ concrete floor. Things are placed over it by Place below.
		private static readonly string[] Terrain =
		{
			"...........~~~~==",
			"___________~~~~==",
			"___________.~~~==",
			"___________..~~~=",
			"___________..:~~=",
			"___________..::~~",
			"...........;;::~~",
			"...........;;;::~",
		};

		public static List<(string, Action, int)> Steps(Map map)
		{
			var steps = new List<(string, Action, int)>();
			if (StartupTests.OnlyOutsideErrors)
				steps.Add((null, () => Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log), doCloseSound: false), 1));
			AddMapGlyphs(steps, map);
			AddM2(steps, map);
			AddM3(steps, map);
			AddMarks(steps, map);
			AddSaveWithoutMod(steps, map);
			AddInterface(steps, map);
			AddInterfaceVariants(steps, map);
			steps.Add((null, () => Spikes.Note("textures drawn without a glyph: " + string.Join(" ", Interface.Icons.Unmapped.OrderBy(n => n))), 0));
			steps.Add((null, () => Find.MainTabsRoot.EscapeCurrentTab(playSound: false), 3));
			ScreenTests.Add(steps, spawned, () => Find.CurrentMap);
			ModWindowTests.Add(steps, spawned);
			CompatScenes.Add(steps, spawned);
			if (ModWindowTests.Active)
				steps.Add(("CompatReport", CompatReport.Write, 0));
			ClickTests.Add(steps, spawned);
			PerfTests.Add(steps, spawned);
			steps.Add(("SpikeGridText", () => Spikes.GridFrames = 120, 130));
			steps.Add(("SpikeLatLong", () =>
			{
				Spikes.Note($"lat/long convention: worst angle between a tile center and the direction from its longitude and latitude: {Spikes.LongLatConventionError():0.000} degrees");
				Spikes.LatLongLookup();
			}, 0));
			// The globe, for the spike that draws a glyph per tile on it.
			steps.Add(("SpikeWorld", () =>
			{
				ASCIIWorldMod.Settings.worldView = WorldViewMode.Globe;
				CameraJumper.TryShowWorld();
			}, 90));
			steps.Add(("Screenshot_spike-world", () => Screenshot("spike-world"), 3));
			WorldTests.Add(steps);
			steps.Add(("MentalEffectFlashesTheGlyphRed", () =>
			{
				ASCIIWorldMod.Settings.display = new DisplayOptions();
				Glyphs.Apply();
				var flash = new Core.StatusFrame { Fg = new Core.ColorSpec("LightRed", "FF3C3C"), FgAlternate = new Core.ColorSpec("Red", "A01414") };
				Color32 light = Glyphs.Literal("LightRed", "FF3C3C"), dark = Glyphs.Literal("Red", "A01414");
				bool Is(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;
				Look chicken = CellLooks.For(spawned["chicken"], spawned["chicken"].Position, withStatuses: false);
				Look spider = CellLooks.For(spawned["megaspider"], spawned["megaspider"].Position, withStatuses: false);
				Check.True(Is(CellLooks.Apply(chicken, flash).Fg, light), "a white glyph does not flash light red");
				Check.True(Is(CellLooks.Apply(spider, flash).Fg, light), "the dark red megaspider does not flash the other (light) red");
				var lightRed = new Look { Code = spider.Code, Fg = light, Bg = spider.Bg };
				Check.True(Is(CellLooks.Apply(lightRed, flash).Fg, dark), "a light red glyph does not flash the other (dark) red");
				Check.True(Is(CellLooks.Apply(chicken, flash).Bg, chicken.Bg), "the flash changed the background");
			}, 0));
			steps.Add(("NoModLogProblemsInGame", () =>
			{
				var problems = Runner.ModLogProblems();
				Check.True(problems.Count == 0, string.Join("\n", problems));
			}, 0));
			return steps;
		}

		// The scene's glyphs, and screenshots under each display option.
		private static void AddMapGlyphs(List<(string, Action, int)> steps, Map map)
		{
			steps.Add(("BuildScene", () => BuildScene(map), 2));
			steps.Add(("ThingGlyphs", CheckThingGlyphs, 0));
			steps.Add(("TerrainGlyphs", () => CheckTerrainGlyphs(map), 0));
			steps.Add(("TerrainLayerPrinted", () => CheckTerrainLayer(map), 0));
			steps.Add(("M2Setup", () => M2Setup(map), 3));
			steps.Add(("LinkedWalls", () => CheckLinkedWalls(map), 0));
			steps.Add(("BorderPattern", CheckBorderPattern, 0));
			steps.Add(("CellCycling", () => CheckCycling(map), 0));
			steps.Add(("Statuses", CheckStatuses, 0));
			steps.Add(("DefaultAtlasCentered", () =>
			{
				// The default set's native tiles are centered in the atlas itself (tools/make_glyphs.py,
				// tile_from_bitmap), so nothing is shifted at draw time.
				Check.Equal(32, Glyphs.Atlas.CellPixels, "default atlas cell size (16 font pixels at 2 texels each)");
				Check.True(Glyphs.Atlas.InkOffset == Vector3.zero, $"ink offset {Glyphs.Atlas.InkOffset}");
			}, 0));
			steps.Add((null, () =>
			{
				// Selected, so the screenshots show the selection brackets against the glyph.
				if (spawned.TryGetValue("colonist", out Thing c))
				{
					Find.Selector.ClearSelection();
					Find.Selector.Select(c, playSound: false, forceDesignatorDeselect: false);
				}
			}, 0));
			foreach ((string shot, Action<DisplayOptions> set, bool enabled) in Shots())
			{
				steps.Add((null, () =>
				{
					ASCIIWorldMod.Settings.enabled = enabled;
					var o = new DisplayOptions();
					set(o);
					ASCIIWorldMod.Settings.display = o;
					Glyphs.Apply();
					Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 8.5f, 0f, origin.z + 4f), 7f);
				}, 4));
				steps.Add(("Screenshot_" + shot, () => Screenshot(shot), 4));
			}
			steps.Add(("ViewRectCoversSnappedCamera", () =>
			{
				// At every zoom, the cells vanilla draws must cover what the snapped camera shows.
				ASCIIWorldMod.Settings.enabled = true;
				ASCIIWorldMod.Settings.display = new DisplayOptions();
				Glyphs.Apply();
				MethodInfo apply = AccessTools.Method(typeof(CameraDriver), "ApplyPositionToGameObject");
				var failures = new List<string>();
				// Within the size range CameraDriverOnGUI clamps to (vanilla's when another mod,
				// such as Camera+, sets the camera's size).
				Find.CameraDriver.CameraDriverOnGUI();
				FloatRange range = Find.CameraDriver.config.sizeRange;
				for (float size = Mathf.Max(6f, range.min); size < 60f; size += 0.73f)
				{
					Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 8.3f, 0f, origin.z + 4.6f), size);
					apply.Invoke(Find.CameraDriver, null);
					Camera cam = Find.Camera;
					float halfW = cam.orthographicSize * UI.screenWidth / UI.screenHeight;
					Vector3 p = cam.transform.position;
					CellRect r = Find.CameraDriver.CurrentViewRect;
					if (r.minX > p.x - halfW || r.maxX + 1 < p.x + halfW || r.minZ > p.z - cam.orthographicSize || r.maxZ + 1 < p.z + cam.orthographicSize)
						failures.Add($"root {size:0.00}: camera {cam.orthographicSize:0.00} at {p.x:0.00},{p.z:0.00}, view rect {r}");
				}
				Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 8.5f, 0f, origin.z + 4f), 7f);
				Check.True(failures.Count == 0, string.Join("; ", failures.Take(5)));
			}, 2));
			steps.Add(("PawnLabelJustBelowAt", () =>
			{
				ASCIIWorldMod.Settings.enabled = true;
				ASCIIWorldMod.Settings.display = new DisplayOptions();
				Glyphs.Apply();
				var c = (Pawn)spawned["colonist"];
				Find.CameraDriver.CameraDriverOnGUI();
				Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 8.5f, 0f, origin.z + 4f), Mathf.Max(7f, Find.CameraDriver.config.sizeRange.min));
				AccessTools.Method(typeof(CameraDriver), "ApplyPositionToGameObject").Invoke(Find.CameraDriver, null);
				float lowest = DefDatabase<FontSetDef>.AllDefsListForReading.SelectMany(f => f.squares).Max(q => q.atBottom);
				Check.True(lowest > 0.2f && lowest < 0.5f, $"lowest @ reaches {lowest} cells below center");
				Vector2 label = GenMapUI.LabelDrawPosFor(c, PawnLabels.VanillaOffset);
				Vector3 inkBottom = c.DrawPos;
				inkBottom.z -= lowest;
				float inkY = UI.screenHeight - Find.Camera.WorldToScreenPoint(inkBottom).y / Prefs.UIScale;
				float cellPixels = UI.screenHeight / (2f * Find.Camera.orthographicSize) / Prefs.UIScale;
				Check.True(label.y > inkY, $"label top {label.y} is not below the @ ink bottom {inkY}");
				Check.True(label.y - inkY < 0.1f * cellPixels, $"label top {label.y} is {label.y - inkY} px below the @, more than 0.1 cell ({cellPixels} px)");
			}, 0));
			steps.Add(("MapLabelsOption", () =>
			{
				ASCIIWorldMod.Settings.enabled = true;
				Check.True(!ASCIIWorldMod.Settings.showMapLabels, "map labels are on by default");
				PawnLabels.OverlayPrefix();
				Check.True(!PawnLabels.DrawPawnLabelPrefix(), "a pawn's map label is drawn with labels off");
				PawnLabels.OverlayFinalizer(null);
				Check.True(PawnLabels.DrawPawnLabelPrefix(), "a pawn label outside the map overlay (the colonist bar) is hidden");
				Check.True(!PawnLabels.ThingLabelPrefix(), "a thing's label is drawn with labels off");
				ASCIIWorldMod.Settings.showMapLabels = true;
				PawnLabels.OverlayPrefix();
				Check.True(PawnLabels.DrawPawnLabelPrefix() && PawnLabels.ThingLabelPrefix(), "labels are hidden with labels on");
				PawnLabels.OverlayFinalizer(null);
				ASCIIWorldMod.Settings.showMapLabels = false;
				// Item labels show at vanilla's closest zoom range, measured against vanilla's own size
				// range even while pixel-perfect zoom widens it.
				Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 8.5f, 0f, origin.z + 4f), 10f);
				Find.CameraDriver.CameraDriverOnGUI();
				Check.Equal(CameraZoomRange.Closest, Find.CameraDriver.CurrentZoom, "zoom range at size 10");
				Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 8.5f, 0f, origin.z + 4f), 7f);
			}, 0));
			steps.Add(("ScrollStepsOneZoomLevel", () =>
			{
				ASCIIWorldMod.Settings.enabled = true;
				ASCIIWorldMod.Settings.display = new DisplayOptions();
				Glyphs.Apply();
				// A discrete notch (3 on 1.7, 1 on 1.6, or anything at least 0.9) is one level.
				PixelPerfectCamera.LevelsForScroll(10f);
				Check.Equal(-1, PixelPerfectCamera.LevelsForScroll(PixelPerfectCamera.NotchDelta), "a notch down");
				Check.Equal(1, PixelPerfectCamera.LevelsForScroll(-PixelPerfectCamera.NotchDelta), "a notch up");
				Check.Equal(-1, PixelPerfectCamera.LevelsForScroll(1f), "a 1.0 event");
				// Smooth scrolling adds up to a notch's worth before it moves a level.
				int events = 0, levels = 0;
				while (levels == 0 && events < 100)
				{
					levels = PixelPerfectCamera.LevelsForScroll(0.25f);
					events++;
				}
				Check.Equal(Mathf.CeilToInt(PixelPerfectCamera.NotchDelta / 0.25f - 1e-3f), events, "0.25 events per level");
				Check.Equal(-1, levels, "smooth scroll down");

				// Zoom levels are another mod's when it sets the camera's size (Camera+).
				if (PixelPerfectCamera.ForeignSize)
					return;
				CameraDriver d = Find.CameraDriver;
				d.SetRootPosAndSize(new Vector3(origin.x + 8.5f, 0f, origin.z + 4f), PixelPerfectCamera.SizeForScale(2f));
				d.CameraDriverOnGUI(); // applies the extended size range
				PixelPerfectCamera.StepZoom(d, 1);
				Check.Equal(3f, PixelPerfectCamera.SnappedScale(d.RootSize), "one level in from 2");
				PixelPerfectCamera.StepZoom(d, -1);
				PixelPerfectCamera.StepZoom(d, -1);
				Check.Equal(1f, PixelPerfectCamera.SnappedScale(d.RootSize), "two levels out from 3");
				PixelPerfectCamera.StepZoom(d, -1);
				Check.Equal(0.5f, PixelPerfectCamera.SnappedScale(d.RootSize), "one level out from 1");
				// 0.5 is pixel perfect for the default font (2 texels per font pixel); one more
				// level out shows glyphs at half that size, past vanilla's farthest zoom at 1080p.
				Check.Equal(0.25f, PixelPerfectCamera.HalfPixelPerfectScale, "half pixel-perfect scale");
				PixelPerfectCamera.StepZoom(d, -1);
				Check.Equal(0.25f, PixelPerfectCamera.SnappedScale(d.RootSize), "half pixel-perfect size");
				PixelPerfectCamera.StepZoom(d, -1);
				Check.True(PixelPerfectCamera.SnappedScale(d.RootSize) >= 0.125f, "stepping past the farthest level");
				d.SetRootPosAndSize(new Vector3(origin.x + 8.5f, 0f, origin.z + 4f), 7f);
			}, 2));
		}

		// Pawns walking, the status showcase, and fire.
		private static void AddM2(List<(string, Action, int)> steps, Map map)
		{
			// Walking: outside ticks, DrawPos (and so the glyph, label, and brackets) is the
			// cell center, while vanilla's own drawer position is between cells.
			steps.Add(("WalkingColonistStartsMoving", () =>
			{
				ASCIIWorldMod.Settings.enabled = true;
				ASCIIWorldMod.Settings.display = new DisplayOptions();
				Glyphs.Apply();
				var c = (Pawn)spawned["colonist"];
				c.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, Cell(8, 4)), JobCondition.InterruptForced);
				Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
			}, 40));
			steps.Add(("WalkingColonistDrawsOnItsCell", () =>
			{
				var c = (Pawn)spawned["colonist"];
				Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
				Vector3 snapped = c.DrawPos, smooth = c.Drawer.DrawPos;
				Check.True(c.pather.Moving || c.Position != Cell(3, 2), "the colonist did not move");
				Check.True(Mathf.Abs(snapped.x - (c.Position.x + 0.5f)) < 1e-4f && Mathf.Abs(snapped.z - (c.Position.z + 0.5f)) < 1e-4f,
					$"DrawPos {snapped} is not the center of {c.Position} (vanilla drawer at {smooth})");
				ASCIIWorldMod.Settings.snapPawns = false;
				Vector3 unsnapped = c.DrawPos;
				ASCIIWorldMod.Settings.snapPawns = true;
				Check.True((unsnapped - smooth).sqrMagnitude < 1e-8f, $"with snapping off DrawPos {unsnapped} differs from the drawer's {smooth}");
			}, 0));
			// The status showcase (M2Setup) in one view, captured at four moments half a
			// blink period apart, so blinks, alternating statuses, and cell cycling show their turns.
			steps.Add(("M2Showcase", () => M2Showcase(map), 3));
			for (int i = 1; i <= 4; i++)
			{
				int n = i;
				steps.Add(("Screenshot_m2-" + n, () =>
				{
					Screenshot("m2-" + n);
					WaitUntilRealtime = Time.realtimeSinceStartup + 0.5f;
				}, 2));
			}
			steps.Add(("FallingPodOffTheGrid", () =>
			{
				Thing pod = spawned["fallingPod"];
				Check.Equal(Glyphs.Code('Θ'), Glyphs.For(pod).Code, "the falling drop pod's glyph code");
				Vector3 at = pod.DrawPos, cell = pod.Position.ToVector3Shifted();
				Check.True(Mathf.Abs(at.x - cell.x) > 0.05f || Mathf.Abs(at.z - cell.z) > 0.05f, $"the falling pod is drawn at its cell's center ({at}), not along its fall");
				// Destroyed before time runs: an empty pod has nothing to land.
				pod.Destroy();
			}, 0));
			// Last, since fire spreads: fire is its own glyph, cycling with what it burns.
			steps.Add(("FireCyclesWithWhatItBurns", () =>
			{
				Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
				var c = (Pawn)spawned["colonist"];
				Thing chair = spawned["chair"];
				// Pawns carry attached fires; furniture burns by fire in its cell, as vanilla does.
				FireUtility.TryAttachFire(c, 0.5f, null);
				FireUtility.TryStartFireIn(chair.Position, map, 0.5f, null);
				Check.True(c.IsBurning(), "the colonist did not catch fire");
				Check.True(chair.IsBurning(), "the chair did not catch fire");
				foreach (Thing t in new[] { c, chair })
				{
					var turns = Overlays.CycleCandidates(map, t.Position).ToList();
					Check.True(turns.Count >= 2 && turns[0] is Fire && turns.Contains(t),
						$"{t.def.defName}'s cell cycles through: " + string.Join(", ", turns.Select(x => x.def.defName)));
					Check.True(!CellLooks.StatusesOf(t).Any(k => k.ToString().Contains("Burn")), $"{t.def.defName} shows a burning status");
				}
				Check.True(Overlays.Cycles(spawned["fire"]), "ground fire does not cycle");
				foreach (Thing f in map.listerThings.ThingsOfDef(ThingDefOf.Fire).ToList())
					f.Destroy();
			}, 0));
		}

		// Light, snow, weather, and an explosion.
		private static void AddM3(List<(string, Action, int)> steps, Map map)
		{
			steps.Add(("M3Setup", () => M3Setup(map), 3));
			steps.Add(("LightingFlatPerCell", () => CheckLighting(map), 0));
			steps.Add(("SnowCover", () => CheckSnow(map), 0));
			steps.Add(("ExplosionRing", () => Check.True(Effects.ActiveBlasts > 0, "no explosion recorded"), 0));
			steps.Add(("Screenshot_m3-1-truecolor", () => Screenshot("m3-1-truecolor"), 3));
			steps.Add(("SixteenColorBands", () =>
			{
				ASCIIWorldMod.Settings.display.paletteMode = Core.PaletteMode.Sixteen;
				Glyphs.Apply();
				IntVec3 inside = Cell(5, 3);
				Check.True(Lighting.IsDark(map, inside), $"the roofed, unlit room is not dark (glow {map.glowGrid.GroundGlowAt(inside)})");
				Look l = Lighting.Band(Glyphs.ForTerrain(map.terrainGrid.TerrainAt(inside)), map, inside);
				Look dg = new Look { Fg = Glyphs.Literal("DarkGray", "") };
				Check.True(l.Fg.r == dg.Fg.r && l.Fg.g == dg.Fg.g && l.Fg.b == dg.Fg.b, "a dark cell is not drawn in the remembered color");
			}, 3));
			steps.Add(("Screenshot_m3-2-16color", () => Screenshot("m3-2-16color"), 3));
		}

		// Zones, designations, and informative motes as cell backgrounds and glyphs.
		private static void AddMarks(List<(string, Action, int)> steps, Map map)
		{
			// A stockpile, a mine designation on rock, and a haul designation on an item, as
			// cell backgrounds, in a strip below the scene.
			IntVec3 zoneCell = IntVec3.Invalid, rockCell = IntVec3.Invalid, haulCell = IntVec3.Invalid;
			Zone_Stockpile stockpile = null;
			Thing rock = null, hauled = null;
			steps.Add((null, () =>
			{
				ASCIIWorldMod.Settings.display = new DisplayOptions();
				Glyphs.Apply();
				Find.PlaySettings.showZones = true;
				int z = origin.z - 3;
				// The strip can lie in unexplored rock below the scene, which fog hides.
				foreach (IntVec3 c in new CellRect(origin.x, z - 1, 12, 3))
				{
					foreach (Thing t in c.GetThingList(map).ToList())
						if (!(t is Pawn))
							t.Destroy();
					map.roofGrid.SetRoof(c, null);
					map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
					map.fogGrid.Unfog(c);
				}
				stockpile = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager);
				map.zoneManager.RegisterZone(stockpile);
				for (int x = 0; x < 4; x++)
					stockpile.AddCell(new IntVec3(origin.x + x, 0, z));
				zoneCell = new IntVec3(origin.x + 1, 0, z);
				rockCell = new IntVec3(origin.x + 6, 0, z);
				rock = GenSpawn.Spawn(ThingDefOf.Granite, rockCell, map);
				map.designationManager.AddDesignation(new Designation(rockCell, DesignationDefOf.Mine));
				haulCell = new IntVec3(origin.x + 9, 0, z);
				hauled = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Steel), haulCell, map);
				map.designationManager.AddDesignation(new Designation(hauled, DesignationDefOf.Haul));
				Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 5.5f, 0f, z + 0.5f), 7f);
			}, 4));
			steps.Add(("MarksAsBackgrounds", () =>
			{
				Look zone = Marks.Mark(Glyphs.ForTerrain(map.terrainGrid.TerrainAt(zoneCell)), map, zoneCell, null);
				Color32 zoneBg = Glyphs.BackgroundFromGame(stockpile.color);
				Check.True(zone.Marked && zone.Bg.Equals(zoneBg), $"a stockpile cell's background is {zone.Bg}, not the zone's {zoneBg}");
				Look mined = CellLooks.For(rock, rockCell, withStatuses: false);
				Look haul = CellLooks.For(hauled, haulCell, withStatuses: false);
				Check.True(mined.Marked && haul.Marked, $"designated things not marked: mine {mined.Marked}, haul {haul.Marked}");
				Check.True(!mined.Bg.Equals(haul.Bg), "mine and haul designations share a background");
				Check.True(!Marks.DrawDesignationsPrefix(), "vanilla's designation icons are still drawn");
				Section section = map.mapDrawer.SectionAt(zoneCell);
				var layers = (List<SectionLayer>)AccessTools.Field(typeof(Section), "layers").GetValue(section);
				SectionLayer zones = layers.FirstOrDefault(l => l.GetType().Name == "SectionLayer_Zones");
				Check.True(zones != null && !Patches.DrawLayerPrefix(zones), "vanilla's zone layer is not suppressed");
				Find.PlaySettings.showZones = false;
			}, 3));
			steps.Add(("ZonesHideWithTheSetting", () =>
			{
				Look zone = Marks.Mark(Glyphs.ForTerrain(map.terrainGrid.TerrainAt(zoneCell)), map, zoneCell, null);
				Check.True(!zone.Marked, "a stockpile cell keeps its background with zones hidden");
				Find.PlaySettings.showZones = true;
			}, 3));
			// Motes and flecks that carry information: a heart over the stockpile and a work
			// progress bar beside the rock, each as a glyph in its cell.
			Thing bar = null;
			steps.Add(("MotesAndFlecksAsGlyphs", () =>
			{
				Check.True(!Glyphs.SpecFor(DefDatabase<ThingDef>.GetNamed("Mote_Speech")).Hidden, "speech bubbles are hidden");
				Check.True(Glyphs.SpecFor(DefDatabase<ThingDef>.GetNamed("Mote_Leaf")).Hidden, "a decorative mote is shown");
				int before = FleckGlyphs.Count;
				FleckMaker.ThrowMetaIcon(zoneCell + IntVec3.East, map, FleckDefOf.Heart);
				Check.True(FleckGlyphs.Count > before, "a heart fleck was not recorded");
				var progress = (MoteProgressBar)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Mote_ProgressBarAlwaysVisible"));
				progress.progress = 0.6f;
				bar = GenSpawn.Spawn(progress, rockCell + IntVec3.East, map);
				Look l = CellLooks.For(bar, rockCell + IntVec3.East, withStatuses: false);
				Check.True(l.Code == Glyphs.Code(Glyphs.MapCp437 ? '▓' : '#'), $"a 60% progress bar shows code {l.Code}");
			}, 2));
			steps.Add(("Screenshot_m9-marks", () => Screenshot("m9-marks"), 3));
		}

		// A save made with the mod loads without it.
		private static void AddSaveWithoutMod(List<(string, Action, int)> steps, Map map)
		{
			// Removing the mod from a save: a saved game names no ASCIIWorld class or def, so it
			// loads without the mod. (The header's mod list names it, as for any mod, and the
			// test mod's own classes are not ASCIIWorld's.)
			steps.Add((null, () => GameDataSaveLoader.SaveGame("asciiworld-removal"), 10));
			steps.Add(("SaveHoldsNothingOfTheMod", () =>
			{
				string text = System.IO.File.ReadAllText(GenFilePaths.FilePathForSavedGame("asciiworld-removal"));
				var found = System.Text.RegularExpressions.Regex.Matches(text, @"Class=""ASCIIWorld[^""]*""|>ASCIIWorld[^<]*<")
					.Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value)
					.Where(v => !v.StartsWith(">ASCIIWorld<") && !v.StartsWith(">ASCIIWorld GameTests<") && !v.StartsWith("Class=\"ASCIIWorld.GameTests."))
					.Distinct().Take(5).ToList();
				Check.True(found.Count == 0, "the save names: " + string.Join(", ", found));
			}, 0));
		}

		// The reworked interface: fonts, theme, widgets, chrome, icons, tabs, and menus.
		private static void AddInterface(List<(string, Action, int)> steps, Map map)
		{
			// Spikes, last because the world spike leaves the map.
			steps.Add((null, () =>
			{
				Find.Selector.ClearSelection();
				Find.Selector.Select(spawned["colonist"], playSound: false, forceDesignatorDeselect: false);
				Spikes.Note("UI fonts loaded from: " + UiFonts.LastSource);
			}, 5));
			steps.Add(("Screenshot_m4-ui-font", () => Screenshot("m4-ui-font"), 3));
			steps.Add(("ThemeReplacesVanillaFrames", () =>
			{
				Check.True(Interface.Theme.On, "the window theme is off");
				// The prefixes draw, which Unity allows only inside OnGUI, so check that they are attached.
				foreach ((System.Reflection.MethodBase m, string prefix) in new (System.Reflection.MethodBase, string)[]
				{
					(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawWindowBackground), new[] { typeof(Rect) }), nameof(Interface.Theme.WindowBackgroundPrefix)),
					(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawMenuSection)), nameof(Interface.Theme.MenuSectionPrefix)),
					(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawButtonGraphic)), nameof(Interface.Theme.ButtonGraphicPrefix)),
				})
				{
					HarmonyLib.Patches info = Harmony.GetPatchInfo(m);
					Check.True(info != null && info.Prefixes.Any(p => p.PatchMethod.Name == prefix), $"{m.Name} has no {prefix}");
				}
				Find.WindowStack.Add(new Dialog_MessageBox("A message box in the text style, with two buttons below, a frame around it, and vanilla's own text inside.", "Accept", null, "Cancel", null, "ASCIIWorld"));
			}, 5));
			steps.Add(("Screenshot_m4-theme-dialog", () => Screenshot("m4-theme-dialog"), 3));
			steps.Add((null, () =>
			{
				Find.WindowStack.TryRemove(typeof(Dialog_MessageBox), doCloseSound: false);
				Current.Game.playSettings.useWorkPriorities = true;
				Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Work"), playSound: false);
			}, 5));
			steps.Add(("Screenshot_m4-theme-work", () => Screenshot("m4-theme-work"), 3));
			steps.Add((null, () => Find.MainTabsRoot.EscapeCurrentTab(playSound: false), 3));
			steps.Add(("TextWidgetsPatched", () =>
			{
				System.Reflection.MethodInfo target = Interface.TextWidgets.DrawTextureTarget();
				HarmonyLib.Patches hook = Harmony.GetPatchInfo(target);
				Check.True(hook != null && hook.Prefixes.Any(p => p.PatchMethod.Name == nameof(Interface.TextWidgets.DrawTexturePrefix)), $"GUI.{target.Name} with {target.GetParameters().Length} parameters has no texture hook");
				// The mod's own settings: checkboxes, sliders, buttons, and a text field.
				Find.WindowStack.Add(new Dialog_ModSettings(ASCIIWorldMod.Instance));
			}, 5));
			steps.Add(("Screenshot_m4-widgets-settings", () => Screenshot("m4-widgets-settings"), 3));
			steps.Add((null, () =>
			{
				Find.WindowStack.TryRemove(typeof(Dialog_ModSettings), doCloseSound: false);
				Find.Selector.ClearSelection();
				Find.Selector.Select(spawned["colonist"], playSound: false, forceDesignatorDeselect: false);
			}, 3));
			steps.Add(("NeedsTabOpens", () => Check.True(InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Needs)) != null, "the Needs tab did not open"), 5));
			steps.Add(("Screenshot_m4-widgets-needs", () => Screenshot("m4-widgets-needs"), 3));
			steps.Add(("ChromePatched", () =>
			{
				foreach ((System.Reflection.MethodBase m, string patch) in new (System.Reflection.MethodBase, string)[]
				{
					(AccessTools.Method(typeof(Command), "GizmoOnGUIInt"), nameof(Interface.Chrome.GizmoPrefix)),
					(AccessTools.Method(typeof(GenUI), nameof(GenUI.DrawTextureWithMaterial)), nameof(Interface.Chrome.DrawTextureWithMaterialPrefix)),
					(AccessTools.Method(typeof(TabRecord), nameof(TabRecord.Draw)), nameof(Interface.Chrome.TabPrefix)),
					(AccessTools.Method(typeof(GlobalControls), nameof(GlobalControls.GlobalControlsOnGUI)), nameof(Interface.Corner.GlobalControlsPrefix)),
					(AccessTools.Method(typeof(WidgetRow), nameof(WidgetRow.ToggleableIcon)), nameof(Interface.Corner.ToggleableIconPrefix)),
					(AccessTools.Method(typeof(ArchitectCategoryTab), nameof(ArchitectCategoryTab.DesignationTabOnGUI)), nameof(Interface.ArchitectList.DesignationTabPrefix)),
					(AccessTools.Method(typeof(RimWorld.Planet.WorldGlobalControls), nameof(RimWorld.Planet.WorldGlobalControls.WorldGlobalControlsOnGUI)), nameof(Interface.Corner.WorldGlobalControlsPrefix)),
					(AccessTools.Method(typeof(LetterStack), nameof(LetterStack.LettersOnGUI)), nameof(Interface.Notifications.LettersPrefix)),
					(AccessTools.Method(typeof(GizmoGridDrawer), nameof(GizmoGridDrawer.DrawGizmoGrid)), nameof(Interface.CommandBar.DrawGizmoGridPrefix)),
					(AccessTools.Method(typeof(ColonistBarColonistDrawer), nameof(ColonistBarColonistDrawer.DrawColonist)), nameof(Interface.ColonistList.DrawColonistPrefix)),
					(AccessTools.Method(typeof(Messages), nameof(Messages.MessagesDoGUI)), nameof(Interface.MessageLog.MessagesDoGUIPrefix)),
					(AccessTools.Method(typeof(FloatMenu), nameof(FloatMenu.DoWindowContents)), nameof(Interface.Menus.DoWindowContentsPrefix)),
					(AccessTools.Method(typeof(Alert), nameof(Alert.DrawAt)), nameof(Interface.Notifications.AlertDrawAtPrefix)),
				})
				{
					HarmonyLib.Patches info = Harmony.GetPatchInfo(m);
					Check.True(info != null && info.Prefixes.Any(p => p.PatchMethod.Name == patch), $"{m.Name} has no {patch}");
				}
				foreach ((System.Reflection.MethodBase m, string _) in Interface.GridText.Targets())
				{
					HarmonyLib.Patches grid = Harmony.GetPatchInfo(m);
					Check.True(grid != null && grid.Transpilers.Count > 0, $"{m.DeclaringType.Name}.{m.Name} does not draw its labels on the grid");
				}
				HarmonyLib.Patches tab = Harmony.GetPatchInfo(AccessTools.Method(typeof(TabRecord), nameof(TabRecord.Draw)));
				Check.True(tab != null && tab.Transpilers.Count > 0, "TabRecord.Draw has no transpiler");
				Check.True(Interface.Chrome.IsSubtleButton(Widgets.ButtonSubtleAtlas), "the subtle button atlas is not recognized");
				// A tabbed window, with the selected colonist's gizmos and the main-button bar below.
				Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("History"), playSound: false);
			}, 5));
			steps.Add(("Screenshot_m4-chrome", () => Screenshot("m4-chrome"), 3));
			steps.Add(("IconsAsGlyphs", () =>
			{
				Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
				foreach ((Type t, string name) in new[] { (typeof(Widgets), nameof(Widgets.ThingIcon)), (typeof(Widgets), nameof(Widgets.DefIcon)), (typeof(PortraitsCache), nameof(PortraitsCache.Get)) })
				{
					HarmonyLib.Patches info = Harmony.GetPatchInfo(AccessTools.Method(t, name, name == nameof(Widgets.ThingIcon) ? new[] { typeof(Rect), typeof(Thing), typeof(float), typeof(Rot4?), typeof(bool), typeof(float), typeof(bool) } : null));
					Check.True(info != null && info.Owners.Contains("sparr.asciiworld"), $"{t.Name}.{name} is not patched");
				}
				// The Structure category: build designators show their things' map glyphs.
				Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Architect"), playSound: false);
			}, 5));
			steps.Add((null, () =>
			{
				var arch = (MainTabWindow_Architect)Find.MainTabsRoot.OpenTab.TabWindow;
				var panels = (List<ArchitectCategoryTab>)AccessTools.Field(typeof(MainTabWindow_Architect), "desPanelsCached").GetValue(arch);
				arch.selectedDesPanel = panels.First(p => p.def.defName == "Structure");
			}, 5));
			steps.Add(("Screenshot_m4-icons-architect", () => Screenshot("m4-icons-architect"), 3));
			steps.Add((null, () =>
			{
				Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
				Find.Selector.ClearSelection();
				Find.Selector.Select(spawned["colonist"], playSound: false, forceDesignatorDeselect: false);
			}, 3));
			steps.Add(("BioTabOpens", () => Check.True(InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Character)) != null, "the Bio tab did not open"), 5));
			steps.Add(("Screenshot_m4-icons-bio", () => Screenshot("m4-icons-bio"), 3));
			steps.Add(("HealthTabOpens", () => Check.True(InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Health)) != null, "the Health tab did not open"), 5));
			steps.Add(("Screenshot_m4-health", () => Screenshot("m4-health"), 3));
			steps.Add(("GearTabOpens", () => Check.True(InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Gear)) != null, "the Gear tab did not open"), 5));
			steps.Add(("Screenshot_m4-gear", () => Screenshot("m4-gear"), 3));
			steps.Add((null, () => Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Research"), playSound: false), 8));
			steps.Add(("Screenshot_m4-research", () => Screenshot("m4-research"), 3));
			foreach (string tab in new[] { "Schedule", "Assign", "Animals", "Wildlife" })
			{
				steps.Add((null, () => Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed(tab), playSound: false), 6));
				steps.Add(("Screenshot_m4-table-" + tab.ToLowerInvariant(), () => Screenshot("m4-table-" + tab.ToLowerInvariant()), 3));
			}
			steps.Add((null, () => Find.MainTabsRoot.EscapeCurrentTab(playSound: false), 3));
			steps.Add(("MenusAndLetters", () =>
			{
				Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
				Messages.Message("A message in text glyphs on the grid.", MessageTypeDefOf.NeutralEvent, historical: false);
				Find.LetterStack.ReceiveLetter("Visitors", "A letter in the text style.", LetterDefOf.NeutralEvent);
				Find.LetterStack.ReceiveLetter("Raid", "A threat letter in the text style.", LetterDefOf.ThreatBig);
				var options = new List<FloatMenuOption>
				{
					new FloatMenuOption("An option", () => { }),
					new FloatMenuOption("Build a wall", () => { }, ThingDefOf.Wall),
					new FloatMenuOption("A disabled option", null),
				};
				Find.WindowStack.Add(new FloatMenu(options, "A float menu"));
				// Letters fade and drop in over their first second.
				WaitUntilRealtime = Time.realtimeSinceStartup + 1.5f;
			}, 5));
			steps.Add(("Screenshot_m4-menus", () => Screenshot("m4-menus"), 3));
			steps.Add((null, () => Find.WindowStack.TryRemove(typeof(FloatMenu), doCloseSound: false), 3));
		}

		// The interface under other display options.
		private static void AddInterfaceVariants(List<(string, Action, int)> steps, Map map)
		{
			// The interface under the other display options: 16 colors, ASCII only, and the
			// second font set.
			steps.Add(("InterfaceUnderOtherOptions", () =>
			{
				// The inspect pane drew in the steps before, through Widgets.Label's prefix.
				Check.True(Interface.GridText.WindowLabels > 0, "no window label was drawn on the grid");
				var o = new DisplayOptions { paletteMode = Core.PaletteMode.Sixteen, cp437 = Core.Cp437Level.Off, fontSet = "DejaVu" };
				ASCIIWorldMod.Settings.display = o;
				Glyphs.Apply();
				Find.Selector.ClearSelection();
				Find.Selector.Select(spawned["colonist"], playSound: false, forceDesignatorDeselect: false);
				Check.True(InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Needs)) != null, "the Needs tab did not open");
			}, 8));
			steps.Add(("Screenshot_m4-variant-inspect", () => Screenshot("m4-variant-inspect"), 3));
			steps.Add((null, () => Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Work"), playSound: false), 6));
			steps.Add(("Screenshot_m4-variant-work", () => Screenshot("m4-variant-work"), 3));
			steps.Add((null, () =>
			{
				Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
				ASCIIWorldMod.Settings.display = new DisplayOptions();
				Glyphs.Apply();
			}, 4));
		}

		// Two samples per font set: its defaults, then widely different options.
		private static IEnumerable<(string, Action<DisplayOptions>, bool)> Shots()
		{
			yield return ("m1-1-wyse-default", o => { }, true);
			yield return ("m1-2-wyse-doubled-ascii-16color-gruvbox", o =>
			{
				o.squareVariantPerSet = false;
				o.squareVariant = SquareVariant.Doubled;
				o.cp437 = Cp437Level.Off;
				o.paletteMode = PaletteMode.Sixteen;
				o.palette = "GruvboxDark";
				o.background = BackgroundMode.Palette;
			}, true);
			yield return ("m1-3-dejavu-default", o => { o.fontSet = "DejaVu"; }, true);
			yield return ("m1-4-dejavu-centered-cp437-16color-solarized", o =>
			{
				o.fontSet = "DejaVu";
				o.squareVariantPerSet = false;
				o.squareVariant = SquareVariant.Centered;
				o.cp437 = Cp437Level.On;
				o.paletteMode = PaletteMode.Sixteen;
				o.palette = "SolarizedDark";
				o.background = BackgroundMode.Palette;
				o.brightForegrounds = false;
			}, true);
			yield return ("m1-5-vanilla", o => { }, false);
		}

		public static void Screenshot(string name)
		{
			Directory.CreateDirectory(ShotDir);
			string path = Path.Combine(ShotDir, name + ".png");
			ScreenCapture.CaptureScreenshot(path);
		}

		private static void BuildScene(Map map)
		{
			Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
			origin = new IntVec3(map.Size.x / 2 - 8, 0, map.Size.z / 2 - 4);
			int h = Terrain.Length, w = Terrain[0].Length;
			var rect = new CellRect(origin.x - 1, origin.z - 1, w + 2, h + 2);
			foreach (IntVec3 c in rect)
			{
				foreach (Thing t in c.GetThingList(map).ToList())
				{
					// Quicktest colonists start near the map center, so move them out of the
					// scene rather than leave them standing in cells the checks expect empty.
					if (t is Pawn p && p.IsColonist)
					{
						p.DeSpawn();
						GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(new IntVec3(origin.x - 12, 0, origin.z - 8), map, 3), map);
					}
					else
					{
						t.Destroy();
					}
				}
				map.roofGrid.SetRoof(c, null);
				map.fogGrid.Unfog(c);
			}
			var terrain = new Dictionary<char, string> { { '.', "Soil" }, { '~', "WaterShallow" }, { '=', "WaterDeep" }, { ':', "Sand" }, { ';', "Marsh" }, { '_', "Concrete" } };
			for (int row = 0; row < h; row++)
				for (int col = 0; col < w; col++)
					map.terrainGrid.SetTerrain(Cell(col, row), DefDatabase<TerrainDef>.GetNamed(terrain[Terrain[row][col]]));
			foreach (IntVec3 c in rect.ExpandedBy(1).EdgeCells)
				map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);

			// A room: steel walls, a wooden door, a bed, a table and chair, items on the floor.
			for (int col = 0; col <= 10; col++)
			{
				Place(map, "Wall", "Steel", col, 1);
				Place(map, "Wall", "Steel", col, 6);
			}
			for (int row = 2; row <= 5; row++)
			{
				Place(map, "Wall", "Steel", 0, row);
				if (row != 4)
					Place(map, "Wall", "Steel", 10, row);
			}
			Place(map, "Door", "WoodLog", 10, 4, "door");
			Place(map, "Bed", "WoodLog", 2, 3, "bed", Rot4.South);
			Place(map, "Table1x2c", "WoodLog", 5, 3, "table");
			Place(map, "DiningChair", "WoodLog", 4, 3, "chair", Rot4.East);
			Place(map, "Shelf", "WoodLog", 7, 2, "shelf");
			Place(map, "Steel", null, 7, 2, "steel", count: 75);
			Place(map, "Silver", null, 8, 2, "silver", count: 120);
			Place(map, "MealSimple", null, 5, 4, "meal");
			Place(map, "Gun_BoltActionRifle", null, 7, 5, "rifle");
			Place(map, "MedicineHerbal", null, 8, 5, "medicine");
			Place(map, "StandingLamp", null, 1, 5, "lamp");

			// Outside: rock, ore, plants, animals, and a colonist.
			Place(map, "Granite", null, 0, 7, "granite");
			Place(map, "Granite", null, 1, 7);
			Place(map, "MineableSteel", null, 2, 7, "ore");
			Place(map, "Plant_TreeOak", null, 4, 7, "tree", growth: 1f);
			Place(map, "Plant_Grass", null, 5, 7, "grass", growth: 1f);
			Place(map, "Plant_Potato", null, 6, 7, "potato", growth: 1f);
			Place(map, "Plant_Potato", null, 7, 7, "potatoYoung", growth: 0.2f);
			Place(map, "Filth_Blood", null, 9, 7);
			Place(map, "Fire", null, 9, 0, "fire");
			Animal(map, "Husky", 12, 7, "husky");
			Animal(map, "Muffalo", 13, 6, "muffalo");
			Animal(map, "Chicken", 11, 6, "chicken");
			Animal(map, "Megaspider", 12, 4, "megaspider");
			Pawn colonist = map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
			if (colonist != null)
			{
				colonist.DeSpawn();
				GenSpawn.Spawn(colonist, Cell(3, 2), map);
				spawned["colonist"] = colonist;
			}
			// A fogged strip along the bottom of the scene, against visible glyphs, so the
			// screenshots show the fog's edge.
			map.fogGrid.Refog(new CellRect(origin.x, origin.z - 3, w, 3));
			map.mapDrawer.RegenerateEverythingNow();
		}

		// Things in states that show statuses, a cell holding two items, and a 4x4 building.
		private static void M2Setup(Map map)
		{
			((ThingWithComps)spawned["rifle"]).SetForbidden(true, warnOnFail: false);
			var c = (Pawn)spawned["colonist"];
			c.drafter.Drafted = true;
			Find.Selector.ClearSelection();
			Find.Selector.Select(c, playSound: false, forceDesignatorDeselect: false);
			HealthUtility.DamageUntilDowned((Pawn)spawned["husky"], allowBleedingWounds: false);
			Thing wood = ThingMaker.MakeThing(ThingDefOf.WoodLog);
			wood.stackCount = 20;
			spawned["wood"] = GenSpawn.Spawn(wood, spawned["steel"].Position, map);
			var solarAt = new IntVec3(origin.x - 6, 0, origin.z + 2);
			foreach (IntVec3 cell in new CellRect(solarAt.x, solarAt.z, 4, 4))
			{
				foreach (Thing t in cell.GetThingList(map).ToList())
					if (!(t is Pawn))
						t.Destroy();
				map.fogGrid.Unfog(cell);
			}
			spawned["solar"] = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("SolarGenerator")), solarAt + new IntVec3(1, 0, 1), map);
			map.mapDrawer.RegenerateEverythingNow();
		}

		private static void M2Showcase(Map map)
		{
			Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
			ASCIIWorldMod.Settings.enabled = true;
			ASCIIWorldMod.Settings.display = new DisplayOptions();
			Glyphs.Apply();
			var c = (Pawn)spawned["colonist"];
			FireUtility.TryAttachFire(c, 0.5f, null);
			// Wall blueprints and a wall frame along the top edge of the scene.
			for (int col = 1; col <= 3; col++)
				GenConstruct.PlaceBlueprintForBuild(ThingDefOf.Wall, Cell(col, 0), map, Rot4.North, Faction.OfPlayer, ThingDefOf.Steel, null, null, true);
			Thing frame = ThingMaker.MakeThing(ThingDefOf.Wall.frameDef, ThingDefOf.Steel);
			frame.SetFaction(Faction.OfPlayer);
			GenSpawn.Spawn(frame, Cell(5, 0), map);
			// A bullet in flight, held in place by the pause, heading south over open ground.
			var bullet = (Projectile)GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("Bullet_BoltActionRifle"), Cell(12, 3), map);
			bullet.Launch(c, Cell(12, 3).ToVector3Shifted(), spawned["husky"], spawned["husky"], ProjectileHitFlags.IntendedTarget, false, null, null);
			// An empty drop pod near the end of its fall, held in the air by the pause.
			Skyfaller pod = SkyfallerMaker.SpawnSkyfaller(ThingDefOf.DropPodIncoming, Cell(14, 2), map);
			pod.ticksToImpact = 12;
			spawned["fallingPod"] = pod;
			Find.Selector.ClearSelection();
			Find.Selector.Select(c, playSound: false, forceDesignatorDeselect: false);
			Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 5f, 0f, origin.z + 3.5f), 9f);
		}

		private static void M3Setup(Map map)
		{
			Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
			ASCIIWorldMod.Settings.enabled = true;
			ASCIIWorldMod.Settings.display = new DisplayOptions();
			Glyphs.Apply();
			// A roof over the room, whose lamp has no power, so the inside is dark.
			for (int col = 1; col <= 9; col++)
				for (int row = 2; row <= 5; row++)
					map.roofGrid.SetRoof(Cell(col, row), RoofDefOf.RoofConstructed);
			// Light and deep snow on the soil of the bottom row, outside.
			for (int col = 3; col <= 8; col++)
				map.snowGrid.SetDepth(Cell(col, 7), col < 6 ? 0.2f : 0.8f);
			map.weatherManager.curWeather = DefDatabase<WeatherDef>.GetNamed("Rain");
			map.weatherManager.lastWeather = map.weatherManager.curWeather;
			// A harmless blast, held mid-spread by the pause.
			GenExplosion.DoExplosion(Cell(14, 1), map, 2.9f, DamageDefOf.Extinguish, null);
			map.mapDrawer.RegenerateEverythingNow();
			Find.CameraDriver.SetRootPosAndSize(new Vector3(origin.x + 5f, 0f, origin.z + 3.5f), 9f);
		}

		private static void CheckLighting(Map map)
		{
			Section section = map.mapDrawer.SectionAt(Cell(5, 3));
			var layers = (List<SectionLayer>)AccessTools.Field(typeof(Section), "layers").GetValue(section);
			SectionLayer vanilla = layers.FirstOrDefault(l => l is SectionLayer_LightingOverlay);
			Check.True(vanilla != null && !Patches.DrawLayerPrefix(vanilla), "vanilla's lighting overlay is not suppressed");
			SectionLayer glyph = layers.FirstOrDefault(l => l is SectionLayer_GlyphLighting);
			Check.True(glyph != null, "no glyph lighting layer");
			Color32[] colors = glyph.subMeshes.Where(m => m.mesh != null).SelectMany(m => m.mesh.colors32).ToArray();
			Check.True(colors.Length > 0 && colors.Length % 4 == 0, $"{colors.Length} lighting vertices");
			for (int i = 0; i < colors.Length; i += 4)
				Check.True(colors[i].Equals(colors[i + 1]) && colors[i].Equals(colors[i + 2]) && colors[i].Equals(colors[i + 3]), $"cell {i / 4}'s light is not flat");
			// A wall takes its brightest unblocked neighbor's light, so it is not drawn dark.
			IntVec3 wall = Cell(5, 6);
			Color32 w = SectionLayer_GlyphLighting.CellLight(map, wall);
			Color32 outside = map.glowGrid.VisualGlowAt(map.cellIndices.CellToIndex(Cell(5, 7)));
			Check.True(w.r + w.g + w.b >= outside.r + outside.g + outside.b, $"wall light {w} is darker than the open cell beside it {outside}");
		}

		private static void CheckSnow(Map map)
		{
			Look light = SectionLayer_GlyphTerrain.Covered(Glyphs.ForTerrain(map.terrainGrid.TerrainAt(Cell(3, 7))), map, Cell(3, 7));
			Look deep = SectionLayer_GlyphTerrain.Covered(Glyphs.ForTerrain(map.terrainGrid.TerrainAt(Cell(7, 7))), map, Cell(7, 7));
			Check.Equal(Glyphs.Code('.'), light.Code, "light snow keeps the terrain glyph");
			Check.Equal(Glyphs.Code('░'), deep.Code, "deep snow");
			Color32 white = Glyphs.Literal("White", "EBF0FA");
			Check.True(light.Fg.r == white.r && light.Fg.b == white.b, "light snow is not white");
		}

		private static void CheckLinkedWalls(Map map)
		{
			var failures = new List<string>();
			foreach ((int col, int row, char glyph) in new[]
			{
				(0, 1, '╔'), (5, 1, '═'), (10, 1, '╗'), (0, 3, '║'), (10, 6, '╝'),
				(0, 6, '╠'), (1, 6, '╦'), // these join the granite below them, as vanilla walls join rock
				(10, 3, '║'), (10, 5, '║'), // above and below the door, which the wall runs through
			})
			{
				IntVec3 cell = Cell(col, row);
				Thing wall = cell.GetThingList(map).FirstOrDefault(t => t.def == ThingDefOf.Wall);
				if (wall == null)
				{
					failures.Add($"no wall at {col},{row}");
					continue;
				}
				int code = CellLooks.For(wall, cell, withStatuses: false).Code;
				if (code != Glyphs.Code(glyph))
					failures.Add($"{col},{row}: expected {glyph}, got {Core.Cp437.Chars[code]}");
			}
			Check.True(failures.Count == 0, string.Join("; ", failures));
		}

		private static void CheckBorderPattern()
		{
			Thing solar = spawned["solar"];
			CellRect r = solar.OccupiedRect();
			Check.Equal(4, r.Width, "solar generator width");
			string Row(int z) => new string(Enumerable.Range(0, 4).Select(x => Core.Cp437.Chars[CellLooks.For(solar, new IntVec3(r.minX + x, 0, r.minZ + z), false).Code]).ToArray());
			string drawn = string.Join("/", Enumerable.Range(0, 4).Reverse().Select(Row));
			char g = Glyphs.SpecFor(solar.def).Glyph;
			Check.Equal($"┌──┐/│{g}{g}│/│{g}{g}│/└──┘", drawn, "solar generator cells, top row first");
		}

		private static void CheckCycling(Map map)
		{
			List<Thing> cell = Overlays.CycleCandidates(map, spawned["steel"].Position).ToList();
			Check.True(spawned["shelf"].OccupiedRect().Contains(spawned["steel"].Position), "the steel is not on the shelf");
			Check.Equal(3, cell.Count, "things cycling in the steel cell (" + string.Join(", ", spawned["steel"].Position.GetThingList(map).Select(t => $"{t.def.defName} at {t.Position}")) + $"; wood at {spawned["wood"].Position}, spawned {spawned["wood"].Spawned})");
			Check.True(cell[0] == spawned["steel"] && cell[1] == spawned["wood"] && cell[2] == spawned["shelf"],
				"turns: " + string.Join(", ", cell.Select(t => t.def.defName)) + " (expected the printed steel, the wood, then the shelf)");
			Check.True(Overlays.CycleCandidates(map, Cell(4, 4)).Count == 0, "an empty floor cell cycles");
			Check.True(!Overlays.Cycles(spawned["grass"]), "plants cycle");
		}

		private static void CheckStatuses()
		{
			var c = (Pawn)spawned["colonist"];
			var cs = CellLooks.StatusesOf(c).ToList();
			Check.True(cs.Contains(Core.StatusKind.Selected) && cs.Contains(Core.StatusKind.Drafted), "colonist statuses: " + string.Join(",", cs));
			var rs = CellLooks.StatusesOf(spawned["rifle"]).ToList();
			Check.True(rs.Count == 0, "the forbidden rifle shows statuses (forbidden is not shown for now): " + string.Join(",", rs));
			var hs = CellLooks.StatusesOf(spawned["husky"]).ToList();
			Check.True(hs.Contains(Core.StatusKind.Downed), "husky statuses: " + string.Join(",", hs));
			Check.True(!Overlays.SelectionBracketPrefix(c), "vanilla selection brackets are drawn");
			Look plain = CellLooks.For(c, c.Position, withStatuses: false), shown = CellLooks.For(c, c.Position, withStatuses: true);
			Check.True(shown.Bg.r == plain.Fg.r && shown.Bg.g == plain.Fg.g && shown.Bg.b == plain.Fg.b, "the selected colonist's colors are not inverted");
		}

		private static IntVec3 Cell(int col, int row) => new IntVec3(origin.x + col, 0, origin.z + (Terrain.Length - 1 - row));

		private static void Place(Map map, string def, string stuff, int col, int row, string key = null, Rot4? rot = null, int count = 1, float growth = -1f)
		{
			ThingDef d = DefDatabase<ThingDef>.GetNamed(def);
			Thing t = ThingMaker.MakeThing(d, stuff != null ? DefDatabase<ThingDef>.GetNamed(stuff) : null);
			t.stackCount = Math.Min(count, d.stackLimit);
			if (t is Plant plant && growth >= 0f)
				plant.Growth = growth;
			t = GenSpawn.Spawn(t, Cell(col, row), map, rot ?? Rot4.North);
			if (key != null)
				spawned[key] = t;
		}

		private static void Animal(Map map, string kind, int col, int row, string key)
		{
			Pawn p = PawnGenerator.GeneratePawn(PawnKindDef.Named(kind), null);
			GenSpawn.Spawn(p, Cell(col, row), map);
			spawned[key] = p;
		}

		private static void Expect(string key, char glyph)
		{
			Check.True(spawned.TryGetValue(key, out Thing t) && t != null, $"{key} was not spawned");
			Look look = Glyphs.For(t);
			Check.True(!look.Hidden, $"{key} ({t.def.defName}) is hidden");
			Check.Equal(Glyphs.Code(glyph), look.Code, $"{key} ({t.def.defName}) glyph code");
		}

		private static void CheckThingGlyphs()
		{
			var failures = new List<string>();
			foreach ((string key, char glyph) in new[]
			{
				("colonist", '@'), ("husky", 'd'), ("muffalo", 'Q'), ("chicken", 'b'), ("megaspider", 'A'),
				("door", '+'), ("bed", '='), ("table", 'π'), ("chair", 'h'), ("steel", '*'), ("silver", '$'),
				("meal", '%'), ("rifle", ')'), ("medicine", '!'), ("lamp", '☼'), ("granite", '#'), ("ore", '*'),
				("tree", '♣'), ("grass", ','), ("potato", ';'), ("potatoYoung", ','), ("fire", '^'),
			})
			{
				try
				{
					Expect(key, glyph);
				}
				catch (TestFailure e)
				{
					failures.Add(e.Message);
				}
			}
			Check.True(failures.Count == 0, string.Join("; ", failures));
		}

		private static void CheckTerrainGlyphs(Map map)
		{
			Check.Equal(Glyphs.Code('~'), Glyphs.ForTerrain(DefDatabase<TerrainDef>.GetNamed("WaterShallow")).Code, "shallow water");
			Check.Equal(Glyphs.Code('≈'), Glyphs.ForTerrain(DefDatabase<TerrainDef>.GetNamed("WaterDeep")).Code, "deep water");
			Check.Equal(Glyphs.Code('.'), Glyphs.ForTerrain(TerrainDefOf.Soil).Code, "soil");
		}

		private static void CheckTerrainLayer(Map map)
		{
			Section section = map.mapDrawer.SectionAt(Cell(0, 0));
			var layers = (List<SectionLayer>)AccessTools.Field(typeof(Section), "layers").GetValue(section);
			SectionLayer glyphs = layers.FirstOrDefault(l => l is SectionLayer_GlyphTerrain);
			Check.True(glyphs != null, "no SectionLayer_GlyphTerrain in the section");
			int verts = glyphs.subMeshes.Sum(m => m.mesh != null ? m.mesh.vertexCount : 0);
			Check.True(verts > 0, "glyph terrain layer printed no vertices");

			Section fogged = map.mapDrawer.SectionAt(new IntVec3(origin.x, 0, origin.z - 2));
			var fogLayers = (List<SectionLayer>)AccessTools.Field(typeof(Section), "layers").GetValue(fogged);
			SectionLayer glyphFog = fogLayers.FirstOrDefault(l => l is SectionLayer_GlyphFog);
			Check.True(glyphFog != null && glyphFog.subMeshes.Sum(m => m.mesh != null ? m.mesh.vertexCount : 0) > 0, "glyph fog layer printed nothing over the fogged strip");
			SectionLayer vanillaFog = fogLayers.FirstOrDefault(l => l is SectionLayer_FogOfWar);
			Check.True(vanillaFog != null && !Patches.DrawLayerPrefix(vanillaFog), "vanilla fog of war is not suppressed");
		}
	}
}
