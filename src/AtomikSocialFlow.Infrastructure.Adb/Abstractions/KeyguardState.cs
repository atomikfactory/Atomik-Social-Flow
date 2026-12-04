namespace AtomikSocialFlow.Infrastructure.Adb.Abstractions;

/// <summary>Reads whether the phone shows its lock screen (locked or asleep) from <c>dumpsys window</c>: Android 12+
/// reports <c>KeyguardShowing=true</c>, older builds <c>mShowingLockscreen=true</c> (or <c>mDreamingLockscreen=true</c>
/// while dozing). One definition shared by the run engine's check before each step (<c>AdbDeviceService</c>) and the
/// platform automations' own check (<c>UiDriver.IsDeviceLockedAsync</c>).</summary>
public static class KeyguardState
{
    /// <summary>The command whose output <see cref="IsShowing" /> reads.</summary>
    public static ShellCommand Command { get; } = ShellCommand.FromArguments("dumpsys", "window");

    /// <summary>True when <paramref name="dumpsysWindowOutput" /> says the lock screen is showing.</summary>
    public static bool IsShowing(string dumpsysWindowOutput)
    {
        ArgumentNullException.ThrowIfNull(dumpsysWindowOutput);
        return dumpsysWindowOutput.Contains("KeyguardShowing=true", StringComparison.Ordinal)
            || dumpsysWindowOutput.Contains("mShowingLockscreen=true", StringComparison.Ordinal)
            || dumpsysWindowOutput.Contains("mDreamingLockscreen=true", StringComparison.Ordinal);
    }
}
