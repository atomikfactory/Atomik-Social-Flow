namespace AtomikSocialFlow.Infrastructure.VideoProbing;

/// <summary>Error codes shared by every <see cref="AtomikSocialFlow.Application.IVideoProbe" /> adapter.</summary>
public static class VideoProbeErrorCodes
{
    /// <summary>The file at the given path does not exist.</summary>
    public const string FileNotFound = "Video.FileNotFound";

    /// <summary>The probe backend could not read the file (unsupported/corrupt container, backend failure, timeout).</summary>
    public const string ProbeFailed = "Video.ProbeFailed";

    /// <summary>The file was probed successfully but contains no video stream.</summary>
    public const string NoVideoStream = "Video.NoVideoStream";
}
