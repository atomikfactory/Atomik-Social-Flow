namespace AtomikSocialFlow.Domain;

/// <summary>The kind of user action a <see cref="ManualActionRequest" /> asks for.</summary>
public enum ManualActionKind
{
    /// <summary>Pick or confirm a music track in the platform's native picker.</summary>
    SelectMusic = 0,

    /// <summary>Set the original/added-music volume sliders manually.</summary>
    SetAudioMix = 1,

    /// <summary>Confirm the app is showing the expected screen before the engine continues.</summary>
    ConfirmScreen = 2,

    /// <summary>Enter text the automation could not enter or verify.</summary>
    EnterText = 3,

    /// <summary>The platform's Save-draft control was tapped but the app did not visibly leave its creation
    /// flow; the user saves the draft on the phone and continues (FR-13).</summary>
    SaveDraft = 4,

    /// <summary>The platform's most private visibility could not be set or read back; the user sets it on the
    /// phone (YouTube: Private, Instagram: Audience Close Friends) and continues (FR-14). TikTok does not
    /// restrict visibility (plan 11 D6) and never raises this action.</summary>
    SetVisibility = 5,

    /// <summary>The phone is locked (or asleep); the user unlocks it and continues, and the engine retries the step
    /// it was on — never the next one. The app never unlocks the phone itself.</summary>
    UnlockDevice = 6,

    /// <summary>FR-20: the scheduled release could not be set or verified on the phone. Whether the platform's
    /// final control was tapped is stated in the request's message; the user finishes (or checks) the schedule
    /// on the phone and continues. Never followed by an automatic retry of the final tap.</summary>
    ScheduleRelease = 7,
}
