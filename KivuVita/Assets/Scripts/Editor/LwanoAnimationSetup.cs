using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using KivuVita.Player;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 4. Set Up Lwano Animations.
    /// Reads every Mixamo FBX in the Lwano folder, sets it up as a Humanoid animation, builds
    /// Lwano.controller (idle/walk/run blend, crouch, jump, plus every extra clip as an action state)
    /// and connects it to the player in the open scene.
    /// Run it again whenever you add animations: missing movement clips are picked up automatically.
    /// </summary>
    public static class LwanoAnimationSetup
    {
        private const string Folder = "Assets/Models/Characters/Lwano";
        private const string ControllerPath = Folder + "/Lwano.controller";

        private const string MaskPath = Folder + "/Lwano_UpperBody.mask";

        // Fallback speeds for "In Place" clips, which carry no speed information of their own.
        // Clips with root motion (e.g. the Action Adventure Pack) report their real speed instead.
        private const float DefaultWalkSpeed = 1.5f;
        private const float DefaultRunSpeed = 3.6f;
        private const float DefaultCrouchSpeed = 0.9f;

        // Actions are fast in real time: full-body (standing) and upper-body (moving) durations.
        private const float FullBodyActionSeconds = 1.1f;
        private const float UpperBodyActionSeconds = 0.7f;

        [MenuItem("KivuVita/4. Set Up Lwano Animations", priority = 4)]
        public static void SetUpFromMenu()
        {
            Dictionary<string, AnimationClip> clips = ImportClips();
            if (clips.Count == 0)
            {
                EditorUtility.DisplayDialog("Lwano animations", "No animation FBX files found in " + Folder, "OK");
                return;
            }

            AnimatorController controller = BuildController(clips, out string report);

            GameObject player = GameObject.Find("Player_Lwano");
            if (player != null && AttachToPlayer(player, controller))
            {
                EditorSceneManager.MarkSceneDirty(player.scene);
                EditorSceneManager.SaveOpenScenes();
            }

            Debug.Log("[KivuVita] Lwano animations:\n" + report);
            EditorUtility.DisplayDialog("Lwano animations", report, "OK");
        }

        /// <summary>Used by the scene builder: connects an existing controller, if there is one.</summary>
        public static bool AttachExisting(GameObject player)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            return controller != null && AttachToPlayer(player, controller);
        }

        // ------------------------------------------------------------ import

        /// <summary>Names of clips made for Lwano's own Mixamo rig (preferred over older clips).</summary>
        private static readonly HashSet<string> RigClips = new HashSet<string>();

        private static Dictionary<string, AnimationClip> ImportClips()
        {
            var result = new Dictionary<string, AnimationClip>();
            RigClips.Clear();
            bool mixamoRig = LwanoModelSetup.UsesMixamoRig;
            Avatar rigAvatar = null;
            if (mixamoRig)
            {
                LwanoModelSetup.ConfigureImporter();
                rigAvatar = AssetDatabase.LoadAllAssetsAtPath(LwanoModelSetup.MixamoModelPath).OfType<Avatar>().FirstOrDefault();
            }
            string rigFolder = mixamoRig ? Path.GetDirectoryName(LwanoModelSetup.MixamoModelPath).Replace('\\', '/') : null;

            Avatar clipAvatar = null;
            if (mixamoRig)
            {
                string firstClip = Directory.GetFiles(rigFolder, "*@*.fbx").Select(f => f.Replace('\\', '/')).FirstOrDefault();
                if (firstClip != null) clipAvatar = BuildSharedClipAvatar(firstClip, rigFolder);
                Debug.Log("[KivuVita] shared clip avatar: " + (clipAvatar != null ? "ok" : "FAILED"));
            }

            // Lwano's own clips first, so they win over older clips with the same name.
            IEnumerable<string> files = Directory.GetFiles(Folder, "*.fbx", SearchOption.AllDirectories)
                .Select(f => f.Replace('\\', '/'))
                .OrderBy(f => rigFolder != null && f.StartsWith(rigFolder + "/") ? 0 : 1);
            foreach (string assetPath in files)
            {
                string fileName = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
                if (fileName == "lwano" || fileName == "lwano_for_mixamo") continue;   // the character itself
                if (fileName.Contains("bot")) continue;     // Mixamo pack sample character (X Bot / Y Bot)

                bool onRig = rigFolder != null && assetPath.StartsWith(rigFolder + "/");
                string clipName = CleanName(assetPath);
                if (result.ContainsKey(clipName)) continue;
                // With Lwano's own rig, old movement clips (made for another skeleton) are not used.
                // Crouch and jump are still allowed from older clips until they are downloaded for Lwano.
                string lower = clipName.ToLowerInvariant();
                if (mixamoRig && !onRig && IsMovementName(clipName) && !lower.Contains("crouch") && !lower.Contains("jump")) continue;

                var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (importer == null) continue;
                bool loop = IsLooping(clipName);

                bool changed = false;
                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    changed = true;
                }
                if (onRig && clipAvatar != null &&
                    (importer.avatarSetup != ModelImporterAvatarSetup.CopyFromOther || importer.sourceAvatar != clipAvatar))
                {
                    // Every clip shares one avatar with Lwano's own rest pose (both legs neutral and
                    // symmetric). An avatar made from an animation file takes its rest pose from the
                    // motion itself, which made the left leg swing out.
                    importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                    importer.sourceAvatar = clipAvatar;
                    importer.SaveAndReimport();
                    if (importer.defaultClipAnimations.Length == 0)
                    {
                        Debug.LogWarning("[KivuVita] " + clipName + ": shared avatar did not fit, using the file's own.");
                        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                        importer.sourceAvatar = null;
                        changed = true;
                    }
                }
                if (importer.materialImportMode != ModelImporterMaterialImportMode.None)
                {
                    importer.materialImportMode = ModelImporterMaterialImportMode.None;
                    changed = true;
                }
                if (changed) importer.SaveAndReimport();

                ModelImporterClipAnimation[] settings = importer.defaultClipAnimations;
                if (settings.Length == 0) continue;
                foreach (ModelImporterClipAnimation c in settings)
                {
                    c.name = clipName;
                    c.loopTime = loop;
                    c.loopPose = loop;
                    // The CharacterController moves and turns Lwano, not the animation.
                    // Root rotation and XZ are NOT baked into the pose: they stay as root motion,
                    // which the Animator ignores (Apply Root Motion is off). So any weaving path
                    // recorded in a clip is thrown away and the body stays centred on the real path.
                    c.lockRootRotation = false;
                    c.lockRootPositionXZ = false;
                    // Height is baked, measured from the feet, so he stays on the ground.
                    c.lockRootHeightY = true;
                    c.keepOriginalPositionY = false;
                    c.heightFromFeet = true;
                    c.rotationOffset = 0f;
                    c.mirror = false;
                }
                importer.clipAnimations = settings;
                importer.SaveAndReimport();

                AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(assetPath)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(a => !a.name.StartsWith("__preview__"));
                if (clip != null && onRig && IsMovementName(clipName))
                {
                    // Lwano's own in-place movement clips: keep the real foot paths.
                    // If the body's turn and sideways sway were thrown away, the feet (which are
                    // stored relative to the body) would swing left and right and drift to one side.
                    // Baking them into the pose plants the feet straight; Unity centres the clip
                    // on its average direction, so he still runs dead straight.
                    Vector3 v = clip.averageSpeed;
                    bool inPlace = new Vector2(v.x, v.z).magnitude < 0.3f;
                    foreach (ModelImporterClipAnimation c in settings)
                    {
                        c.lockRootRotation = true;
                        c.keepOriginalOrientation = false;
                        if (inPlace)
                        {
                            c.lockRootPositionXZ = true;
                            c.keepOriginalPositionXZ = false;
                        }
                    }
                    importer.clipAnimations = settings;
                    importer.SaveAndReimport();
                    clip = AssetDatabase.LoadAllAssetsAtPath(assetPath)
                        .OfType<AnimationClip>()
                        .FirstOrDefault(a => !a.name.StartsWith("__preview__"));
                }
                if (clip != null)
                {
                    result[clipName] = clip;
                    if (onRig) RigClips.Add(clipName);
                }
            }
            return result;
        }

        /// <summary>
        /// Builds one humanoid avatar from an animation file's skeleton, using the bone mapping and the
        /// rest pose of the character file, and saves it next to the clips.
        /// </summary>
        private static Avatar BuildSharedClipAvatar(string clipPath, string folder)
        {
            var modelImporter = AssetImporter.GetAtPath(LwanoModelSetup.MixamoModelPath) as ModelImporter;
            var clipAsset = AssetDatabase.LoadAssetAtPath<GameObject>(clipPath);
            if (modelImporter == null || clipAsset == null) return null;
            HumanDescription hd = modelImporter.humanDescription;
            if (hd.human == null || hd.human.Length == 0 || hd.skeleton == null) return null;

            GameObject inst = Object.Instantiate(clipAsset);
            try
            {
                var present = new HashSet<string>(inst.GetComponentsInChildren<Transform>(true).Select(t => t.name));
                // In the animation files Unity folds the top "Lwano" node into the file's root object,
                // so bones whose parent was "Lwano" now hang directly under the root: re-parent them.
                var parentField = typeof(SkeletonBone).GetField("parentName",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                var skeleton = new List<SkeletonBone>
                {
                    new SkeletonBone { name = inst.name, position = inst.transform.localPosition,
                        rotation = inst.transform.localRotation, scale = inst.transform.localScale }
                };
                foreach (SkeletonBone b in hd.skeleton)
                {
                    if (b.name == inst.name || !present.Contains(b.name) || b.name.EndsWith("(Clone)")) continue;
                    object boxed = b;
                    if (parentField != null)
                    {
                        Transform t = inst.GetComponentsInChildren<Transform>(true).First(x => x.name == b.name);
                        string realParent = t.parent != null ? t.parent.name : "";
                        parentField.SetValue(boxed, realParent);
                    }
                    skeleton.Add((SkeletonBone)boxed);
                }
                hd.skeleton = skeleton.ToArray();
                Avatar avatar = AvatarBuilder.BuildHumanAvatar(inst, hd);
                if (avatar == null || !avatar.isValid || !avatar.isHuman) return null;
                avatar.name = "Lwano_ClipAvatar";
                string path = folder + "/Lwano_ClipAvatar.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(avatar, path);
                AssetDatabase.SaveAssets();
                return AssetDatabase.LoadAssetAtPath<Avatar>(path);
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        private static string CleanName(string assetPath)
        {
            string n = Path.GetFileNameWithoutExtension(assetPath);
            int at = n.IndexOf('@');
            if (at >= 0) n = n.Substring(at + 1);                       // "Lwano_for_mixamo@Running"
            if (n.ToLowerInvariant().StartsWith("lwano_")) n = n.Substring(6);
            return n.Trim();
        }

        private static bool IsLooping(string name)
        {
            string n = name.ToLowerInvariant();
            if (n.Contains("stop") || n.Contains("to ") || n.Contains("turn") || n.Contains("landing") || n.Contains("roll")) return false;
            return n.Contains("idle") || n.Contains("walk") || n.Contains("run") || n.Contains("sprint") || n.Contains("pose") ||
                   n.Contains("scared") || n.Contains("sneak") || n.Contains("talking") || n.Contains("strafe") || n.Contains("aim") ||
                   n.Contains("cheer") || n.Contains("clap");
        }

        private static bool IsMovementName(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("idle") || n.Contains("walk") || n.Contains("run") || n.Contains("jump") || n.Contains("crouch");
        }

        // ------------------------------------------------------------ controller

        /// <summary>First clip whose name is exactly one of the preferred names, otherwise the first that matches.</summary>
        private static AnimationClip Pick(Dictionary<string, AnimationClip> clips, string[] preferred, System.Func<string, bool> match)
        {
            // Lwano's own-rig clips first; older clips only fill gaps.
            if (RigClips.Count > 0)
            {
                var own = clips.Where(p => RigClips.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
                AnimationClip mine = PickFrom(own, preferred, match);
                if (mine != null) return mine;
            }
            return PickFrom(clips, preferred, match);
        }

        private static AnimationClip PickFrom(Dictionary<string, AnimationClip> clips, string[] preferred, System.Func<string, bool> match)
        {
            foreach (string want in preferred)
            {
                foreach (var pair in clips)
                {
                    if (pair.Key.ToLowerInvariant() == want) return pair.Value;
                }
            }
            return Find(clips, match);
        }

        private static AnimationClip Find(Dictionary<string, AnimationClip> clips, System.Func<string, bool> match)
        {
            foreach (var pair in clips)
            {
                if (match(pair.Key.ToLowerInvariant())) return pair.Value;
            }
            return null;
        }

        private static readonly string[] FightWords = { "punch", "hook", "kick", "block", "dodg", "stun", "shoved", "getting up", "cheer", "clap", "point", "defeat", "stretch" };
        private static readonly HashSet<string> HeldStates = new HashSet<string> { "Idle", "Cheering", "Clapping", "Defeated", "Sitting Idle", "Sitting", "Sleeping Idle" };
        private static readonly string[] WeaponWords = { " arc", "sitting", "rifle", "pistol", "aim", "firing", "reload", "melee", "strafe", "dying", "talking", "female", "backward", "drunk" };
        private static bool Plain(string n) => !WeaponWords.Any(n.Contains);

        private static AnimatorController BuildController(Dictionary<string, AnimationClip> clips, out string report)
        {
            AnimationClip idle = Pick(clips, new[] { "breathing idle", "idle" },
                n => Plain(n) && n.Contains("idle") && !n.Contains("crouch") && !n.Contains("fall"));
            AnimationClip walk = Pick(clips, new[] { "walking", "walk" },
                n => Plain(n) && n.Contains("walk") && !n.Contains("crouch") && !n.Contains("sneak"));
            AnimationClip run = Pick(clips, new[] { "running", "running (1)", "run" },
                n => Plain(n) && n.Contains("run") && !n.Contains("stop") && !n.Contains("jump"));
            AnimationClip crouchIdle = Pick(clips, new[] { "crouching idle", "crouch idle", "male crouch pose" },
                n => Plain(n) && n.Contains("crouch") && (n.Contains("idle") || n.Contains("pose")));
            AnimationClip crouchWalk = Pick(clips, new[] { "crouched walking", "crouch walk" },
                n => Plain(n) && n.Contains("crouch") && n.Contains("walk"));
            AnimationClip jump = Pick(clips, new[] { "jump", "jumping up" }, n => Plain(n) && n.Contains("jump") && !n.Contains("running"));

            // Weapons (Mixamo names as downloaded).
            AnimationClip Get(params string[] names) => PickFrom(clips, names, n => false);
            AnimationClip rifleIdle = Get("rifle idle"), rifleWalk = Get("walk with rifle", "rifle walk"), rifleRun = Get("rifle run");
            AnimationClip rifleBack = Get("backwards rifle walk", "rifle walk backwards"), strafe = Get("strafe left");
            AnimationClip rifleAim = Get("rifle aiming idle"), firing = Get("firing rifle"), reloading = Get("reloading");
            AnimationClip pistolIdle = Get("pistol idle"), pistolWalk = Get("pistol walk"), pistolBack = Get("pistol walk backward"), pistolAim = Get("pistol aim");
            AnimationClip melee = Get("standing melee attack horizontal");
            AnimationClip crouchAim = Get("idle crouching aiming"), crouchRifleWalk = Get("walk crouching forward right"), crouchStrafe = Get("crouch walk strafe left");
            AnimationClip dying = Get("dying"), runDying = Get("rifle run to dying"), walkDying = Get("walking to dying");
            AnimationClip arcRight = Get("walk forward arc right"), sitting = Get("sitting idle");
            var movement = new HashSet<AnimationClip> { idle, walk, run, crouchIdle, crouchWalk, jump, rifleIdle, rifleWalk, rifleRun, rifleBack, strafe,
                rifleAim, firing, reloading, pistolIdle, pistolWalk, pistolBack, pistolAim, melee, crouchAim, crouchRifleWalk, crouchStrafe, dying, runDying, walkDying, arcRight };

            AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("WeaponType", AnimatorControllerParameterType.Int);    // 0 none, 1 long gun, 2 pistol, 3 blade
            controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);       // sideways speed, m/s (right +)
            controller.AddParameter("MoveZ", AnimatorControllerParameterType.Float);       // forward speed, m/s (back -)
            controller.AddParameter("Aim", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Reload", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Melee", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("ReloadSpeed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Turn", AnimatorControllerParameterType.Float);        // -1 turning left .. +1 turning right while walking
            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            // Real speeds of the clips, so the blend points match how fast the feet actually travel
            // (this is what stops the feet sliding).
            float walkSpeed = Mathf.Clamp(NaturalSpeed(walk, DefaultWalkSpeed), 1.1f, 2.2f);
            float runSpeed = Mathf.Clamp(NaturalSpeed(run, DefaultRunSpeed), Mathf.Max(walkSpeed + 1f, 2.8f), 5.5f);
            float crouchSpeed = Mathf.Clamp(NaturalSpeed(crouchWalk, DefaultCrouchSpeed), 0.6f, 1.6f);

            // Standing locomotion: idle -> walk -> run by speed. Foot IK keeps the feet planted and
            // lets the knees bend to reach them, which fixes stiff retargeted legs.
            AnimatorState locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree loco, 0);
            locomotion.iKOnFeet = RigClips.Count == 0;
            loco.blendParameter = "Speed";
            loco.useAutomaticThresholds = false;
            if (idle != null) loco.AddChild(idle, 0f);
            if (walk != null && arcRight != null)
            {
                // Walking round a corner: the arc clip (mirrored for left turns) instead of a straight walk.
                var turnTree = new BlendTree { name = "Walk Turn", blendParameter = "Turn", useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(turnTree, controller);
                turnTree.AddChild(arcRight, -1f);
                turnTree.AddChild(walk, 0f);
                turnTree.AddChild(arcRight, 1f);
                ChildMotion[] kids = turnTree.children;
                kids[0].mirror = true;
                turnTree.children = kids;
                loco.AddChild(turnTree, walkSpeed);
            }
            else if (walk != null) loco.AddChild(walk, walkSpeed);
            if (run != null) loco.AddChild(run, runSpeed);
            sm.defaultState = locomotion;

            // Crouching.
            if (crouchIdle != null || crouchWalk != null)
            {
                AnimatorState crouch = controller.CreateBlendTreeInController("Crouch", out BlendTree crouchTree, 0);
                crouch.iKOnFeet = RigClips.Count == 0;
                crouchTree.blendParameter = "Speed";
                crouchTree.useAutomaticThresholds = false;
                if (crouchIdle != null) crouchTree.AddChild(crouchIdle, 0f);
                if (crouchWalk != null) crouchTree.AddChild(crouchWalk, crouchSpeed);

                AnimatorStateTransition toCrouch = locomotion.AddTransition(crouch);
                toCrouch.AddCondition(AnimatorConditionMode.If, 0, "Crouch");
                toCrouch.hasExitTime = false;
                toCrouch.duration = 0.25f;

                AnimatorStateTransition toStand = crouch.AddTransition(locomotion);
                toStand.AddCondition(AnimatorConditionMode.IfNot, 0, "Crouch");
                toStand.hasExitTime = false;
                toStand.duration = 0.25f;
            }

            // Jump.
            if (jump != null)
            {
                AnimatorState jumpState = sm.AddState("Jump");
                jumpState.motion = jump;
                jumpState.iKOnFeet = RigClips.Count == 0;
                AnimatorStateTransition anyToJump = sm.AddAnyStateTransition(jumpState);
                anyToJump.AddCondition(AnimatorConditionMode.If, 0, "Jump");
                anyToJump.canTransitionToSelf = false;
                anyToJump.duration = 0.1f;
                AnimatorStateTransition back = jumpState.AddTransition(locomotion);
                back.hasExitTime = true;
                back.exitTime = 0.85f;
                back.duration = 0.2f;
            }

            // ---------------- Armed movement: Lwano faces where he aims and can walk any direction.
            string report2 = "";
            AnimatorState crouchPlain = null;
            foreach (ChildAnimatorState cs in sm.states) if (cs.state.name == "Crouch") crouchPlain = cs.state;
            AnimatorState rifleMove = Directional(controller, "Rifle Move", rifleIdle, rifleWalk, rifleRun, rifleBack, strafe, walkSpeed, runSpeed);
            AnimatorState pistolMove = Directional(controller, "Pistol Move", pistolIdle ?? rifleIdle, pistolWalk ?? rifleWalk, run, pistolBack ?? rifleBack, strafe, walkSpeed, runSpeed);
            AnimatorState rifleCrouch = Directional(controller, "Rifle Crouch", crouchAim ?? crouchIdle, crouchRifleWalk ?? crouchWalk, null, crouchWalk, crouchStrafe, crouchSpeed, crouchSpeed);
            void Link(AnimatorState from, AnimatorState to, params (AnimatorConditionMode m, float v, string p)[] conds)
            {
                if (from == null || to == null) return;
                AnimatorStateTransition t = from.AddTransition(to);
                t.hasExitTime = false; t.duration = 0.2f;
                foreach (var c in conds) t.AddCondition(c.m, c.v, c.p);
            }
            var stand = (AnimatorConditionMode.IfNot, 0f, "Crouch"); var crouched = (AnimatorConditionMode.If, 0f, "Crouch");
            (AnimatorConditionMode, float, string) Wt(int v) => (AnimatorConditionMode.Equals, v, "WeaponType");
            if (rifleMove != null)
            {
                Link(locomotion, rifleMove, Wt(1), stand); Link(locomotion, pistolMove, Wt(2), stand);
                Link(locomotion, rifleCrouch, Wt(1), crouched); Link(locomotion, rifleCrouch, Wt(2), crouched);
                Link(rifleMove, locomotion, Wt(0)); Link(rifleMove, locomotion, Wt(3)); Link(rifleMove, pistolMove, Wt(2)); Link(rifleMove, rifleCrouch, crouched);
                Link(pistolMove, locomotion, Wt(0)); Link(pistolMove, locomotion, Wt(3)); Link(pistolMove, rifleMove, Wt(1)); Link(pistolMove, rifleCrouch, crouched);
                Link(rifleCrouch, rifleMove, Wt(1), stand); Link(rifleCrouch, pistolMove, Wt(2), stand);
                Link(rifleCrouch, locomotion, Wt(0), stand); Link(rifleCrouch, locomotion, Wt(3), stand);
                if (crouchPlain != null)
                {
                    Link(rifleCrouch, crouchPlain, Wt(0), crouched); Link(rifleCrouch, crouchPlain, Wt(3), crouched);
                    Link(crouchPlain, rifleCrouch, Wt(1)); Link(crouchPlain, rifleCrouch, Wt(2));
                    // Plain crouch only when unarmed or holding a blade.
                    foreach (AnimatorStateTransition t in locomotion.transitions)
                        if (t.destinationState == crouchPlain) t.AddCondition(AnimatorConditionMode.Less, 1, "WeaponType");
                    Link(locomotion, crouchPlain, Wt(3), crouched);
                }
                report2 += "\nWeapons: rifle move, pistol move, armed crouch";
            }
            // Death (no way back).
            if (dying != null)
            {
                AnimatorState dead = sm.AddState("Dead");
                dead.motion = dying;
                AnimatorStateTransition toDead = sm.AddAnyStateTransition(dead);
                toDead.AddCondition(AnimatorConditionMode.If, 0, "Dead");
                toDead.canTransitionToSelf = false; toDead.duration = 0.15f;
                report2 += ", death";
            }

            // Upper-body layer: actions play on arms and torso while the legs keep moving.
            AvatarMask mask = BuildUpperBodyMask();
            controller.AddLayer("Actions");
            AnimatorControllerLayer[] layers = controller.layers;
            layers[1].avatarMask = mask;
            layers[1].defaultWeight = 1f;
            controller.layers = layers;
            AnimatorStateMachine upper = controller.layers[1].stateMachine;
            AnimatorState empty = upper.AddState("Empty");
            upper.defaultState = empty;

            // Every other clip becomes an action: full-body on layer 0 (when standing still),
            // upper-body on layer 1 (when moving). Both are sped up so they feel instant.
            var actions = new List<string>();
            foreach (var pair in clips)
            {
                if (movement.Contains(pair.Value)) continue;
                float length = Mathf.Max(0.1f, pair.Value.length);

                AnimatorState state = sm.AddState(pair.Key);
                state.motion = pair.Value;
                state.tag = "Action";
                string lower = pair.Key.ToLowerInvariant();
                bool natural = lower.Contains("talking") || lower.Contains("pose") || lower.Contains("scared") || FightWords.Any(lower.Contains);
                state.speed = natural ? 1f : Mathf.Clamp(length / FullBodyActionSeconds, 1f, 3.5f);
                if (lower.Contains("punch") || lower.Contains("kick") || lower.Contains("block") || lower.Contains("dodg")) state.speed = 1.25f;   // snappier
                // Fight stance, crowd cheering and the beaten pose stay until code moves on (NpcCombat / PlayerFists).
                if (!HeldStates.Contains(pair.Key))
                {
                    AnimatorStateTransition back = state.AddTransition(locomotion);
                    back.hasExitTime = true;
                    back.exitTime = 0.88f;
                    back.duration = 0.15f;
                }

                AnimatorState upperState = upper.AddState(pair.Key);
                upperState.motion = pair.Value;
                upperState.speed = Mathf.Clamp(length / UpperBodyActionSeconds, 1f, 4.5f);
                AnimatorStateTransition upperBack = upperState.AddTransition(empty);
                upperBack.hasExitTime = true;
                upperBack.exitTime = 0.85f;
                upperBack.duration = 0.12f;

                actions.Add(pair.Key);
            }

            // ---------------- Weapon layer (upper body): aiming poses, reloading, the machete swing.
            // IK Pass is on so the hands are put on the weapon after these poses.
            controller.AddLayer("Weapon");
            AnimatorControllerLayer[] wl = controller.layers;
            int wi = wl.Length - 1;
            wl[wi].avatarMask = mask;
            wl[wi].defaultWeight = 1f;
            wl[wi].iKPass = true;
            controller.layers = wl;
            AnimatorStateMachine wsm = controller.layers[wi].stateMachine;
            AnimatorState wEmpty = wsm.AddState("Empty");
            wsm.defaultState = wEmpty;
            void Pose(string name, AnimationClip clip, int type)
            {
                if (clip == null) return;
                AnimatorState st = wsm.AddState(name); st.motion = clip;
                AnimatorStateTransition a = wEmpty.AddTransition(st);
                a.hasExitTime = false; a.duration = 0.18f;
                a.AddCondition(AnimatorConditionMode.If, 0, "Aim"); a.AddCondition(AnimatorConditionMode.Equals, type, "WeaponType");
                AnimatorStateTransition b = st.AddTransition(wEmpty);
                b.hasExitTime = false; b.duration = 0.2f;
                b.AddCondition(AnimatorConditionMode.IfNot, 0, "Aim");
                AnimatorStateTransition c = st.AddTransition(wEmpty);
                c.hasExitTime = false; c.duration = 0.2f;
                c.AddCondition(AnimatorConditionMode.NotEqual, type, "WeaponType");
            }
            Pose("Aim Rifle", rifleAim ?? firing, 1);
            Pose("Aim Pistol", pistolAim, 2);
            void OneShot(string name, AnimationClip clip, string trigger, bool speedParam)
            {
                if (clip == null) return;
                AnimatorState st = wsm.AddState(name); st.motion = clip;
                if (speedParam) { st.speedParameterActive = true; st.speedParameter = "ReloadSpeed"; }
                AnimatorStateTransition a = wsm.AddAnyStateTransition(st);
                a.hasExitTime = false; a.duration = 0.12f; a.canTransitionToSelf = false;
                a.AddCondition(AnimatorConditionMode.If, 0, trigger);
                AnimatorStateTransition b = st.AddTransition(wEmpty);
                b.hasExitTime = true; b.exitTime = 0.92f; b.duration = 0.15f;
            }
            OneShot("Reload", reloading, "Reload", true);
            OneShot("Melee", melee, "Melee", false);
            if (melee != null)
            {
                foreach (ChildAnimatorState cs in wsm.states)
                    if (cs.state.name == "Melee") cs.state.speed = Mathf.Clamp(melee.length / 0.6f, 1f, 3f);
            }

            AssetDatabase.SaveAssets();

            var missing = new List<string>();
            if (idle == null) missing.Add("Idle");
            if (walk == null) missing.Add("Walking");
            if (run == null) missing.Add("Running");
            if (crouchIdle == null) missing.Add("Crouch Idle");
            if (crouchWalk == null) missing.Add("Crouched Walking");
            if (jump == null) missing.Add("Jump");

            report = $"Speeds (m/s): walk {walkSpeed:0.00}, run {runSpeed:0.00}, crouch {crouchSpeed:0.00}\n" +
                     "Movement: idle " + Name(idle) + ", walk " + Name(walk) + ", run " + Name(run) +
                     ", crouch idle " + Name(crouchIdle) + ", crouch walk " + Name(crouchWalk) + ", jump " + Name(jump) +
                     "\nActions: " + (actions.Count > 0 ? string.Join(", ", actions) : "none") +
                     report2 +
                     (missing.Count > 0 ? "\nStill missing: " + string.Join(", ", missing) + ". Add them from Mixamo and run this again." : "\nAll movement animations found.");
            return controller;
        }

        /// <summary>
        /// 2D blend (MoveX sideways, MoveZ forward) for armed movement: idle, walk and run forward, walk back,
        /// and side steps (the left strafe mirrored for the right). Missing clips are simply left out.
        /// </summary>
        private static AnimatorState Directional(AnimatorController controller, string name, AnimationClip idle, AnimationClip fwd, AnimationClip run,
                                                  AnimationClip back, AnimationClip left, float walkSpeed, float runSpeed)
        {
            if (idle == null && fwd == null) return null;
            AnimatorState state = controller.CreateBlendTreeInController(name, out BlendTree tree, 0);
            tree.blendType = BlendTreeType.FreeformCartesian2D;
            tree.blendParameter = "MoveX";
            tree.blendParameterY = "MoveZ";
            var kids = new List<ChildMotion>();
            void Add(AnimationClip c, float x, float z, bool mirror = false)
            {
                if (c == null) return;
                kids.Add(new ChildMotion { motion = c, position = new Vector2(x, z), timeScale = 1f, mirror = mirror });
            }
            Add(idle, 0f, 0f);
            Add(fwd, 0f, walkSpeed);
            if (run != null && run != fwd) Add(run, 0f, runSpeed);
            Add(back, 0f, -walkSpeed * 0.8f);
            Add(left, -walkSpeed * 0.8f, 0f);
            Add(left, walkSpeed * 0.8f, 0f, true);
            tree.children = kids.ToArray();
            return state;
        }

        private static string Name(Object o) => o != null ? "yes" : "MISSING";

        /// <summary>Horizontal speed the clip's root actually travels at, or the fallback for in-place clips.</summary>
        private static float NaturalSpeed(AnimationClip clip, float fallback)
        {
            if (clip == null) return fallback;
            Vector3 v = clip.averageSpeed;
            float horizontal = new Vector2(v.x, v.z).magnitude;
            return horizontal > 0.3f ? horizontal : fallback;
        }

        /// <summary>Reads the walk/run/crouch blend points back from the controller.</summary>
        private static void ReadSpeeds(AnimatorController controller, out float walk, out float run, out float crouch)
        {
            walk = DefaultWalkSpeed;
            run = DefaultRunSpeed;
            crouch = DefaultCrouchSpeed;
            foreach (ChildAnimatorState child in controller.layers[0].stateMachine.states)
            {
                if (!(child.state.motion is BlendTree tree)) continue;
                ChildMotion[] motions = tree.children;
                if (child.state.name == "Locomotion")
                {
                    if (motions.Length > 1) walk = motions[1].threshold;
                    if (motions.Length > 2) run = motions[2].threshold;
                }
                else if (child.state.name == "Crouch" && motions.Length > 1)
                {
                    crouch = motions[1].threshold;
                }
            }
        }

        private static AvatarMask BuildUpperBodyMask()
        {
            AssetDatabase.DeleteAsset(MaskPath);
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            }
            foreach (AvatarMaskBodyPart part in new[] { AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head,
                         AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm,
                         AvatarMaskBodyPart.LeftFingers, AvatarMaskBodyPart.RightFingers })
            {
                mask.SetHumanoidBodyPartActive(part, true);
            }
            AssetDatabase.CreateAsset(mask, MaskPath);
            return mask;
        }

        // ------------------------------------------------------------ scene

        private static bool AttachToPlayer(GameObject player, AnimatorController controller)
        {
            Transform model = player.transform.Find("Lwano_Model");
            if (model == null) return false;

            Animator animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            PlayerAnimatorBridge bridge = player.GetComponent<PlayerAnimatorBridge>();
            if (bridge == null) bridge = player.AddComponent<PlayerAnimatorBridge>();

            var so = new SerializedObject(bridge);
            so.FindProperty("motor").objectReferenceValue = player.GetComponent<PlayerMotor>();
            so.FindProperty("interactor").objectReferenceValue = player.GetComponent<Interactor>();
            so.FindProperty("animator").objectReferenceValue = animator;

            string door = controller.layers[0].stateMachine.states.Select(s => s.state.name)
                .FirstOrDefault(n => n.ToLowerInvariant().Contains("door")) ??
                controller.layers[0].stateMachine.states.Select(s => s.state.name)
                .FirstOrDefault(n => n.ToLowerInvariant().Contains("opening"));
            string pick = controller.layers[0].stateMachine.states.Select(s => s.state.name)
                .FirstOrDefault(n => n.ToLowerInvariant() == "picking up") ??
                controller.layers[0].stateMachine.states.Select(s => s.state.name)
                .FirstOrDefault(n => n.ToLowerInvariant().Contains("pick"));
            if (door != null) so.FindProperty("doorState").stringValue = door;
            if (pick != null) so.FindProperty("pickUpState").stringValue = pick;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Movement speeds = the animations' real speeds, with gentler acceleration so
            // idle -> walk -> run blends smoothly instead of snapping.
            ReadSpeeds(controller, out float walkSpeed, out float runSpeed, out float crouchSpeed);
            PlayerMotor motor = player.GetComponent<PlayerMotor>();
            if (motor != null)
            {
                var mso = new SerializedObject(motor);
                mso.FindProperty("walkSpeed").floatValue = walkSpeed;
                mso.FindProperty("runSpeed").floatValue = runSpeed;
                mso.FindProperty("crouchSpeed").floatValue = crouchSpeed;
                mso.FindProperty("groundAcceleration").floatValue = 9f;
                mso.ApplyModifiedPropertiesWithoutUndo();
            }

            // Relaxed shoulders and arms. Mixamo's own rig already has natural shoulders.
            // Lwano's own skeleton and skin weights with clips made for it: no posture correction
            // needed (the component stays so it can be tuned live in the Inspector).
            PostureRelaxer relaxer = model.GetComponent<PostureRelaxer>();
            if (relaxer == null) relaxer = model.gameObject.AddComponent<PostureRelaxer>();
            var rso = new SerializedObject(relaxer);
            rso.FindProperty("shoulderDrop").floatValue = LwanoModelSetup.UsesMixamoRig ? 0f : 6f;
            rso.FindProperty("upperArmDrop").floatValue = LwanoModelSetup.UsesMixamoRig ? 0f : 3f;
            rso.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }
    }
}
