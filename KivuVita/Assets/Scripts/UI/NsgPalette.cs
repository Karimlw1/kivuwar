using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace KivuVita.UI
{
    /// <summary>
    /// The game's colours: white, black and red. Anything in the screen UI that was built with an older warm
    /// colour (yellow, amber, cream) is turned to white (text, cream) or red (accents) when a scene starts.
    /// </summary>
    public class NsgPalette : MonoBehaviour
    {
        public static readonly Color White = new Color(0.96f, 0.96f, 0.96f);
        public static readonly Color Red = new Color(0.82f, 0.07f, 0.09f);
        public static readonly Color Black = new Color(0.02f, 0.02f, 0.02f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<NsgPalette>() != null) return;
            var go = new GameObject("NSG_Palette"); DontDestroyOnLoad(go);
            var p = go.AddComponent<NsgPalette>();
            SceneManager.sceneLoaded += (s, m) => p.StartCoroutine(p.Sweep());
            p.StartCoroutine(p.Sweep());
        }

        private IEnumerator Sweep()
        {
            // Some HUD pieces are made a little after the scene starts.
            for (int pass = 0; pass < 3; pass++)
            {
                yield return new WaitForSecondsRealtime(pass == 0 ? 0.1f : 1.5f);
                foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (c.renderMode == RenderMode.WorldSpace) continue;
                    foreach (TMP_Text t in c.GetComponentsInChildren<TMP_Text>(true)) t.color = Fix(t.color, true);
                    foreach (Image i in c.GetComponentsInChildren<Image>(true)) i.color = Fix(i.color, false);
                }
            }
        }

        /// <summary>Warm colours become white (text and cream) or red (strong accents). Others stay.</summary>
        public static Color Fix(Color c, bool text)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            bool warm = h > 0.04f && h < 0.2f;
            if (!warm || v < 0.35f) return c;
            Color to = s < 0.35f || text ? White : Red;
            to.a = c.a;
            return to;
        }
    }
}
