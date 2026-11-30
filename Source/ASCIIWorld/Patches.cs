using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ASCIIWorld
{
	public static class Patches
	{
		// Vanilla section layers that ASCII mode replaces or drops.
		private static readonly string[] SuppressedLayers =
		{
			"Verse.SectionLayer_Terrain", "Verse.SectionLayer_TerrainScatter", "Verse.SectionLayer_Snow",
			"Verse.SectionLayer_Sand", "Verse.SectionLayer_Watergen", "Verse.SectionLayer_EdgeShadows",
			"Verse.SectionLayer_SunShadows", "Verse.SectionLayer_BuildingsDamage", "Verse.SectionLayer_PollutionCloud",
			"Verse.SectionLayer_FogOfWar", "Verse.SectionLayer_LightingOverlay",
			// Zones and plans show as cell backgrounds (Marks).
			"Verse.SectionLayer_Zones", "Verse.SectionLayer_Plans",
		};

		private static readonly List<Type> suppressed = new List<Type>();
		private static readonly HashSet<string> errorsLogged = new HashSet<string>();

		public static int PatchedPrint, PatchedDynamic, PatchedLayers;

		public static void Apply(Harmony harmony)
		{
			List<Type> types = AllTypes().ToList();

			var printPrefix = new HarmonyMethod(typeof(Patches), nameof(PrintPrefix));
			var dynamicPrefix = new HarmonyMethod(typeof(Patches), nameof(DynamicDrawPrefix));
			foreach (Type t in types.Where(t => typeof(Thing).IsAssignableFrom(t) && !t.ContainsGenericParameters))
			{
				MethodInfo print = Declared(t, "Print", typeof(SectionLayer));
				if (print != null)
				{
					harmony.Patch(print, prefix: printPrefix);
					PatchedPrint++;
				}
				MethodInfo draw = Declared(t, "DynamicDrawPhaseAt", typeof(DrawPhase), typeof(Vector3), typeof(bool));
				if (draw != null)
				{
					harmony.Patch(draw, prefix: dynamicPrefix);
					PatchedDynamic++;
				}
			}

			foreach (string name in SuppressedLayers)
			{
				Type t = AccessTools.TypeByName(name);
				if (t != null)
					suppressed.Add(t);
			}
			var layerPrefix = new HarmonyMethod(typeof(Patches), nameof(DrawLayerPrefix));
			foreach (Type t in types.Where(t => typeof(MapDrawLayer).IsAssignableFrom(t) && !t.ContainsGenericParameters))
			{
				MethodInfo m = Declared(t, "DrawLayer");
				if (m != null && (t == typeof(MapDrawLayer) || suppressed.Any(s => s.IsAssignableFrom(t))))
				{
					harmony.Patch(m, prefix: layerPrefix);
					PatchedLayers++;
				}
			}

			harmony.Patch(AccessTools.Method(typeof(MapDrawer), nameof(MapDrawer.MapMeshDirty), new[] { typeof(IntVec3), typeof(ulong), typeof(bool), typeof(bool) }),
				prefix: new HarmonyMethod(typeof(Patches), nameof(MapMeshDirtyPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Explosion), nameof(Explosion.StartExplosion)),
				postfix: new HarmonyMethod(typeof(Effects), nameof(Effects.StartExplosionPostfix)));
			harmony.Patch(AccessTools.Method(typeof(OverlayDrawer), nameof(OverlayDrawer.DrawAllOverlays)),
				prefix: new HarmonyMethod(typeof(Overlays), nameof(Overlays.DrawAllOverlaysPrefix)));
			harmony.Patch(AccessTools.Method(typeof(SelectionDrawer), nameof(SelectionDrawer.DrawSelectionBracketFor)),
				prefix: new HarmonyMethod(typeof(Overlays), nameof(Overlays.SelectionBracketPrefix)));
			var skip = new HarmonyMethod(typeof(Patches), nameof(SkipWhenActive));
			harmony.Patch(AccessTools.Method(typeof(FleckManager), nameof(FleckManager.FleckManagerDraw)), prefix: skip);
			harmony.Patch(AccessTools.Method(typeof(WeatherManager), nameof(WeatherManager.DrawAllWeather)), prefix: skip);
			harmony.Patch(AccessTools.Method(typeof(SilhouetteUtility), nameof(SilhouetteUtility.ShouldDrawSilhouette)),
				prefix: new HarmonyMethod(typeof(Patches), nameof(NoSilhouette)));
			harmony.Patch(AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.DrawPos)),
				postfix: new HarmonyMethod(typeof(PawnSnapping), nameof(PawnSnapping.DrawPosPostfix)));
			harmony.Patch(AccessTools.Method(typeof(TickManager), nameof(TickManager.DoSingleTick)),
				prefix: new HarmonyMethod(typeof(PawnSnapping), nameof(PawnSnapping.TickPrefix)),
				finalizer: new HarmonyMethod(typeof(PawnSnapping), nameof(PawnSnapping.TickFinalizer)));
			harmony.Patch(AccessTools.Method(typeof(CameraDriver), "ApplyPositionToGameObject"),
				postfix: new HarmonyMethod(typeof(PixelPerfectCamera), nameof(PixelPerfectCamera.Postfix)));
			harmony.Patch(AccessTools.Method(typeof(GenMapUI), nameof(GenMapUI.LabelDrawPosFor), new[] { typeof(Thing), typeof(float) }),
				prefix: new HarmonyMethod(typeof(PawnLabels), nameof(PawnLabels.Prefix)),
				postfix: new HarmonyMethod(typeof(PawnLabels), nameof(PawnLabels.Postfix)));
			// The map labels option: names under pawns, drawn by PawnUIOverlay (the same DrawPawnLabel
			// overload also draws the colonist bar's names, so it is skipped only while the map
			// overlay runs), and labels under things.
			harmony.Patch(AccessTools.Method(typeof(PawnUIOverlay), nameof(PawnUIOverlay.DrawPawnGUIOverlay)),
				prefix: new HarmonyMethod(typeof(PawnLabels), nameof(PawnLabels.OverlayPrefix)),
				finalizer: new HarmonyMethod(typeof(PawnLabels), nameof(PawnLabels.OverlayFinalizer)));
			harmony.Patch(AccessTools.Method(typeof(GenMapUI), nameof(GenMapUI.DrawPawnLabel), new[] { typeof(Pawn), typeof(Vector2), typeof(float), typeof(float), typeof(Dictionary<string, string>), typeof(GameFont), typeof(bool), typeof(bool) }),
				prefix: new HarmonyMethod(typeof(PawnLabels), nameof(PawnLabels.DrawPawnLabelPrefix)));
			foreach (Type[] args in new[] { new[] { typeof(Thing), typeof(string) }, new[] { typeof(Thing), typeof(string), typeof(Color) } })
				harmony.Patch(AccessTools.Method(typeof(GenMapUI), nameof(GenMapUI.DrawThingLabel), args),
					prefix: new HarmonyMethod(typeof(PawnLabels), nameof(PawnLabels.ThingLabelPrefix)));
			// The interface theme for vanilla's windows (UI/Theme.cs).
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawWindowBackground), new[] { typeof(Rect) }),
				prefix: new HarmonyMethod(typeof(Interface.Theme), nameof(Interface.Theme.WindowBackgroundPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawWindowBackground), new[] { typeof(Rect), typeof(Color) }),
				prefix: new HarmonyMethod(typeof(Interface.Theme), nameof(Interface.Theme.WindowBackgroundTintedPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawMenuSection)),
				prefix: new HarmonyMethod(typeof(Interface.Theme), nameof(Interface.Theme.MenuSectionPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawButtonGraphic)),
				prefix: new HarmonyMethod(typeof(Interface.Theme), nameof(Interface.Theme.ButtonGraphicPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Window), nameof(Window.WindowOnGUI)),
				prefix: new HarmonyMethod(typeof(Interface.Theme), nameof(Interface.Theme.WindowOnGUIPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawBox)),
				prefix: new HarmonyMethod(typeof(Interface.Theme), nameof(Interface.Theme.DrawBoxPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), "ButtonTextWorker"),
				prefix: new HarmonyMethod(typeof(Interface.Theme), nameof(Interface.Theme.ButtonTextWorkerPrefix)));
			harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawWindowBackgroundTutor)),
				prefix: new HarmonyMethod(typeof(Interface.Theme), nameof(Interface.Theme.WindowBackgroundTutorPrefix)));
			Interface.TextWidgets.Apply(harmony);
			Interface.Chrome.Apply(harmony);
			Interface.Icons.Apply(harmony);
			Interface.GridText.Apply(harmony);
			Interface.Corner.Apply(harmony);
			Interface.ArchitectList.Apply(harmony);
			Interface.Notifications.Apply(harmony);
			Interface.Tooltips.Apply(harmony);
			Interface.MouseAttachment.Apply(harmony);
			Interface.CommandBar.Apply(harmony);
			Interface.ColonistList.Apply(harmony);
			Interface.MessageLog.Apply(harmony);
			Interface.Menus.Apply(harmony);
			FlatWorld.Apply(harmony);
			DragHighlights.Apply(harmony);
			Marks.Apply(harmony);
			FleckGlyphs.Apply(harmony);
			Interface.EdgeDeadZones.Apply(harmony);
			Interface.ResearchList.Apply(harmony);
			harmony.Patch(AccessTools.Method(typeof(UIRoot), nameof(UIRoot.UIRootOnGUI)),
				prefix: new HarmonyMethod(typeof(Patches), nameof(UIRootOnGUIPrefix)));
			harmony.Patch(AccessTools.PropertyGetter(typeof(CameraDriver), nameof(CameraDriver.CurrentZoom)),
				postfix: new HarmonyMethod(typeof(PixelPerfectCamera), nameof(PixelPerfectCamera.CurrentZoomPostfix)));
			harmony.Patch(AccessTools.Method(typeof(CameraDriver), nameof(CameraDriver.CameraDriverOnGUI)),
				prefix: new HarmonyMethod(typeof(PixelPerfectCamera), nameof(PixelPerfectCamera.OnGUIPrefix)));
			harmony.Patch(AccessTools.PropertyGetter(typeof(CameraDriver), nameof(CameraDriver.CurrentViewRect)),
				postfix: new HarmonyMethod(typeof(PixelPerfectCamera), nameof(PixelPerfectCamera.ViewRectPostfix)));
		}

		private static IEnumerable<Type> AllTypes()
		{
			foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
			{
				Type[] ts;
				try
				{
					ts = a.GetTypes();
				}
				catch (ReflectionTypeLoadException e)
				{
					ts = e.Types.Where(t => t != null).ToArray();
				}
				catch
				{
					continue;
				}
				foreach (Type t in ts)
					yield return t;
			}
		}

		private static MethodInfo Declared(Type t, string name, params Type[] args)
		{
			MethodInfo m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, args, null);
			return m != null && !m.IsAbstract && m.GetMethodBody() != null ? m : null;
		}

		private static void LogOnce(string key, Exception e)
		{
			if (errorsLogged.Add(key))
				Log.Error($"[ASCIIWorld] {key}: {e}");
		}

		public static bool PrintPrefix(Thing __instance, SectionLayer __0)
		{
			if (!GlyphsState.Active)
				return true;
			try
			{
				GlyphDrawer.Print(__instance, __0);
			}
			catch (Exception e)
			{
				LogOnce("printing " + __instance.def?.defName, e);
			}
			return false;
		}

		public static bool DynamicDrawPrefix(Thing __instance, DrawPhase __0, Vector3 __1)
		{
			if (!GlyphsState.Active)
				return true;
			if (__0 != DrawPhase.Draw)
				return false;
			if (__instance.def.drawerType != DrawerType.RealtimeOnly && __instance.Spawned)
				return false;
			try
			{
				GlyphDrawer.DrawDynamic(__instance, __1);
			}
			catch (Exception e)
			{
				LogOnce("drawing " + __instance.def?.defName, e);
			}
			return false;
		}

		public static bool DrawLayerPrefix(MapDrawLayer __instance)
		{
			if (!GlyphsState.Active)
				return true;
			Type t = __instance.GetType();
			for (int i = 0; i < suppressed.Count; i++)
				if (suppressed[i].IsAssignableFrom(t))
					return false;
			return true;
		}

		public static bool SkipWhenActive() => !GlyphsState.Active;

		// IMGUI's skin follows the theme setting; this runs inside OnGUI, where GUI.skin is usable.
		public static void UIRootOnGUIPrefix()
		{
			if (GlyphsState.Initialized)
			{
				Interface.TextWidgets.UpdateSkin();
				// The experiment keys, in play and on the main menu. Polled here rather than from a
				// GameComponent, which saves would record, so removing the mod leaves saves clean.
				ASCIIWorldMod.HandleKeys();
			}
			PixelPerfectCamera.DrawMargins();
			Interface.MouseAttachment.Update();
		}

		public static void MapMeshDirtyPrefix(ref ulong __1)
		{
			Lighting.MapMeshDirtyPrefix(ref __1);
			Marks.MapMeshDirtyPrefix(ref __1);
		}

		public static bool NoSilhouette(ref bool __result)
		{
			if (!GlyphsState.Active)
				return true;
			__result = false;
			return false;
		}
	}

	// With pawn snapping on, a spawned pawn's DrawPos is the center of its cell, so its glyph,
	// name label, selection brackets, overlays, and the camera following it all step from cell
	// to cell together. Simulation ticks still see vanilla's interpolated DrawPos (projectile
	// origins and beam angles read it), so the snapping changes only what is drawn.
	public static class PawnSnapping
	{
		[ThreadStatic]
		private static int tickDepth;

		public static bool Snapping => GlyphsState.Active && ASCIIWorldMod.Settings.snapPawns && tickDepth == 0;

		public static void TickPrefix() => tickDepth++;

		public static Exception TickFinalizer(Exception __exception)
		{
			tickDepth--;
			return __exception;
		}

		public static void DrawPosPostfix(Pawn __instance, ref Vector3 __result)
		{
			if (!Snapping || !__instance.Spawned)
				return;
			IntVec3 c = __instance.Position;
			__result.x = c.x + 0.5f;
			__result.z = c.z + 0.5f;
		}
	}

	// Pawn name labels sit just below the @ glyph: their top edge is a small gap below the
	// lowest the @ reaches in any font set, the same for every font so labels do not move
	// when the font changes. Vanilla places them 0.6 cells below center (PawnUIOverlay) and
	// 4 pixels higher for animals; in ASCII mode every pawn gets the same position.
	public static class PawnLabels
	{
		public const float VanillaOffset = -0.6f;
		public const float Gap = 0.04f;

		private static float offset = float.NaN;

		public static float Offset
		{
			get
			{
				if (float.IsNaN(offset))
				{
					float lowest = 0f;
					foreach (FontSetDef set in DefDatabase<FontSetDef>.AllDefsListForReading)
						foreach (FontSquareRef sq in set.squares)
							lowest = Mathf.Max(lowest, sq.atBottom);
					offset = -(lowest + Gap);
				}
				return offset;
			}
		}

		public static bool Hidden => GlyphsState.Active && !ASCIIWorldMod.Settings.showMapLabels;

		[ThreadStatic]
		private static bool inMapOverlay;

		public static void OverlayPrefix() => inMapOverlay = true;

		public static Exception OverlayFinalizer(Exception __exception)
		{
			inMapOverlay = false;
			return __exception;
		}

		public static bool DrawPawnLabelPrefix() => !(inMapOverlay && Hidden);

		public static bool ThingLabelPrefix() => !Hidden;

		public static void Prefix(Thing thing, ref float worldOffsetZ)
		{
			if (GlyphsState.Active && thing is Pawn && worldOffsetZ == VanillaOffset)
				worldOffsetZ = Offset;
		}

		public static void Postfix(Thing thing, float worldOffsetZ, ref Vector2 __result)
		{
			if (GlyphsState.Active && thing is Pawn pawn && worldOffsetZ == Offset && !pawn.RaceProps.Humanlike)
				__result.y += 4f;
		}
	}

	// With a bitmap font, zoom snaps to sizes where each glyph texel covers a whole number of
	// screen pixels (or a whole fraction, zoomed far out), and the camera to whole cells.
	public static class PixelPerfectCamera
	{
		public static float LastPixelsPerCell;

		// True while the camera's size differs from vanilla's RootSize because of the snapping.
		private static bool applied;

		public static void Postfix()
		{
			applied = false;
			Camera cam = Find.Camera;
			if (!Active || cam == null)
				return;
			applied = true;
			float pixelsPerCell = SnappedScale(cam.orthographicSize) * Glyphs.Atlas.CellPixels;
			LastPixelsPerCell = pixelsPerCell;
			cam.orthographicSize = Screen.height / (2f * pixelsPerCell);
			// The camera moves in whole cells, with the screen's whole columns and rows of cells
			// centered, so the part of a cell left over at each edge is the same on both sides
			// and at any scroll position; DrawMargins covers those parts. Vanilla's camera keeps
			// its exact position, so panning adds up.
			Vector3 p = cam.transform.position;
			int cols = Mathf.FloorToInt(Screen.width / pixelsPerCell), rows = Mathf.FloorToInt(Screen.height / pixelsPerCell);
			p.x = Mathf.Round(p.x - cols / 2f) + cols / 2f;
			p.z = Mathf.Round(p.z - rows / 2f) + rows / 2f;
			cam.transform.position = p;
			marginX = (Screen.width - cols * pixelsPerCell) / 2f;
			marginY = (Screen.height - rows * pixelsPerCell) / 2f;
		}

		// Screen pixels at each side (x) and at the top and bottom (y) where whole cells do not fit.
		private static float marginX, marginY;

		// The partly shown cells at the screen's edges, as the background, under the interface.
		public static void DrawMargins()
		{
			if (!applied || !Active || Event.current.type != EventType.Repaint)
				return;
			float s = Prefs.UIScale;
			float x = marginX / s, y = marginY / s, w = UI.screenWidth, h = UI.screenHeight;
			Color bg = Glyphs.BackgroundColor;
			if (x > 0.01f)
			{
				Interface.UiGlyphs.Fill(new Rect(0f, 0f, x, h), bg);
				Interface.UiGlyphs.Fill(new Rect(w - x, 0f, x, h), bg);
			}
			if (y > 0.01f)
			{
				Interface.UiGlyphs.Fill(new Rect(0f, 0f, w, y), bg);
				Interface.UiGlyphs.Fill(new Rect(0f, h - y, w, y), bg);
			}
		}

		public static bool Active =>
			GlyphsState.Active && ASCIIWorldMod.Settings.pixelPerfectZoom && Glyphs.Atlas != null && Glyphs.Atlas.Bitmap &&
			Current.ProgramState == ProgramState.Playing && !WorldRendererUtility.WorldSelected && Screen.height > 0;

		// Zoom levels: atlas texels per screen pixel of 1, 2, 3, ... zooming in, and 1/2, 1/4, ...
		// zooming out. The level nearest an orthographic size:
		public static float SnappedScale(float orthographicSize)
		{
			float scale = Screen.height / (2f * orthographicSize) / Glyphs.Atlas.CellPixels;
			return scale >= 1f ? Mathf.Max(1f, Mathf.Round(scale)) : 1f / Mathf.Pow(2f, Mathf.Round(Mathf.Log(1f / scale, 2f)));
		}

		public static float SizeForScale(float scale) => Screen.height / (2f * scale * Glyphs.Atlas.CellPixels);

		private static float StepScale(float scale, int direction) =>
			direction > 0 ? (scale >= 1f ? scale + 1f : scale * 2f) : (scale > 1f ? scale - 1f : scale / 2f);

		// Event.delta.y for one wheel notch: Waylith reports 3 (UnityStubs' Event.scrollWheelDeltaPerTick),
		// Unity on Linux 1.
#if RIMWORLD_1_7
		public const float NotchDelta = 3f;
#else
		public const float NotchDelta = 1f;
#endif
		// One event this large is one discrete notch, whatever the version's notch size.
		private const float DiscreteEvent = 0.9f;

		private static float accumulated;

		// How many zoom levels a scroll event moves: one per discrete notch, and smooth scrolling
		// (fractions of a notch) adds up until it makes one. Positive delta zooms out.
		public static int LevelsForScroll(float delta)
		{
			if (Mathf.Abs(delta) >= DiscreteEvent)
			{
				accumulated = 0f;
				return delta > 0f ? -1 : 1;
			}
			if (accumulated != 0f && Mathf.Sign(accumulated) != Mathf.Sign(delta))
				accumulated = 0f;
			accumulated += delta;
			if (Mathf.Abs(accumulated) < NotchDelta)
				return 0;
			int levels = accumulated > 0f ? -1 : 1;
			accumulated = 0f;
			return levels;
		}

		private static readonly AccessTools.FieldRef<CameraDriver, float> desiredSize = AccessTools.FieldRefAccess<CameraDriver, float>("desiredSize");
		private static readonly MethodInfo setRootSize = AccessTools.PropertySetter(typeof(CameraDriver), "RootSize");
		private static readonly MethodInfo preventsMotion = AccessTools.PropertyGetter(typeof(CameraDriver), "AnythingPreventsCameraMotion");
		private static readonly FieldInfo config = AccessTools.Field(typeof(CameraDriver), "config");

		// Moves the camera one zoom level in (+1) or out (-1), within vanilla's size range.
		public static void StepZoom(CameraDriver driver, int direction)
		{
			float scale = StepScale(SnappedScale(driver.RootSize), direction);
			FloatRange range = ((CameraMapConfig)config.GetValue(driver)).sizeRange;
			float size = SizeForScale(scale);
			if (size < range.min || size > range.max)
				return;
			desiredSize(driver) = size;
			setRootSize.Invoke(driver, new object[] { size });
		}

		private static FloatRange vanillaRange = new FloatRange(-1f, -1f);

		// While snapping, the zoom range widens past vanilla's (CameraDriverOnGUI clamps the size
		// to it on every call), and vanilla's range comes back when snapping is off:
		// - in to a third of vanilla's closest zoom, since size 11 allows only one level at 1080p
		//   with 32-texel cells;
		// - out to at least the level where glyphs are half their pixel-perfect size (one font
		//   pixel per half screen pixel), which at 1080p is past vanilla's farthest zoom.
		private static void UpdateSizeRange(CameraDriver driver)
		{
			var c = (CameraMapConfig)config.GetValue(driver);
			if (vanillaRange.min < 0f)
				vanillaRange = c.sizeRange;
			if (!Active)
			{
				c.sizeRange = vanillaRange;
				return;
			}
			c.sizeRange.min = vanillaRange.min / 3f;
			c.sizeRange.max = Mathf.Max(vanillaRange.max, SizeForScale(HalfPixelPerfectScale) * 1.001f);
		}

		// Vanilla's zoom ranges (CameraDriver.CurrentZoom) are relative to its size range, which
		// UpdateSizeRange widens; they are measured against vanilla's own range, so that what
		// depends on them (item labels show only at the closest range) behaves as in vanilla.
		public static void CurrentZoomPostfix(CameraDriver __instance, ref CameraZoomRange __result)
		{
			if (vanillaRange.min < 0f || !Active)
				return;
			float size = __instance.RootSize;
			FloatRange r = vanillaRange;
			__result = size < r.min + 1f ? CameraZoomRange.Closest
				: size < r.max * 0.23f ? CameraZoomRange.Close
				: size < r.max * 0.7f ? CameraZoomRange.Middle
				: size < r.max * 0.95f ? CameraZoomRange.Far
				: CameraZoomRange.Furthest;
		}

		// The atlas scale at which one font pixel covers half a screen pixel.
		public static float HalfPixelPerfectScale => 0.5f / Glyphs.Atlas.TexelsPerPixel;

		// Scrolling and the zoom keys move one zoom level per notch or key press.
		public static void OnGUIPrefix(CameraDriver __instance)
		{
			UpdateSizeRange(__instance);
			Event e = Event.current;
			if (e == null || !Active || Find.CurrentMap == null || (bool)preventsMotion.Invoke(__instance, null))
				return;
			int levels = 0;
			if (e.type == EventType.ScrollWheel)
			{
				levels = LevelsForScroll(e.delta.y);
				e.Use();
			}
			else if (KeyBindingDefOf.MapZoom_In.KeyDownEvent)
			{
				levels = 1;
				e.Use();
			}
			else if (KeyBindingDefOf.MapZoom_Out.KeyDownEvent)
			{
				levels = -1;
				e.Use();
			}
			if (levels != 0)
				StepZoom(__instance, levels);
		}

		// Vanilla culls map sections and dynamic things against a rect it computes from RootSize,
		// so when the snapped camera shows more than RootSize, the edges went undrawn. This is
		// CameraDriver.CurrentViewRect's own formula, with the camera's actual size and position.
		public static void ViewRectPostfix(ref CellRect __result)
		{
			if (!applied)
				return;
			Camera cam = Find.Camera;
			if (cam == null || UI.screenHeight <= 0)
				return;
			float size = cam.orthographicSize;
			float aspect = (float)UI.screenWidth / UI.screenHeight;
			Vector3 p = cam.transform.position;
			__result = new CellRect
			{
				minX = Mathf.FloorToInt(p.x - size * aspect - 1f),
				maxX = Mathf.CeilToInt(p.x + size * aspect),
				minZ = Mathf.FloorToInt(p.z - size - 1f),
				maxZ = Mathf.CeilToInt(p.z + size),
			};
		}
	}
}
