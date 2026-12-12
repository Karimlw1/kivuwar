using UnityEngine;

namespace KivuVita.Audio
{
    /// <summary>
    /// Adds an AudioSource without the "Only custom filters can be played" warning: a fresh AudioSource tries to
    /// play on awake before playOnAwake can be switched off. It is created on a child that is still switched off.
    /// </summary>
    public static class QuietSource
    {
        public static AudioSource Add(GameObject host)
        {
            var child = new GameObject("Audio");
            child.SetActive(false);
            child.transform.SetParent(host.transform, false);
            var s = child.AddComponent<AudioSource>();
            s.playOnAwake = false;
            child.SetActive(true);
            return s;
        }
    }
}
