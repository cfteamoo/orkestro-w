using Orkestro.Core.Model;
using Orkestro.Core.Vault;
var docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Orkestro");
var app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Orkestro");
var s = new VaultStore(new VaultPaths(Path.Combine(docs, "Connections.orkestro"), Path.Combine(app, "vault.key"), Path.Combine(docs, "Backups"), Path.Combine(app, "WinUI", "last-version")));
Console.WriteLine($"seed {args[0]}: {await s.OpenAsync()}");
Node Add(NodeKind kind, string name, string? parent, double order, string host, int port, string password)
{
    var n = Node.NewConnection(kind, name, parent, order);
    n.Host = host; n.Port = port; n.Username = "tester"; n.Password = s.Encrypt(password);
    if (kind == NodeKind.Ftp) n.Set("encryption", "none");
    s.File.AddNode(n);
    return n;
}
switch (args[0])
{
    case "new":
        var office = Node.NewFolder("Офис", null, 1); s.File.AddNode(office);
        var lab = Node.NewFolder("Лаборатория", null, 2); s.File.AddNode(lab);
        Add(NodeKind.Rdp, "Сервер 1", office.Id, 1, "127.0.0.2", 3389, "Wrong-1x");
        Add(NodeKind.Ssh, "Консоль", office.Id, 2, "127.0.0.1", 22, "Made-Up-1x");
        Add(NodeKind.Ftp, "Файлы", office.Id, 3, "127.0.0.1", 2121, "Made-Up-1");
        Add(NodeKind.Rdp, "Запасной", lab.Id, 1, "10.255.0.9", 3389, "x");
        s.File.Settings.Language = "ru"; s.File.Settings.Theme = "light"; s.File.Settings.CheckUpdates = false;
        break;
    case "password":
        s.File.Nodes.Single(n => n.Name == "Сервер 1").Password = s.Encrypt("Made-Up-1x");
        break;
    case "lock":
        s.File.Settings.LockTreeDrag = true;
        break;
    case "iconoff":
        s.File.Settings.IconOpensProperties = false;
        break;
    case "two":
        var second = Add(NodeKind.Rdp, "Сервер 2", s.File.Nodes.Single(n => n.Name == "Офис").Id, 4, "127.0.0.3", 3389, "Made-Up-2x");
        second.Username = "tester2";
        break;
    case "dark":
        s.File.Settings.Theme = "dark";
        break;
    case "closing":
        s.File.Settings.TerminalTheme = "dark";
        break;
    case "light":
        s.File.Settings.Theme = "light";
        break;
    case "flood":
        Add(NodeKind.Ssh, "Поток", s.File.Nodes.Single(n => n.Name == "Лаборатория").Id, 2, "127.0.0.1", 2222, "Made-Up-1x");
        s.File.Settings.TerminalTheme = "app";
        break;
    case "updates":
        s.File.Settings.CheckUpdates = true;
        break;
    case "where":
        var node = s.File.Nodes.Single(n => n.Name == args[1]);
        Console.WriteLine($"parent of {node.Name}: {s.File.Find(node.ParentId ?? "")?.Name}");
        return;
}
await s.SaveAsync();
