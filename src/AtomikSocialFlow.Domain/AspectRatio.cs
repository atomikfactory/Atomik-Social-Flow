using System.Globalization;

namespace AtomikSocialFlow.Domain;

/// <summary>A width:height ratio reduced to lowest terms, e.g. 1080x1920 -&gt; 9:16.</summary>
public readonly record struct AspectRatio
{
    private AspectRatio(int width, int height)
    {
        Width = width;
        Height = height;
    }

    /// <summary>The reduced width component.</summary>
    public int Width { get; }

    /// <summary>The reduced height component.</summary>
    public int Height { get; }

    /// <summary>Reduces <paramref name="width" />x<paramref name="height" /> to lowest terms by their GCD.</summary>
    public static AspectRatio FromDimensions(int width, int height)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be positive.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be positive.");
        }

        var divisor = Gcd(width, height);
        return new AspectRatio(width / divisor, height / divisor);
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Width}:{Height}");
}
