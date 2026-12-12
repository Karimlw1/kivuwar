using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KivuVita.EditorTools
{
    /// <summary>Adds Screen Space Ambient Occlusion to the URP renderer (once). Called by CombatSetup.</summary>
    public static class LookSetup
    {
        public static string AddAmbientOcclusion()
        {
            var asset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return "No URP asset.";
            var so = new SerializedObject(asset);
            SerializedProperty list = so.FindProperty("m_RendererDataList");
            if (list == null || list.arraySize == 0) return "No renderer.";
            var data = list.GetArrayElementAtIndex(0).objectReferenceValue as ScriptableRendererData;
            if (data == null) return "No renderer.";
            if (data.rendererFeatures.Any(f => f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion")) return "Ambient occlusion already on.";
            Type t = typeof(ScriptableRendererFeature).Assembly.GetTypes().FirstOrDefault(x => x.Name == "ScreenSpaceAmbientOcclusion");
            if (t == null) return "Ambient occlusion not available.";
            var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(t);
            feature.name = "ScreenSpaceAmbientOcclusion";
            AssetDatabase.AddObjectToAsset(feature, data);
            var dso = new SerializedObject(data);
            SerializedProperty features = dso.FindProperty("m_RendererFeatures");
            SerializedProperty map = dso.FindProperty("m_RendererFeatureMap");
            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            if (map != null)
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long id);
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            }
            dso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            return "Ambient occlusion added.";
        }
    }
}
