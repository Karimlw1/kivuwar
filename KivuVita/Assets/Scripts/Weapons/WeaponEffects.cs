using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using KivuVita.Cameras;
using KivuVita.NPC;

namespace KivuVita.Weapons
{
    /// <summary>
    /// Every weapon effect, made in code (no assets needed): muzzle flash with light and smoke, brass shells,
    /// tracers, impacts that depend on what was hit (dust and chips on ground and walls, splinters on wood, sparks
    /// on tin, blood on people, splashes in water), bullet holes that stay, and RPG rockets with explosions.
    /// One particle system per effect, emitted where needed: cheap enough for integrated graphics.
    /// Sounds: Resources/WeaponAudio (Impact_Dirt, Impact_Wood, Impact_Metal, Impact_Flesh, Ricochet, Explosion, Shell, Rocket).
    /// </summary>
    public class WeaponEffects : MonoBehaviour
    {
        private static WeaponEffects instance;
        public static WeaponEffects Instance
        {
            get
            {
                if (instance == null) instance = new GameObject("Weapon_Effects").AddComponent<WeaponEffects>();
                return instance;
            }
        }

        private enum Surface { Dirt, Stone, Wood, Metal, Flesh, Water }

        private ParticleSystem dust, chips, sparks, splinters, bloodMist, bloodDrops, flash, smoke, shells, fire, bigSmoke, splash;
        private Light flashLight, blastLight;
        private float flashLevel, blastLevel;
        private Material holeMat, bloodMat, scorchMat, tracerMat;
        private readonly List<GameObject> marks = new List<GameObject>();
        private int markIndex;
        private const int MaxMarks = 120;

        private class TracerLine { public LineRenderer line; public Vector3 from, dir; public float length, travelled; public bool active; }
        private readonly List<TracerLine> tracers = new List<TracerLine>();
        private readonly Dictionary<string, AudioClip> sounds = new Dictionary<string, AudioClip>();
        private int lastImpactSoundFrame;

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            foreach (AudioClip c in Resources.LoadAll<AudioClip>("WeaponAudio")) sounds[c.name] = c;

            Texture2D soft = Radial(64, (r, a) => Mathf.Pow(Mathf.Clamp01(1f - r), 2f));
            Texture2D puff = Radial(128, (r, a) => Mathf.Clamp01(1f - r) * (0.75f + 0.25f * Mathf.PerlinNoise(Mathf.Cos(a) * 3f + 5f, Mathf.Sin(a) * 3f + r * 4f)));
            Texture2D star = Radial(64, (r, a) => Mathf.Clamp01(Mathf.Pow(1f - r, 3f) * 1.4f + Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2.5f)), 30f) * Mathf.Clamp01(1f - r) * 0.8f));
            Texture2D hole = Radial(64, (r, a) => r < 0.18f ? 1f : Mathf.Clamp01(1f - (r - 0.18f) / 0.5f) * (0.55f + 0.45f * Mathf.PerlinNoise(Mathf.Cos(a) * 4f, Mathf.Sin(a) * 4f)), true);
            Texture2D splat = Radial(128, (r, a) => Mathf.Clamp01((0.55f + 0.35f * Mathf.PerlinNoise(Mathf.Cos(a) * 2.5f + 3f, Mathf.Sin(a) * 2.5f)) - r) * 3f, true);

            Material add = Mat(star, true), alpha = Mat(puff, false), softAdd = Mat(soft, true), softAlpha = Mat(soft, false);
            holeMat = Mat(hole, false); holeMat.color = new Color(0.06f, 0.05f, 0.05f, 0.95f);
            bloodMat = Mat(splat, false); bloodMat.color = new Color(0.28f, 0.01f, 0.01f, 0.92f);
            scorchMat = Mat(splat, false); scorchMat.color = new Color(0.03f, 0.03f, 0.03f, 0.85f);
            tracerMat = Mat(soft, true); tracerMat.color = new Color(1f, 0.8f, 0.45f, 1f);

            dust = PS("Dust", alpha, 0.05f, false, 2f, true, 1f, 2.2f);
            chips = PS("Chips", softAlpha, 1.2f, true, 0f, false, 1f, 1f);
            sparks = PS("Sparks", softAdd, 1f, true, 0.5f, false, 1f, 0.6f);
            splinters = PS("Splinters", softAlpha, 1.5f, true, 0.3f, false, 1f, 1f);
            bloodMist = PS("Blood_Mist", alpha, 0.1f, false, 3f, true, 1f, 1.8f);
            bloodDrops = PS("Blood_Drops", softAlpha, 1.6f, true, 0f, false, 1f, 1f);
            flash = PS("Muzzle_Flash", add, 0f, false, 0f, false, 1f, 1.3f);
            smoke = PS("Gun_Smoke", alpha, -0.04f, false, 1.5f, true, 1f, 3f);
            fire = PS("Explosion_Fire", add, -0.1f, false, 3f, true, 1f, 1.8f);
            bigSmoke = PS("Explosion_Smoke", alpha, -0.08f, false, 0.8f, true, 1f, 2.5f);
            splash = PS("Water_Splash", softAlpha, 1.4f, true, 0.4f, false, 1f, 1f);
            shells = ShellPS();

            flashLight = MakeLight("Muzzle_Light", new Color(1f, 0.75f, 0.45f), 7f);
            blastLight = MakeLight("Blast_Light", new Color(1f, 0.6f, 0.3f), 28f);
            for (int i = 0; i < 12; i++)
            {
                var go = new GameObject("Tracer");
                go.transform.SetParent(transform, false);
                LineRenderer l = go.AddComponent<LineRenderer>();
                l.sharedMaterial = tracerMat;
                l.positionCount = 2;
                l.startWidth = 0.018f; l.endWidth = 0.006f;
                l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                l.receiveShadows = false;
                l.enabled = false;
                tracers.Add(new TracerLine { line = l });
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            flashLevel = Mathf.MoveTowards(flashLevel, 0f, dt * 25f);
            flashLight.intensity = flashLevel * 4f;
            flashLight.enabled = flashLevel > 0.01f;
            blastLevel = Mathf.MoveTowards(blastLevel, 0f, dt * 3f);
            blastLight.intensity = blastLevel * 10f;
            blastLight.enabled = blastLevel > 0.01f;
            foreach (TracerLine t in tracers)
            {
                if (!t.active) continue;
                t.travelled += 650f * dt;
                float head = Mathf.Min(t.travelled, t.length), tail = Mathf.Max(0f, t.travelled - 7f);
                if (tail >= t.length) { t.active = false; t.line.enabled = false; continue; }
                t.line.SetPosition(0, t.from + t.dir * tail);
                t.line.SetPosition(1, t.from + t.dir * head);
            }
        }

        // ------------------------------------------------------------------ guns

        public void MuzzleFlash(Transform muzzle, WeaponKind kind)
        {
            float size = kind == WeaponKind.Pistol ? 0.3f : kind == WeaponKind.Shotgun ? 0.65f : kind == WeaponKind.Launcher ? 1.2f : kind == WeaponKind.MachineGun ? 0.55f : 0.45f;
            Vector3 p = muzzle.position;
            Vector3 f = muzzle.forward;
            Emit(flash, p + f * size * 0.25f, Vector3.zero, size * Random.Range(0.85f, 1.15f), 0.05f, new Color(1f, 0.85f, 0.6f, 1f), Random.Range(0f, 360f));
            Emit(flash, p + f * size * 0.55f, f * 2f, size * 0.6f, 0.04f, new Color(1f, 0.7f, 0.4f, 0.9f), Random.Range(0f, 360f));
            Emit(smoke, p + f * 0.1f, f * 0.6f + Vector3.up * 0.3f, size * 0.5f, Random.Range(0.9f, 1.6f), new Color(0.7f, 0.7f, 0.7f, 0.22f), Random.Range(0f, 360f));
            flashLight.transform.position = p + f * 0.3f;
            flashLevel = 1f;
        }

        public void Shell(Vector3 at, Vector3 velocity, bool shotgunShell)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = at,
                velocity = velocity + Random.insideUnitSphere * 0.4f,
                startSize3D = shotgunShell ? new Vector3(0.022f, 0.032f, 0.022f) : new Vector3(0.011f, 0.019f, 0.011f),
                startLifetime = 4f,
                startColor = shotgunShell ? new Color(0.7f, 0.12f, 0.1f) : new Color(0.85f, 0.65f, 0.25f),
                rotation3D = Random.insideUnitSphere * 180f,
                angularVelocity3D = Random.insideUnitSphere * 900f,
            };
            shells.Emit(ep, 1);
            if (sounds.TryGetValue("Shell", out AudioClip c)) StartCoroutine(Delayed(c, at + Vector3.down * 1.2f, 0.45f, 0.25f));
        }

        public void Tracer(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            if (d.magnitude < 4f) return;
            foreach (TracerLine t in tracers)
            {
                if (t.active) continue;
                t.active = true; t.from = from; t.dir = d.normalized; t.length = d.magnitude; t.travelled = 1.5f;
                t.line.enabled = true;
                return;
            }
        }

        // ------------------------------------------------------------------ impacts

        public void Impact(RaycastHit h, Vector3 dir, bool flesh, bool melee = false)
        {
            Surface s = flesh ? Surface.Flesh : Classify(h.collider);
            Vector3 p = h.point, n = h.normal.sqrMagnitude > 0.1f ? h.normal : -dir;
            Vector3 bounce = Vector3.Reflect(dir, n);
            switch (s)
            {
                case Surface.Dirt:
                case Surface.Stone:
                {
                    Color c = s == Surface.Dirt ? new Color(0.52f, 0.43f, 0.33f, 0.7f) : new Color(0.62f, 0.6f, 0.56f, 0.65f);
                    for (int i = 0; i < 4; i++)
                        Emit(dust, p + n * 0.05f, n * Random.Range(0.4f, 1.4f) + Random.insideUnitSphere * 0.4f, Random.Range(0.18f, 0.42f), Random.Range(1.1f, 2.2f), c, Random.Range(0f, 360f));
                    for (int i = 0; i < 7; i++)
                        Emit(chips, p, (n + bounce + Random.insideUnitSphere * 0.7f).normalized * Random.Range(2.5f, 6f), Random.Range(0.01f, 0.03f), Random.Range(0.4f, 0.9f), c * 0.6f + new Color(0, 0, 0, 1), 0f);
                    break;
                }
                case Surface.Wood:
                    for (int i = 0; i < 9; i++)
                        Emit(splinters, p, (n + Random.insideUnitSphere * 0.8f).normalized * Random.Range(2f, 5f), Random.Range(0.012f, 0.03f), Random.Range(0.5f, 1.1f), new Color(0.62f, 0.47f, 0.3f, 1f), 0f);
                    Emit(dust, p + n * 0.05f, n * 0.6f, 0.2f, 1f, new Color(0.6f, 0.5f, 0.38f, 0.45f), Random.Range(0f, 360f));
                    break;
                case Surface.Metal:
                    for (int i = 0; i < 12; i++)
                        Emit(sparks, p + n * 0.02f, (bounce + Random.insideUnitSphere * 0.6f).normalized * Random.Range(3f, 9f), Random.Range(0.012f, 0.025f), Random.Range(0.12f, 0.4f), new Color(1f, 0.8f, 0.45f, 1f), 0f);
                    Emit(dust, p + n * 0.04f, n * 0.4f, 0.12f, 0.6f, new Color(0.5f, 0.5f, 0.5f, 0.3f), 0f);
                    break;
                case Surface.Flesh:
                    for (int i = 0; i < 3; i++)
                        Emit(bloodMist, p, (dir * 0.8f + Random.insideUnitSphere * 0.5f) * 1.2f, Random.Range(0.12f, 0.28f), Random.Range(0.25f, 0.5f), new Color(0.38f, 0.02f, 0.02f, 0.8f), Random.Range(0f, 360f));
                    for (int i = 0; i < 12; i++)
                        Emit(bloodDrops, p, (dir + Random.insideUnitSphere * 0.7f).normalized * Random.Range(1.5f, 4f), Random.Range(0.012f, 0.03f), Random.Range(0.5f, 0.9f), new Color(0.3f, 0.01f, 0.01f, 1f), 0f);
                    BloodSplat(p, dir);
                    break;
                case Surface.Water:
                    for (int i = 0; i < 14; i++)
                        Emit(splash, p, (Vector3.up * 2f + Random.insideUnitSphere).normalized * Random.Range(1.5f, 4f), Random.Range(0.015f, 0.04f), Random.Range(0.4f, 0.8f), new Color(0.8f, 0.85f, 0.9f, 0.7f), 0f);
                    break;
            }
            if (s != Surface.Flesh && s != Surface.Water && !melee) Mark(holeMat, p, n, Random.Range(0.05f, 0.08f), h.collider);

            if (Time.frameCount != lastImpactSoundFrame)
            {
                lastImpactSoundFrame = Time.frameCount;
                string key = s == Surface.Wood ? "Impact_Wood" : s == Surface.Metal ? (Random.value < 0.35f ? "Ricochet" : "Impact_Metal") : s == Surface.Flesh ? "Impact_Flesh" : "Impact_Dirt";
                if (sounds.TryGetValue(key, out AudioClip c)) AudioSource.PlayClipAtPoint(c, p, 0.7f);
            }
        }

        private static Surface Classify(Collider c)
        {
            if (c is TerrainCollider) return Surface.Dirt;
            string n = c.name.ToLowerInvariant();
            Renderer r = c.GetComponent<Renderer>();
            if (r != null && r.sharedMaterial != null) n += " " + r.sharedMaterial.name.ToLowerInvariant();
            if (n.Contains("water") || n.Contains("river") || n.Contains("puddle")) return Surface.Water;
            if (n.Contains("metal") || n.Contains("roof") || n.Contains("tin") || n.Contains("pole") || n.Contains("lamp") || n.Contains("drum") ||
                n.Contains("jerry") || n.Contains("pot") || n.Contains("brasero") || n.Contains("barbell") || n.Contains("truck") || n.Contains("car")) return Surface.Metal;
            if (n.Contains("plank") || n.Contains("wood") || n.Contains("shack") || n.Contains("trunk") || n.Contains("bark") || n.Contains("door") ||
                n.Contains("table") || n.Contains("chair") || n.Contains("bench") || n.Contains("stall") || n.Contains("stool") || n.Contains("shutter")) return Surface.Wood;
            if (n.Contains("road") || n.Contains("ground") || n.Contains("dirt") || n.Contains("path")) return Surface.Dirt;
            return Surface.Stone;
        }

        private void BloodSplat(Vector3 p, Vector3 dir)
        {
            if (Physics.Raycast(p, (dir + Vector3.down * 0.6f).normalized, out RaycastHit wall, 2.5f, ~0, QueryTriggerInteraction.Ignore) &&
                wall.collider.GetComponentInParent<IDamageable>() == null)
                Mark(bloodMat, wall.point, wall.normal, Random.Range(0.25f, 0.5f), wall.collider);
        }

        /// <summary>A flat mark (bullet hole, blood, scorch) stuck to a surface. The oldest disappear first.</summary>
        public void Mark(Material mat, Vector3 p, Vector3 n, float size, Collider on)
        {
            GameObject q;
            if (marks.Count < MaxMarks)
            {
                q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.name = "Mark";
                var r = q.GetComponent<Renderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                marks.Add(q);
            }
            else
            {
                q = marks[markIndex];
                markIndex = (markIndex + 1) % MaxMarks;
            }
            q.GetComponent<Renderer>().sharedMaterial = mat;
            q.transform.SetParent(on != null && on.attachedRigidbody == null ? on.transform : null, true);
            q.transform.position = p + n * 0.006f;
            q.transform.rotation = Quaternion.LookRotation(-n) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            Vector3 ls = q.transform.parent != null ? q.transform.parent.lossyScale : Vector3.one;
            q.transform.localScale = new Vector3(size / Mathf.Max(0.001f, Mathf.Abs(ls.x)), size / Mathf.Max(0.001f, Mathf.Abs(ls.y)), 1f / Mathf.Max(0.001f, Mathf.Abs(ls.z)));
            q.SetActive(true);
        }

        public Material BloodMaterial => bloodMat;

        // ------------------------------------------------------------------ rockets and explosions

        public void FireRocket(Vector3 origin, Vector3 dir, WeaponDefinition w, Transform owner)
        {
            var go = new GameObject("Rocket");
            go.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(dir));
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(go.transform, false);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(0.08f, 0.25f, 0.08f);
            body.GetComponent<Renderer>().material.color = new Color(0.25f, 0.3f, 0.2f);
            var trail = go.AddComponent<ParticleSystem>();
            var main = trail.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 2.5f; main.startSpeed = 0.3f; main.startSize = 0.35f;
            main.startColor = new Color(0.75f, 0.75f, 0.72f, 0.35f);
            var em = trail.emission; em.rateOverTime = 90f;
            var sh = trail.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.05f;
            var sz = trail.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, 2.5f));
            var col = trail.colorOverLifetime; col.enabled = true; col.color = Fade();
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = bigSmoke.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            go.AddComponent<Rocket>().Launch(this, dir * 75f, w, owner);
            if (sounds.TryGetValue("Rocket", out AudioClip c)) AudioSource.PlayClipAtPoint(c, origin, 1f);
        }

        public void Explode(Vector3 p, float damage, float radius)
        {
            for (int i = 0; i < 22; i++)
                Emit(fire, p + Random.insideUnitSphere * 0.5f, Random.insideUnitSphere * Random.Range(3f, 8f) + Vector3.up * 2f, Random.Range(1f, 2.6f), Random.Range(0.35f, 0.8f), new Color(1f, Random.Range(0.45f, 0.7f), 0.2f, 1f), Random.Range(0f, 360f));
            for (int i = 0; i < 26; i++)
                Emit(bigSmoke, p + Random.insideUnitSphere * 1.2f, Random.insideUnitSphere * 2f + Vector3.up * Random.Range(1f, 3f), Random.Range(1.8f, 4f), Random.Range(4f, 8f), new Color(0.18f, 0.17f, 0.16f, 0.65f), Random.Range(0f, 360f));
            for (int i = 0; i < 40; i++)
                Emit(chips, p + Vector3.up * 0.2f, (Random.insideUnitSphere + Vector3.up * 1.2f).normalized * Random.Range(6f, 16f), Random.Range(0.03f, 0.09f), Random.Range(1f, 2.2f), new Color(0.25f, 0.2f, 0.16f, 1f), 0f);
            for (int i = 0; i < 16; i++)
            {
                Vector3 ring = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                Emit(dust, p + ring * 0.5f, ring * Random.Range(5f, 9f), Random.Range(1f, 2f), Random.Range(1.5f, 3f), new Color(0.5f, 0.42f, 0.33f, 0.55f), 0f);
            }
            blastLight.transform.position = p + Vector3.up * 1.5f;
            blastLevel = 1f;
            if (Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit g, 2f, ~0, QueryTriggerInteraction.Ignore))
                Mark(scorchMat, g.point, g.normal, radius * 0.7f, g.collider);

            var done = new HashSet<IDamageable>();
            foreach (Collider c in Physics.OverlapSphere(p, radius, ~0, QueryTriggerInteraction.Ignore))
            {
                IDamageable d = c.GetComponentInParent<IDamageable>();
                float k = 1f - Mathf.Clamp01(Vector3.Distance(c.ClosestPoint(p), p) / radius);
                if (d != null && done.Add(d)) d.TakeHit(damage * k, c.ClosestPoint(p), (c.transform.position - p).normalized, c);
                if (c.attachedRigidbody != null) c.attachedRigidbody.AddExplosionForce(damage * 4f, p, radius, 1.5f, ForceMode.Impulse);
            }
            if (sounds.TryGetValue("Explosion", out AudioClip clip)) AudioSource.PlayClipAtPoint(clip, p, 1f);
            CameraModeController cam = FindFirstObjectByType<CameraModeController>();
            if (cam != null) cam.AddShake(Mathf.Clamp01(1.2f - Vector3.Distance(cam.transform.position, p) / 40f));
            TownAlarm.Raise(p, 150f);
        }

        // ------------------------------------------------------------------ building blocks

        private static void Emit(ParticleSystem ps, Vector3 pos, Vector3 vel, float size, float life, Color color, float rotation)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = pos, velocity = vel, startSize = size, startLifetime = life, startColor = color, rotation = rotation,
            };
            ps.Emit(ep, 1);
        }

        private IEnumerator Delayed(AudioClip c, Vector3 at, float delay, float volume)
        {
            yield return new WaitForSeconds(delay);
            AudioSource.PlayClipAtPoint(c, at, volume);
        }

        private ParticleSystem PS(string name, Material mat, float gravity, bool stretch, float drag, bool grow, float from, float to)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            if (drag > 0f)
            {
                var lim = ps.limitVelocityOverLifetime;
                lim.enabled = true; lim.drag = drag; lim.multiplyDragByParticleSize = false; lim.multiplyDragByParticleVelocity = false;
            }
            if (grow)
            {
                var sz = ps.sizeOverLifetime;
                sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, from * 0.6f, 1f, to));
            }
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade();
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            r.velocityScale = 0.04f; r.lengthScale = 2.5f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        private ParticleSystem ShellPS()
        {
            var go = new GameObject("Shells");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 300;
            main.gravityModifier = 1f;
            main.startSize3D = true;
            main.startRotation3D = true;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var col = ps.collision;
            col.enabled = true; col.type = ParticleSystemCollisionType.World; col.quality = ParticleSystemCollisionQuality.Low;
            col.bounce = 0.3f; col.dampen = 0.4f; col.lifetimeLoss = 0f;
            var rot = ps.rotationOverLifetime; rot.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            var brass = new Material(Shader.Find("Universal Render Pipeline/Particles/Lit"));
            brass.SetFloat("_Smoothness", 0.75f);
            brass.SetFloat("_Metallic", 0.9f);
            r.sharedMaterial = brass;
            r.alignment = ParticleSystemRenderSpace.World;
            ps.Play();
            return ps;
        }

        private Light MakeLight(string name, Color c, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = 0f;
            l.shadows = LightShadows.None; l.enabled = false;
            return l;
        }

        private static Gradient Fade()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        private static Material Mat(Texture2D tex, bool additive)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.SrcAlpha : UnityEngine.Rendering.BlendMode.SrcAlpha));
            m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = 3000;
            return m;
        }

        private static Texture2D Radial(int size, System.Func<float, float, float> alpha, bool mipmaps = false)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, mipmaps);
            t.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(Mathf.Sqrt(dx * dx + dy * dy), Mathf.Atan2(dy, dx)))));
                }
            t.Apply();
            return t;
        }

        /// <summary>RPG rocket in flight: fast, drops a little, explodes on whatever it touches.</summary>
        private class Rocket : MonoBehaviour
        {
            private WeaponEffects fx; private Vector3 velocity; private WeaponDefinition w; private Transform owner; private float born;

            public void Launch(WeaponEffects f, Vector3 v, WeaponDefinition weapon, Transform from)
            {
                fx = f; velocity = v; w = weapon; owner = from; born = Time.time;
            }

            private void Update()
            {
                float dt = Time.deltaTime;
                velocity += Vector3.down * 2.5f * dt;
                Vector3 step = velocity * dt;
                foreach (RaycastHit h in Physics.RaycastAll(transform.position, step.normalized, step.magnitude, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (owner != null && h.collider.transform.IsChildOf(owner)) continue;
                    Blow(h.point);
                    return;
                }
                transform.position += step;
                transform.rotation = Quaternion.LookRotation(velocity);
                if (Time.time - born > 6f) Blow(transform.position);
            }

            private void Blow(Vector3 at)
            {
                fx.Explode(at, w.damage, Mathf.Max(2f, w.explosionRadius));
                var trail = GetComponent<ParticleSystem>();
                trail.transform.SetParent(null);
                var em = trail.emission; em.enabled = false;
                foreach (Transform c in transform) Destroy(c.gameObject);
                Destroy(this);
                Destroy(gameObject, 3f);
            }
        }
    }
}
