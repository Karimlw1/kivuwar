using System;

namespace KivuVita.Dialogue
{
    /// <summary>
    /// One conversation, written as JSON in Resources/Dialogue/&lt;id&gt;.json:
    /// { "id": "evening_omari", "lines": [
    ///     { "speaker": "omari", "en": "Eh, small brother!", "fr": "Eh, petit frère !" },
    ///     { "choices": [ { "en": "You cheated!", "fr": "T'as triché !", "next": "cheat" }, ... ] },
    ///     { "label": "cheat", "speaker": "jeanbeck", "en": "...", "fr": "...", "run": "flag:x", "next": "end" } ] }
    /// Lines play in order. "next" jumps to a label ("end" stops). "ifFlag"/"ifNotFlag" skip a line unless the
    /// story flag is (not) set. "run" = story commands when the line shows. "wait" = seconds (radio/barks).
    /// </summary>
    [Serializable]
    public class DialogueFile
    {
        public string id;
        /// <summary>true = a few lines said in passing (subtitles + voice), the game does not stop.</summary>
        public bool bark;
        public DialogueLine[] lines;
    }

    [Serializable]
    public class DialogueLine
    {
        public string label;
        public string speaker;
        public string en;
        public string fr;
        public string run;
        public string next;
        public string ifFlag;
        public string ifNotFlag;
        public float wait;
        public DialogueChoice[] choices;
    }

    [Serializable]
    public class DialogueChoice
    {
        public string en;
        public string fr;
        public string next;
        public string run;
        public string ifFlag;
    }
}
