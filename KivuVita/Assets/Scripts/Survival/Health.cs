using System;
using UnityEngine;

namespace KivuVita.Survival
{
    /// <summary>
    /// Lwano's health. It does not regenerate by itself: it comes back through first aid, food and rest.
    /// </summary>
    public class Health : MonoBehaviour
    {
        [SerializeField] private float maxHealth = 100f;

        private float current;
        private bool isDead;

        public float Current => current;
        public float Max => maxHealth;
        public float Normalized => maxHealth > 0f ? current / maxHealth : 0f;
        public bool IsDead => isDead;

        /// <summary>Raised whenever health changes. Value is 0..1.</summary>
        public event Action<float> Changed;

        /// <summary>Raised once when health reaches zero.</summary>
        public event Action Died;

        private void Awake()
        {
            current = maxHealth;
        }

        public void Damage(float amount)
        {
            if (isDead || amount <= 0f) return;

            current = Mathf.Max(0f, current - amount);
            Changed?.Invoke(Normalized);

            if (current <= 0f)
            {
                isDead = true;
                Died?.Invoke();
            }
        }

        public void Heal(float amount)
        {
            if (isDead || amount <= 0f) return;

            current = Mathf.Min(maxHealth, current + amount);
            Changed?.Invoke(Normalized);
        }

        /// <summary>Sets health directly, used when loading a save.</summary>
        public void SetCurrent(float value)
        {
            current = Mathf.Clamp(value, 0f, maxHealth);
            isDead = current <= 0f;
            Changed?.Invoke(Normalized);
        }
    }
}
