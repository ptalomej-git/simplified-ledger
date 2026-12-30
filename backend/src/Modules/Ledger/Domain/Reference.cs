using System.Text.RegularExpressions;

namespace Ledger.Domain;

internal static partial class Reference
{
    public const string Rule =
        "The reference must be 1 to 64 characters: Latin letters, digits, '-', '_', '.' or '~'.";

    // "." and ".." are refused: URL path normalization would make them unreachable for commit and unwind.
    public static bool IsValid(string? value) =>
        value is not null and not "." and not ".." && Allowed().IsMatch(value);

    [GeneratedRegex(@"\A[A-Za-z0-9._~-]{1,64}\z")]
    private static partial Regex Allowed();
}
