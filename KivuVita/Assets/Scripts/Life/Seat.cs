using UnityEngine;

namespace KivuVita.Life
{
    /// <summary>A rock, stool or plastic chair by a house where people sit in the evening.</summary>
    public class Seat : MonoBehaviour
    {
        [Tooltip("Height of the seat top above the ground.")]
        [SerializeField] private float height = 0.42f;
        public NpcLife Occupant { get; set; }
        public bool Free => Occupant == null || !Occupant.gameObject.activeInHierarchy;
        /// <summary>Where the sitter stands before sitting down (feet in front of the seat).</summary>
        public Vector3 SitPoint => transform.position + transform.forward * 0.05f;
        public Quaternion Facing => Quaternion.LookRotation(transform.forward);
        public float Height => height;
    }
}
