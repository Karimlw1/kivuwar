using System.Collections;
using UnityEngine;
using KivuVita.Dialogue;
using KivuVita.Saving;
using KivuVita.World;

namespace KivuVita.Story
{
    /// <summary>
    /// Act I, the evening (scenes 2-4 of the plan): a new game starts at 18:00 in good weather with the first
    /// objective, "Go to your family's house". The zones and conversations set up by KivuVita > 11 do the rest:
    /// family yard -> talk to Omari -> go back home -> go to bed. A loaded save skips this setup.
    /// </summary>
    public class ActOneEvening : MonoBehaviour
    {
        [SerializeField] private float startHour = 18f;
        [SerializeField] private string introDialogue = "act1_intro";

        private bool newGame;
        private NsgLogo logo;

        private void Awake()
        {
            newGame = !SaveManager.IsLoadingSave;
            if (newGame) StoryFlags.Load(null);   // a fresh start forgets the last run
            if (newGame) logo = NsgLogo.Show();   // the logo covers the screen from the first frame while the game loads
        }

        private void OnEnable() { SaveManager.Restored += Evening; DialogueRunner.Finished += SceneDone; }
        private void OnDisable() { SaveManager.Restored -= Evening; DialogueRunner.Finished -= SceneDone; }

        /// <summary>Back at an evening checkpoint: the clock runs again up to 21:00.</summary>
        private static void Evening()
        {
            if (StoryFlags.Has("act1_night") || TimeOfDay.Instance == null) return;
            TimeOfDay.Instance.SetRunning(true); TimeOfDay.Instance.SetHold(21f);
        }

        /// <summary>A checkpoint after each family scene.</summary>
        private static void SceneDone(string id)
        {
            if ((id == "act1_yard" || id == "act1_omari") && SaveManager.Instance != null) SaveManager.Instance.Save(false);
        }

        private IEnumerator Start()
        {
            if (!newGame)
            {
                yield return null; yield return null;
                if (!StoryFlags.Has("act1_night") && TimeOfDay.Instance != null) { TimeOfDay.Instance.SetRunning(true); TimeOfDay.Instance.SetHold(21f); }
                yield break;
            }
            yield return null;
            // The game now opens on the night itself: logo, a short letter about where we are, "SAKE, NORD-KIVU",
            // and the Katanyama are already in the town. (The old evening, the banana-grove opening and the bed
            // scene are kept in the code but no longer played.)
            if (ActOneNight.Instance != null) ActOneNight.Instance.BlackNow();
            while (logo != null && !logo.Done) yield return null;
            if (ActOneNight.Instance != null) yield return ActOneNight.Instance.BeginNight();
        }
    }
}
