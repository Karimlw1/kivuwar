using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class GomaBuilder
{
    const float Scale = 0.25f;        // map compression (try 0.35 if streets feel tight)
    const float TileSize = 250f;
    const float HouseRadius = 4.7f;
    const float HouseSpacing = 9.3f;
    const string Out = "Assets/Models/Goma";
    const string SceneDir = "Assets/Scenes/Act02_Goma";

    class Buf
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<int> t = new List<int>();
        public void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.AddRange(new[] { i, i + 1, i + 2 });
        }
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
    }

    class Way { public long id; public List<long> refs = new List<long>(); public string highway; public bool building; }
    struct Seg { public Vector2 a, b; public float half; }

    // 0 asphalt, 1-3 walls, 4 iron roof, 5 rusty roof, 6 dirt street, 7 doors and windows
    static Dictionary<Vector2Int, Buf[]> tiles;
    static readonly List<Vector4> mapRoads = new List<Vector4>();
    static readonly List<float> mapWidths = new List<float>();

    [MenuItem("KivuVita/16 Build Goma (OSM)")]
    public static void Build()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../_design/goma_osm"));
        string[] files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.osm") : new string[0];
        if (files.Length == 0) { UnityEngine.Debug.LogError("Goma: no .osm files in " + dir); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // Read all exports (overlapping ways are kept once)
        var nodes = new Dictionary<long, Vector2>();   // x = lon, y = lat (relative to Goma)
        var ways = new Dictionary<long, Way>();
        var inv = CultureInfo.InvariantCulture;
        foreach (string file in files)
        {
            XElement root = XDocument.Load(file).Root;
            foreach (var n in root.Elements("node"))
                nodes[(long)n.Attribute("id")] = new Vector2(
                    (float)(double.Parse(n.Attribute("lon").Value, inv) - 29.2),
                    (float)(double.Parse(n.Attribute("lat").Value, inv) + 1.67));
            foreach (var e in root.Elements("way"))
            {
                var w = new Way { id = (long)e.Attribute("id") };
                foreach (var tag in e.Elements("tag"))
                {
                    string k = (string)tag.Attribute("k");
                    if (k == "highway") w.highway = (string)tag.Attribute("v");
                    if (k == "building") w.building = true;
                }
                if (w.highway == null && !w.building) continue;
                foreach (var nd in e.Elements("nd")) w.refs.Add((long)nd.Attribute("ref"));
                ways[w.id] = w;
            }
        }

        // Centre of the data
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = -min;
        foreach (var w in ways.Values)
            foreach (long r in w.refs)
                if (nodes.TryGetValue(r, out var p)) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        Vector2 mid = (min + max) / 2f;
        System.Func<Vector2, Vector2> toGame = p => new Vector2((p.x - mid.x) * 111275f, (p.y - mid.y) * 110574f) * Scale;

        tiles = new Dictionary<Vector2Int, Buf[]>();
        var roadGrid = new Dictionary<Vector2Int, List<Seg>>();
        var mainRoad = new List<Vector2>();
        mapRoads.Clear();
        mapWidths.Clear();

        // Roads: positions are compressed, widths stay real
        foreach (var w in ways.Values)
        {
            float width = RoadWidth(w.highway);
            if (width <= 0) continue;
            for (int i = 1; i < w.refs.Count; i++)
            {
                if (!nodes.TryGetValue(w.refs[i - 1], out var na) || !nodes.TryGetValue(w.refs[i], out var nb)) continue;
                Vector2 a = toGame(na), b = toGame(nb);
                int parts = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 20f));
                for (int s = 0; s < parts; s++)
                {
                    Vector2 from = Vector2.Lerp(a, b, s / (float)parts), to = Vector2.Lerp(a, b, (s + 1f) / parts);
                    AddRoad(from, to, width / 2f, roadGrid);
                    mapRoads.Add(new Vector4(from.x, from.y, to.x, to.y));
                    mapWidths.Add(width);
                    if (width >= 10) mainRoad.Add((from + to) / 2f);
                }
            }
        }

        // Houses: full size, skipped if they would touch a road or another house
        var houseGrid = new Dictionary<Vector2Int, List<Vector2>>();
        int houses = 0;
        GomaMyHouses.Plan(mapRoads, mapWidths, mainRoad);
        foreach (var w in ways.Values)
        {
            if (!w.building || w.refs.Count < 4) continue;
            Vector2 sum = Vector2.zero, first = Vector2.zero, second = Vector2.zero;
            int count = 0;
            for (int i = 0; i < w.refs.Count - 1; i++)
            {
                if (!nodes.TryGetValue(w.refs[i], out var n)) continue;
                Vector2 p = toGame(n);
                if (count == 0) first = p;
                if (count == 1) second = p;
                sum += p; count++;
            }
            if (count < 3) continue;
            Vector2 c = sum / count;
            if (OnRoad(c, roadGrid) || NearHouse(c, houseGrid) || GomaMyHouses.Near(c, 5f)) continue;
            var cell = Cell(c, 10f);
            if (!houseGrid.ContainsKey(cell)) houseGrid[cell] = new List<Vector2>();
            houseGrid[cell].Add(c);
            Vector2 edge = second - first;
            AddHouse(c, Mathf.Atan2(edge.x, edge.y) * Mathf.Rad2Deg, 1 + (int)(w.id % 3), 3f + w.id % 4 * 0.25f);
            houses++;
        }

        var homes = new List<Vector2>();
        foreach (var cellHouses in houseGrid.Values) homes.AddRange(cellHouses);
        WriteScene(toGame(min), toGame(max), mainRoad, homes,
            p => !OnRoad(p, roadGrid) && !NearHouse(p, houseGrid, 5.5f) && !GomaMyHouses.Near(p, 2f));
        UnityEngine.Debug.Log($"Goma built: {files.Length} files, {houses} houses, {tiles.Count} tiles.");
    }

    static float RoadWidth(string kind)
    {
        if (kind == null) return 0;
        switch (kind.Replace("_link", ""))
        {
            case "trunk": case "primary": return 10f;
            case "secondary": return 8f;
            case "tertiary": return 7f;
            case "residential": case "unclassified": case "living_street": return 5f;
            default: return 0;
        }
    }

    static Vector2Int Cell(Vector2 p, float size) =>
        new Vector2Int(Mathf.FloorToInt(p.x / size), Mathf.FloorToInt(p.y / size));

    static Buf[] TileAt(Vector2 p)
    {
        var key = Cell(p, TileSize);
        if (!tiles.TryGetValue(key, out var b))
        {
            tiles[key] = b = new Buf[8];
            for (int i = 0; i < b.Length; i++) b[i] = new Buf();
        }
        return b;
    }

    static Vector3 V(Vector2 p, float y) => new Vector3(p.x, y, p.y);

    static void AddRoad(Vector2 a, Vector2 b, float half, Dictionary<Vector2Int, List<Seg>> grid)
    {
        Vector2 d = (b - a).normalized;
        Vector2 right = new Vector2(d.y, -d.x) * half;
        Vector2 s = a - d * half * 0.5f, e = b + d * half * 0.5f;
        float y = half >= 5f ? 0.04f : 0.02f;
        TileAt((a + b) / 2f)[half >= 4f ? 0 : 6].Quad(V(s - right, y), V(e - right, y), V(e + right, y), V(s + right, y));

        float pad = half + HouseRadius;
        Vector2Int lo = Cell(Vector2.Min(a, b) - Vector2.one * pad, 20f);
        Vector2Int hi = Cell(Vector2.Max(a, b) + Vector2.one * pad, 20f);
        for (int x = lo.x; x <= hi.x; x++)
            for (int z = lo.y; z <= hi.y; z++)
            {
                var k = new Vector2Int(x, z);
                if (!grid.ContainsKey(k)) grid[k] = new List<Seg>();
                grid[k].Add(new Seg { a = a, b = b, half = half });
            }
    }

    static bool OnRoad(Vector2 p, Dictionary<Vector2Int, List<Seg>> grid)
    {
        if (!grid.TryGetValue(Cell(p, 20f), out var list)) return false;
        foreach (var s in list)
        {
            Vector2 ab = s.b - s.a;
            float t = Mathf.Clamp01(Vector2.Dot(p - s.a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            if (Vector2.Distance(p, s.a + ab * t) < s.half + HouseRadius) return true;
        }
        return false;
    }

    static bool NearHouse(Vector2 p, Dictionary<Vector2Int, List<Vector2>> grid, float distance = HouseSpacing)
    {
        var c = Cell(p, 10f);
        for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                if (grid.TryGetValue(c + new Vector2Int(x, z), out var list))
                    foreach (var other in list)
                        if (Vector2.Distance(p, other) < distance) return true;
        return false;
    }

    static void AddHouse(Vector2 c, float yaw, int wall, float height)
    {
        var buf = TileAt(c);
        var rot = Quaternion.Euler(0, yaw, 0);
        Vector3 o = V(c, 0), up = Vector3.up * height;
        Vector3 a = o + rot * new Vector3(-3f, 0, -3.5f), b = o + rot * new Vector3(3f, 0, -3.5f);
        Vector3 cc = o + rot * new Vector3(3f, 0, 3.5f), d = o + rot * new Vector3(-3f, 0, 3.5f);
        Vector3[] ring = { a, b, cc, d };
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = ring[i], q = ring[(i + 1) % 4];
            buf[wall].Quad(p, p + up, q + up, q);
        }

        // Pitched iron roof
        System.Func<float, float, float, Vector3> L = (x, y, z) => o + rot * new Vector3(x, y, z);
        float eave = height - 0.12f, ridge = height + 1.3f;
        Buf roof = buf[(Mathf.Abs(Mathf.RoundToInt(c.x + c.y)) % 3 == 0) ? 5 : 4];
        roof.Quad(L(-3.3f, eave, -3.8f), L(-3.3f, eave, 3.8f), L(0, ridge, 3.8f), L(0, ridge, -3.8f));
        roof.Quad(L(0, ridge, -3.8f), L(0, ridge, 3.8f), L(3.3f, eave, 3.8f), L(3.3f, eave, -3.8f));
        buf[wall].Tri(L(-3, height, -3.5f), L(0, ridge, -3.5f), L(3, height, -3.5f));
        buf[wall].Tri(L(3, height, 3.5f), L(0, ridge, 3.5f), L(-3, height, 3.5f));

        // Door and windows
        System.Action<float, float, float> front = (x, y0, y1) =>
            buf[7].Quad(L(x - 0.5f, y0, -3.52f), L(x - 0.5f, y1, -3.52f), L(x + 0.5f, y1, -3.52f), L(x + 0.5f, y0, -3.52f));
        System.Action<float> back = x =>
            buf[7].Quad(L(x + 0.5f, 1f, 3.52f), L(x + 0.5f, 2f, 3.52f), L(x - 0.5f, 2f, 3.52f), L(x - 0.5f, 1f, 3.52f));
        front(0, 0, 2.1f); front(-1.8f, 1f, 2f); front(1.8f, 1f, 2f);
        back(-1.5f); back(1.5f);
    }

    static Material Mat(string name, Color color)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { enableInstancing = true };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", 0.1f);
        AssetDatabase.CreateAsset(m, $"{Out}/{name}.mat");
        return m;
    }

    static void WriteScene(Vector2 min, Vector2 max, List<Vector2> mainRoad, List<Vector2> homes, System.Func<Vector2, bool> free)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        AssetDatabase.DeleteAsset(Out);   // only this tool's own output
        Directory.CreateDirectory(Out);
        Directory.CreateDirectory(SceneDir);
        AssetDatabase.Refresh();

        Material[] mats =
        {
            Mat("Asphalt", new Color(0.09f, 0.09f, 0.1f)),
            Mat("WallCream", new Color(0.85f, 0.76f, 0.58f)),
            Mat("WallBlue", new Color(0.45f, 0.62f, 0.72f)),
            Mat("WallWood", new Color(0.55f, 0.38f, 0.24f)),
            Mat("RoofIron", new Color(0.62f, 0.65f, 0.68f)),
            Mat("RoofRust", new Color(0.55f, 0.27f, 0.16f)),
            Mat("Dirt", new Color(0.42f, 0.35f, 0.28f)),
            Mat("Openings", new Color(0.12f, 0.08f, 0.06f))
        };

        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "Ground";
        Vector2 size = max - min, centre = (min + max) / 2f;
        ground.transform.position = V(centre, -0.5f);
        ground.transform.localScale = new Vector3(size.x + 100f, 1f, size.y + 100f);
        var soil = Mat("Ground", new Color(0.24f, 0.22f, 0.2f));
        ground.GetComponent<MeshRenderer>().sharedMaterial = soil;
        GomaDecor.Textures(mats, soil, new Vector2(size.x + 100f, size.y + 100f));
        var tileObjects = new Dictionary<Vector2Int, GameObject>();

        var root = new GameObject("Goma_Tiles");
        var list = new List<GameObject>();
        var centres = new List<Vector2>();
        foreach (var pair in tiles)
        {
            var tile = new GameObject($"Tile_{pair.Key.x}_{pair.Key.y}");
            tile.transform.SetParent(root.transform);
            for (int m = 0; m < mats.Length; m++)
            {
                Buf buf = pair.Value[m];
                if (buf.v.Count == 0) continue;
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.SetVertices(buf.v);
                mesh.SetTriangles(buf.t, 0);
                mesh.RecalculateNormals();
                // Texture coordinates in metres: one repeat every 3 m
                Vector3[] normals = mesh.normals;
                var uv = new Vector2[buf.v.Count];
                for (int i = 0; i < uv.Length; i++)
                {
                    Vector3 p = buf.v[i], n = normals[i];
                    Vector3 across = Vector3.Cross(Vector3.up, n).normalized;
                    uv[i] = (Mathf.Abs(n.y) > 0.5f ? new Vector2(p.x, p.z) : new Vector2(Vector3.Dot(p, across), p.y)) / 3f;
                }
                mesh.uv = uv;
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, $"{Out}/{tile.name}_{mats[m].name}.asset");

                var go = new GameObject(mats[m].name) { isStatic = true };
                go.transform.SetParent(tile.transform);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mats[m];
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (m >= 1 && m <= 3) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            list.Add(tile);
            tileObjects[pair.Key] = tile;
            centres.Add(((Vector2)pair.Key + Vector2.one * 0.5f) * TileSize);
        }

        GomaDecor.Props(tileObjects, TileSize, homes, free);
        GomaMyHouses.Place(tileObjects, TileSize);

        var cam = UnityEngine.Camera.main;
        cam.transform.position = new Vector3(0, 1.7f, 0);
        cam.farClipPlane = 400f;

        var sun = Object.FindFirstObjectByType<Light>();
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0);
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.None;
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.6f, 0.62f, 0.66f);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 150f;
        RenderSettings.fogEndDistance = 350f;
        RenderSettings.fogColor = new Color(0.62f, 0.65f, 0.68f);

        var streamer = new GameObject("GomaStreamer").AddComponent<GomaStreamer>();
        streamer.tiles = list.ToArray();
        streamer.centres = centres.ToArray();
        streamer.tileSize = TileSize;
        streamer.target = cam.transform;

        var pauseMap = streamer.gameObject.AddComponent<GomaPauseMap>();
        pauseMap.roads = mapRoads.ToArray();
        pauseMap.widths = mapWidths.ToArray();
        pauseMap.min = min;
        pauseMap.max = max;

        // District names, placed from the Goma_Map_NSG picture (pixel position, 0.786 game metres per pixel,
        // measured from its bottom-right corner, which is the south-east corner of the data)
        var districts = new (string name, float px, float py)[]
        {
            ("NDOSHO", 615, 160), ("KYESHERO", 135, 473), ("TERMINUS", 915, 413), ("HIMBI", 700, 780),
            ("KATOYI", 1370, 320), ("MABANGA NORD", 1860, 657), ("MABANGA SUD", 1755, 895),
            ("MURARA", 2180, 978), ("KAHEMBE", 2230, 1283), ("KARISIMBI", 2140, 535)
        };
        pauseMap.names = districts.Select(d => d.name).ToArray();
        pauseMap.namePos = districts.Select(d => new Vector2(max.x - (2391 - d.px) * 0.786f, min.y + (1540 - d.py) * 0.786f)).ToArray();

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, SceneDir + "/Goma.unity");
        GomaPlayerSetup.Add(scene, streamer, mainRoad);
        EditorSceneManager.SaveScene(scene);
    }
}