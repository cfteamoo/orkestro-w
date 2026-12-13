namespace Orkestro.Core.Model;

/// <summary>
/// Tabs "as wide as their titles" when they do not fit (owner, 0.60, variant В): the longest titles are cut first, down
/// to one common width; shorter titles stay whole until that width comes down to them; at the end every tab is of one
/// width, and at the narrowest only the icon and the × are left (then the tab bar scrolls, as WinUI has it).
/// </summary>
public static class TabFit
{
    /// <summary>
    /// The widest a title may be so that the titles take no more than <paramref name="room"/> (the tab bar's width less
    /// each tab's icon, ×, padding): null when they fit whole; 0 when even without titles the tabs do not fit.
    /// </summary>
    public static double? Cap(IReadOnlyList<double> titles, double room)
    {
        var total = 0.0;
        foreach (var t in titles) total += Math.Max(0, t);
        if (total <= room) return null;
        if (room <= 0 || titles.Count == 0) return 0;
        // Water level: from the shortest up, a title that fits within an even share stays whole.
        var sorted = titles.Select(t => Math.Max(0, t)).OrderBy(t => t).ToArray();
        var left = room;
        for (var i = 0; i < sorted.Length; i++)
        {
            var share = left / (sorted.Length - i);
            if (sorted[i] > share) return Math.Max(0, share);
            left -= sorted[i];
        }
        return null; // not reached: the total did not fit
    }
}
