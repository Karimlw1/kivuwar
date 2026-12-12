using UnityEngine;

namespace KivuVita.NPC
{
    /// <summary>Colours this person's clothes and hair (so the same body looks like different people).</summary>
    public class NpcAppearance : MonoBehaviour
    {
        [SerializeField] private Color clothesTint = Color.white;
        [SerializeField] private Color hairTint = Color.white;
        [SerializeField] private Color shoesTint = Color.white;

        public Color HairTint => hairTint;

        public void Set(Color clothes, Color hair, Color shoes)
        {
            clothesTint = clothes; hairTint = hair; shoesTint = shoes;
        }

        private void Awake()
        {
            var block = new MaterialPropertyBlock();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                Color c = n.Contains("suit") ? clothesTint : n.Contains("shoes") ? shoesTint
                    : (n.Contains("afro") || n.Contains("short0") || n.Contains("braid") || n.Contains("ponytail") || n.Contains("bob")) ? hairTint : Color.white;
                if (c == Color.white) continue;
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", c);
                r.SetPropertyBlock(block);
            }
        }
    }
}
