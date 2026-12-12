using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace KivuVita.EditorTools
{
    /// <summary>Menu: KivuVita > Diagnose Lwano. Writes Logs/lwano_diag.txt (works in Edit and Play mode).</summary>
    public static class LwanoDiagnostics
    {
        [MenuItem("KivuVita/Diagnose Lwano", priority = 50)]
        public static void Run()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Model path: " + LwanoModelSetup.ModelPath + "  playing: " + Application.isPlaying);
            GameObject player = GameObject.Find("Player_Lwano");
            Transform model = player != null ? player.transform.Find("Lwano_Model") : null;
            if (model == null) { sb.AppendLine("No Player_Lwano/Lwano_Model"); Write(sb); return; }
            sb.AppendLine($"model local pos {model.localPosition} rot {model.localEulerAngles} scale {model.localScale}");
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) sb.AppendLine($"controller height {cc.height} center {cc.center}");
            var anim = model.GetComponent<Animator>();
            if (anim != null)
            {
                sb.AppendLine($"animator enabled {anim.enabled} controller {(anim.runtimeAnimatorController ? anim.runtimeAnimatorController.name : "NONE")} avatar {(anim.avatar ? anim.avatar.name : "NONE")} valid {(anim.avatar && anim.avatar.isValid)} human {(anim.avatar && anim.avatar.isHuman)} culling {anim.cullingMode} rootMotion {anim.applyRootMotion}");
                if (Application.isPlaying && anim.runtimeAnimatorController != null)
                {
                    for (int l = 0; l < anim.layerCount; l++)
                    {
                        var st = anim.GetCurrentAnimatorStateInfo(l);
                        var clips = anim.GetCurrentAnimatorClipInfo(l);
                        sb.AppendLine($"layer {l} state hash {st.shortNameHash} t {st.normalizedTime:0.00} clips: " + string.Join(", ", clips.Select(c => c.clip.name + "@" + c.weight.ToString("0.00"))));
                    }
                    foreach (var p in anim.parameters)
                        sb.AppendLine($"param {p.name} = " + (p.type == AnimatorControllerParameterType.Float ? anim.GetFloat(p.name).ToString("0.00") : p.type == AnimatorControllerParameterType.Bool ? anim.GetBool(p.name).ToString() : "-"));
                    Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                    Transform lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                    if (hips) sb.AppendLine($"hips world y {hips.position.y:0.000}  player y {player.transform.position.y:0.000}  leftFoot y {(lf ? lf.position.y : 0):0.000}");
                }
            }
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                sb.AppendLine($"renderer {r.name} enabled {r.enabled} shadow {r.shadowCastingMode} bounds {r.bounds.center} {r.bounds.size} updateOffscreen {r.updateWhenOffscreen} mats " + string.Join("|", r.sharedMaterials.Select(m => m ? m.name : "null")));
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Models/Characters/Lwano/Lwano.controller");
            if (ac != null)
            {
                foreach (var cs in ac.layers[0].stateMachine.states)
                {
                    var s = cs.state;
                    if (s.motion is BlendTree bt)
                        sb.AppendLine($"state {s.name} blend: " + string.Join(", ", bt.children.Select(c => (c.motion ? c.motion.name : "null") + "@" + c.threshold.ToString("0.00"))));
                    else sb.AppendLine($"state {s.name} motion {(s.motion ? s.motion.name : "null")} tag {s.tag}");
                }
                sb.AppendLine("default: " + ac.layers[0].stateMachine.defaultState?.name);
                foreach (var clip in ac.animationClips.Distinct())
                {
                    string path = AssetDatabase.GetAssetPath(clip);
                    sb.AppendLine($"clip {clip.name} len {clip.length:0.00} human {clip.humanMotion} avgSpeed {clip.averageSpeed} loop {clip.isLooping} from {path}");
                }
            }
            foreach (string f in Directory.GetFiles("Assets/Models/Characters/Lwano/maximo", "*.fbx"))
            {
                var imp = AssetImporter.GetAtPath(f.Replace('\\', '/')) as ModelImporter;
                if (imp == null) continue;
                sb.AppendLine($"import {Path.GetFileName(f)} type {imp.animationType} avatarSetup {imp.avatarSetup} src {(imp.sourceAvatar ? imp.sourceAvatar.name : "-")} clips {imp.clipAnimations.Length}");
            }
            Write(sb);
        }

        private static void Write(StringBuilder sb)
        {
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/lwano_diag.txt", sb.ToString());
            Debug.Log("[KivuVita] wrote Logs/lwano_diag.txt");
        }
    }
}
