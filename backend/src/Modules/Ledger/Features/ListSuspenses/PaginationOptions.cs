using System.ComponentModel.DataAnnotations;

namespace Ledger.Features.ListSuspenses;

internal sealed class PaginationOptions
{
    /// <summary>Largest page a client may ask for. A request without a limit is not paginated.</summary>
    [Range(1, int.MaxValue - 1)]
    public int MaxPageSize { get; init; } = 1000;
}
