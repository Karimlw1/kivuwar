using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KivuVita.Settings
{
    /// <summary>
    /// The game's picture: film-like tone mapping (ACES), soft glow on lights, gentle colour grading,
    /// a little vignette, and ambient occlusion (soft contact shadows in corners and under objects).
    /// Built at the start of every level; the Post-processing and Ambient occlusion settings switch it.
    /// </summary>
    public static class GameLook
    {
        private static Volume volume;

        public static void Apply(bool postFx, bool ambientOcclusion)
        {
            if (volume == null)
            {
                var go = new GameObject("Game_Look");
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 10f;
                var p = ScriptableObject.CreateInstance<VolumeProfile>();
                var tm = p.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
                // A filmic look, not a toy one: less exposure and saturation, more contrast, soft bloom only on real
                // lights, warm highlights and cool shadows, a little grain to break up clean CG surfaces.
                var bloom = p.Add<Bloom>(true); bloom.threshold.Override(1.2f); bloom.intensity.Override(0.28f); bloom.scatter.Override(0.6f);
                var ca = p.Add<ColorAdjustments>(true); ca.postExposure.Override(0.12f); ca.contrast.Override(16f); ca.saturation.Override(-8f);
                var wb = p.Add<WhiteBalance>(true); wb.temperature.Override(4f);
                var smh = p.Add<ShadowsMidtonesHighlights>(true);
                smh.shadows.Override(new Vector4(0.95f, 0.98f, 1.05f, 0.02f));
                smh.midtones.Override(new Vector4(1.01f, 1f, 0.98f, 0f));
                smh.highlights.Override(new Vector4(1.05f, 1.01f, 0.95f, -0.03f));
                var split = p.Add<SplitToning>(true); split.shadows.Override(new Color(0.42f, 0.47f, 0.55f)); split.highlights.Override(new Color(0.6f, 0.53f, 0.45f)); split.balance.Override(-15f);
                var grain = p.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.14f); grain.response.Override(0.8f);
                var vig = p.Add<Vignette>(true); vig.intensity.Override(0.22f); vig.smoothness.Override(0.5f);
                volume.profile = p;
            }
            volume.enabled = postFx;
            SetAmbientOcclusion(ambientOcclusion);
        }

        /// <summary>Turns the renderer's ambient occlusion feature on or off (added by KivuVita > 10 if missing).</summary>
        private static void SetAmbientOcclusion(bool on)
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return;
            FieldInfo f = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
            if (!(f?.GetValue(asset) is ScriptableRendererData[] list)) return;
            foreach (ScriptableRendererData data in list)
            {
                if (data == null) continue;
                foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                    if (feature != null && feature.GetType().Name == "ScreenSpaceAmbientOcclusion") feature.SetActive(on);
            }
        }
    }
}
