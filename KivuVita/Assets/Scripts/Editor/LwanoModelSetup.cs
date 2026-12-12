using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using KivuVita.Cameras;
using KivuVita.Player;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Puts the real Lwano model (exported from Blender/MPFB) on the player in place of the capsule.
    /// Menu: KivuVita > 3. Put Lwano Model In Scene. The scene builder also calls this automatically.
    /// It sets the FBX up as a Humanoid (so Mixamo animations will work), extracts its textures and
    /// materials so they can be edited, and fixes eyebrows/eyelashes to use transparency.
    /// </summary>
    public static class LwanoModelSetup
    {
        public const string OriginalModelPath = "Assets/Models/Characters/Lwano/Lwano.fbx";
        /// <summary>Lwano rigged by Mixamo itself: his animations match this skeleton exactly.</summary>
        public const string MixamoModelPath = "Assets/Models/Characters/Lwano/maximo/Lwano_for_mixamo.fbx";
        public static bool UsesMixamoRig => System.IO.File.Exists(MixamoModelPath);
        public static string ModelPath => UsesMixamoRig ? MixamoModelPath : OriginalModelPath;
        private static string ModelFolder => System.IO.Path.GetDirectoryName(ModelPath).Replace('\\', '/');
        private static string TexturesFolder => ModelFolder + "/Textures";
        private static string MaterialsFolder => ModelFolder + "/Materials";
        private const string ModelObjectName = "Lwano_Model";
        private const float TargetHeight = 1.76f;
        private const float FeetSpacing = 0.12f;
        private const int IgnoreRaycastLayer = 2;

        [MenuItem("KivuVita/3. Put Lwano Model In Scene", priority = 3)]
        public static void PutInOpenScene()
        {
            GameObject player = GameObject.Find("Player_Lwano");
            if (player == null)
            {
                EditorUtility.DisplayDialog("Lwano model", "No Player_Lwano in the open scene. Run KivuVita > 2. Build Sake Test Area first.", "OK");
                return;
            }

            PlayerMotor motor = player.GetComponent<PlayerMotor>();
            CameraModeController cam = Object.FindFirstObjectByType<CameraModeController>();
            if (!TryAttach(player, motor, cam))
            {
                EditorUtility.DisplayDialog("Lwano model", "Could not find " + ModelPath, "OK");
                return;
            }

            LwanoAnimationSetup.AttachExisting(player);
            EditorSceneManager.MarkSceneDirty(player.scene);
            EditorSceneManager.SaveOpenScenes();
            Selection.activeGameObject = player;
            Debug.Log("[KivuVita] Lwano model placed on the player.");
        }

        /// <summary>Replaces the placeholder body with the model. Returns false if the FBX is missing.</summary>
        public static bool TryAttach(GameObject player, PlayerMotor motor, CameraModeController cam)
        {
            if (!ConfigureImporter()) return false;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (prefab == null) return false;

            Transform old = player.transform.Find(ModelObjectName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Transform placeholder = player.transform.Find("Body_Placeholder");
            if (placeholder != null) Object.DestroyImmediate(placeholder.gameObject);

            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, player.transform);
            model.name = ModelObjectName;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            // Face the same way as the player (+Z). On a character facing +Z, the left arm is at -X.
            Transform leftArm = FindBone(model.transform, "LeftArm");
            Transform rightArm = FindBone(model.transform, "RightArm");
            if (leftArm != null && rightArm != null)
            {
                float lx = player.transform.InverseTransformPoint(leftArm.position).x;
                float rx = player.transform.InverseTransformPoint(rightArm.position).x;
                if (lx > rx) model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            // Correct size and feet on the ground.
            Bounds b = RendererBounds(model);
            if (b.size.y > 0.3f && (b.size.y < 1.55f || b.size.y > 2.05f))
            {
                model.transform.localScale *= TargetHeight / b.size.y;
                b = RendererBounds(model);
            }
            float feet = player.transform.InverseTransformPoint(b.min).y;
            model.transform.localPosition -= new Vector3(0f, feet, 0f);

            Animator animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            SetLayerRecursively(model, IgnoreRaycastLayer);

            // Keep the feet on the ground during every animation.
            FootGrounder grounder = model.GetComponent<FootGrounder>();
            if (grounder == null) grounder = model.AddComponent<FootGrounder>();
            SetRef(grounder, "controller", player.GetComponent<CharacterController>());
            // Ankle joint height above the sole, standing flat in shoes (about 8 cm).
            var gso = new SerializedObject(grounder);
            gso.FindProperty("ankleHeight").floatValue = 0.08f;
            gso.ApplyModifiedPropertiesWithoutUndo();

            var renderers = new List<Object>();
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                renderers.Add(r);
                r.shadowCastingMode = ShadowCastingMode.On;
            }

            if (cam != null) SetRefArray(cam, "hideInFirstPerson", renderers.ToArray());
            if (motor != null) SetRef(motor, "bodyVisual", null);
            return true;
        }

        /// <summary>Humanoid rig, editable textures and materials, transparent brows and lashes.</summary>
        public static bool ConfigureImporter()
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) return false;

            if (!AssetDatabase.IsValidFolder(TexturesFolder))
            {
                AssetDatabase.CreateFolder(ModelFolder, "Textures");
                importer.ExtractTextures(TexturesFolder);
                AssetDatabase.Refresh();
            }

            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (importer.materialLocation != ModelImporterMaterialLocation.External)
            {
                importer.materialLocation = ModelImporterMaterialLocation.External;
                importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
                importer.materialSearch = ModelImporterMaterialSearch.RecursiveUp;
                changed = true;
            }
            if (importer.importAnimation)
            {
                importer.importAnimation = false;
                changed = true;
            }
            if (changed) importer.SaveAndReimport();

            // Keep a little space between the feet when animations are applied, so the back
            // foot never swings across behind the other one.
            if (UsesMixamoRig && importer.animationType == ModelImporterAnimationType.Human)
            {
                HumanDescription hd = importer.humanDescription;
                if (Mathf.Abs(hd.feetSpacing - FeetSpacing) > 0.001f)
                {
                    hd.feetSpacing = FeetSpacing;
                    importer.humanDescription = hd;
                    importer.SaveAndReimport();
                }
            }

            FixMaterials();
            return true;
        }

        private static void FixMaterials()
        {
            // The materials the model actually uses (wherever Unity put them).
            var used = new HashSet<Material>();
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (prefab != null)
            {
                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
                    foreach (Material m in r.sharedMaterials)
                        if (m != null && AssetDatabase.IsMainAsset(m)) used.Add(m);
            }
            string folder = AssetDatabase.IsValidFolder(MaterialsFolder) ? MaterialsFolder : ModelFolder;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null) used.Add(m);
            }

            foreach (Material mat in used)
            {
                string n = mat.name.ToLowerInvariant();

                // Some materials lose their image link in the FBX (Mixamo drops them all): reconnect by
                // name. For Mixamo's model the textures next to it are always the right ones.
                if (mat.HasProperty("_BaseMap") && (UsesMixamoRig || mat.GetTexture("_BaseMap") == null))
                {
                    Texture2D tex = FindTextureFor(n);
                    if (tex != null)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                        Debug.Log($"[KivuVita] {mat.name}: connected texture {tex.name}");
                    }
                }

                if (n.Contains("eyebrow") || n.Contains("eyelash"))
                {
                    if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
                    if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.4f);
                    if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.renderQueue = (int)RenderQueue.AlphaTest;
                }

                float smoothness = n.Contains("hair") ? 0.05f : n.Contains("eye") && !n.Contains("brow") && !n.Contains("lash") ? 0.8f : 0.25f;
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
                EditorUtility.SetDirty(mat);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Material "Lwano.male_casualsuit05.008" -> texture "male_casualsuit05_diffuse", etc.</summary>
        private static Texture2D FindTextureFor(string materialName)
        {
            string n = materialName.ToLowerInvariant();
            string[] parts = n.Split('.');
            string token = parts.Length > 1 ? parts[1] : parts[0];
            if (n.Contains("low-poly") || n.Contains("high-poly")) token = "_eye";   // brown_eye, not eyebrow/eyelashes
            else if (n.Contains("eyebrow")) token = "eyebrow";
            else if (n.Contains("eyelash")) token = "eyelashes";
            else if (n.Contains("teeth")) token = "teeth";
            else if (n.Contains("casualsuit")) token = "lwano_outfit";              // recoloured sleeveless top + trousers
            else if (n.Contains("hair")) token = "lwano_hair";
            else if (n.Contains("shoes")) token = "shoes";
            else if (token == "body" || n.Contains("generic") || n.Contains("skin")) token = "lwano_skin";

            string folder = AssetDatabase.IsValidFolder(TexturesFolder) ? TexturesFolder : ModelFolder;
            Texture2D best = null;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (file.Contains("normal") || file.Contains("_nm")) continue;
                if (file.StartsWith(token) || file.Contains(token))
                {
                    best = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (file.Contains("diffuse") || file == token) break;
                }
            }
            return best;
        }

        private static Transform FindBone(Transform root, string nameEnd)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.EndsWith(nameEnd) && !t.name.EndsWith("Fore" + nameEnd)) return t;
            }
            return null;
        }

        private static Bounds RendererBounds(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursively(child.gameObject, layer);
        }

        private static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) return;
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetRefArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null || !prop.isArray) return;
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
