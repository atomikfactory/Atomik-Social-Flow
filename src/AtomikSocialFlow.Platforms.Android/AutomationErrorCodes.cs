namespace AtomikSocialFlow.Platforms.Android;

/// <summary>Error codes returned by the Android UI automation layer in <c>Result.Error.Code</c>.</summary>
public static class AutomationErrorCodes
{
    /// <summary>A screen (or selector) was waited for and never appeared within the timeout.</summary>
    public const string ScreenNotReached = "Automation.ScreenNotReached";

    /// <summary>A selector could not be resolved against the current hierarchy.</summary>
    public const string SelectorNotFound = "Automation.SelectorNotFound";

    /// <summary>An operation targeted a selector marked <c>forbidden</c> in the catalog (e.g. Upload/Publish).</summary>
    public const string Forbidden = "Automation.Forbidden";

    /// <summary>Text could not be entered reliably (non-ASCII, or the read-back did not match).</summary>
    public const string UnsupportedText = "Automation.UnsupportedText";

    /// <summary>The selector catalog could not be loaded or parsed.</summary>
    public const string CatalogInvalid = "Automation.CatalogInvalid";

    /// <summary>A read-back verification did not match what was entered/applied.</summary>
    public const string VerificationFailed = "Automation.VerificationFailed";

    /// <summary>The requested platform has no automation registered.</summary>
    public const string PlatformNotRegistered = "Platform.NotRegistered";

    /// <summary>The app asked whether to continue an existing draft; discarding it is left to the user unless explicitly allowed.</summary>
    public const string DraftPromptShown = "Automation.DraftPromptShown";

    /// <summary>The phone's lock screen is showing (asleep or locked); nothing can be driven until the user unlocks it.</summary>
    public const string DeviceLocked = "Automation.DeviceLocked";
}
