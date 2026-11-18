using CircuitWeave.Studio.WinUI.Components;

namespace CircuitWeave.Studio.UIv2.Graph;

/// <summary>Bounded table of members already present in the current graph window.</summary>
internal sealed record HwirHierarchyMemberPage(
    int Index, int PageCount, IReadOnlyList<HwirGraphProjection.PlacedNode> Nodes)
{
    private const int PageSize = 24;

    public static HwirHierarchyMemberPage Read(HwirGraphProjection.Slice? window, int requestedPage)
    {
        if (window is null || window.Nodes.Count == 0)
            return new(0, 0, []);

        int pageCount = (window.Nodes.Count + PageSize - 1) / PageSize;
        int page = Math.Clamp(requestedPage, 0, pageCount - 1);
        return new(page, pageCount, window.Nodes.Skip(page * PageSize).Take(PageSize).ToArray());
    }
}
