/*
 * The AcceptFriendship / DeclineFriendship capabilities. A viewer answers a friendship offer over UDP to the simulator
 * that delivered it; an offer re-sent at login and answered after a teleport to another simulator was lost, and the
 * offer came back at every login. Offers re-sent at login are now marked offline, so the viewer answers through the
 * capability of the region it is in.
 */

using Nini.Config;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.CoreModules.Avatar.Friends;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;
using Xunit;
using FriendInfo = OpenSim.Services.Interfaces.FriendInfo;

namespace InWorldz.Phlox.Tests;

public class FriendshipOfferCapTests
{
    private const int OK = 200, BadRequest = 400, Gone = 410, MethodNotAllowed = 405;

    private static (Scene scene, FriendsModule fm) NewScene()
    {
        IConfigSource config = new IniConfigSource();
        config.AddConfig("Modules");
        config.Configs["Modules"].Set("FriendsModule", "FriendsModule");
        config.AddConfig("Friends");
        config.Configs["Friends"].Set("Connector", "OpenSim.Services.FriendsService.dll");
        config.AddConfig("FriendsService");
        config.Configs["FriendsService"].Set("StorageProvider", "OpenSim.Data.Null.dll");

        Scene scene = new SceneHelpers().SetupScene();
        var fm = new FriendsModule();
        SceneHelpers.SetupSceneModules(scene, config, fm);
        return (scene, fm);
    }

    // What an offer from 'offerer' to 'recipient' stores while the recipient is away (FriendsModule.StoreBackwards).
    private static void StorePendingOffer(FriendsModule fm, UUID recipient, UUID offerer) =>
        fm.FriendsService.StoreFriend(recipient.ToString(), offerer.ToString(), 0);

    private static FriendInfo Row(FriendsModule fm, UUID owner, UUID friend) =>
        fm.FriendsService.GetFriends(owner).FirstOrDefault(f => f.Friend == friend.ToString());

    [Fact]
    public void AnOfferResentAtLoginIsMarkedOfflineSoTheViewerAnswersByCapability()
    {
        var (scene, fm) = NewScene();
        UUID recipient = UUID.Random(), offerer = UUID.Random();
        UserAccountHelpers.CreateUserWithInventory(scene, offerer);
        StorePendingOffer(fm, recipient, offerer);

        ScenePresence sp = SceneHelpers.AddScenePresence(scene, recipient);
        var received = new List<GridInstantMessage>();
        ((TestClient)sp.ControllingClient).OnReceivedInstantMessage += received.Add;
        scene.EventManager.TriggerOnClientLogin(sp.ControllingClient);
        fm.SendFriendsOnlineIfNeeded(sp.ControllingClient);

        GridInstantMessage offer = Assert.Single(received, im => im.dialog == (byte)InstantMessageDialog.FriendshipOffered);
        Assert.Equal(offerer.Guid, offer.fromAgentID);
        Assert.Equal(1, offer.offline);
    }

    [Fact]
    public void AcceptingAPendingOfferByCapabilityMakesTheFriendship()
    {
        var (scene, fm) = NewScene();
        UUID recipient = UUID.Random(), offerer = UUID.Random();
        StorePendingOffer(fm, recipient, offerer);
        SceneHelpers.AddScenePresence(scene, recipient);

        Assert.Equal(OK, fm.AnswerFriendshipOfferByCap(scene, recipient, "POST", offerer.ToString(), true, out bool success));

        Assert.True(success);
        Assert.Equal((int)FriendRights.CanSeeOnline, Row(fm, recipient, offerer)?.MyFlags);
        Assert.Equal((int)FriendRights.CanSeeOnline, Row(fm, offerer, recipient)?.MyFlags);
    }

    [Fact]
    public void DecliningAPendingOfferByCapabilityRemovesIt()
    {
        var (scene, fm) = NewScene();
        UUID recipient = UUID.Random(), offerer = UUID.Random();
        StorePendingOffer(fm, recipient, offerer);
        SceneHelpers.AddScenePresence(scene, recipient);

        Assert.Equal(OK, fm.AnswerFriendshipOfferByCap(scene, recipient, "DELETE", offerer.ToString(), false, out bool success));

        Assert.True(success);
        Assert.Null(Row(fm, recipient, offerer));
        Assert.Null(Row(fm, offerer, recipient));
    }

    [Fact]
    public void WithoutAPendingOfferTheCapabilityMakesNoFriendship()
    {
        var (scene, fm) = NewScene();
        UUID agent = UUID.Random(), stranger = UUID.Random();
        SceneHelpers.AddScenePresence(scene, agent);

        Assert.Equal(OK, fm.AnswerFriendshipOfferByCap(scene, agent, "POST", stranger.ToString(), true, out bool success));

        Assert.False(success);
        Assert.Null(Row(fm, agent, stranger));
        Assert.Null(Row(fm, stranger, agent));
    }

    [Fact]
    public void AnOfferAlreadyAcceptedIsNotPendingAnyMore()
    {
        var (scene, fm) = NewScene();
        UUID recipient = UUID.Random(), offerer = UUID.Random();
        StorePendingOffer(fm, recipient, offerer);
        SceneHelpers.AddScenePresence(scene, recipient);
        fm.AnswerFriendshipOfferByCap(scene, recipient, "POST", offerer.ToString(), true, out _);

        Assert.Equal(OK, fm.AnswerFriendshipOfferByCap(scene, recipient, "DELETE", offerer.ToString(), false, out bool success));

        Assert.False(success);
        Assert.NotNull(Row(fm, recipient, offerer));
    }

    [Fact]
    public void AnOfferMadeWhileTheAgentIsHereIsFoundInTheService()
    {
        var (scene, fm) = NewScene();
        UUID recipient = UUID.Random(), offerer = UUID.Random();
        SceneHelpers.AddScenePresence(scene, recipient);
        StorePendingOffer(fm, recipient, offerer); // written after this region cached the agent's friends

        Assert.Equal(OK, fm.AnswerFriendshipOfferByCap(scene, recipient, "POST", offerer.ToString(), true, out bool success));

        Assert.True(success);
    }

    [Theory]
    [InlineData("GET", true, MethodNotAllowed)]
    [InlineData("DELETE", true, MethodNotAllowed)]
    [InlineData("GET", false, MethodNotAllowed)]
    public void OnlyPostAcceptsAndOnlyDeleteOrPostDeclines(string method, bool accept, int expected)
    {
        var (scene, fm) = NewScene();
        UUID recipient = UUID.Random(), offerer = UUID.Random();
        StorePendingOffer(fm, recipient, offerer);
        SceneHelpers.AddScenePresence(scene, recipient);

        Assert.Equal(expected, fm.AnswerFriendshipOfferByCap(scene, recipient, method, offerer.ToString(), accept, out _));
        Assert.Equal(0, Row(fm, recipient, offerer)?.MyFlags);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-uuid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void ABadOrMissingOffererIsABadRequest(string from)
    {
        var (scene, fm) = NewScene();
        UUID agent = UUID.Random();
        SceneHelpers.AddScenePresence(scene, agent);

        Assert.Equal(BadRequest, fm.AnswerFriendshipOfferByCap(scene, agent, "POST", from, true, out _));
    }

    [Fact]
    public void TheQuotedFormAViewerMightSendIsAccepted()
    {
        var (scene, fm) = NewScene();
        UUID recipient = UUID.Random(), offerer = UUID.Random();
        StorePendingOffer(fm, recipient, offerer);
        SceneHelpers.AddScenePresence(scene, recipient);

        Assert.Equal(OK, fm.AnswerFriendshipOfferByCap(scene, recipient, "POST", "\"" + offerer + "\"", true, out bool success));
        Assert.True(success);
    }

    [Fact]
    public void AnAgentNotInTheRegionGetsGone()
    {
        var (scene, fm) = NewScene();
        UUID absent = UUID.Random(), offerer = UUID.Random();
        StorePendingOffer(fm, absent, offerer);

        Assert.Equal(Gone, fm.AnswerFriendshipOfferByCap(scene, absent, "POST", offerer.ToString(), true, out _));
        Assert.Equal(0, Row(fm, absent, offerer)?.MyFlags);
    }
}
