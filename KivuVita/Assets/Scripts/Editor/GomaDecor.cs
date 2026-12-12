using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

// Called by GomaBuilder: reuses the textures and prop prefabs already made for Sake.
public static class GomaDecor
{
    public static void Textures(Material[] mats, Material ground, Vector2 groundSize)
    {
        // order: 0 asphalt, 1-3 walls, 4 iron roof, 5 rusty roof, 6 dirt, 7 openings
        Apply(mats[1], "PaintedPlaster010", new Color(1f, 0.9f, 0.7f));
        Apply(mats[2], "PaintedPlaster010", new Color(0.65f, 0.82f, 0.95f));
        Apply(mats[3], "Concrete044D", new Color(0.85f, 0.83f, 0.8f));
        Apply(mats[6], "Ground031", new Color(0.95f, 0.85f, 0.75f));
        Apply(ground, "Ground106", new Color(0.55f, 0.52f, 0.5f));   // dark volcanic soil
        ground.SetTextureScale("_BaseMap", groundSize / 3f);
        EditorUtility.SetDirty(ground);
    }

    static void Apply(Material m, string set, Color tint)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/AmbientCG/{set}/{set}_Color.jpg");
        if (tex == null) { UnityEngine.Debug.LogWarning("Goma: texture not found " + set); return; }
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", tint);
        EditorUtility.SetDirty(m);
    }

    public static void Props(Dictionary<Vector2Int, GameObject> tiles, float tileSize, List<Vector2> homes, Func<Vector2, bool> free)
    {
        var rng = new Random(243);
        // prefab, how many
        var wanted = new (string name, int count)[]
        {
            ("RustyCar_A", 8), ("RustyCar_B", 8), ("CoconutPalm", 60), ("Vine", 50),
            ("Quern", 20), ("Stone", 120), ("RustyCan", 80)
        };
        var used = new List<Vector2>();
        int total = 0;
        foreach (var (name, count) in wanted)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Props/{name}.prefab");
            if (prefab == null) { UnityEngine.Debug.LogWarning("Goma: prop not found " + name); continue; }

            int placed = 0;
            for (int tries = 0; tries < count * 30 && placed < count && homes.Count > 0; tries++)
            {
                Vector2 home = homes[rng.Next(homes.Count)];
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                Vector2 p = home + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 7f;
                if (!free(p) || used.Exists(u => Vector2.Distance(u, p) < 5f)) continue;
                var key = new Vector2Int(Mathf.FloorToInt(p.x / tileSize), Mathf.FloorToInt(p.y / tileSize));
                if (!tiles.TryGetValue(key, out var tile)) continue;

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, tile.transform);
                go.transform.position = new Vector3(p.x, 0, p.y);
                go.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0) * prefab.transform.rotation;

                // No shadows, and hidden when small on screen (saves FPS)
                var renderers = go.GetComponentsInChildren<Renderer>();
                foreach (var r in renderers) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (go.GetComponentInChildren<LODGroup>() == null)
                {
                    var lod = go.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(0.04f, renderers) });
                    lod.RecalculateBounds();
                }
                used.Add(p);
                placed++;
            }
            total += placed;
        }
        UnityEngine.Debug.Log($"Goma: {total} props placed.");
    }
}
