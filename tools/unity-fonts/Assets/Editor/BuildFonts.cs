using System.IO;
using UnityEditor;
using UnityEngine;

// Builds the UI font AssetBundle (tools/unity-fonts/build.sh runs this in batch mode).
// fonts.json, written by tools/make_glyphs.py, lists each font: its asset name, size, and
// rendering; build.sh copies each source TTF to Assets/Fonts/<asset>.ttf first.
public static class BuildFonts
{
	[System.Serializable]
	private class FontEntry
	{
		public string asset;
		public string source;
		public int size;
		public string rendering;
	}

	[System.Serializable]
	private class FontList
	{
		public FontEntry[] fonts;
	}

	public const string BundleName = "asciiworld_fonts";

	public static void Build()
	{
		var list = JsonUtility.FromJson<FontList>(File.ReadAllText("fonts.json"));
		foreach (FontEntry f in list.fonts)
		{
			string path = "Assets/Fonts/" + f.asset + ".ttf";
			AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
			var importer = (TrueTypeFontImporter)AssetImporter.GetAtPath(path);
			importer.fontSize = f.size;
			importer.fontTextureCase = FontTextureCase.Dynamic;
			importer.includeFontData = true;
			importer.characterPadding = 1;
			importer.fontRenderingMode = f.rendering == "raster" ? FontRenderingMode.HintedRaster : FontRenderingMode.Smooth;
			importer.assetBundleName = BundleName;
			importer.SaveAndReimport();
		}
		// One bundle per platform; RimWorld 1.6 loads the one with its platform's suffix
		// (ModAssetBundlesHandler), and 1.7 reads any of them.
		foreach ((string dir, BuildTarget target) in new[] { ("linux", BuildTarget.StandaloneLinux64), ("win", BuildTarget.StandaloneWindows64), ("mac", BuildTarget.StandaloneOSX) })
		{
			string output = Path.Combine("Build", dir);
			Directory.CreateDirectory(output);
			BuildPipeline.BuildAssetBundles(output, BuildAssetBundleOptions.ChunkBasedCompression, target);
			Debug.Log("ASCIIWorld fonts: built " + Path.Combine(output, BundleName));
		}
	}
}
