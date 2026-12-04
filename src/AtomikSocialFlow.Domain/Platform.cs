namespace AtomikSocialFlow.Domain;

/// <summary>A social platform the app can target. Only YouTube ships an automation in v1;
/// Instagram and TikTok are reserved extension points.</summary>
public enum Platform
{
    /// <summary>YouTube (Shorts), the only platform automated in v1.</summary>
    YouTube = 0,

    /// <summary>Reserved for a future Instagram (Reels) automation.</summary>
    Instagram = 1,

    /// <summary>Reserved for a future TikTok automation.</summary>
    TikTok = 2,
}
