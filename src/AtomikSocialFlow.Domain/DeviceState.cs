namespace AtomikSocialFlow.Domain;

/// <summary>The authorization/connectivity state ADB reports for a device.</summary>
public enum DeviceState
{
    /// <summary>Connected and authorized; commands can be sent.</summary>
    Device = 0,

    /// <summary>Connected but USB debugging has not been authorized on the phone yet.</summary>
    Unauthorized = 1,

    /// <summary>Listed but not responding (e.g. mid-boot or asleep).</summary>
    Offline = 2,

    /// <summary>Connected but lacking required permissions.</summary>
    NoPermissions = 3,

    /// <summary>Any other/unrecognized state string.</summary>
    Unknown = 4,
}
