namespace AtomikSocialFlow.Domain;

/// <summary>The shape of a video's frame, derived from its width and height.</summary>
public enum VideoOrientation
{
    /// <summary>Taller than wide.</summary>
    Portrait = 0,

    /// <summary>Wider than tall.</summary>
    Landscape = 1,

    /// <summary>Width equals height.</summary>
    Square = 2,
}
