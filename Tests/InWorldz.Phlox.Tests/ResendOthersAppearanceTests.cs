using System.Reflection;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.CoreModules.Avatar.AvatarFactory;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// [Confluence] A newcomer gets the looks of the others a second time. 2026-12-29: a resident saw another one as a cloud
/// from login on, for over an hour; "appearance send" on the region cleared it at once. The avatar and its look go out as
/// separate packets, and Firestorm drops a look that arrives before its avatar (process_avatar_appearance) although it
/// acknowledges it, so the one send there was could be lost for good.
/// </summary>
// No process-wide state: each test has its own scene, so the class runs in parallel.
public class ResendOthersAppearanceTests
{
    private sealed class CountingClient : TestClient
    {
        public readonly List<UUID> Looks = new();
        public CountingClient(AgentCircuitData acd, Scene scene) : base(acd, scene) { }
        public override void SendAppearance(UUID agentID, byte[] visualParams, byte[] textureEntry, float hover) => Looks.Add(agentID);
    }

    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo Due = typeof(ScenePresence).GetField("m_resendOthersAppearanceTime", Private)!;

    private static Scene SetupScene()
    {
        var scene = new SceneHelpers().SetupScene();
        SceneHelpers.SetupSceneModules(scene, new AvatarFactoryModule());
        return scene;
    }

    // As the region does it when a viewer has said it is ready.
    private static (ScenePresence Sp, CountingClient Client) Arrive(Scene scene)
    {
        AgentCircuitData acd = SceneHelpers.GenerateAgentData(UUID.Random());
        var client = new CountingClient(acd, scene);
        ScenePresence sp = SceneHelpers.AddScenePresence(scene, client, acd);
        typeof(ScenePresence).GetField("NeedInitialData", Private)!.SetValue(sp, -1);
        client.Looks.Clear();
        sp.SendOtherAgentsAvatarFullToMe();
        return (sp, client);
    }

    [Fact]
    public void TheOthersLooksComeOnceMoreAfterAWhile()
    {
        Scene scene = SetupScene();
        ScenePresence a = SceneHelpers.AddScenePresence(scene, UUID.Random());
        ScenePresence b = SceneHelpers.AddScenePresence(scene, UUID.Random());
        var (sp, client) = Arrive(scene);
        UUID[] others = new[] { a.UUID, b.UUID }.OrderBy(id => id).ToArray();
        Assert.Equal(others, client.Looks.OrderBy(id => id));

        // not yet: a lost packet needs time to be sent again
        double wait = (double)Due.GetValue(sp)! - OpenSim.Framework.Util.GetTimeStampMS();
        Assert.InRange(wait, 5000, 10000);
        client.Looks.Clear();
        sp.Update();
        Assert.Empty(client.Looks);

        // due: everybody else, not itself, and only this once
        Due.SetValue(sp, 1.0);
        sp.Update();
        Assert.Equal(others, client.Looks.OrderBy(id => id));
        client.Looks.Clear();
        sp.Update();
        Assert.Empty(client.Looks);
    }

    [Fact]
    public void NobodyElseHereMeansNoSecondSend()
    {
        var (sp, client) = Arrive(SetupScene());
        Assert.Empty(client.Looks);
        Assert.Equal(0.0, (double)Due.GetValue(sp)!);
    }

    [Fact]
    public void SomebodyWhoLeftInTheMeantimeIsNotSent()
    {
        Scene scene = SetupScene();
        ScenePresence stays = SceneHelpers.AddScenePresence(scene, UUID.Random());
        // its own circuit code: the helper gives everybody the same one, and a later arrival would take over the circuit
        AgentCircuitData acd = SceneHelpers.GenerateAgentData(UUID.Random());
        acd.circuitcode = 4711;
        ScenePresence leaves = SceneHelpers.AddScenePresence(scene, acd);
        var (sp, client) = Arrive(scene);
        client.Looks.Clear();

        UUID left = leaves.UUID;
        scene.CloseAgent(left, true);
        Assert.Null(scene.GetScenePresence(left));
        Due.SetValue(sp, 1.0);
        sp.Update();
        Assert.Equal(new[] { stays.UUID }, client.Looks);
    }
}
