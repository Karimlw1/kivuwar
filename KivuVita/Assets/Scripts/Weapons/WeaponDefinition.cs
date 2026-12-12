using UnityEngine;

namespace KivuVita.Weapons
{
    public enum WeaponKind { MachineGun, Launcher, Rifle, Shotgun, Pistol, Melee }

    /// <summary>
    /// One weapon type (AK-47, Makarov, machete...). Assets live in Resources/Weapons/Weapon_&lt;id&gt;.
    /// Tier 1-5: Lwano carries at most one weapon of each tier. Ammo is an inventory item (ammoItemId) and runs out.
    /// </summary>
    [CreateAssetMenu(menuName = "KivuVita/Weapon", fileName = "Weapon_")]
    public class WeaponDefinition : ScriptableObject
    {
        public string id;
        public string nameKey;
        [Range(1, 5)] public int tier = 2;
        public WeaponKind kind = WeaponKind.Rifle;

        [Header("Firing")]
        public bool automatic;
        public float damage = 30f;
        public float roundsPerMinute = 600f;
        public int magazineSize = 30;
        public float reloadTime = 2.5f;
        public string ammoItemId;
        public float range = 250f;
        [Tooltip("Cone in degrees, from the hip / aiming.")]
        public float hipSpread = 3f;
        public float aimSpread = 0.7f;
        [Tooltip("Camera kick per shot, degrees.")]
        public float recoil = 1f;
        public int pellets = 1;
        [Tooltip("Rockets only: blast radius in metres.")]
        public float explosionRadius;
        public float aimFieldOfView = 42f;

        [Header("Look and sound")]
        public GameObject model;
        public AudioClip[] fireSounds;
        public AudioClip reloadSound;
        public AudioClip emptySound;
        [Tooltip("Played a moment after the shot: the echo across the hills.")]
        public AudioClip tailSound;
        [Tooltip("Blades: played when the swing connects with someone.")]
        public AudioClip[] hitSounds;

        public bool IsMelee => kind == WeaponKind.Melee;
        public bool UsesAmmo => !IsMelee;
    }

    /// <summary>Anything bullets and blasts can hurt.</summary>
    public interface IDamageable
    {
        void TakeHit(float damage, Vector3 point, Vector3 direction, Collider part);
        bool IsFlesh { get; }
    }
}
