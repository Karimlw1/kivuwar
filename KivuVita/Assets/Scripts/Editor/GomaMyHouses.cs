using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Places your own compounds along the streets, gate facing the road.
public static class GomaMyHouses
{
    const string Folder = "Assets/Models/MyHouses_Unity/";
    const string PackFolder = "Assets/Models/MyHouses_Pack/";
    public struct Spot { public GameObject prefab; public Vector2 pos; public float yaw, radius; }
    public static readonly List<Spot> Spots = new List<Spot>();

    public static void Plan(List<Vector4> roads, List<float> widths, List<Vector2> mainRoad, int total = 80, int mainShare = 30)
    {
        Spots.Clear();
        var names = new[] { "Kiosk", "Compound_1", "Compound_2", "Compound_3", "Compound_4", "Compound_5", "Compound_6" };
        var loaded = names.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>(Folder + n + ".obj")).ToList();
        if (loaded.Any(p => p == null)) { UnityEngine.Debug.LogWarning("Goma: your houses were not found in " + Folder); return; }
        var kiosk = loaded[0];
        var compounds = loaded.Skip(1).ToList();
        var shops = new List<GameObject>();
        var homes = new List<GameObject>();
        if (System.IO.Directory.Exists(PackFolder))
            foreach (var f in System.IO.Directory.GetFiles(PackFolder, "*.obj"))
            {
                var g = AssetDatabase.LoadAssetAtPath<GameObject>(f.Replace('\\', '/'));
                if (g == null) continue;
                (g.name.StartsWith("Shop") || g.name == "TwoStorey_Flat" ? shops : homes).Add(g);
            }
        if (shops.Count == 0) shops.Add(kiosk);

        Vector2 start = mainRoad.Count > 0 ? mainRoad.OrderByDescending(p => p.y).First() : Vector2.zero;
        var rng = new System.Random(7);
        System.Func<float, IEnumerable<int>> order = (maxWidth) => Enumerable.Range(0, roads.Count)
            .Where(i => maxWidth < 0 ? widths[i] >= 10f : widths[i] < maxWidth)
            .Select(i => new { i, key = rng.NextDouble() + (Vector2.Distance(new Vector2(roads[i].x, roads[i].y), start) < 120f ? 0 : 1) })
            .OrderBy(x => x.key).Select(x => x.i);
        System.Func<List<GameObject>, GameObject> pick = l => l[rng.Next(l.Count)];

        // 1. Main road: mostly boutiques, a few compounds
        int tries = 0, placedMain = 0;
        foreach (int i in order(-1))
        {
            if (Spots.Count >= mainShare || tries++ > 4000) break;
            var prefab = placedMain == 0 ? kiosk : (rng.NextDouble() < 0.8 ? pick(shops) : pick(compounds));
            if (TryPlace(prefab, i, roads, widths, rng)) placedMain++;
        }
        // 2. Neighbourhoods: mostly walled compounds, some other houses
        tries = 0;
        foreach (int i in order(10f))
        {
            if (Spots.Count >= total || tries++ > 6000) break;
            TryPlace(rng.NextDouble() < 0.4 ? pick(compounds) : pick(homes.Count > 0 ? homes : compounds), i, roads, widths, rng);
        }
        UnityEngine.Debug.Log($"Goma: {Spots.Count} of your houses planned.");
    }

    static bool TryPlace(GameObject prefab, int i, List<Vector4> roads, List<float> widths, System.Random rng)
    {
        Bounds b = Measure(prefab);
        float depth = b.extents.x, front = b.extents.z;
        Vector2 a = new Vector2(roads[i].x, roads[i].y), c = new Vector2(roads[i].z, roads[i].w);
        Vector2 along = (c - a).normalized;
        Vector2 side = new Vector2(along.y, -along.x) * (rng.Next(2) == 0 ? 1 : -1);
        Vector2 pos = (a + c) / 2f + side * (widths[i] / 2f + depth + 0.7f);

        float radius = (depth + front) / 2f;
        if (Spots.Any(s => Vector2.Distance(s.pos, pos) < s.radius + radius)) return false;
        var points = new[] { pos, pos + side * depth + along * front, pos + side * depth - along * front,
                             pos - side * depth + along * front, pos - side * depth - along * front };
        if (points.Any(p => OnRoad(p, roads, widths))) return false;

        // The gate is on the model's -X side
        float yaw = Vector3.SignedAngle(Vector3.left, new Vector3(-side.x, 0, -side.y), Vector3.up);
        Spots.Add(new Spot { prefab = prefab, pos = pos, yaw = yaw, radius = radius });
        return true;
    }

    public static bool Near(Vector2 p, float margin) => Spots.Exists(s => Vector2.Distance(s.pos, p) < s.radius + margin);

    public static void Place(Dictionary<Vector2Int, GameObject> tiles, float tileSize)
    {
        int placed = 0;
        var mats = Materials(Folder, "myhouses.mtl");
        foreach (var pair in Materials(PackFolder, "mypack.mtl")) mats[pair.Key] = pair.Value;
        foreach (var s in Spots)
        {
            var key = new Vector2Int(Mathf.FloorToInt(s.pos.x / tileSize), Mathf.FloorToInt(s.pos.y / tileSize));
            if (!tiles.TryGetValue(key, out var tile)) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(s.prefab, tile.transform);
            go.transform.SetPositionAndRotation(new Vector3(s.pos.x, 0.01f, s.pos.y), Quaternion.Euler(0, s.yaw, 0));
            foreach (var f in go.GetComponentsInChildren<MeshFilter>())
                f.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
            var renderers = go.GetComponentsInChildren<Renderer>();
            foreach (var r in renderers)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i] != null && mats.TryGetValue(slots[i].name, out var m)) slots[i] = m;
                r.sharedMaterials = slots;
            }
            // Heavy models (compounds) disappear sooner than light ones
            int tris = go.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh.triangles.Length / 3);
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(tris > 15000 ? 0.12f : 0.05f, renderers) });
            lod.RecalculateBounds();
            placed++;
        }
        UnityEngine.Debug.Log($"Goma: {placed} of your houses placed.");
    }

    // Unity's OBJ import left the houses white, so build the materials from the .mtl file
    static Dictionary<string, Material> Materials(string folder, string mtlName)
    {
        var result = new Dictionary<string, Material>();
        string file = folder + mtlName;
        if (!System.IO.File.Exists(file)) return result;
        Material current = null;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (string line in System.IO.File.ReadAllLines(file))
        {
            string[] part = line.Trim().Split(' ');
            if (part[0] == "newmtl")
            {
                current = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                current.SetFloat("_Smoothness", 0.05f);
                current.SetFloat("_Cull", 0f);
                AssetDatabase.CreateAsset(current, $"Assets/Models/Goma/{part[1]}.mat");
                result[part[1]] = current;
            }
            else if (current != null && part[0] == "Kd")
                current.SetColor("_BaseColor", new Color(float.Parse(part[1], inv), float.Parse(part[2], inv), float.Parse(part[3], inv)));
            else if (current != null && part[0] == "map_Kd")
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + part[1]);
                if (tex == null) UnityEngine.Debug.LogWarning("Goma: missing house texture " + part[1]);
                else current.SetTexture("_BaseMap", tex);
            }
        }
        foreach (var m in result.Values) EditorUtility.SetDirty(m);
        return result;
    }

    static Bounds Measure(GameObject prefab)
    {
        var filters = prefab.GetComponentsInChildren<MeshFilter>();
        Bounds b = filters[0].sharedMesh.bounds;
        foreach (var f in filters) b.Encapsulate(f.sharedMesh.bounds);
        return b;
    }

    static bool OnRoad(Vector2 p, List<Vector4> roads, List<float> widths)
    {
        for (int i = 0; i < roads.Count; i++)
        {
            Vector2 a = new Vector2(roads[i].x, roads[i].y), ab = new Vector2(roads[i].z, roads[i].w) - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            if ((p - a - ab * t).sqrMagnitude < Mathf.Pow(widths[i] / 2f + 0.3f, 2)) return true;
        }
        return false;
    }
}