using CircuitWeave.Studio.UIv2.Navigation;

namespace CircuitWeave.Studio.UIv2.Commands;

/// <summary>Search only UI routes. Never return project-supplied executable actions.</summary>
public static class CommandPaletteIndex
{
    public static IReadOnlyList<WorkbenchView> Find(string query)
    {
        string needle = (query ?? "").Trim();
        if (needle.Length > 128) return [];
        return Enum.GetValues<WorkbenchView>()
            .Where(view => StageCatalog.Label(view).Contains(needle,
                StringComparison.OrdinalIgnoreCase))
            .Take(15).ToArray();
    }
}

