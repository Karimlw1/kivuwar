using System.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.Cameras;
using KivuVita.Localization;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.Story;

namespace KivuVita.Dialogue
{
    /// <summary>
    /// Plays conversations as short cinematics: fade, black bars, the HUD hides, the camera cuts to whoever is
    /// speaking, everyone turns to face them, the recorded voice plays (Resources/Voices/&lt;lang&gt;/&lt;id&gt;_&lt;line&gt;)
    /// and the scene moves on by itself. E / Space only hurries a line. Files marked "bark" play as subtitles
    /// in passing without stopping the game. Afterwards Lwano gets control back.
    /// </summary>
    public class DialogueRunner : MonoBehaviour
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { InCinematic = false; HoldCamera = false; }

        private static DialogueRunner instance;
        public static DialogueRunner Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<DialogueRunner>();
                    if (instance == null) instance = new GameObject("Dialogue").AddComponent<DialogueRunner>();
                }
                return instance;
            }
        }

        public static event Action<string> Started;
        public static event Action<string> Finished;
        /// <summary>True while a cinematic conversation is on screen (other UI hides).</summary>
        public static bool InCinematic { get; private set; }
        /// <summary>For scenes that do not go through a dialogue (the opening): hides the HUD pieces that watch InCinematic.</summary>
        public static void SetCinematic(bool on) => InCinematic = on;
        /// <summary>When set, conversations keep the current camera shot instead of framing each speaker.</summary>
        public static bool HoldCamera;
        public bool IsPlaying { get; private set; }

        [SerializeField] private float readingCharsPerSecond = 16f;

        private static readonly Dictionary<string, Color> SpeakerColors = new Dictionary<string, Color>
        {
            { "lwano", new Color(1f, 1f, 1f) }, { "omari", new Color(0.85f, 0.85f, 0.85f) }, { "jeanbeck", new Color(0.85f, 0.85f, 0.85f) },
            { "papa", new Color(0.85f, 0.85f, 0.85f) }, { "maman", new Color(0.85f, 0.85f, 0.85f) }, { "radio", new Color(0.75f, 0.75f, 0.75f) },
            { "katanyama", new Color(1f, 0.35f, 0.3f) },
        };

        private CanvasGroup subtitleGroup, barkGroup;
        private TMP_Text subtitle, barkText;
        private RectTransform barTop, barBottom;
        private Image fade;
        private AudioSource voice, barkVoice;
        private float barkUntil, bars;
        private PlayerInputReader input;
        private CameraModeController cam;
        private Transform[] shots;
        private Light faceLight;
        private int shotIndex;

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            Build();
            voice = KivuVita.Audio.QuietSource.Add(gameObject); voice.playOnAwake = false;
            voice.spatialBlend = 0f; voice.playOnAwake = false;
            barkVoice = KivuVita.Audio.QuietSource.Add(gameObject); barkVoice.playOnAwake = false;
            barkVoice.spatialBlend = 0f; barkVoice.playOnAwake = false;
            shots = new[] { new GameObject("Dialogue_Shot_A").transform, new GameObject("Dialogue_Shot_B").transform };
            foreach (Transform s in shots) s.SetParent(transform, false);
            faceLight = new GameObject("Dialogue_Face_Light").AddComponent<Light>();
            faceLight.transform.SetParent(transform, false);
            faceLight.type = LightType.Point;
            faceLight.color = new Color(1f, 0.9f, 0.8f);
            faceLight.range = 2.5f;
            faceLight.intensity = 0.9f;
            faceLight.shadows = LightShadows.None;
            faceLight.enabled = false;
        }

        private void OnDestroy() { if (instance == this) { instance = null; InCinematic = false; } }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            barkGroup.alpha = Mathf.MoveTowards(barkGroup.alpha, Time.unscaledTime < barkUntil ? 1f : 0f, dt * 3f);
            bars = Mathf.MoveTowards(bars, InCinematic ? 1f : 0f, dt * 2.5f);
            float h = 130f * Mathf.SmoothStep(0f, 1f, bars);
            barTop.sizeDelta = new Vector2(0f, h);
            barBottom.sizeDelta = new Vector2(0f, h);
        }

        // ------------------------------------------------------------------ API

        public static DialogueFile Load(string id)
        {
            var asset = Resources.Load<TextAsset>("Dialogue/" + id);
            if (asset == null) { Debug.LogWarning($"[Dialogue] Resources/Dialogue/{id}.json not found"); return null; }
            return JsonUtility.FromJson<DialogueFile>(asset.text);
        }

        /// <summary>
        /// Plays a conversation. standAt / faceTowards (optional): where Lwano stands for the scene (the screen
        /// fades while he is moved there). onDone runs when it ends.
        /// </summary>
        public void Play(string id, Action onDone = null, Vector3? standAt = null, Vector3? faceTowards = null)
        {
            DialogueFile file = Load(id);
            if (file == null || file.lines == null) { onDone?.Invoke(); return; }
            if (file.bark) { StartCoroutine(Barks(file)); onDone?.Invoke(); return; }
            if (IsPlaying) return;
            StartCoroutine(Run(file, id, onDone, standAt, faceTowards));
        }

        /// <summary>A single subtitle that doesn't stop anything (passer-by, radio).</summary>
        public void Bark(string speaker, string text, float seconds = 3.5f)
        {
            barkText.text = string.IsNullOrEmpty(speaker) ? text : $"<color=#{ColorUtility.ToHtmlStringRGB(ColorOf(speaker))}>{Name(speaker)}:</color> {text}";
            barkUntil = Time.unscaledTime + seconds;
        }

        public void BarkKey(string speaker, string locKey, float seconds = 3.5f) => Bark(speaker, Loc.Get(locKey), seconds);

        // ------------------------------------------------------------------ cinematic

        private IEnumerator Run(DialogueFile file, string id, Action onDone, Vector3? standAt, Vector3? faceTowards)
        {
            IsPlaying = true;
            Started?.Invoke(id);
            if (input == null) input = FindFirstObjectByType<PlayerInputReader>();
            if (cam == null) cam = FindFirstObjectByType<CameraModeController>();
            bool hadControl = input != null && input.GameplayEnabled;
            if (input != null) input.SetGameplayInputEnabled(false);
            Transform lwano = Speaker("lwano");
            GameObject hud = GameObject.Find("HUD");
            Canvas hudCanvas = hud != null ? hud.GetComponent<Canvas>() : null;

            if (standAt.HasValue && lwano != null)
            {
                yield return Fade(1f, 0.35f);
                MovePlayer(lwano, standAt.Value, faceTowards);
                InCinematic = true;
                if (hudCanvas != null) hudCanvas.enabled = false;
                yield return null;
                yield return Fade(0f, 0.45f);
            }
            else
            {
                InCinematic = true;
                if (hudCanvas != null) hudCanvas.enabled = false;
                yield return new WaitForSecondsRealtime(0.3f);
            }

            var labels = new Dictionary<string, int>();
            for (int i = 0; i < file.lines.Length; i++)
                if (!string.IsNullOrEmpty(file.lines[i].label)) labels[file.lines[i].label] = i;

            Transform lastOther = null;
            int index = 0;
            while (index >= 0 && index < file.lines.Length)
            {
                int lineNo = index;
                DialogueLine line = file.lines[index++];
                if (!string.IsNullOrEmpty(line.ifFlag) && !StoryFlags.Has(line.ifFlag)) continue;
                if (!string.IsNullOrEmpty(line.ifNotFlag) && StoryFlags.Has(line.ifNotFlag)) continue;
                StoryCommands.Run(line.run);
                string jump = line.next;

                if (line.choices != null && line.choices.Length > 0)
                    jump = line.choices[0].next;          // scenes play by themselves: the first branch is the story
                else if (!string.IsNullOrEmpty(Text(line.en, line.fr)))
                {
                    Transform speaker = Speaker(line.speaker);
                    if (speaker != null && speaker != lwano) lastOther = speaker;
                    Transform listener = speaker == lwano ? lastOther ?? FirstOther(file, lwano) : lwano;
                    Stage(speaker, listener, lwano);
                    yield return Say(file.id, lineNo, line);
                }

                if (!string.IsNullOrEmpty(jump))
                {
                    if (jump == "end") break;
                    if (labels.TryGetValue(jump, out int to)) index = to;
                }
            }

            subtitleGroup.alpha = 0f;
            if (faceLight != null) faceLight.enabled = false;
            StoryFlags.Set("seen:" + id);
            InCinematic = false;
            if (cam != null)
            {
                if (lwano != null) cam.SetLook(lwano.eulerAngles.y, 8f);
                cam.ClearStoryOverride(0.8f);
            }
            yield return new WaitForSecondsRealtime(0.5f);
            if (hudCanvas != null) hudCanvas.enabled = true;
            IsPlaying = false;
            if (input != null && hadControl) input.SetGameplayInputEnabled(true);
            Finished?.Invoke(id);
            onDone?.Invoke();
        }

        private IEnumerator Say(string fileId, int lineNo, DialogueLine line)
        {
            string text = Text(line.en, line.fr);
            AudioClip clip = Resources.Load<AudioClip>($"Voices/{(Loc.Language == "fr" ? "fr" : "en")}/{fileId}_{lineNo}");
            string name = Name(line.speaker);
            subtitle.text = string.IsNullOrEmpty(name) ? text : $"<color=#{ColorUtility.ToHtmlStringRGB(ColorOf(line.speaker))}>{name}</color>\n{text}";
            subtitle.maxVisibleCharacters = 99999;
            subtitleGroup.alpha = 1f;
            float duration = clip != null ? clip.length + 0.35f : Mathf.Max(2.2f, text.Length / readingCharsPerSecond) + 0.4f;
            if (line.wait > 0f) duration = Mathf.Max(duration, line.wait);
            if (clip != null) { voice.Stop(); voice.clip = clip; voice.Play(); }
            yield return null;
            float end = Time.unscaledTime + duration;
            while (Time.unscaledTime < end)
            {
                if (HurryPressed()) break;
                yield return null;
            }
            voice.Stop();
            subtitleGroup.alpha = 0.0f;
            yield return new WaitForSecondsRealtime(0.12f);
        }

        /// <summary>Everyone looks at the speaker; the camera frames the speaker's face, slightly from the side.</summary>
        private void Stage(Transform speaker, Transform listener, Transform lwano)
        {
            if (speaker == null) return;
            foreach (NpcAgent n in FindObjectsByType<NpcAgent>(FindObjectsSortMode.None))
            {
                if (n.Role != NpcRole.Story) continue;
                float d = Vector3.Distance(n.transform.position, speaker.position);
                if (d > 10f) continue;
                n.FaceFor(n.transform == speaker ? (listener != null ? listener : lwano) : speaker, 30f);
            }
            if (lwano != null && speaker != lwano) TurnTowards(lwano, speaker.position);
            if (HoldCamera) return;          // a scene has its own fixed shot (e.g. the radio at night)

            // A three-quarter close-up: 1.3 m from the speaker's face, 35 degrees off the line to the listener,
            // so the listener never stands in front of the lens.
            Vector3 head = Head(speaker);
            Vector3 toListener = listener != null ? Head(listener) - head : speaker.forward;
            toListener.y = 0f;
            if (toListener.sqrMagnitude < 0.01f) toListener = speaker.forward;
            Vector3 dir = Quaternion.Euler(0f, 35f, 0f) * toListener.normalized;
            Vector3 pos = head + dir * 1.35f + Vector3.up * 0.02f;
            // Walls and furniture pull the camera in; people never block it.
            float best = 1.35f;
            foreach (RaycastHit h in Physics.RaycastAll(head, dir, 1.35f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                if (h.collider.GetComponentInParent<CharacterController>() != null || h.collider.GetComponentInParent<NpcAgent>() != null) continue;
                best = Mathf.Min(best, h.distance - 0.15f);
            }
            pos = head + dir * Mathf.Max(0.6f, best) + Vector3.up * 0.02f;

            Transform shot = shots[shotIndex = 1 - shotIndex];
            shot.position = pos;
            shot.rotation = Quaternion.LookRotation(head + Vector3.down * 0.06f - pos);
            if (cam != null) cam.SetStoryOverride(shot, 0.45f);
            // Soft light on the face, so night scenes stay readable.
            if (faceLight != null)
            {
                faceLight.transform.position = head + dir * 0.9f + Vector3.up * 0.35f + Vector3.Cross(Vector3.up, dir) * 0.4f;
                faceLight.enabled = true;
            }
        }

        private static void TurnTowards(Transform who, Vector3 target)
        {
            Vector3 d = target - who.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) who.rotation = Quaternion.LookRotation(d);
        }

        private static void MovePlayer(Transform lwano, Vector3 pos, Vector3? face)
        {
            var cc = lwano.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            lwano.position = pos;
            if (face.HasValue) TurnTowards(lwano, face.Value);
            if (cc != null) cc.enabled = true;
        }

        private IEnumerator Fade(float to, float seconds)
        {
            float from = fade.color.a;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, t / seconds));
                yield return null;
            }
            fade.color = new Color(0f, 0f, 0f, to);
        }

        // ------------------------------------------------------------------ barks

        private IEnumerator Barks(DialogueFile file)
        {
            for (int i = 0; i < file.lines.Length; i++)
            {
                DialogueLine line = file.lines[i];
                if (!string.IsNullOrEmpty(line.ifFlag) && !StoryFlags.Has(line.ifFlag)) continue;
                if (!string.IsNullOrEmpty(line.ifNotFlag) && StoryFlags.Has(line.ifNotFlag)) continue;
                StoryCommands.Run(line.run);
                string text = Text(line.en, line.fr);
                if (string.IsNullOrEmpty(text)) continue;
                AudioClip clip = Resources.Load<AudioClip>($"Voices/{(Loc.Language == "fr" ? "fr" : "en")}/{file.id}_{i}");
                float secs = clip != null ? clip.length + 0.6f : Mathf.Max(2.5f, text.Length / readingCharsPerSecond);
                Bark(line.speaker, text, secs);
                if (clip != null) { barkVoice.Stop(); barkVoice.PlayOneShot(clip); }
                yield return new WaitForSecondsRealtime(secs);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static Transform Speaker(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id == "lwano")
            {
                GameObject p = GameObject.FindWithTag("Player");
                return p != null ? p.transform : null;
            }
            string n = char.ToUpper(id[0]) + id.Substring(1);
            // The character itself (it has an NpcAgent), not a model child that has the same name.
            var agent = FindObjectsByType<KivuVita.NPC.NpcAgent>(FindObjectsSortMode.None).FirstOrDefault(a => a.name == n);
            if (agent != null) return agent.transform;
            GameObject g = GameObject.Find(n);
            return g != null ? g.transform : null;
        }

        private static Transform FirstOther(DialogueFile file, Transform lwano)
        {
            foreach (DialogueLine l in file.lines)
            {
                if (string.IsNullOrEmpty(l.speaker) || l.speaker == "lwano") continue;
                Transform t = Speaker(l.speaker);
                if (t != null && t != lwano) return t;
            }
            return null;
        }

        private static Vector3 Head(Transform who)
        {
            Animator a = who.GetComponentInChildren<Animator>();
            if (a != null && a.isHuman)
            {
                Transform h = a.GetBoneTransform(HumanBodyBones.Head);
                if (h != null) return h.position + Vector3.up * 0.05f;
            }
            return who.position + Vector3.up * 1.6f;
        }

        private static bool HurryPressed()
        {
            Keyboard k = Keyboard.current; Gamepad g = Gamepad.current;
            return (k != null && (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) ||
                   (g != null && g.buttonSouth.wasPressedThisFrame);
        }

        private static string Text(string en, string fr) => Loc.Language == "fr" && !string.IsNullOrEmpty(fr) ? fr : en ?? "";

        private static string Name(string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) return "";
            // Some callers already pass a translated name ("Soldat Katanyama"): use it as it is, no warning.
            string key = "npc." + speaker.ToLowerInvariant();
            return Loc.Has(key) ? Loc.Get(key) : char.ToUpper(speaker[0]) + speaker.Substring(1);
        }

        private static Color ColorOf(string speaker) =>
            speaker != null && SpeakerColors.TryGetValue(speaker.ToLowerInvariant(), out Color c) ? c : new Color(0.85f, 0.85f, 0.85f);

        // ------------------------------------------------------------------ UI

        private void Build()
        {
            var canvasGo = new GameObject("Dialogue_Canvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            barTop = Bar(canvasGo.transform, "Bar_Top", 1f);
            barBottom = Bar(canvasGo.transform, "Bar_Bottom", 0f);

            var sub = new GameObject("Subtitle", typeof(RectTransform), typeof(CanvasGroup));
            sub.transform.SetParent(canvasGo.transform, false);
            var sr = (RectTransform)sub.transform;
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0.5f, 0f);
            sr.anchoredPosition = new Vector2(0f, 150f);
            sr.sizeDelta = new Vector2(1500f, 120f);
            subtitleGroup = sub.GetComponent<CanvasGroup>();
            subtitleGroup.alpha = 0f;
            subtitle = Label(sr, 34f);
            subtitle.alignment = TextAlignmentOptions.Bottom;

            var bark = new GameObject("Bark", typeof(RectTransform), typeof(CanvasGroup));
            bark.transform.SetParent(canvasGo.transform, false);
            var kr = (RectTransform)bark.transform;
            kr.anchorMin = kr.anchorMax = kr.pivot = new Vector2(0.5f, 0f);
            kr.anchoredPosition = new Vector2(0f, 280f);
            kr.sizeDelta = new Vector2(1500f, 60f);
            barkGroup = bark.GetComponent<CanvasGroup>();
            barkGroup.alpha = 0f;
            barkText = Label(kr, 30f);
            barkText.alignment = TextAlignmentOptions.Center;

            var f = new GameObject("Fade", typeof(RectTransform), typeof(Image));
            f.transform.SetParent(canvasGo.transform, false);
            var fr = (RectTransform)f.transform;
            fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = fr.offsetMax = Vector2.zero;
            fade = f.GetComponent<Image>();
            fade.color = new Color(0f, 0f, 0f, 0f);
            fade.raycastTarget = false;
        }

        private static RectTransform Bar(Transform parent, string name, float y)
        {
            var g = new GameObject(name, typeof(RectTransform), typeof(Image));
            g.transform.SetParent(parent, false);
            var r = (RectTransform)g.transform;
            r.anchorMin = new Vector2(0f, y); r.anchorMax = new Vector2(1f, y); r.pivot = new Vector2(0.5f, y);
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = new Vector2(0f, 0f);
            Image i = g.GetComponent<Image>();
            i.color = Color.black;
            i.raycastTarget = false;
            return r;
        }

        private static TMP_Text Label(RectTransform parent, float size)
        {
            var g = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            g.transform.SetParent(parent, false);
            var r = (RectTransform)g.transform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            var t = g.GetComponent<TextMeshProUGUI>();
            t.fontSize = size; t.color = Color.white;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.outlineWidth = 0.2f; t.outlineColor = new Color32(0, 0, 0, 220);
            t.raycastTarget = false;
            return t;
        }
    }
}
