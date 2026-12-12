using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using KivuVita.Cameras;
using KivuVita.Player;
using KivuVita.Vehicles;

// Called by GomaBuilder (menu 16). Takes Lwano from the Sake scene; Sake is closed without saving.
public static class GomaPlayerSetup
{
    const string SakePath = "Assets/Scenes/Act01_Sake/Sake_TestArea.unity";
    const string CarsFolder = "Assets/Prefabs/Props/Cars";

    public static void Add(Scene goma, GomaStreamer streamer, List<Vector2> mainRoad)
    {
        // Start near the north-west end of RN2 (Ndosho side)
        var points = mainRoad.OrderByDescending(p => p.y).ToList();
        Vector2 start = Vector2.zero, dir = new Vector2(0.75f, -0.66f);
        if (points.Count > 8)
        {
            start = points[3];
            dir = (points[8] - points[3]).normalized;
        }
        Vector3 forward = new Vector3(dir.x, 0, dir.y);
        Vector3 side = new Vector3(dir.y, 0, -dir.x) * 3.5f;
        Vector3 origin = new Vector3(start.x, 0.1f, start.y);
        Quaternion heading = Quaternion.LookRotation(forward);

        Scene sake = EditorSceneManager.OpenScene(SakePath, OpenSceneMode.Additive);
        GameObject[] roots = sake.GetRootGameObjects();
        PlayerMotor motor = roots.Select(r => r.GetComponentInChildren<PlayerMotor>(true)).FirstOrDefault(m => m != null);
        CameraModeController cam = roots.Select(r => r.GetComponentInChildren<CameraModeController>(true)).FirstOrDefault(c => c != null);
        if (motor == null || cam == null)
        {
            EditorSceneManager.CloseScene(sake, true);
            UnityEngine.Debug.LogError("Goma: Lwano or his camera not found in the Sake scene.");
            return;
        }

        // Screen UI (HUD, prompts, event system)
        var moving = roots.Where(r =>
            r.GetComponentsInChildren<Renderer>(true).Length == 0 &&
            (r.GetComponentInChildren<EventSystem>(true) != null ||
             r.GetComponentsInChildren<Canvas>(true).Any(c => c.renderMode != RenderMode.WorldSpace))).ToList();

        foreach (var go in new[] { motor.gameObject, cam.gameObject })
        {
            go.transform.SetParent(null, true);
            if (!moving.Contains(go)) moving.Add(go);
        }

        GameObject testCamera = streamer.target.gameObject;
        foreach (var go in moving) SceneManager.MoveGameObjectToScene(go, goma);
        Object.DestroyImmediate(testCamera);
        EditorSceneManager.CloseScene(sake, true);

        motor.gameObject.SetActive(true);
        motor.transform.SetPositionAndRotation(origin + side, heading);
        cam.transform.position = origin + side + Vector3.up * 1.7f - forward * 3f;
        cam.GetComponent<Camera>().farClipPlane = 400f;
        streamer.target = motor.transform;
        streamer.testFly = false;

        AddCars(goma, origin + side, forward, heading);
    }

    static void AddCars(Scene goma, Vector3 basePos, Vector3 forward, Quaternion heading)
    {
        if (!AssetDatabase.IsValidFolder(CarsFolder)) { UnityEngine.Debug.LogWarning("Goma: no folder " + CarsFolder); return; }
        var cars = AssetDatabase.FindAssets("t:Prefab", new[] { CarsFolder })
            .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(p => p != null && p.GetComponent<CarController>() != null)
            .OrderByDescending(p => p.name.ToLower().Contains("uaz") || p.name.ToLower().Contains("moto"))
            .Take(5).ToList();

        for (int i = 0; i < cars.Count; i++)
        {
            var car = (GameObject)PrefabUtility.InstantiatePrefab(cars[i], goma);
            car.transform.SetPositionAndRotation(basePos + forward * (6f + i * 8f), heading);
        }
        UnityEngine.Debug.Log($"Goma: Lwano added with {cars.Count} cars.");
    }
}
