// [Confluence] The login server's "search_token" (ViewerWebToken), which signs a resident in to the website
// inside the viewer's own browser, and the search fix that stops people and groups showing twice
// (BasicSearchModule stands down when ConfluenceSearchModule is the [Search] module).

using System.Reflection;
using Nini.Config;
using OpenMetaverse;
using Xunit;

using OpenSim.Framework;
using OpenSim.Region.CoreModules.Framework.Search;

namespace InWorldz.Phlox.Tests;

public class ViewerWebTokenTests
{
    [Fact]
    public void AnIssuedTokenReadsBackItsAgentAndSession()
    {
        UUID agent = UUID.Random();
        UUID session = UUID.Random();

        string token = ViewerWebToken.Issue(agent, session);

        Assert.Matches("^[0-9a-f]{96}$", token);
        Assert.True(ViewerWebToken.TryRead(token, out UUID readAgent, out UUID readSession));
        Assert.Equal(agent, readAgent);
        Assert.Equal(session, readSession);
    }

    [Fact]
    public void AChangedTokenIsRefused()
    {
        string token = ViewerWebToken.Issue(UUID.Random(), UUID.Random());

        // Another agent's ID with the original MAC, and a flipped MAC character.
        string otherAgent = UUID.Random().ToString().Replace("-", "") + token.Substring(32);
        char last = token[^1] == '0' ? '1' : '0';
        string badMac = token.Substring(0, token.Length - 1) + last;

        Assert.False(ViewerWebToken.TryRead(otherAgent, out _, out _));
        Assert.False(ViewerWebToken.TryRead(badMac, out _, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("zz")]
    public void JunkIsRefused(string token)
    {
        Assert.False(ViewerWebToken.TryRead(token, out UUID agent, out UUID session));
        Assert.Equal(UUID.Zero, agent);
        Assert.Equal(UUID.Zero, session);
    }

    [Fact]
    public void NinetySixNonHexCharactersAreRefused()
    {
        Assert.False(ViewerWebToken.TryRead(new string('x', 96), out _, out _));
    }

    [Theory]
    [InlineData("ConfluenceSearchModule", false)]
    [InlineData("OpenSimSearch", true)]
    [InlineData(null, true)]
    public void BasicSearchStandsDownOnlyForConfluenceSearch(string searchModule, bool expectEnabled)
    {
        IniConfigSource config = new IniConfigSource();
        config.AddConfig("Modules").Set("SearchModule", "BasicSearchModule");
        if (searchModule != null)
            config.AddConfig("Search").Set("Module", searchModule);

        BasicSearchModule module = new BasicSearchModule();
        module.Initialise(config);

        FieldInfo enabled = typeof(BasicSearchModule).GetField("m_Enabled", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.Equal(expectEnabled, (bool)enabled.GetValue(module));
    }
}
