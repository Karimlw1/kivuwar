using System;
using UnityEngine;

namespace KivuVita.Survival
{
    /// <summary>
    /// Hunger and thirst, stored as "fullness" from 100 (fine) down to 0 (starving / dehydrated).
    /// Low values slow stamina recovery. At zero, health slowly drops.
    /// Rates are per real minute for now; Phase 3 will tie them to the in-game clock.
    /// </summary>
    public class SurvivalNeeds : MonoBehaviour
    {
        [SerializeField] private Health health;
        [SerializeField] private Stamina stamina;

        [SerializeField] private float maxValue = 100f;
        [Tooltip("Food lost per real minute.")]
        [SerializeField] private float hungerPerMinute = 0.8f;
        [Tooltip("Water lost per real minute. Thirst comes faster than hunger.")]
        [SerializeField] private float thirstPerMinute = 1.4f;
        [Tooltip("Below this, stamina recovers at half speed.")]
        [SerializeField] private float lowThreshold = 25f;
        [Tooltip("Health lost per minute while food or water is at zero.")]
        [SerializeField] private float emptyDamagePerMinute = 5f;

        private float food;
        private float water;

        public float Food => food;
        public float Water => water;
        public float FoodNormalized => food / maxValue;
        public float WaterNormalized => water / maxValue;
        public bool IsHungry => food < lowThreshold;
        public bool IsThirsty => water < lowThreshold;

        public event Action Changed;

        private void Awake()
        {
            food = maxValue;
            water = maxValue;
        }

        private void Update()
        {
            float minutes = Time.deltaTime / 60f;
            food = Mathf.Max(0f, food - hungerPerMinute * minutes);
            water = Mathf.Max(0f, water - thirstPerMinute * minutes);

            if (stamina != null)
            {
                stamina.RegenMultiplier = IsHungry || IsThirsty ? 0.5f : 1f;
            }

            if (health != null && (food <= 0f || water <= 0f))
            {
                health.Damage(emptyDamagePerMinute * minutes);
            }

            Changed?.Invoke();
        }

        public void Eat(float amount)
        {
            food = Mathf.Min(maxValue, food + amount);
            Changed?.Invoke();
        }

        public void Drink(float amount)
        {
            water = Mathf.Min(maxValue, water + amount);
            Changed?.Invoke();
        }

        /// <summary>Sets both values directly, used when loading a save.</summary>
        public void SetValues(float newFood, float newWater)
        {
            food = Mathf.Clamp(newFood, 0f, maxValue);
            water = Mathf.Clamp(newWater, 0f, maxValue);
            Changed?.Invoke();
        }
    }
}
