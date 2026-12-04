namespace AtomikSocialFlow.Domain;

/// <summary>A local video file's probed facts, with orientation and aspect ratio derived from
/// its dimensions. Never holds the file bytes.</summary>
public sealed record VideoAsset
{
    /// <summary>Creates a video asset from probed facts.</summary>
    public VideoAsset(string filePath, string fileName, long sizeBytes, TimeSpan duration, int width, int height, string container)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(container);
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be positive.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be positive.");
        }

        FilePath = filePath;
        FileName = fileName;
        SizeBytes = sizeBytes;
        Duration = duration;
        Width = width;
        Height = height;
        Container = container;
        Orientation = width == height ? VideoOrientation.Square
            : width < height ? VideoOrientation.Portrait
            : VideoOrientation.Landscape;
        AspectRatio = AspectRatio.FromDimensions(width, height);
    }

    /// <summary>The absolute local file path.</summary>
    public string FilePath { get; }

    /// <summary>The file name component of <see cref="FilePath" />.</summary>
    public string FileName { get; }

    /// <summary>The file size in bytes.</summary>
    public long SizeBytes { get; }

    /// <summary>The video's duration.</summary>
    public TimeSpan Duration { get; }

    /// <summary>The frame width in pixels.</summary>
    public int Width { get; }

    /// <summary>The frame height in pixels.</summary>
    public int Height { get; }

    /// <summary>The container/extension, e.g. "mp4".</summary>
    public string Container { get; }

    /// <summary>Derived from <see cref="Width" />/<see cref="Height" />.</summary>
    public VideoOrientation Orientation { get; }

    /// <summary>Derived from <see cref="Width" />/<see cref="Height" />, reduced to lowest terms.</summary>
    public AspectRatio AspectRatio { get; }
}
