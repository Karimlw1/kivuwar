using System.Linq;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.Cameras;
using KivuVita.Combat;
using KivuVita.Localization;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.Weapons;
using KivuVita.World;

namespace KivuVita.Story
{
    /// <summary>
    /// The very first thing the player sees: the journey ahead, rewinding. Quick shots, each with a caption,
    /// going back in time: Goma by the lake under the volcano, the road down to Goma with refugees and FARDC
    /// soldiers, the road blocked by a burnt lorry, Lwano alone on a forest track, the army leaving Sake,
    /// Sake's sign and its market. Then the night chase (ColdOpen), then "5 HOURS EARLIER..." over Sake at dusk.
    /// Uses the sets built by MontageSetup (far outside the play area). Space / Enter / A skips.
    /// </summary>
    public class OpeningMontage : MonoBehaviour
    {
        private const float BaseX = 3000f, Spacing = 900f;
        private enum Set { Sake, LeaveSake, Forest, Obstacles, RoadGoma, Goma, Dusk }

        private class Walker { public GameObject go; public Animator anim; public Vector3 dir; public float speed; public float phase; }
        private static readonly int LocoId = Animator.StringToHash("Locomotion");

        private Transform shot, setsRoot;
        private CameraModeController cam;
        private PlayerInputReader input;
        private CanvasGroup black, flash, captionGroup;
        private Light moon;
        private TextMeshProUGUI caption, bigTitle;
        private AudioSource sfx;
        private readonly List<Walker> walkers = new List<Walker>();
        private readonly List<GameObject> temp = new List<GameObject>();
        private bool skip, rewinding;
        private TextMeshProUGUI counter;
        private CanvasGroup counterGroup;
        private float clock = 4f * 86400f + 6f * 3600f;
        private float oldFar, oldFog, oldFogEnd;
        private bool done;
        private static AudioClip whoosh;

        // ------------------------------------------------------------------ entry points

        public static IEnumerator PlayMontage()
        {
            var m = Create();
            if (m == null) yield break;
            m.StartCoroutine(m.Montage());
            while (!m.done) yield return null;
            Destroy(m.gameObject);
        }

        /// <summary>
        /// The new opening shot: Goma burning in the afternoon, filmed like a phone video from behind a wooden fence,
        /// black smoke over the town, people running, far screams and gunfire.
        /// </summary>
        public static IEnumerator PlayGomaBurning()
        {
            var m = Create();
            if (m == null) yield break;
            m.StartCoroutine(m.GomaBurning());
            while (!m.done) yield return null;
            Destroy(m.gameObject);
        }

        private IEnumerator GomaBurning()
        {
            Begin(16.4f);
            SkyOverride.Pop();                           // daylight, overcast: not the night sky
            black.alpha = 1f;
            StartCoroutine(WarSounds(8f));
            // Shot 1: from behind the fence posts, the smoke over Goma; shaky, like a phone.
            Place(Set.Goma); Fire(Set.Goma);
            Smoke(Set.Goma, "Plume", 220f, 1100f); Smoke(Set.Goma, "Smoke", 160f, 700f);
            caption.text = "Goma, RDC"; captionGroup.alpha = 1f;
            Vector3 o = Origin(Set.Goma);
            for (int i = 0; i < 3; i++)
            {
                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(post.GetComponent<Collider>());
                post.transform.position = o + new Vector3(-21.2f + i * 0.9f, 25.2f, -43.2f + i * 0.25f);
                post.transform.localScale = new Vector3(0.12f, 1.6f, 0.12f);
                post.transform.rotation = Quaternion.Euler(Random.Range(-6f, 6f), 0f, Random.Range(-8f, 8f));
                post.GetComponent<Renderer>().material.color = new Color(0.22f, 0.15f, 0.1f);
                temp.Add(post);
            }
            StartCoroutine(FadeTo(black, 0f, 0.4f));
            for (float t = 0f; t < 4.2f && !skip; t += Time.deltaTime)
            {
                float n = Time.time * 2.3f;
                Vector3 shake = new Vector3(Mathf.PerlinNoise(n, 0f) - 0.5f, Mathf.PerlinNoise(0f, n) - 0.5f, 0f) * 0.25f;
                Frame(o + new Vector3(-20f + t * 0.4f, 26f, -44f) + shake, o + new Vector3(-150f + t * 25f, -60f, 900f));
                yield return null;
            }
            yield return Flash();
            // Shot 2: on the road, people running towards the camera, away from the fighting.
            Clear(); Place(Set.RoadGoma);
            Smoke(Set.RoadGoma, "Smoke", 120f, 600f);
            for (int i = 0; i < 16; i++)
                Walk(Body(i % 3 == 0 ? "woman" : "man"), Set.RoadGoma, new Vector3(Random.Range(-5f, 5f), 0f, Random.Range(6f, 45f)), -Random.Range(2.8f, 3.6f), i % 2 == 0 ? Kind.Refugee : Kind.Civilian);
            yield return null;
            StartCoroutine(FadeTo(flash, 0f, 0.18f));
            Vector3 r = Origin(Set.RoadGoma);
            for (float t = 0f; t < 3.6f && !skip; t += Time.deltaTime)
            {
                float n = Time.time * 2.6f;
                Vector3 shake = new Vector3(Mathf.PerlinNoise(n, 0f) - 0.5f, Mathf.PerlinNoise(0f, n) - 0.5f, 0f) * 0.2f;
                Frame(r + new Vector3(1.5f, 1.6f, -2f - t * 0.8f) + shake, r + new Vector3(0f, 1.2f, 30f));
                yield return null;
            }
            captionGroup.alpha = 0f;
            yield return FadeTo(black, 1f, 0.35f);
            End();
        }

        /// <summary>Far screams and bursts of gunfire under the opening.</summary>
        private IEnumerator WarSounds(float seconds)
        {
            var guns = Resources.LoadAll<AudioClip>("StoryAudio").Where(c => c.name.StartsWith("Gun")).ToArray();
            var screams = Resources.LoadAll<AudioClip>("StoryAudio/Screams");
            for (float t = 0f; t < seconds && !skip; )
            {
                if (guns.Length > 0 && Random.value < 0.6f) sfx.PlayOneShot(guns[Random.Range(0, guns.Length)], Random.Range(0.5f, 0.9f));
                if (screams.Length > 0 && Random.value < 0.7f) sfx.PlayOneShot(screams[Random.Range(0, screams.Length)], Random.Range(0.35f, 0.7f));
                float w = Random.Range(0.5f, 1.3f);
                yield return new WaitForSeconds(w); t += w;
            }
        }

        public static IEnumerator PlayDuskTitle()
        {
            var m = Create();
            if (m == null) yield break;
            m.StartCoroutine(m.Dusk());
            while (!m.done) yield return null;
            Destroy(m.gameObject);
        }

        private static OpeningMontage Create()
        {
            GameObject sets = null;
            foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == "Opening_Montage" && t.parent == null) { sets = t.gameObject; break; }
            if (sets == null) { Debug.LogWarning("[NSG] Opening montage sets missing: run KivuVita > 10 to build them."); UI.HudMessages.ShowText("Opening montage: run KivuVita > 10 first"); return null; }
            var m = new GameObject("Opening_Montage_Player").AddComponent<OpeningMontage>();
            m.setsRoot = sets.transform;
            return m;
        }

        private void Update()
        {
            Keyboard k = Keyboard.current; Gamepad g = Gamepad.current;
            if ((k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) || (g != null && g.buttonSouth.wasPressedThisFrame)) skip = true;
            foreach (Walker w in walkers)
            {
                if (w.go == null) continue;
                w.go.transform.position += w.dir * w.speed * Time.deltaTime;
                if (w.anim != null) w.anim.SetFloat("Speed", w.speed);
            }
            if (counter != null && rewinding)
            {
                clock -= Time.deltaTime * 2600f;   // the tape counter spins back through the days
                int day = Mathf.Max(1, 1 + Mathf.FloorToInt(clock / 86400f));
                float sec = Mathf.Repeat(clock, 86400f);
                counter.text = $"<< REW   {Loc.Get("montage.day")} {day}   {(int)(sec / 3600):00}:{(int)(sec / 60) % 60:00}:{(int)sec % 60:00}";
                counterGroup.alpha = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
            }
        }

        // ------------------------------------------------------------------ the montage

        private IEnumerator Montage()
        {
            Begin(22.8f);   // the journey happens by night
            black.alpha = 1f;
            rewinding = true;
            counterGroup.alpha = 1f;
            yield return FadeTo(black, 0f, 0.8f);

            // Goma in the distance (the furthest point of the journey, so it comes first: time runs backwards).
            yield return Shot(Set.Goma, "montage.goma", 3.2f, () =>
            {
                Smoke(Set.Goma, "Plume", 160f, 900f);
            }, t => (new Vector3(-20f, 26f - t * 1.2f, -40f - t * 4f), new Vector3(-150f, -60f, 900f)));

            // The road to Goma: refugees with their loads, a FARDC soldier walking with them.
            yield return Shot(Set.RoadGoma, "montage.road", 2.8f, () =>
            {
                Walk(Body("fardc"), Set.RoadGoma, new Vector3(0.4f, 0f, 2f), 1.3f, Kind.Fardc);
                for (int i = 0; i < 12; i++)
                    Walk(Body(i % 3 == 0 ? "man" : "woman"), Set.RoadGoma, new Vector3(Random.Range(-4.5f, 4.5f), 0f, Random.Range(-2f, 30f)), Random.Range(1.1f, 1.4f), i % 2 == 0 ? Kind.Refugee : Kind.Civilian);
            }, t => (new Vector3(1.2f, 1.7f, -3f + t * 1.3f), new Vector3(0f, -10f, 300f)));

            // Obstacles on the way: a burnt lorry and rocks across the road.
            yield return Shot(Set.Obstacles, "montage.obstacles", 2.8f, () =>
            {
                Smoke(Set.Obstacles, "Smoke", 60f, 300f);
                Walk(Body("fardc"), Set.Obstacles, new Vector3(3f, 0f, 4f), 1.2f, Kind.Fardc);
                for (int i = 0; i < 8; i++)
                    Walk(Body(i % 2 == 0 ? "man" : "woman"), Set.Obstacles, new Vector3(Random.Range(-1f, 4.5f), 0f, Random.Range(8f, 30f)), Random.Range(1f, 1.3f), Kind.Civilian);
            }, t => (new Vector3(4f, 1.6f, -2f + t * 1.1f), new Vector3(-1f, 1f, 20f)));

            // Through the forest: Lwano alone, a bag on his back.
            yield return Shot(Set.Forest, "montage.forest", 2.8f, () =>
            {
                Walk(Body("lwano"), Set.Forest, new Vector3(0.2f, 0f, 3f), 1.35f, Kind.Lwano);
            }, t => (new Vector3(0.6f, 1.65f, 0.4f + t * 1.35f), new Vector3(0.2f, 1.2f, 40f)));

            // Leaving Sake: the army going out on the road, smoke on the horizon.
            yield return Shot(Set.LeaveSake, "montage.leave", 2.8f, () =>
            {
                Smoke(Set.LeaveSake, "Smoke", 90f, 700f);
                for (int i = 0; i < 7; i++)
                    Walk(Body("fardc"), Set.LeaveSake, new Vector3(Random.Range(-3.5f, 3.5f), 0f, 4f + i * 6f + Random.Range(-1f, 1f)), Random.Range(1.2f, 1.45f), Kind.Fardc);
            }, t => (new Vector3(-0.8f, 1.75f, -1f + t * 1.3f), new Vector3(0f, 2f, 200f)));

            // Sake: the sign, the market street, ordinary life.
            yield return Shot(Set.Sake, null, 3.2f, () =>
            {
                for (int i = 0; i < 18; i++)
                {
                    float dir = Random.value < 0.5f ? 1f : -1f;
                    Walk(Body(i % 2 == 0 ? "man" : "woman"), Set.Sake, new Vector3(Random.Range(-4f, 4f), 0f, Random.Range(14f, 60f)), Random.Range(0.9f, 1.3f) * dir, Kind.Civilian);
                }
            }, t => (new Vector3(-1.5f, 1.6f, 2f + t * 0.6f), new Vector3(4f, 1.8f, 22f)));

            yield return Flash();
            rewinding = false;
            counterGroup.alpha = 0f;
            black.alpha = 1f;
            End();
        }

        /// <summary>"5 HOURS EARLIER..." over Sake at dusk, smoke rising behind the houses.</summary>
        private IEnumerator Dusk()
        {
            Begin(18.3f);
            black.alpha = 1f;
            Smoke(Set.Dusk, "Smoke", 70f, 400f);
            Fire(Set.Dusk);
            Place(Set.Dusk);
            bigTitle.text = "<color=#D11218>" + Loc.Get("montage.hours") + "</color> " + Loc.Get("montage.earlier");
            float t = 0f;
            StartCoroutine(FadeTo(black, 0f, 1.2f));
            while (t < 4.5f && !skip)
            {
                t += Time.deltaTime;
                Frame(Origin(Set.Dusk) + new Vector3(10f - t * 0.6f, 24f, -60f), Origin(Set.Dusk) + new Vector3(0f, 8f, 140f));
                yield return null;
            }
            yield return FadeTo(black, 1f, 0.9f);
            bigTitle.text = "";
            End();
        }

        // ------------------------------------------------------------------ shots

        private IEnumerator Shot(Set set, string captionKey, float seconds, System.Action populate, System.Func<float, (Vector3 cam, Vector3 look)> path)
        {
            if (skip) yield break;
            Clear();
            Place(set);
            Fire(set);
            Random.InitState((int)set * 97 + 3);
            populate();
            yield return null;                               // let the new set finish appearing behind the flash
            StartCoroutine(FadeTo(flash, 0f, 0.18f));
            caption.text = captionKey != null ? Loc.Get(captionKey) : "";
            captionGroup.alpha = captionKey != null ? 1f : 0f;
            Vector3 o = Origin(set);
            for (float t = 0f; t < seconds && !skip; t += Time.deltaTime)
            {
                var (c, l) = path(t);
                Frame(o + c, o + l);
                yield return null;
            }
            yield return Flash();
        }

        /// <summary>The "rewind" cut: a quick white flash and a whoosh.</summary>
        private IEnumerator Flash()
        {
            if (whoosh == null) { var w = Resources.LoadAll<AudioClip>("FightAudio/Swing"); if (w.Length > 0) whoosh = w[0]; }
            if (whoosh != null && !skip) sfx.PlayOneShot(whoosh, 0.6f);
            captionGroup.alpha = 0f;
            // Rise to a soft peak and stay there: the next shot is built behind it, so its loading hitch is hidden.
            for (float t = 0f; t < 0.12f; t += Time.unscaledDeltaTime) { flash.alpha = t / 0.12f * 0.6f; yield return null; }
            flash.alpha = 0.6f;
        }

        private void Frame(Vector3 c, Vector3 look)
        {
            float n = Time.time * 1.3f;
            c += new Vector3(Mathf.PerlinNoise(n, 0f) - 0.5f, Mathf.PerlinNoise(0f, n) - 0.5f, 0f) * 0.06f;
            shot.SetPositionAndRotation(c, Quaternion.LookRotation(look - c));
        }

        private static Vector3 Origin(Set s) => new Vector3(BaseX, 0f, (int)s * Spacing);

        private void Place(Set active)
        {
            setsRoot.gameObject.SetActive(true);
            foreach (Transform s in setsRoot) s.gameObject.SetActive(s.name == "Set_" + active);
        }

        // ------------------------------------------------------------------ people

        private enum Kind { Civilian, Refugee, Fardc, Lwano }
        private List<GameObject> men, women;
        private GameObject lwanoBody;

        private GameObject Body(string kind)
        {
            if (men == null)
            {
                men = new List<GameObject>(); women = new List<GameObject>();
                foreach (NpcAgent a in FindObjectsByType<NpcAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    Animator an = a.GetComponentInChildren<Animator>(true);
                    if (an == null) continue;
                    if (a.name.StartsWith("Man_") || a.name.StartsWith("Guard_")) men.Add(an.gameObject);
                    else if (a.name.StartsWith("Woman_")) women.Add(an.gameObject);
                }
                var p = GameObject.FindWithTag("Player");
                lwanoBody = p != null ? p.GetComponentInChildren<Animator>(true)?.gameObject : null;
            }
            if (kind == "lwano") return lwanoBody;
            var list = kind == "woman" ? women : men;
            return list.Count > 0 ? list[Random.Range(0, list.Count)] : null;
        }

        private static Material Solid(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c);
            return m;
        }

        private static readonly Color[] Pagne = { new Color(0.9f, 0.45f, 0.1f), new Color(0.15f, 0.45f, 0.8f), new Color(0.85f, 0.15f, 0.2f), new Color(0.95f, 0.8f, 0.2f), new Color(0.6f, 0.2f, 0.6f), new Color(0.2f, 0.6f, 0.4f) };

        private void Walk(GameObject body, Set set, Vector3 local, float speed, Kind kind)
        {
            if (body == null) return;
            var root = new GameObject("Walker");
            Vector3 dir = speed >= 0f ? Vector3.forward : Vector3.back;
            root.transform.SetPositionAndRotation(Origin(set) + local, Quaternion.LookRotation(dir));
            GameObject copy = Instantiate(body, root.transform);
            copy.transform.localPosition = Vector3.zero; copy.transform.localRotation = Quaternion.identity;
            copy.SetActive(true);
            foreach (MonoBehaviour mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
            var lod = copy.GetComponent<LODGroup>(); if (lod != null) lod.enabled = false;
            var anim = copy.GetComponent<Animator>();
            anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.Update(Random.Range(0f, 1f));
            Transform head = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            Transform chest = anim.isHuman ? (anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest)) : null;

            var block = new MaterialPropertyBlock();
            Color clothes = kind == Kind.Fardc ? new Color(0.3f, 0.36f, 0.22f) : Pagne[Random.Range(0, Pagne.Length)];
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.name.ToLowerInvariant().Contains("suit") || kind == Kind.Lwano) continue;
                r.GetPropertyBlock(block); block.SetColor("_BaseColor", clothes); r.SetPropertyBlock(block);
            }
            if (kind == Kind.Fardc && head != null)
            {
                // Helmet and rifle.
                Attach(PrimitiveType.Sphere, head, new Vector3(0f, 0.09f, -0.01f), new Vector3(0.27f, 0.2f, 0.3f), new Color(0.22f, 0.26f, 0.16f));
                // A torch on the rifle, lighting the road ahead.
                var torch = new GameObject("Torch").AddComponent<Light>();
                torch.type = LightType.Spot; torch.range = 22f; torch.spotAngle = 40f; torch.intensity = 5f; torch.color = new Color(1f, 0.95f, 0.85f); torch.shadows = LightShadows.None;
                torch.transform.SetParent(root.transform, false); torch.transform.localPosition = new Vector3(0.25f, 1.35f, 0.45f); torch.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
                var arms = root.AddComponent<NpcArms>();
                var ak = Resources.Load<WeaponDefinition>("Weapons/Weapon_ak47");
                if (ak != null) { arms.Arm(ak); StartCoroutine(Carry(arms, root.transform)); }
            }
            if (kind == Kind.Refugee && head != null)
                Attach(PrimitiveType.Cube, head, new Vector3(0f, 0.22f, 0f), new Vector3(0.62f, 0.32f, 0.45f), Pagne[Random.Range(0, Pagne.Length)] * 0.8f);
            if (kind == Kind.Lwano && chest != null)
                Attach(PrimitiveType.Cube, chest, -chest.InverseTransformDirection(root.transform.forward) * 0.2f, new Vector3(0.36f, 0.46f, 0.2f), new Color(0.12f, 0.12f, 0.12f));

            walkers.Add(new Walker { go = root, anim = anim, dir = dir, speed = Mathf.Abs(speed), phase = Random.value });
        }

        private IEnumerator Carry(NpcArms arms, Transform who)
        {
            yield return null;
            arms.Draw(true);
            while (arms != null) { arms.AimAt(who.position + who.forward * 10f + Vector3.up * 0.6f, false); yield return null; }
        }

        private void Attach(PrimitiveType type, Transform bone, Vector3 local, Vector3 scale, Color c)
        {
            var g = GameObject.CreatePrimitive(type);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(bone, false);
            g.transform.localPosition = local;
            g.transform.localRotation = Quaternion.identity;
            Vector3 ls = bone.lossyScale;
            g.transform.localScale = new Vector3(scale.x / Mathf.Max(0.001f, ls.x), scale.y / Mathf.Max(0.001f, ls.y), scale.z / Mathf.Max(0.001f, ls.z));
            g.GetComponent<Renderer>().sharedMaterial = Solid(c);
        }

        // ------------------------------------------------------------------ smoke and fire

        private static Material smokeMat;
        private void Smoke(Set set, string marker, float width, float height)
        {
            Transform s = setsRoot.Find("Set_" + set);
            if (s == null) return;
            foreach (Transform m in s)
            {
                if (m.name != "FX_" + marker) continue;
                var go = new GameObject("Smoke");
                go.transform.position = m.position;
                temp.Add(go);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.duration = 10f; main.loop = true; main.prewarm = true;
                main.startLifetime = 12f; main.startSpeed = height / 14f;
                main.startSize = new ParticleSystem.MinMaxCurve(width * 0.5f, width);
                main.startColor = new Color(0.22f, 0.21f, 0.2f, 0.55f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 120;
                var em = ps.emission; em.rateOverTime = 8f;
                var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 8f; shape.radius = width * 0.15f;
                shape.rotation = new Vector3(-90f, 0f, 0f);
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(width * 0.06f);
                vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0f);
                var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.2f));
                var col = ps.colorOverLifetime; col.enabled = true;
                var gr = new Gradient();
                gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                           new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
                col.color = gr;
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = SmokeMaterial();
                r.sortingFudge = 10f;
                ps.Play();
            }
        }

        private void Fire(Set set)
        {
            Transform s = setsRoot.Find("Set_" + set);
            if (s == null) return;
            foreach (Transform m in s)
            {
                if (m.name != "FX_Fire") continue;
                var l = new GameObject("Fire_Glow").AddComponent<Light>();
                l.transform.position = m.position + Vector3.up * 6f;
                l.type = LightType.Point; l.range = 70f; l.intensity = 8f; l.color = new Color(1f, 0.45f, 0.12f);
                temp.Add(l.gameObject);
            }
        }

        private static Material SmokeMaterial()
        {
            if (smokeMat != null) return smokeMat;
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x - N / 2f) / (N / 2f), dy = (y - N / 2f) / (N / 2f);
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a *= 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            tex.Apply();
            smokeMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            smokeMat.SetTexture("_BaseMap", tex);
            smokeMat.SetFloat("_Surface", 1f);
            smokeMat.SetFloat("_Blend", 0f);
            smokeMat.SetOverrideTag("RenderType", "Transparent");
            smokeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            smokeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            smokeMat.SetInt("_ZWrite", 0);
            smokeMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            smokeMat.renderQueue = 3000;
            return smokeMat;
        }

        // ------------------------------------------------------------------ setup / teardown

        private void Begin(float hour)
        {
            if (moon == null && hour > 20f)
            {
                // Moonlight for the night shots: cool, soft, enough to read people and roads against the fires.
                moon = new GameObject("Montage_Moon").AddComponent<Light>();
                moon.type = LightType.Directional; moon.color = new Color(0.62f, 0.72f, 1f); moon.intensity = 0.55f;
                moon.shadows = LightShadows.Soft; moon.shadowStrength = 0.6f;
                moon.transform.rotation = Quaternion.Euler(38f, 150f, 0f);
            }
            cam = FindFirstObjectByType<CameraModeController>();
            input = FindFirstObjectByType<PlayerInputReader>();
            if (input != null) input.SetGameplayInputEnabled(false);
            BuildUi();
            shot = new GameObject("Montage_Shot").transform;
            temp.Add(shot.gameObject);
            if (cam != null) cam.SetStoryOverride(shot, 0f);
            if (Camera.main != null) { oldFar = Camera.main.farClipPlane; Camera.main.farClipPlane = 6000f; }
            oldFog = RenderSettings.fogDensity; oldFogEnd = RenderSettings.fogEndDistance;
            RenderSettings.fogDensity = Mathf.Min(oldFog, 0.0006f);
            RenderSettings.fogEndDistance = Mathf.Max(oldFogEnd, 5000f);
            if (TimeOfDay.Instance != null) TimeOfDay.Instance.SetTime(hour);
            if (WeatherController.Instance != null) WeatherController.Instance.SetWeather(WeatherType.Cloudy, 0f);
            SkyOverride.Push("NightSky", 0.35f);     // real night sky photo with stars
        }

        private void Clear()
        {
            foreach (Walker w in walkers) if (w.go != null) Destroy(w.go);
            walkers.Clear();
            foreach (GameObject g in temp) if (g != null && g != shot.gameObject) Destroy(g);
            temp.RemoveAll(g => g == null || g != shot.gameObject);
        }

        private void End()
        {
            if (flash != null) flash.alpha = 0f;
            if (moon != null) Destroy(moon.gameObject);
            Clear();
            if (shot != null) Destroy(shot.gameObject);
            setsRoot.gameObject.SetActive(false);
            if (Camera.main != null && oldFar > 0f) Camera.main.farClipPlane = oldFar;
            RenderSettings.fogDensity = oldFog; RenderSettings.fogEndDistance = oldFogEnd;
            SkyOverride.Pop();
            if (cam != null) cam.ClearStoryOverride(0f);
            if (input != null) input.SetGameplayInputEnabled(true);
            done = true;
        }

        private IEnumerator FadeTo(CanvasGroup g, float to, float seconds)
        {
            float from = g.alpha;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) { g.alpha = Mathf.Lerp(from, to, t / seconds); yield return null; }
            g.alpha = to;
        }

        private void BuildUi()
        {
            var go = new GameObject("Montage_UI", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            go.GetComponent<Canvas>().sortingOrder = 185;
            var cs = go.GetComponent<CanvasScaler>(); cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; cs.referenceResolution = new Vector2(1920f, 1080f); cs.matchWidthOrHeight = 1f;
            // Cinema bars.
            foreach (float y in new[] { 0f, 1f })
            {
                var b = new GameObject("Bar", typeof(RectTransform), typeof(Image));
                b.transform.SetParent(go.transform, false);
                var r = (RectTransform)b.transform; r.anchorMin = new Vector2(0f, y); r.anchorMax = new Vector2(1f, y); r.pivot = new Vector2(0.5f, y); r.sizeDelta = new Vector2(0f, 90f);
                b.GetComponent<Image>().color = Color.black;
            }
            // Caption: white bold text in a dark box, top left (like a documentary).
            var box = new GameObject("Caption", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            box.transform.SetParent(go.transform, false);
            var br = (RectTransform)box.transform; br.anchorMin = br.anchorMax = br.pivot = new Vector2(0f, 1f); br.anchoredPosition = new Vector2(70f, -140f);
            box.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);
            var hl = box.GetComponent<HorizontalLayoutGroup>(); hl.padding = new RectOffset(22, 22, 10, 10);
            hl.childControlWidth = hl.childControlHeight = true;
            var fit = box.GetComponent<ContentSizeFitter>(); fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            captionGroup = box.GetComponent<CanvasGroup>(); captionGroup.alpha = 0f;
            var ct = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            ct.transform.SetParent(box.transform, false);
            caption = ct.GetComponent<TextMeshProUGUI>(); caption.fontSize = 34f; caption.fontStyle = FontStyles.Bold; caption.color = Color.white;
            // Big title, bottom left.
            var tt = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            tt.transform.SetParent(go.transform, false);
            var tr = (RectTransform)tt.transform; tr.anchorMin = new Vector2(0.05f, 0.12f); tr.anchorMax = new Vector2(0.95f, 0.34f); tr.offsetMin = tr.offsetMax = Vector2.zero;
            bigTitle = tt.GetComponent<TextMeshProUGUI>(); bigTitle.fontSize = 96f; bigTitle.fontStyle = FontStyles.Bold | FontStyles.Italic; bigTitle.alignment = TextAlignmentOptions.BottomLeft;
            bigTitle.text = "";
            // Rewind counter, top right.
            var ctr = new GameObject("Rewind", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(CanvasGroup));
            ctr.transform.SetParent(go.transform, false);
            var crt = (RectTransform)ctr.transform; crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f); crt.anchoredPosition = new Vector2(-70f, -140f); crt.sizeDelta = new Vector2(700f, 50f);
            counter = ctr.GetComponent<TextMeshProUGUI>(); counter.fontSize = 30f; counter.fontStyle = FontStyles.Bold; counter.alignment = TextAlignmentOptions.Right; counter.color = Color.white;
            counterGroup = ctr.GetComponent<CanvasGroup>(); counterGroup.alpha = 0f;
            // Fades.
            black = Overlay(go.transform, "Black", Color.black);
            flash = Overlay(go.transform, "Flash", new Color(0.78f, 0.82f, 0.9f));     // cool grey, like a tape rewinding
            sfx = KivuVita.Audio.QuietSource.Add(go); sfx.playOnAwake = false; sfx.spatialBlend = 0f;
        }

        private static CanvasGroup Overlay(Transform parent, string name, Color c)
        {
            var o = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            o.transform.SetParent(parent, false);
            var r = (RectTransform)o.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            o.GetComponent<Image>().color = c; o.GetComponent<Image>().raycastTarget = false;
            var g = o.GetComponent<CanvasGroup>(); g.alpha = 0f; g.blocksRaycasts = false;
            return g;
        }
    }
}
