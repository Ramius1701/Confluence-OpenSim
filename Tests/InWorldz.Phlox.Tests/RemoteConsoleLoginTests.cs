/*
 * [Confluence] (2026-12-13) The remote (REST) console refuses every login unless both ConsoleUser and ConsolePass
 * are set. An empty ConsolePass used to accept an empty PASS, and the shipped defaults had a public user/password.
 */

using System.Collections;
using Nini.Config;
using OpenSim.Framework.Console;
using Xunit;

namespace InWorldz.Phlox.Tests;

public class RemoteConsoleLoginTests
{
    private sealed class TestConsole : RemoteConsole
    {
        public TestConsole() : base("test") { }
        public int Login(string user, string pass)
        {
            var request = new Hashtable { ["body"] = $"USER={user}&PASS={pass}" };
            try
            {
                return (int)HandleHttpStartSession(request)["int_response_code"];
            }
            catch (System.NullReferenceException)
            {
                return 200;   // past the login check: the session setup needs an HTTP server this test has none of
            }
        }
    }

    private static TestConsole Console(string user, string pass)
    {
        var config = new IniConfigSource();
        IConfig network = config.AddConfig("Network");
        if (user != null) network.Set("ConsoleUser", user);
        if (pass != null) network.Set("ConsolePass", pass);
        var console = new TestConsole();
        console.ReadConfig(config);
        return console;
    }

    [Theory]
    [InlineData("Owner", "")]
    [InlineData("Owner", null)]
    [InlineData("", "pw")]
    [InlineData(null, null)]
    public void NoLoginWithoutBothAUserAndAPassword(string user, string pass)
    {
        TestConsole console = Console(user, pass);
        Assert.Equal(401, console.Login(user ?? "", pass ?? ""));
        Assert.Equal(401, console.Login("", ""));
    }

    [Fact]
    public void TheConfiguredUserAndPasswordGetIn()
    {
        TestConsole console = Console("Owner", "pw");
        Assert.Equal(401, console.Login("Owner", "wrong"));
        Assert.NotEqual(401, console.Login("Owner", "pw"));
    }
}
