using System.Text;
using Orkestro.Core.Rdm;
using Orkestro.Core.Share;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

public class RdcManTests
{
    // Made-up servers and people; the shape of a file of RDCMan 2.93 (schema 3).
    private static string File(string password, string profilePassword) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <RDCMan programVersion="2.93" schemaVersion="3">
          <file>
            <credentialsProfiles>
              <credentialsProfile inherit="None">
                <profileName scope="File">Админ склада</profileName>
                <userName>sklad.admin</userName>
                <password>{profilePassword}</password>
                <domain>ROMASHKA</domain>
              </credentialsProfile>
            </credentialsProfiles>
            <properties>
              <expanded>True</expanded>
              <name>Мои серверы</name>
            </properties>
            <logonCredentials inherit="None">
              <profileName scope="Local">Custom</profileName>
              <userName>ivan.test</userName>
              <password>{password}</password>
              <domain>ROMASHKA</domain>
            </logonCredentials>
            <group>
              <properties>
                <expanded>True</expanded>
                <name>Склад Север</name>
              </properties>
              <connectionSettings inherit="None">
                <connectToConsole>False</connectToConsole>
                <port>3390</port>
              </connectionSettings>
              <server>
                <properties>
                  <displayName>Касса 1</displayName>
                  <name>kassa-01.example.test</name>
                </properties>
              </server>
              <group>
                <properties>
                  <name>Базы данных</name>
                </properties>
                <logonCredentials inherit="None">
                  <profileName scope="File">Админ склада</profileName>
                </logonCredentials>
                <server>
                  <properties>
                    <displayName />
                    <name>db-01.example.test</name>
                  </properties>
                  <connectionSettings inherit="None">
                    <port>13389</port>
                  </connectionSettings>
                </server>
              </group>
            </group>
            <server>
              <properties>
                <displayName>Офис ПК</displayName>
                <name>10.0.0.15</name>
              </properties>
              <logonCredentials inherit="None">
                <profileName scope="Local">Custom</profileName>
                <userName>other user</userName>
                <password />
                <domain />
              </logonCredentials>
            </server>
            <smartGroup>
              <properties>
                <name>Все кассы</name>
              </properties>
            </smartGroup>
          </file>
          <connected />
          <favorites />
          <recentlyUsed />
        </RDCMan>
        """;

    [Fact]
    public void Groups_become_folders_and_servers_take_what_is_set_above_them()
    {
        var text = File("QUJD", "REVG");
        Assert.True(RdcManFile.IsRdcMan(text));
        Assert.False(RdcManFile.IsRdcMan("""{ "app": "orkestro-share" }"""));
        var parsed = RdcManFile.Parse(text, null, _ => null);

        Assert.Equal(new[] { "Склад Север", "Касса 1", "Базы данных", "db-01.example.test", "Офис ПК" }, parsed.Entries.Select(e => e.Name));
        var kassa = parsed.Entries.Single(e => e.Name == "Касса 1");
        Assert.Equal("rdp", kassa.Kind);
        Assert.Equal(new[] { "Склад Север" }, kassa.Path);
        Assert.Equal("kassa-01.example.test", kassa.Host);
        Assert.Equal(3390, kassa.Port);
        Assert.Equal("ivan.test", kassa.Username);
        Assert.Equal("ROMASHKA", kassa.Domain);

        var db = parsed.Entries.Single(e => e.Host == "db-01.example.test");
        Assert.Equal(new[] { "Склад Север", "Базы данных" }, db.Path);
        Assert.Equal(13389, db.Port);
        Assert.Equal("sklad.admin", db.Username);

        var office = parsed.Entries.Single(e => e.Name == "Офис ПК");
        Assert.Empty(office.Path);
        Assert.Null(office.Port);
        Assert.Equal("other user", office.Username);
        Assert.Null(office.Password);

        // Passwords this user cannot read: none, and counted (the file's, the profile's, each where used).
        Assert.All(parsed.Entries, e => Assert.Null(e.Password));
        Assert.True(parsed.PasswordsFailed > 0);
    }

    [Fact]
    public void A_server_account_in_the_domain_box_becomes_a_local_account()
    {
        static string Server(string name, string user, string domain) => $"""
                <server>
                  <properties><name>{name}</name></properties>
                  <logonCredentials inherit="None">
                    <profileName scope="Local">Custom</profileName>
                    <userName>{user}</userName>
                    <password />
                    <domain>{domain}</domain>
                  </logonCredentials>
                </server>
            """;
        var text = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <RDCMan programVersion="2.93" schemaVersion="3">
              <file>
                <properties><name>Test</name></properties>
            {Server("pc-1.example.test", "Администратор", "[server]")}
            {Server("pc-2.example.test", "operator", "[Display]")}
            {Server("pc-3.example.test", "ivan.test@example.test", "[server]")}
            {Server("pc-4.example.test", ".\\Администратор", "")}
            {Server("pc-5.example.test", "Администратор", "ROMASHKA")}
            {Server("pc-6.example.test", ".\\Администратор", ".")}
            {Server("pc-7.example.test", "ROMASHKA\\ivan.test", "OTHER")}
            {Server("pc-8.example.test", "Администратор", ".")}
            {Server("pc-9.example.test", "operator", ".\\")}
            {Server("pc-10.example.test", "ivan.test", "ROMASHKA")}
              </file>
            </RDCMan>
            """;
        var parsed = RdcManFile.Parse(text, null, _ => null);
        string Sign(string host)
        {
            var e = parsed.Entries.Single(x => x.Host == host);
            return e.Username + " | " + e.Domain;
        }
        Assert.Equal(".\\Администратор | ", Sign("pc-1.example.test"));
        Assert.Equal(".\\operator | ", Sign("pc-2.example.test"));
        Assert.Equal("ivan.test@example.test | ", Sign("pc-3.example.test"));
        Assert.Equal(".\\Администратор | ", Sign("pc-4.example.test"));
        Assert.Equal("Администратор | ROMASHKA", Sign("pc-5.example.test"));
        Assert.Equal(".\\Администратор | ", Sign("pc-6.example.test"));
        Assert.Equal("ROMASHKA\\ivan.test | ", Sign("pc-7.example.test"));
        Assert.Equal(".\\Администратор | ", Sign("pc-8.example.test"));
        Assert.Equal(".\\operator | ", Sign("pc-9.example.test"));
        Assert.Equal("ivan.test | ROMASHKA", Sign("pc-10.example.test"));
    }

    [Fact]
    public void Passwords_saved_by_this_windows_user_are_read()
    {
        if (!OperatingSystem.IsWindows()) return;
        string Encrypted(string password) => Convert.ToBase64String(RdcManFile.Protect(Encoding.Unicode.GetBytes(password + "\0"))!);
        var parsed = RdcManFile.Parse(File(Encrypted("Пароль кассы 1"), Encrypted("Sklad-Secret-2")), null, RdcManFile.Unprotect);
        Assert.Equal(0, parsed.PasswordsFailed);
        Assert.Equal("Пароль кассы 1", parsed.Entries.Single(e => e.Name == "Касса 1").Password);
        Assert.Equal("Sklad-Secret-2", parsed.Entries.Single(e => e.Host == "db-01.example.test").Password);
    }

    [Fact]
    public void Only_the_checked_folders_are_imported()
    {
        var parsed = RdcManFile.Parse(File("", ""), null, _ => null);
        var folders = ShareSelect.FolderList(parsed.Entries);
        Assert.Equal(new[] { "Склад Север", "Базы данных" }, folders.Select(f => f.Name));
        Assert.Equal(folders[0].Key, folders[1].Parent);

        // Only the inner folder: it starts at the top.
        var picked = ShareSelect.Folders(parsed.Entries, new HashSet<string> { folders[1].Key });
        Assert.Equal(new[] { "Базы данных", "db-01.example.test" }, picked.Select(e => e.Name));
        Assert.Empty(picked[0].Path);
        Assert.Equal(new[] { "Базы данных" }, picked[1].Path);

        var key = VaultCrypto.NewKey();
        var target = VaultFile.CreateNew(key);
        var into = Orkestro.Core.Model.Node.NewFolder("Импорт", null, 0);
        target.AddNode(into);
        var result = ShareImport.Merge(target, picked, p => VaultCrypto.Encrypt(p, key), _ => null, into.Id);
        Assert.Equal(1, result.Folders);
        Assert.Equal(1, result.Rdp);
        var db = target.Nodes.Single(n => n.Host == "db-01.example.test");
        Assert.Equal(13389, db.Port);
        Assert.Equal(into.Id, target.Find(db.ParentId!)!.ParentId);
    }
}
