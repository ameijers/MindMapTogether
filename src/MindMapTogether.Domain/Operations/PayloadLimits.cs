using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

/// <summary>Limits on what one operation may contain.</summary>
public static class PayloadLimits
{
    public const int MaxIdLength = 100;
    public const int MaxLabelLength = 200;
    public const int MaxTextLength = 4_000;
    public const int MaxListItems = 100;

    /// <summary>Nodes in one AddNodes, such as a pasted list.</summary>
    public const int MaxNewNodes = 200;

    /// <summary>Besides its home parent.</summary>
    public const int MaxExtraParents = 5;

    public const int MaxGroupMembers = 50;

    internal static Rejection? CheckId(string id) =>
        string.IsNullOrWhiteSpace(id) || id.Length > MaxIdLength
            ? Invalid($"An id must have 1 to {MaxIdLength} characters.")
            : null;

    internal static Rejection? CheckLabel(string label) =>
        string.IsNullOrWhiteSpace(label) || label.Trim().Length > MaxLabelLength
            ? Invalid($"A label must have 1 to {MaxLabelLength} characters.")
            : null;

    internal static Rejection? CheckText(string? text) =>
        text?.Length > MaxTextLength ? Invalid($"A text can have at most {MaxTextLength} characters.") : null;

    internal static Rejection? CheckCount<T>(IReadOnlyList<T>? items) =>
        items?.Count > MaxListItems ? Invalid($"A list can have at most {MaxListItems} items.") : null;

    internal static Rejection? CheckDefined<TEnum>(TEnum? value)
        where TEnum : struct, Enum =>
        value is { } actual && !Enum.IsDefined(actual)
            ? Invalid($"'{actual}' is not a valid {typeof(TEnum).Name}.")
            : null;

    internal static Rejection? CheckItems(IReadOnlyList<OutcomeItem>? items) =>
        CheckCount(items)
        ?? items?.Select(item => CheckId(item.Id) ?? CheckRequiredText(item.Text) ?? CheckText(item.Detail))
            .FirstOrDefault(rejection => rejection is not null);

    internal static Rejection? CheckItems(IReadOnlyList<NextStep>? items) =>
        CheckCount(items)
        ?? items?.Select(item => CheckId(item.Id) ?? CheckRequiredText(item.Text) ?? CheckOwner(item.Owner))
            .FirstOrDefault(rejection => rejection is not null);

    internal static Rejection Invalid(string message) => new(RejectionReason.InvalidPayload, message);

    internal static Rejection? CheckOwner(string? owner) =>
        owner?.Length > MaxLabelLength ? Invalid($"An owner can have at most {MaxLabelLength} characters.") : null;

    internal static Rejection? CheckRequiredText(string text) =>
        string.IsNullOrWhiteSpace(text) ? Invalid("A text cannot be empty.") : CheckText(text);
}
