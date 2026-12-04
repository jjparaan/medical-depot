namespace MedicalDepot.Api.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public static class Paging
{
    public static (int Page, int PageSize) Normalize(int page, int pageSize, int max = 100) =>
        (Math.Max(1, page), Math.Clamp(pageSize, 1, max));
}
