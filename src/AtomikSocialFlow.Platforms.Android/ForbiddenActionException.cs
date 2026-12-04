namespace AtomikSocialFlow.Platforms.Android;

/// <summary>
/// Thrown by <see cref="UiDriver" /> when a caller asks it to act on a selector marked
/// <c>forbidden</c> in the selector catalog (e.g. an Upload/Publish/Save-draft control). Thrown
/// <em>before</em> any ADB call is made (AC-Y8) — this is a programmer error (a page object asking
/// for a forbidden action), not an expected runtime outcome, so it is an exception rather than a
/// <see cref="AtomikSocialFlow.Domain.Result" /> failure.
/// </summary>
public sealed class ForbiddenActionException : Exception
{
    /// <summary>Creates the exception for <paramref name="selectorName" />.</summary>
    public ForbiddenActionException(string selectorName)
        : base($"Selector '{selectorName}' is marked forbidden and cannot be acted on by UiDriver.")
    {
        SelectorName = selectorName;
    }

    /// <summary>Creates the exception with a custom message.</summary>
    public ForbiddenActionException(string message, string selectorName, Exception? innerException)
        : base(message, innerException)
    {
        SelectorName = selectorName;
    }

    /// <summary>Parameterless constructor required by CA1032; <see cref="SelectorName" /> is empty.</summary>
    public ForbiddenActionException()
        : base("A forbidden selector was acted on.")
    {
        SelectorName = string.Empty;
    }

    /// <summary>The name of the forbidden selector that was targeted.</summary>
    public string SelectorName { get; }
}
