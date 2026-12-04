namespace AtomikSocialFlow.Application;

/// <summary>A snapshot of a video transfer's progress.</summary>
public sealed record TransferProgress(long BytesTransferred, long TotalBytes)
{
    /// <summary>0..100, or 0 when <see cref="TotalBytes" /> is unknown.</summary>
    public double PercentComplete => TotalBytes <= 0 ? 0 : Math.Clamp((double)BytesTransferred / TotalBytes * 100, 0, 100);
}
