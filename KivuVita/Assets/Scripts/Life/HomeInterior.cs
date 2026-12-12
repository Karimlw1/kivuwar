using UnityEngine;

namespace KivuVita.Life
{
    /// <summary>The room used for the inside of town houses (hidden until Lwano walks into one).</summary>
    public class HomeInterior : MonoBehaviour
    {
        [SerializeField] private Vector3 playerLocal = new Vector3(0f, 0.08f, 0.9f);
        [SerializeField] private Vector3[] spotsLocal = { new Vector3(1.4f, 0.06f, 3.3f), new Vector3(-1.5f, 0.06f, 2.0f), new Vector3(1.6f, 0.06f, 1.5f) };

        public Vector3 PlayerSpot => transform.TransformPoint(playerLocal);
        public float PlayerYaw => transform.eulerAngles.y;
        public Vector3[] Spots
        {
            get
            {
                var s = new Vector3[spotsLocal.Length];
                for (int i = 0; i < s.Length; i++) s[i] = transform.TransformPoint(spotsLocal[i]);
                return s;
            }
        }
    }
}
