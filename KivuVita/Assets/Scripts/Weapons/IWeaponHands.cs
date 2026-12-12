using UnityEngine;

namespace KivuVita.Weapons
{
    /// <summary>Whoever holds a weapon (Lwano or an armed NPC): where the hands go and where the eyes look.</summary>
    public interface IWeaponHands
    {
        WeaponDefinition Current { get; }
        Transform GripRight { get; }
        Transform GripLeft { get; }
        bool IsAiming { get; }
        Vector3 LookPoint { get; }
    }
}
