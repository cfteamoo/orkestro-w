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
    public void A_domain_in_the_user_name_wins_over_the_domain_box(string user, string domain, string sentUser, string sentDomain)
    {
        Assert.Equal((sentUser, sentDomain), SignInName.ForRdp(user, domain));
    }
}
