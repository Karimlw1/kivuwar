using UnityEngine;

namespace KivuVita.Life
{
    /// <summary>
    /// One townsperson's daily life: a home (a house door), a place they spend the day (their market stall,
    /// field or corner), and a habit of staying at home or going out. LifeDirector moves them through the day.
    /// </summary>
    public class NpcLife : MonoBehaviour
    {
        [SerializeField] private HomeDoor home;
        [SerializeField] private Vector3 daySpot;
        [Tooltip("Stays at home much of the day (cooking, children, the old).")]
        [SerializeField] private bool homebody;
        [Tooltip("Wake and sleep times differ a little from person to person.")]
        [SerializeField] private float wakeHour = 5.5f, bedHour = 21f;

        public HomeDoor Home => home;
        public Vector3 DaySpot => daySpot;
        public bool Homebody => homebody;
        public float WakeHour => wakeHour;
        public float BedHour => bedHour;

        /// <summary>Inside their house (hidden from the street).</summary>
        public bool Inside { get; set; }
        /// <summary>Walking home to go in.</summary>
        public bool GoingHome { get; set; }

        public void Setup(HomeDoor door, Vector3 spot, bool stayHome, float wake, float bed)
        {
            home = door; daySpot = spot; homebody = stayHome; wakeHour = wake; bedHour = bed;
        }
    }
}
