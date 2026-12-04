namespace AtomikSocialFlow.Platforms.Android.Selectors;

/// <summary>
/// Parses and evaluates a selector catalog's <c>appVersionRange</c> string (docs/plan/03-domain-and-interfaces.md
/// §5), e.g. <c>"&gt;=19.0"</c> or a comma-separated conjunction <c>"&gt;=19.0,&lt;22.0"</c>. Comparisons use
/// <see cref="Version" /> semantics (missing components default to 0), so <c>"21.37.42"</c> satisfies
/// <c>"&gt;=19.0"</c>.
/// </summary>
public static class AppVersionRange
{
    /// <summary>True when <paramref name="version" /> satisfies every clause of <paramref name="range" />.
    /// An empty/null range always matches.</summary>
    public static bool IsSatisfiedBy(string? range, string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (string.IsNullOrWhiteSpace(range))
        {
            return true;
        }

        var actual = ParseVersion(version);
        foreach (var clause in range.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!EvaluateClause(clause, actual))
            {
                return false;
            }
        }

        return true;
    }

    private static bool EvaluateClause(string clause, Version actual)
    {
        var (op, versionText) = SplitOperator(clause);
        var bound = ParseVersion(versionText);
        var comparison = actual.CompareTo(bound);
        return op switch
        {
            ">=" => comparison >= 0,
            "<=" => comparison <= 0,
            ">" => comparison > 0,
            "<" => comparison < 0,
            "==" or "=" => comparison == 0,
            _ => throw new FormatException($"Unrecognized version range operator in clause '{clause}'."),
        };
    }

    private static (string Operator, string Version) SplitOperator(string clause)
    {
        foreach (var op in new[] { ">=", "<=", "==", ">", "<", "=" })
        {
            if (clause.StartsWith(op, StringComparison.Ordinal))
            {
                return (op, clause[op.Length..].Trim());
            }
        }

        // No operator: treat as exact match.
        return ("==", clause.Trim());
    }

    private static Version ParseVersion(string text)
    {
        var parts = text.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var numbers = new int[Math.Max(parts.Length, 2)];
        for (var i = 0; i < parts.Length; i++)
        {
            numbers[i] = int.TryParse(parts[i], out var n) ? n : 0;
        }

        return numbers.Length switch
        {
            2 => new Version(numbers[0], numbers[1]),
            3 => new Version(numbers[0], numbers[1], numbers[2]),
            _ => new Version(numbers[0], numbers[1], numbers[2], numbers[3]),
        };
    }
}
