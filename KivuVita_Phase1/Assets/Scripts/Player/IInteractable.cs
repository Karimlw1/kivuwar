namespace KivuVita.Player
{
    /// <summary>
    /// Anything Lwano can use: doors, switches, items, characters.
    /// Put a script that implements this on the object (or on a parent of its collider).
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Localization key for the on-screen prompt, for example "interact.door.open".</summary>
        string GetPromptKey();

        /// <summary>Whether pressing the interact key does anything right now.</summary>
        bool CanInteract(Interactor interactor);

        /// <summary>Called when the player presses the interact key while looking at this object.</summary>
        void Interact(Interactor interactor);
    }
}
