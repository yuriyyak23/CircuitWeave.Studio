namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>Textual line alignment only, never RTL or functional equivalence.</summary>
public sealed record RtlDiffRow(int? LeftLine, string Left, int? RightLine, string Right,
    string Kind);
public sealed record RtlTextDiff(
    RtlDocumentIdentity Left, RtlDocumentIdentity Right,
    IReadOnlyList<RtlDiffRow> Rows, bool Partial)
{
    public const int PageSize = 32;
    public int Pages => Math.Max(1, (Rows.Count + PageSize - 1) / PageSize);
    public IReadOnlyList<RtlDiffRow> Page(int index) => Rows
        .Skip(Math.Clamp(index, 0, Pages - 1) * PageSize).Take(PageSize).ToArray();
}

/// <summary>
/// Deterministic bounded LCS of TWO independently inspected text previews.
/// No read/parse/IO. Hidden or truncated text can never be claimed equal.
/// </summary>
public static class RtlDiffProjection
{
    public const int MaxLinesPerSide = 320;

    public static RtlTextDiff Compare(RtlArtifactDocument left, RtlArtifactDocument right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (!left.CanDisplay || !right.CanDisplay ||
            !ValidIdentity(left) || !ValidIdentity(right) ||
            left.Identity == right.Identity)
            throw new InvalidDataException("Two distinct exact read-only RTL previews are required.");
        RtlTextProjection a = RtlTextProjection.Create(left.Text);
        RtlTextProjection b = RtlTextProjection.Create(right.Text);
        RtlDisplayLine[] ls = a.Lines.Take(MaxLinesPerSide).ToArray();
        RtlDisplayLine[] rs = b.Lines.Take(MaxLinesPerSide).ToArray();
        bool partial = a.Partial || b.Partial ||
            a.Lines.Count > MaxLinesPerSide || b.Lines.Count > MaxLinesPerSide;
        // 321x321 cells at most. Only complete displayed lines are matchable.
        int[,] dp = new int[ls.Length + 1, rs.Length + 1];
        for (int i = ls.Length - 1; i >= 0; i--)
            for (int j = rs.Length - 1; j >= 0; j--)
                dp[i, j] = Equal(ls[i], rs[j])
                    ? 1 + dp[i + 1, j + 1]
                    : Math.Max(dp[i + 1, j], dp[i, j + 1]);

        List<RtlDiffRow> rows = new List<RtlDiffRow>(ls.Length + rs.Length);
        int x = 0, y = 0;
        while (x < ls.Length || y < rs.Length)
        {
            if (x < ls.Length && y < rs.Length && Equal(ls[x], rs[y]))
            {
                rows.Add(new(ls[x].Number, ls[x].Text, rs[y].Number, rs[y].Text, "Same text"));
                x++; y++;
            }
            else if (x < ls.Length && (y == rs.Length || dp[x + 1, y] >= dp[x, y + 1]))
            {
                rows.Add(new(ls[x].Number, ls[x].Text, null, "", ls[x].Partial ? "Partial left" : "Only left"));
                x++;
            }
            else
            {
                rows.Add(new(null, "", rs[y].Number, rs[y].Text, rs[y].Partial ? "Partial right" : "Only right"));
                y++;
            }
        }
        return new(left.Identity, right.Identity, rows, partial);
    }

    private static bool ValidIdentity(RtlArtifactDocument document)
    {
        RtlDocumentIdentity id = document.Identity;
        return id.ReadOnly && id.Revision > 0 && document.Size > 0 &&
            id.ViewKind == "Code" &&
            !string.IsNullOrWhiteSpace(id.ProjectId) &&
            !string.IsNullOrWhiteSpace(id.ArtifactId) &&
            id.Sha256.Length == 64 &&
            id.Sha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or
                >= 'A' and <= 'F');
    }

    private static bool Equal(RtlDisplayLine a, RtlDisplayLine b) =>
        !a.Partial && !b.Partial &&
        string.Equals(a.Text, b.Text, StringComparison.Ordinal);
}
