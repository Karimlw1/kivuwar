using UnityEngine;

namespace KivuVita.NPC
{
    /// <summary>Turns the head (and a little of the body) towards Lwano when he comes close and is in front.</summary>
    [RequireComponent(typeof(Animator))]
    public class NpcLook : MonoBehaviour
    {
        [SerializeField] private float range = 5f;
        [SerializeField] private float maxWeight = 0.85f;
        private Animator anim;
        private Transform target;
        private float weight;

        private void Awake()
        {
            anim = GetComponent<Animator>();
        }

        private void Start()
        {
            GameObject p = GameObject.FindWithTag("Player");
            if (p == null) p = GameObject.Find("Player_Lwano");
            target = p != null ? p.transform : null;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (target == null || layerIndex != 0) return;
            Vector3 head = target.position + Vector3.up * 1.6f;
            Vector3 to = head - transform.position;
            bool look = to.sqrMagnitude < range * range && Vector3.Dot(transform.forward, to.normalized) > 0.1f;
            weight = Mathf.MoveTowards(weight, look ? maxWeight : 0f, Time.deltaTime * 1.5f);
            anim.SetLookAtWeight(weight, 0.15f, 0.8f, 0.4f, 0.6f);
            anim.SetLookAtPosition(head);
        }
    }
}
