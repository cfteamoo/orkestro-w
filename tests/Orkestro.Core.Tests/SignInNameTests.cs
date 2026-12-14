using Orkestro.Core.Net;

namespace Orkestro.Core.Tests;

public class SignInNameTests
{
    [Theory]
    [InlineData(".\\Администратор", ".", "Администратор", ".")]
    [InlineData(".\\Администратор", "", "Администратор", ".")]
    [InlineData("ROMASHKA\\ivan.test", "OTHER", "ivan.test", "ROMASHKA")]
    [InlineData("ivan.test", "ROMASHKA", "ivan.test", "ROMASHKA")]
    [InlineData("ivan.test@example.test", "ROMASHKA", "ivan.test@example.test", "")]
    [InlineData(" operator ", " ROMASHKA ", "operator", "ROMASHKA")]
    [InlineData("", "", "", "")]
    [InlineData("Администратор", ".\\", "Администратор", ".")]
    [InlineData("ivan.test", "ROMASHKA\\", "ivan.test", "ROMASHKA")]
    public void A_domain_in_the_user_name_wins_over_the_domain_box(string user, string domain, string sentUser, string sentDomain)
    {
        Assert.Equal((sentUser, sentDomain), SignInName.ForRdp(user, domain));
    }

    [Theory]
    [InlineData("Администратор", ".\\", ".\\Администратор")]
    [InlineData("Администратор", ".", ".\\Администратор")]
    [InlineData(".\\Администратор", ".", ".\\Администратор")]
    [InlineData("ivan.test", "ROMASHKA", "ROMASHKA\\ivan.test")]
    [InlineData("ivan.test@example.test", "ROMASHKA", "ivan.test@example.test")]
    [InlineData("ivan.test", "", "ivan.test")]
    public void Mstsc_gets_one_backslash_between_the_domain_and_the_name(string user, string domain, string joined)
    {
        Assert.Equal(joined, SignInName.Joined(user, domain));
        Assert.Contains("username:s:" + joined + "\r\n", MstscFile.Text("pc-1.example.test", 3389, user, domain));
    }
}
