using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using KivuVita.Audio;
using KivuVita.Environment;
using KivuVita.Player;
using KivuVita.World;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 8. Set Up Sound. Wires every sound in Assets/Audio into the open scene:
    /// ambience (night/day/wind), distant war events, the river, street-lamp hum, footsteps, doors, the light
    /// switch, the flashlight, pickups, map and inventory. New clips dropped in those folders are picked up
    /// next time (Events: names with Gunshot / Gunfire / Crowd / Dog; Footsteps: Grass / Wood / Concrete or any).
    /// </summary>
    public static class SoundSetup
    {
        private const string Root = "Assets/Audio";

        [MenuItem("KivuVita/8. Set Up Sound", priority = 8)]
        public static void SetUpFromMenu()
        {
            string report = SetUpOpenScene();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("Sound", report, "OK");
        }

        public static string SetUpOpenScene()
        {
            ConfigureImports();
            var log = new List<string>();

            GameObject old = GameObject.Find("Audio");
            if (old != null) Object.DestroyImmediate(old);
            var audioRoot = new GameObject("Audio");

            var amb = audioRoot.AddComponent<AmbienceController>();
            var so = new SerializedObject(amb);
            so.FindProperty("nightBed").objectReferenceValue = Clip("Ambience/Night_Bed");
            so.FindProperty("crickets").objectReferenceValue = Clip("Ambience/Crickets");
            so.FindProperty("insects").objectReferenceValue = Clip("Ambience/Insects");
            so.FindProperty("wind").objectReferenceValue = Clip("Ambience/Wind_Trees");
            so.FindProperty("dayNature").objectReferenceValue = Clip("Ambience/Day_Nature");
            so.ApplyModifiedPropertiesWithoutUndo();

            var events = audioRoot.AddComponent<DistantEvents>();
            so = new SerializedObject(events);
            SetArray(so, "singleShots", Clips("Events", "Gunshot"));
            SetArray(so, "bursts", Clips("Events", "Gunfire", "Burst"));
            SetArray(so, "crowd", Clips("Events", "Crowd", "Shout", "Panic", "Scream"));
            SetArray(so, "dogs", Clips("Events", "Dog", "Bark"));
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Add($"Distant events: {Clips("Events", "Gunshot").Length} shots, {Clips("Events", "Gunfire", "Burst").Length} bursts, " +
                    $"{Clips("Events", "Crowd", "Shout", "Panic", "Scream").Length} crowd, {Clips("Events", "Dog", "Bark").Length} dogs");

            // River: a row of 3D sources along the water.
            AudioClip river = Clip("Ambience/River");
            Transform riverRoot = new GameObject("River_Sounds").transform;
            riverRoot.SetParent(audioRoot.transform, false);
            for (float x = -48f; x <= 48f; x += 16f)
            {
                var go = new GameObject("River_Source");
                go.transform.SetParent(riverRoot, false);
                go.transform.position = new Vector3(x, -0.5f, -68f + 3f * Mathf.Sin(x / 25f));
                Loop3D(go, river, 0.55f, 4f, 40f);
            }

            // Street lamps hum while lit.
            AudioClip humClip = Clip("Ambience/Lamp_Hum");
            int lamps = 0;
            foreach (NightOnlyLight lamp in Object.FindObjectsByType<NightOnlyLight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                AudioSource hum = GetOrAdd<AudioSource>(lamp.gameObject);
                Loop3D(lamp.gameObject, humClip, 0.18f, 0.5f, 7f, hum);
                hum.playOnAwake = false;
                var lso = new SerializedObject(lamp);
                lso.FindProperty("hum").objectReferenceValue = hum;
                lso.ApplyModifiedPropertiesWithoutUndo();
                lamps++;
            }

            // Doors, light switch, flashlight.
            AudioClip creak = Clip("Sfx/Door_Creak"), shut = Clip("Sfx/Door_Shut"), sw = Clip("Sfx/Light_Switch"), click = Clip("Sfx/Flashlight_Click");
            int doors = 0;
            foreach (Door door in Object.FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                AudioSource s = OneShot3D(door.gameObject, 1f, 12f);
                var dso = new SerializedObject(door);
                dso.FindProperty("audioSource").objectReferenceValue = s;
                dso.FindProperty("openClip").objectReferenceValue = creak;
                dso.FindProperty("closeClip").objectReferenceValue = shut;
                dso.FindProperty("lockedClip").objectReferenceValue = shut;
                dso.ApplyModifiedPropertiesWithoutUndo();
                doors++;
            }
            foreach (LightSwitch ls in Object.FindObjectsByType<LightSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                AudioSource s = OneShot3D(ls.gameObject, 0.5f, 6f);
                var lso = new SerializedObject(ls);
                lso.FindProperty("audioSource").objectReferenceValue = s;
                lso.FindProperty("clickClip").objectReferenceValue = sw;
                lso.ApplyModifiedPropertiesWithoutUndo();
            }

            GameObject player = GameObject.Find("Player_Lwano");
            if (player != null)
            {
                Flashlight fl = player.GetComponent<Flashlight>();
                if (fl != null)
                {
                    AudioSource s = GetOrAdd<AudioSource>(player);
                    s.spatialBlend = 0f;
                    s.playOnAwake = false;
                    var fso = new SerializedObject(fl);
                    fso.FindProperty("audioSource").objectReferenceValue = s;
                    fso.FindProperty("clickClip").objectReferenceValue = click;
                    fso.ApplyModifiedPropertiesWithoutUndo();
                }

                PlayerFootsteps steps = GetOrAdd<PlayerFootsteps>(player);
                var sso = new SerializedObject(steps);
                sso.FindProperty("motor").objectReferenceValue = player.GetComponent<PlayerMotor>();
                AudioClip[] all = Clips("Footsteps");
                SetArray(sso, "steps", all.Where(c => !Has(c.name, "Grass", "Wood", "Concrete")).ToArray());
                SetArray(sso, "grassSteps", all.Where(c => Has(c.name, "Grass")).ToArray());
                SetArray(sso, "woodSteps", all.Where(c => Has(c.name, "Wood")).ToArray());
                SetArray(sso, "concreteSteps", all.Where(c => Has(c.name, "Concrete")).ToArray());
                sso.ApplyModifiedPropertiesWithoutUndo();
                log.Add($"Footsteps: {all.Length} clips");

                var gs = audioRoot.AddComponent<GameSounds>();
                var gso = new SerializedObject(gs);
                gso.FindProperty("interactor").objectReferenceValue = player.GetComponent<Interactor>();
                gso.FindProperty("pickup").objectReferenceValue = Clip("Sfx/Pickup");
                gso.FindProperty("paper").objectReferenceValue = Clip("Sfx/Paper_Rustle");
                gso.ApplyModifiedPropertiesWithoutUndo();
            }

            log.Add($"Street lamps with hum: {lamps}, doors: {doors}");
            string report = "Sound is set up.\n" + string.Join("\n", log);
            Debug.Log("[KivuVita] " + report);
            return report;
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        private static bool Has(string name, params string[] words) => words.Any(w => name.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0);

        private static AudioClip Clip(string rel)
        {
            foreach (string ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/{rel}{ext}");
                if (c != null) return c;
            }
            return null;
        }

        private static AudioClip[] Clips(string folder, params string[] words)
        {
            string path = $"{Root}/{folder}";
            if (!AssetDatabase.IsValidFolder(path)) return new AudioClip[0];
            return AssetDatabase.FindAssets("t:AudioClip", new[] { path })
                .Select(g => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c != null && (words.Length == 0 || Has(c.name, words)))
                .OrderBy(c => c.name).ToArray();
        }

        private static void SetArray(SerializedObject so, string field, AudioClip[] clips)
        {
            SerializedProperty p = so.FindProperty(field);
            p.arraySize = clips.Length;
            for (int i = 0; i < clips.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        }

        private static AudioSource Loop3D(GameObject go, AudioClip clip, float volume, float min, float max, AudioSource s = null)
        {
            if (s == null) s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = true;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = min;
            s.maxDistance = max;
            s.dopplerLevel = 0f;
            s.volume = volume;
            return s;
        }

        private static AudioSource OneShot3D(GameObject go, float min, float max)
        {
            AudioSource s = GetOrAdd<AudioSource>(go);
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = min;
            s.maxDistance = max;
            s.dopplerLevel = 0f;
            return s;
        }

        /// <summary>Ambience stays compressed in memory (no disk streaming), short effects are decompressed: no drop-outs.</summary>
        private static void ConfigureImports()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { Root }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;
                bool ambience = (path.Contains("/Ambience/") && !path.Contains("Lamp_Hum")) || path.Contains("/Weather/Rain_");
                AudioImporterSampleSettings s = imp.defaultSampleSettings;
                // Compressed in memory, not streamed: 8 streams at once ran dry while the editor and the big scene used the
                // disk, and the background cut in and out every ~2 s. A few MB of RAM instead.
                AudioClipLoadType want = ambience ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                if (s.loadType == want && imp.forceToMono == !ambience) continue;
                s.loadType = want;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.6f;
                imp.defaultSampleSettings = s;
                imp.forceToMono = !ambience;
                imp.SaveAndReimport();
            }
        }
    }
}
