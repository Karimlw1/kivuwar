using UnityEngine;
using KivuVita.Items;
using KivuVita.Player;

namespace KivuVita.Audio
{
    /// <summary>Small one-off sounds: picking things up, unfolding the map, opening the inventory.</summary>
    public class GameSounds : MonoBehaviour
    {
        [SerializeField] private Interactor interactor;
        [SerializeField] private AudioClip pickup;
        [SerializeField] private AudioClip paper;
        [Range(0f, 1f)] [SerializeField] private float volume = 0.8f;

        private static GameSounds instance;
        private AudioSource source;

        public static float Volume = 1f;

        private void Awake()
        {
            instance = this;
            source = KivuVita.Audio.QuietSource.Add(gameObject); source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.playOnAwake = false;
        }

        private void OnEnable() { if (interactor != null) interactor.Interacted += OnInteracted; }
        private void OnDisable() { if (interactor != null) interactor.Interacted -= OnInteracted; }

        private void OnInteracted(IInteractable used)
        {
            if (used is ItemPickup) Play(pickup);
        }

        public static void Paper() { if (instance != null) instance.Play(instance.paper); }
        public static void PickupSound() { if (instance != null) instance.Play(instance.pickup); }

        private void Play(AudioClip clip)
        {
            if (clip == null) return;
            source.pitch = Random.Range(0.94f, 1.06f);
            source.PlayOneShot(clip, volume * Volume);
        }
    }
}
