using System;
using UnityEngine;

namespace KivuVita.Survival
{
    /// <summary>
    /// Stamina for running and jumping.
    /// When it reaches zero the player becomes exhausted and cannot sprint
    /// until stamina recovers past a threshold, so constant running is not a solution.
    /// Phase 2 will connect this to hunger, thirst and rest.
    /// </summary>
    public class Stamina : MonoBehaviour
    {
        [SerializeField] private float maxStamina = 100f;
        [Tooltip("Stamina recovered per second while not spending it.")]
        [SerializeField] private float regenPerSecond = 12f;
        [Tooltip("Seconds to wait after spending stamina before it starts to recover.")]
        [SerializeField] private float regenDelay = 1.2f;
        [Tooltip("After exhaustion, stamina must climb back to this value before sprinting is allowed.")]
        [SerializeField] private float recoverFromExhaustionAt = 35f;

        private float current;
        private float lastSpendTime = -999f;
        private bool exhausted;

        public float Current => current;
        public float Max => maxStamina;
        public float Normalized => maxStamina > 0f ? current / maxStamina : 0f;
        public bool IsExhausted => exhausted;
        public bool CanSprint => !exhausted && current > 0f;

        /// <summary>Recovery speed multiplier. Hunger and thirst lower it.</summary>
        public float RegenMultiplier { get; set; } = 1f;

        /// <summary>Raised whenever stamina changes. Value is 0..1.</summary>
        public event Action<float> Changed;

        private void Awake()
        {
            maxStamina *= 1.5f;                    // Lwano runs 50% longer before he is out of breath
            current = maxStamina;
        }

        private void Update()
        {
            if (current >= maxStamina) return;
            if (Time.time - lastSpendTime < regenDelay) return;

            current = Mathf.Min(maxStamina, current + regenPerSecond * RegenMultiplier * Time.deltaTime);
            if (exhausted && current >= recoverFromExhaustionAt)
            {
                exhausted = false;
            }
            Changed?.Invoke(Normalized);
        }

        /// <summary>Spends a fixed amount (for example a jump). Returns false if there is not enough.</summary>
        public bool TryConsume(float amount)
        {
            if (exhausted || current < amount) return false;
            Spend(amount);
            return true;
        }

        /// <summary>Drains stamina continuously (for example while sprinting).</summary>
        public void Drain(float amount)
        {
            Spend(amount);
        }

        /// <summary>Restores stamina directly (rest, items, story events).</summary>
        public void Restore(float amount)
        {
            current = Mathf.Min(maxStamina, current + amount);
            if (exhausted && current >= recoverFromExhaustionAt)
            {
                exhausted = false;
            }
            Changed?.Invoke(Normalized);
        }

        /// <summary>Sets stamina directly, used when loading a save.</summary>
        public void SetCurrent(float value)
        {
            current = Mathf.Clamp(value, 0f, maxStamina);
            exhausted = current <= 0f;
            Changed?.Invoke(Normalized);
        }

        private void Spend(float amount)
        {
            current = Mathf.Max(0f, current - amount);
            lastSpendTime = Time.time;
            if (current <= 0f)
            {
                exhausted = true;
            }
            Changed?.Invoke(Normalized);
        }
    }
}
