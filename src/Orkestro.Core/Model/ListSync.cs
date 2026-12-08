namespace Orkestro.Core.Model;

/// <summary>
/// Brings a list of rows up to date in place: rows that stay are kept as they are, and the list is
/// touched only where something was really added, removed or moved — by taking a row out and putting
/// one in, the two changes every list control understands (WinUI's tree knows no "move" and no
/// "replace all" without making every row again).
/// </summary>
public static class ListSync
{
    /// <param name="rows">The list to change.</param>
    /// <param name="wanted">The ids it has to hold, in order.</param>
    /// <param name="idOf">A row's id.</param>
    /// <param name="make">A new row for the id at that place of <paramref name="wanted"/>.</param>
    public static void Apply<T>(IList<T> rows, IReadOnlyList<string> wanted, Func<T, string> idOf, Func<int, T> make)
    {
        var ids = wanted.ToHashSet();
        var seen = new HashSet<string>();
        for (var i = rows.Count - 1; i >= 0; i--)
        {
            if (!ids.Contains(idOf(rows[i]))) rows.RemoveAt(i);
        }
        // The same id twice (a row dropped where its twin already is): the later ones go.
        for (var i = 0; i < rows.Count; i++)
        {
            if (seen.Add(idOf(rows[i]))) continue;
            rows.RemoveAt(i);
            i--;
        }
        for (var i = 0; i < wanted.Count; i++)
        {
            if (i < rows.Count && idOf(rows[i]) == wanted[i]) continue;
            var found = false;
            var row = default(T);
            for (var k = i + 1; k < rows.Count; k++)
            {
                if (idOf(rows[k]) != wanted[i]) continue;
                row = rows[k];
                rows.RemoveAt(k);
                found = true;
                break;
            }
            rows.Insert(i, found ? row! : make(i));
        }
        while (rows.Count > wanted.Count) rows.RemoveAt(rows.Count - 1);
    }
}
