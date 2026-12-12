using UnityEngine;

// Full map with Lwano's arrow, shown while the game is paused (Esc).
[RequireComponent(typeof(GomaStreamer))]
public class GomaPauseMap : MonoBehaviour
{
    public Vector4[] roads;      // ax, az, bx, bz
    public float[] widths;
    public Vector2 min, max;     // world area covered by the map
    public string[] names;       // district names and where they sit (x, z)
    public Vector2[] namePos;
    GUIStyle label;

    Texture2D map, arrow;
    GomaStreamer streamer;

    void Start()
    {
        streamer = GetComponent<GomaStreamer>();
        DrawMap();
        DrawArrow();
    }

    void DrawMap()
    {
        const int w = 1024;
        Vector2 size = max - min;
        float scale = w / size.x;
        int h = Mathf.CeilToInt(size.y * scale);
        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(13, 14, 16, 245);

        // Streets first, RN2 and main roads on top
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < roads.Length; i++)
            {
                bool main = widths[i] >= 10f;
                if (main != (pass == 1)) continue;
                Color32 colour = main ? new Color32(215, 25, 32, 255) : new Color32(125, 125, 130, 255);
                int radius = main ? 3 : 1;
                Vector2 a = (new Vector2(roads[i].x, roads[i].y) - min) * scale;
                Vector2 b = (new Vector2(roads[i].z, roads[i].w) - min) * scale;
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b)));
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                    for (int dx = -radius; dx <= radius; dx++)
                        for (int dy = -radius; dy <= radius; dy++)
                        {
                            int x = (int)p.x + dx, y = (int)p.y + dy;
                            if (x >= 0 && y >= 0 && x < w && y < h) px[y * w + x] = colour;
                        }
                }
            }

        map = new Texture2D(w, h, TextureFormat.RGBA32, false);
        map.SetPixels32(px);
        map.Apply();
    }

    void DrawArrow()
    {
        arrow = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        for (int x = 0; x < 32; x++)
            for (int y = 0; y < 32; y++)
            {
                float d = Mathf.Abs(x - 15.5f);
                bool inside = y >= 3 && d <= (31 - y) * 0.45f && y >= 11 - d * 0.7f;
                arrow.SetPixel(x, y, inside ? Color.white : Color.clear);
            }
        arrow.Apply();
    }

    void OnGUI()
    {
        if (Time.timeScale > 0f || map == null || streamer.target == null) return;

        // Right of the pause menu
        var area = new Rect(Screen.width * 0.34f, Screen.height * 0.1f, Screen.width * 0.63f, Screen.height * 0.8f);
        float fit = Mathf.Min(area.width / map.width, area.height / map.height);
        var r = new Rect(0, 0, map.width * fit, map.height * fit) { center = area.center };
        GUI.DrawTexture(r, map);
        GUI.Label(new Rect(r.x + 10, r.y + 8, 200, 25), "GOMA");

        if (label == null)
            label = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        for (int i = 0; names != null && i < names.Length; i++)
        {
            var c = new Vector2(r.x + Mathf.InverseLerp(min.x, max.x, namePos[i].x) * r.width,
                                r.yMax - Mathf.InverseLerp(min.y, max.y, namePos[i].y) * r.height);
            var box = new Rect(c.x - 80, c.y - 10, 160, 20);
            label.normal.textColor = Color.black;
            GUI.Label(new Rect(box.x + 1, box.y + 1, box.width, box.height), names[i], label);
            label.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
            GUI.Label(box, names[i], label);
        }

        Vector3 pos = streamer.target.position;
        float u = Mathf.InverseLerp(min.x, max.x, pos.x);
        float v = Mathf.InverseLerp(min.y, max.y, pos.z);
        var at = new Vector2(r.x + u * r.width, r.yMax - v * r.height);

        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(streamer.target.eulerAngles.y, at);
        GUI.DrawTexture(new Rect(at.x - 12, at.y - 12, 24, 24), arrow);
        GUI.matrix = old;
    }
}