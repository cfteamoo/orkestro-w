using Orkestro.Core.Net;

namespace Orkestro.Core.Tests;

public class MstscFileTests
{
    [Fact]
    public void The_file_has_the_address_and_the_user_never_a_password()
    {
        Assert.Equal("full address:s:server.example.local:3390\r\nusername:s:EXAMPLE\\test-user\r\n",
            MstscFile.Text("server.example.local", 3390, "test-user", "EXAMPLE"));
        Assert.Equal("full address:s:server.example.local:3389\r\n", MstscFile.Text("server.example.local", 3389, "", "EXAMPLE"));
        Assert.Equal("full address:s:10.0.0.5:3389\r\nusername:s:test-user@example.local\r\n",
            MstscFile.Text("10.0.0.5", 3389, "test-user@example.local", "EXAMPLE"));
    }

    [Fact]
    public void An_ipv6_address_goes_in_brackets()
    {
        Assert.Equal("[fd00::5]:3389", MstscFile.Target("fd00::5", 3389));
        Assert.Equal("[fd00::5]:3389", MstscFile.Target("[fd00::5]", 3389));
    }

    [Fact]
    public void A_value_cannot_add_a_setting_of_its_own()
    {
        var text = MstscFile.Text("server.example.local", 3389, "test-user\r\nalternate shell:s:cmd", "");
        Assert.Equal(2, text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void The_file_name_comes_from_the_connection()
    {
        Assert.Equal("Склад 1 _ сервер.rdp", MstscFile.FileName("Склад 1 / сервер"));
        Assert.Equal("Orkestro.rdp", MstscFile.FileName("  ..  "));
    }
}
