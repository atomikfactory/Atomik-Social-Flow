namespace AtomikSocialFlow.Platforms.Android.Selectors;

/// <summary>
/// One way to find a node, tried in the order listed on <see cref="SelectorDefinition.Strategies" />
/// (first hit wins). Exactly one "kind" of field is expected to be set per instance; see
/// <see cref="Kind" />. Mirrors the JSON strategy shapes from docs/plan/03-domain-and-interfaces.md §5:
/// <c>{resourceId}</c>, <c>{contentDesc}</c>, <c>{contentDescRegex}</c>, <c>{text}</c>, <c>{textRegex}</c>,
/// <c>{className, index?}</c>, <c>{nafRowIndex, containerResourceId}</c>.
/// </summary>
/// <remarks>
/// The resolver treats every non-null field on a strategy as one clause of a conjunction ("AND"):
/// e.g. <c>{ ResourceId: "track_gain", Index: 1 }</c> means "the 2nd (0-based) node whose resource id
/// is <c>track_gain</c>", and <c>{ ResourceId: "sound_button_title", Text: "Add sound" }</c> means
/// "the node with that resource id AND that exact text". This is a superset of the single-field
/// examples in docs/plan/03-domain-and-interfaces.md §5, needed to disambiguate screens that differ
/// only by a control's current value (e.g. the sound button's title, or a NAF row's height after a
/// description is entered, via <see cref="MinHeight" />).
/// </remarks>
public sealed record SelectorStrategy(
    string? ResourceId = null,
    string? ContentDesc = null,
    string? ContentDescRegex = null,
    string? Text = null,
    string? TextRegex = null,
    string? ClassName = null,
    int? Index = null,
    int? NafRowIndex = null,
    string? ContainerResourceId = null,
    int? MinHeight = null)
{
    /// <summary>A short label for logs describing every clause set on this strategy,
    /// e.g. <c>resourceId=track_gain index=1</c>.</summary>
    public string Kind
    {
        get
        {
            var clauses = new List<string>();
            if (ResourceId is not null)
            {
                clauses.Add($"resourceId={ResourceId}");
            }

            if (ContentDesc is not null)
            {
                clauses.Add($"contentDesc={ContentDesc}");
            }

            if (ContentDescRegex is not null)
            {
                clauses.Add($"contentDescRegex={ContentDescRegex}");
            }

            if (Text is not null)
            {
                clauses.Add($"text={Text}");
            }

            if (TextRegex is not null)
            {
                clauses.Add($"textRegex={TextRegex}");
            }

            if (ClassName is not null)
            {
                clauses.Add($"className={ClassName}");
            }

            if (Index is { } index)
            {
                clauses.Add($"index={index}");
            }

            if (NafRowIndex is { } rowIndex)
            {
                clauses.Add($"nafRowIndex={rowIndex}");
            }

            if (ContainerResourceId is not null)
            {
                clauses.Add($"containerResourceId={ContainerResourceId}");
            }

            if (MinHeight is { } minHeight)
            {
                clauses.Add($"minHeight={minHeight}");
            }

            return clauses.Count == 0 ? "empty" : string.Join(' ', clauses);
        }
    }
}
