using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Orkestro.Core.Model;
using Xunit;

namespace Orkestro.Core.Tests;

public class ListSyncTests
{
    private sealed record Row(string Id);

    private static (ObservableCollection<Row> Rows, List<NotifyCollectionChangedAction> Changes) Make(params string[] ids)
    {
        var rows = new ObservableCollection<Row>(ids.Select(i => new Row(i)));
        var changes = new List<NotifyCollectionChangedAction>();
        rows.CollectionChanged += (_, e) => changes.Add(e.Action);
        return (rows, changes);
    }

    private static void Apply(ObservableCollection<Row> rows, params string[] wanted) =>
        ListSync.Apply(rows, wanted, r => r.Id, i => new Row(wanted[i]));

    [Fact]
    public void An_unchanged_list_is_not_touched()
    {
        var (rows, changes) = Make("a", "b", "c");
        Apply(rows, "a", "b", "c");
        Assert.Empty(changes);
    }

    [Fact]
    public void Rows_that_stay_are_the_same_rows()
    {
        var (rows, _) = Make("a", "b", "c");
        var before = rows.ToList();
        Apply(rows, "c", "a", "new", "b");
        Assert.Equal(new[] { "c", "a", "new", "b" }, rows.Select(r => r.Id));
        Assert.Same(before[0], rows[1]);
        Assert.Same(before[1], rows[3]);
        Assert.Same(before[2], rows[0]);
    }

    /// <summary>A renamed row that sorts elsewhere: one row out, one row in — the rest stays.</summary>
    [Fact]
    public void One_moved_row_is_two_changes()
    {
        var (rows, changes) = Make("a", "b", "c", "d");
        Apply(rows, "a", "d", "b", "c");
        Assert.Equal(new[] { "a", "d", "b", "c" }, rows.Select(r => r.Id));
        Assert.Equal(new[] { NotifyCollectionChangedAction.Remove, NotifyCollectionChangedAction.Add }, changes);
    }

    /// <summary>WinUI's tree makes every row again on "reset" and ignores "move": neither is used.</summary>
    [Theory]
    [InlineData("a,b,c,d,e", "e,d,c,b,a")]
    [InlineData("a,b,c", "")]
    [InlineData("", "a,b,c")]
    [InlineData("a,b,c,d", "b,x,d,y")]
    [InlineData("a,a,b", "b,a")]
    public void Only_rows_taken_out_and_put_in(string from, string to)
    {
        static string[] Ids(string text) => text.Length == 0 ? [] : text.Split(',');
        var (rows, changes) = Make(Ids(from));
        Apply(rows, Ids(to));
        Assert.Equal(Ids(to), rows.Select(r => r.Id));
        Assert.All(changes, c => Assert.True(c is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove));
    }
}
