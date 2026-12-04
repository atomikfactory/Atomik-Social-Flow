using System.Globalization;

namespace AtomikSocialFlow.Domain;

/// <summary>An integer value constrained to the inclusive range 0..100.</summary>
public readonly record struct Percentage
{
    /// <summary>The smallest valid value.</summary>
    public const int MinValue = 0;

    /// <summary>The largest valid value.</summary>
    public const int MaxValue = 100;

    /// <summary>Creates a percentage, throwing when <paramref name="value" /> is outside 0..100.</summary>
    public Percentage(int value)
    {
        if (value is < MinValue or > MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value), value, string.Create(CultureInfo.InvariantCulture, $"Percentage must be between {MinValue} and {MaxValue}."));
        }

        Value = value;
    }

    /// <summary>The underlying 0..100 value.</summary>
    public int Value { get; }

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Value}%");
}
