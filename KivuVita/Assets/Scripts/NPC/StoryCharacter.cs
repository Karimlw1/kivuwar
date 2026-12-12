using System.Collections;
using UnityEngine;
using KivuVita.Dialogue;
using KivuVita.Localization;
using KivuVita.Story;
using KivuVita.Player;

namespace KivuVita.NPC
{
    /// <summary>
    /// Someone Lwano can talk to (family, Jeanbeck, townsfolk). Shows "Talk to Omari", turns to face him and
    /// says the next line (localized keys). The dialogue system will replace the lines later.
    /// </summary>
    public class StoryCharacter : MonoBehaviour, IInteractable, IPromptText
    {
        [Tooltip("Localization key of the name, e.g. npc.omari. Empty = a passer-by.")]
        [SerializeField] private string nameKey;
        [SerializeField] private string[] lineKeys;
        [SerializeField] private bool randomLine;
        [Tooltip("Conversations, first match wins: \"flag?dialogue_id\" plays only if the story flag is set; a plain id always matches.")]
        [SerializeField] private string[] dialogues;
        [Tooltip("Speaker id for one-line barks (empty = no name shown).")]
        [SerializeField] private string speaker;
        private int next;
        private Coroutine turning;

        public string NameKey => nameKey;

        public void Setup(string name, string[] lines, bool random)
        {
            nameKey = name; lineKeys = lines; randomLine = random;
        }

        public void SetDialogues(string speakerId, params string[] ids)
        {
            speaker = speakerId; dialogues = ids;
        }

        private string PickDialogue()
        {
            if (dialogues == null) return null;
            foreach (string d in dialogues)
            {
                if (string.IsNullOrEmpty(d)) continue;
                int q = d.IndexOf('?');
                if (q < 0) return d;
                string flag = d.Substring(0, q);
                bool negate = flag.StartsWith("!");
                if (negate) flag = flag.Substring(1);
                if (StoryFlags.Has(flag) != negate) return d.Substring(q + 1);
            }
            return null;
        }

        public string GetPromptKey() => "interact.talk";

        public string GetPromptText()
        {
            string talk = Loc.Get("interact.talk");
            return string.IsNullOrEmpty(nameKey) ? talk : talk + " - " + Loc.Get(nameKey);
        }

        public bool CanInteract(Interactor interactor)
        {
            var npc = GetComponent<NpcAgent>();
            bool hasSomething = PickDialogue() != null || (lineKeys != null && lineKeys.Length > 0);
            var fight = GetComponent<KivuVita.Combat.NpcCombat>();
            return hasSomething && (npc == null || !npc.Panicking) && (fight == null || !fight.Busy) && !DialogueRunner.Instance.IsPlaying;
        }

        public void Interact(Interactor interactor)
        {
            if (turning != null) StopCoroutine(turning);
            string dialogue = PickDialogue();
            if (dialogue != null) DialogueRunner.Instance.Play(dialogue);
            else
            {
                int i = randomLine ? Random.Range(0, lineKeys.Length) : next;
                next = (next + 1) % lineKeys.Length;
                DialogueRunner.Instance.BarkKey(speaker, lineKeys[i]);
            }
            var npc = GetComponent<NpcAgent>();
            if (npc != null && npc.Role != NpcRole.Wanderer) npc.FaceFor(interactor.transform, dialogue != null ? 25f : 5f);
            else turning = StartCoroutine(Face(interactor.transform));
        }

        private IEnumerator Face(Transform who)
        {
            for (float t = 0f; t < 1.2f; t += Time.deltaTime)
            {
                Vector3 d = who.position - transform.position; d.y = 0f;
                if (d.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 240f * Time.deltaTime);
                yield return null;
            }
            turning = null;
        }
    }
}
