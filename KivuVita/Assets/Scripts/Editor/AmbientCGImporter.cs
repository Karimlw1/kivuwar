using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 7. Import Textures (ambientCG). Unpacks every ambientCG "1K-JPG" zip found in
    /// kivuwar/_textures into Assets/Textures/AmbientCG/&lt;name&gt;/ (only the colour and normal maps are kept,
    /// to stay light), then rebuilds the town so the materials pick them up.
    /// </summary>
    public static class AmbientCGImporter
    {
        private const string Target = "Assets/Textures/AmbientCG";

        [MenuItem("KivuVita/7. Import Textures (ambientCG)", priority = 7)]
        public static void ImportFromMenu()
        {
            string source = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "_textures"));
            if (!Directory.Exists(source))
            {
                EditorUtility.DisplayDialog("Textures", "Put the ambientCG .zip files in:\n" + source, "OK");
                return;
            }
            int count = 0;
            foreach (string zip in Directory.GetFiles(source, "*.zip"))
            {
                string id = Path.GetFileNameWithoutExtension(zip).Replace("_1K-JPG", "").Replace("_2K-JPG", "");
                string folder = Path.Combine(Target, id);
                Directory.CreateDirectory(folder);
                using (ZipArchive archive = ZipFile.OpenRead(zip))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string n = entry.Name;
                        string kind = n.Contains("_Color.") ? "Color" : n.Contains("_NormalGL.") ? "NormalGL" : null;
                        if (kind == null) continue;
                        entry.ExtractToFile(Path.Combine(folder, $"{id}_{kind}.jpg"), true);
                    }
                }
                count++;
            }
            AssetDatabase.Refresh();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Target }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                bool normal = path.EndsWith("_NormalGL.jpg");
                bool changed = false;
                if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
                if (imp.maxTextureSize != 1024) { imp.maxTextureSize = 1024; changed = true; }
                if (changed) imp.SaveAndReimport();
            }
            Debug.Log($"[KivuVita] Imported {count} ambientCG texture sets.");
            if (EditorUtility.DisplayDialog("Textures", $"Imported {count} texture sets. Rebuild the town now so they are used?", "Rebuild", "Later"))
                SakeTownBuilder.RebuildFromMenu();
        }
    }
}
