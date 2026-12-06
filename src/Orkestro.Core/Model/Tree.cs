using System.Globalization;

namespace Orkestro.Core.Model;

/// <summary>Folder and connection tree operations (src/shared/tree.ts in Orkestro Classic).</summary>
public static class Tree
{
    private static int KindRank(Node n) => n.Kind switch
    {
        NodeKind.Folder => 0,
        NodeKind.Rdp => 1,
        NodeKind.Ssh => 2,
        NodeKind.Ftp => 3,
        _ => 4,
    };

    /// <summary>Names compared the way people read them: case ignored, "pc-2" before "pc-10".</summary>
    public static int CompareNames(string a, string b) =>
        CultureInfo.InvariantCulture.CompareInfo.Compare(
            a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.NumericOrdering);

    public static List<Node> ChildrenOf(IEnumerable<Node> nodes, string? parentId, string sort)
    {
        var list = nodes.Where(n => n.ParentId == parentId).ToList();
        if (sort == "manual")
        {
            list.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : CompareNames(a.Name, b.Name));
        }
        else
        {
            list.Sort((a, b) => KindRank(a) != KindRank(b) ? KindRank(a) - KindRank(b) : CompareNames(a.Name, b.Name));
        }
        return list;
    }

    /// <summary>Every node below this one (not the node itself).</summary>
    public static HashSet<string> DescendantIds(IReadOnlyList<Node> nodes, string id)
    {
        var result = new HashSet<string>();
        var stack = new Stack<string>();
        stack.Push(id);
        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            foreach (var n in nodes)
            {
                if (n.ParentId == cur && result.Add(n.Id)) stack.Push(n.Id);
            }
        }
        return result;
    }

    public static double NextOrder(IEnumerable<Node> nodes, string? parentId)
    {
        double max = -1;
        foreach (var n in nodes)
        {
            if (n.ParentId == parentId && n.Order > max) max = n.Order;
        }
        return max + 1;
    }

    /// <summary>The path from the root to the node, the node included.</summary>
    public static List<Node> Ancestry(IReadOnlyList<Node> nodes, string id)
    {
        var byId = new Dictionary<string, Node>();
        foreach (var n in nodes) byId.TryAdd(n.Id, n);
        var result = new List<Node>();
        var seen = new HashSet<string>();
        byId.TryGetValue(id, out var cur);
        while (cur is not null && seen.Add(cur.Id))
        {
            result.Insert(0, cur);
            cur = cur.ParentId is { } p && byId.TryGetValue(p, out var parent) ? parent : null;
        }
        return result;
    }

    /// <summary>Can <paramref name="id"/> go into <paramref name="newParentId"/>? Not into itself or below itself, only into a folder.</summary>
    public static bool CanMove(IReadOnlyList<Node> nodes, string id, string? newParentId)
    {
        if (newParentId is null) return true;
        if (newParentId == id || DescendantIds(nodes, id).Contains(newParentId)) return false;
        return nodes.FirstOrDefault(n => n.Id == newParentId)?.IsFolder == true;
    }

    /// <summary>
    /// Give the children of a folder (or of the root) this order: parent and position are written
    /// for each of them.
    /// </summary>
    public static void SetChildren(IReadOnlyList<Node> nodes, string? parentId, IReadOnlyList<string> orderedIds)
    {
        var byId = nodes.ToDictionary(n => n.Id);
        for (var i = 0; i < orderedIds.Count; i++)
        {
            if (!byId.TryGetValue(orderedIds[i], out var n)) continue;
            n.ParentId = parentId;
            n.Order = i;
        }
    }

    public static List<Node> Search(IEnumerable<Node> nodes, string query)
    {
        var q = query.Trim();
        if (q.Length == 0) return [];
        bool Has(string s) => s.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        return nodes
            .Where(n => n.IsFolder ? Has(n.Name) : Has(n.Name) || Has(n.Host) || Has(n.Username))
            .OrderBy(n => n.IsFolder ? 1 : 0)
            .ThenBy(n => n.Name, Comparer<string>.Create(CompareNames))
            .ToList();
    }

    /// <summary>
    /// A setting that a connection can take from its folders: the nearest value that isn't "default"
    /// up the tree, else the global one.
    /// </summary>
    public static string ResolveInherited(IReadOnlyList<Node> nodes, string id, string key, string globalValue)
    {
        var chain = Ancestry(nodes, id);
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            var v = chain[i].Get(key);
            if (v is not null && v != "default") return v;
        }
        return globalValue;
    }

    public static string NewId() => Guid.NewGuid().ToString("D");
}
