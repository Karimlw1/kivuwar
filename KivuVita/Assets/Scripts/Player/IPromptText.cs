namespace KivuVita.Player
{
    /// <summary>
    /// Optional: an interactable that builds its own prompt text,
    /// for example "Pick up Water bottle" where the item name changes.
    /// The text must already be localized.
    /// </summary>
    public interface IPromptText
    {
        string GetPromptText();
    }
}
