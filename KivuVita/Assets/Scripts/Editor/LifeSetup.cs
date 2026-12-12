using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using KivuVita.Life;
using KivuVita.NPC;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Town life: every plank house gets a door Lwano can use, townspeople get a home and a daily routine,
    /// and a house interior (a copy of Jeanbeck's room, under the ground) is prepared with its own NavMesh.
    /// Called by CombatSetup (so KivuVita > 10 and 13 both run it).
    /// </summary>
    public static class LifeSetup
    {
        public static string SetUpOpenScene(GameObject npcs)
        {
            string interior = BuildInterior();
            // Ceilings and roofs get colliders, so the camera stays inside a room.
            int ceilings = 0;
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string n = t.name;
                if (!(n == "Ceiling" || n.StartsWith("Roof") || n.Contains("Roof_Sheet") || n.StartsWith("Gable"))) continue;
                if (t.GetComponent<Collider>() != null || t.GetComponent<MeshFilter>() == null) continue;
                t.gameObject.AddComponent<BoxCollider>();
                // Never part of the walkable ground (no people on roofs).
                var mod = t.gameObject.GetComponent<NavMeshModifier>() ?? t.gameObject.AddComponent<NavMeshModifier>();
                mod.ignoreFromBuild = true;
                ceilings++;
            }

            // ---- houses
            var houses = new List<HomeDoor>();
            int seats = 0;
            Random.State saved = Random.state; Random.InitState(31);
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t == null) continue;   // an old seat removed earlier in this loop
                if (!t.name.StartsWith("Shack_") || t.parent == null || t.parent.name.StartsWith("Shack_")) continue;
                foreach (var old in t.GetComponents<HomeDoor>()) Object.DestroyImmediate(old);
                Transform door = t.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(c => c.name.Contains("Door") && !c.name.Contains("Frame") && !c.name.Contains("Lintel"));
                Vector3 d = door != null ? door.position : t.position;
                Vector3 point = new Vector3(d.x, t.position.y, d.z) - t.forward * 0.7f;
                if (UnityEngine.AI.NavMesh.SamplePosition(point, out UnityEngine.AI.NavMeshHit hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) point = hit.position;
                HomeDoor hd = t.gameObject.AddComponent<HomeDoor>();
                hd.Setup(point, t.eulerAngles.y, false);
                houses.Add(hd);
                // A rock or a stool by the door, facing the street.
                Transform oldSeat = t.Find("Seat");
                if (oldSeat != null) Object.DestroyImmediate(oldSeat.gameObject);
                if (Random.value < 0.5f) { MakeSeat(t, point + t.right * (Random.value < 0.5f ? 1.3f : -1.3f) - t.forward * 0.1f, -t.forward); seats++; }
            }

            // ---- residents
            int residents = 0;
            if (houses.Count > 0)
            {
                Transform town = npcs.transform.Find("Townsfolk");
                var count = new Dictionary<HomeDoor, int>();
                foreach (NpcAgent a in (town != null ? town : npcs.transform).GetComponentsInChildren<NpcAgent>(true))
                {
                    if (!(a.name.StartsWith("Man_") || a.name.StartsWith("Woman_"))) continue;
                    foreach (var old in a.GetComponents<NpcLife>()) Object.DestroyImmediate(old);
                    Vector3 p = a.transform.position;
                    HomeDoor home = houses.Where(h => !count.ContainsKey(h) || count[h] < 4)
                                          .OrderBy(h => (h.DoorPoint - p).sqrMagnitude + Random.Range(0f, 400f)).FirstOrDefault();
                    if (home == null) continue;
                    count[home] = count.TryGetValue(home, out int c) ? c + 1 : 1;
                    NpcLife life = a.gameObject.AddComponent<NpcLife>();
                    bool woman = a.name.StartsWith("Woman_");
                    life.Setup(home, p, (woman && Random.value < 0.35f) || Random.value < 0.08f, Random.Range(5f, 6.5f), Random.Range(20.5f, 22.5f));
                    home.AddResident(life);
                    a.GoesInside = false;              // LifeDirector sends them in, at their own door
                    EditorUtility.SetDirty(life); EditorUtility.SetDirty(home); EditorUtility.SetDirty(a);
                    residents++;
                }
            }
            if (npcs.GetComponent<LifeDirector>() == null) npcs.AddComponent<LifeDirector>();
            Random.state = saved;
            return $"{houses.Count} houses can be entered (E at the door), {residents} people live in them, {seats} seats by the doors, {ceilings} ceilings and roofs solid for the camera. {interior}";
        }

        /// <summary>A copy of Jeanbeck's room, 200 m under the town, used as the inside of every house.</summary>
        private static string BuildInterior()
        {
            GameObject old = GameObject.Find("Home_Interior");
            if (old != null) Object.DestroyImmediate(old);
            GameObject src = GameObject.Find("House_Jeanbeck");
            if (src == null) return "No house interior (House_Jeanbeck missing: run KivuVita > 6).";
            GameObject room = Object.Instantiate(src);
            room.name = "Home_Interior";
            room.transform.SetPositionAndRotation(new Vector3(0f, -200f, 0f), Quaternion.identity);
            foreach (Transform t in room.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
            room.AddComponent<HomeInterior>();

            // The doorway: an invisible wall with "Leave the house" on it, and darkness behind.
            var exit = new GameObject("Exit_Door");
            exit.transform.SetParent(room.transform, false);
            exit.transform.localPosition = new Vector3(0f, 1f, -0.06f);
            var col = exit.AddComponent<BoxCollider>();
            col.size = new Vector3(1.05f, 2.1f, 0.12f);
            exit.AddComponent<HomeDoor>().Setup(Vector3.zero, 0f, true);
            var dark = GameObject.CreatePrimitive(PrimitiveType.Cube);
            dark.name = "Night_Outside";
            dark.transform.SetParent(room.transform, false);
            dark.transform.localPosition = new Vector3(0f, 1.2f, -1.5f);
            dark.transform.localScale = new Vector3(4f, 3.5f, 0.1f);
            Object.DestroyImmediate(dark.GetComponent<Collider>());
            dark.GetComponent<Renderer>().sharedMaterial = BlackMaterial();

            // Its own walkable floor for the people inside.
            NavMeshSurface surf = room.AddComponent<NavMeshSurface>();
            surf.collectObjects = CollectObjects.Children;
            surf.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surf.BuildNavMesh();
            if (surf.navMeshData == null) return "Interior NavMesh failed.";
            Scene scene = SceneManager.GetActiveScene();
            string dir = Path.Combine(Path.GetDirectoryName(scene.path) ?? "Assets", scene.name).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Path.GetDirectoryName(dir).Replace('\\', '/'), Path.GetFileName(dir));
            string path = dir + "/NavMesh-HomeInterior.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surf.navMeshData, path);
            return "House interior ready.";
        }

        private static Material FindMat(string word)
        {
            foreach (string g in AssetDatabase.FindAssets(word + " t:Material"))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                if (m != null) return m;
            }
            return null;
        }

        private static void MakeSeat(Transform house, Vector3 at, Vector3 facing)
        {
            bool rock = Random.value < 0.55f;
            var seat = GameObject.CreatePrimitive(rock ? PrimitiveType.Sphere : PrimitiveType.Cylinder);
            seat.name = "Seat";
            seat.transform.SetParent(house, true);
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out UnityEngine.AI.NavMeshHit hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) at = hit.position;
            Transform body = seat.transform;
            // The Seat component sits on an empty at ground level; the visible rock/stool is its child.
            var root = new GameObject("Seat");
            root.transform.SetParent(house, true);
            root.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing));
            body.SetParent(root.transform, false);
            body.name = rock ? "Rock" : "Stool";
            if (rock) { body.localPosition = new Vector3(0f, 0.17f, -0.05f); body.localScale = new Vector3(0.62f, 0.5f, 0.55f); body.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f); }
            else { body.localPosition = new Vector3(0f, 0.21f, -0.05f); body.localScale = new Vector3(0.36f, 0.21f, 0.36f); }
            Material m = rock ? (FindMat("Rock") ?? FindMat("Stone")) : (FindMat("Wood") ?? FindMat("Plank"));
            if (m != null) body.GetComponent<Renderer>().sharedMaterial = m;
            root.AddComponent<Seat>();
        }

        private static Material BlackMaterial()
        {
            const string path = "Assets/Materials/Interior_Night.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", new Color(0.01f, 0.012f, 0.02f));
            if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}

