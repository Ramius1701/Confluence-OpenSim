// [Confluence] [OBJECT ACCESS] log: one line whenever someone takes, copies, deletes, returns, duplicates, buys or
// re-owns an object they do not own, so a grid owner can see how admin rights are used. Owners' own actions
// are not logged. Lines are caught by a log4net memory appender, as BlockedOwnerLogRateTests.

using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;
using Nini.Config;
using OpenMetaverse;
using Xunit;

using OpenSim.Framework;
using OpenSim.Region.CoreModules.Framework.InventoryAccess;
using OpenSim.Region.CoreModules.World.Objects.BuySell;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;

namespace InWorldz.Phlox.Tests;

// Adds a log4net appender to the root logger, so it runs alone.
[Collection("phlox-state")]
public class ObjectAccessLogTests : IDisposable
{
    private static readonly UUID OwnerId = new("5d1f6a2e-3b47-4c8e-9a01-7e2c4b9d6f10");
    private static readonly UUID OtherId = new("a7c3e9b1-2d45-4f60-8b17-3c9e5a1d7f22");

    private readonly MemoryAppender m_capture = new MemoryAppender { Threshold = Level.All };
    private readonly Hierarchy m_hierarchy = (Hierarchy)log4net.LogManager.GetRepository(typeof(Scene).Assembly);
    private readonly Level m_previousLevel;
    private readonly TestScene m_scene;
    private readonly BuySellModule m_buySell = new BuySellModule();

    public ObjectAccessLogTests()
    {
        m_capture.ActivateOptions();
        m_previousLevel = m_hierarchy.Root.Level;
        m_hierarchy.Root.AddAppender(m_capture);
        m_hierarchy.Root.Level = Level.All;
        m_hierarchy.Configured = true;
        IConfigSource config = new IniConfigSource();
        config.AddConfig("Modules").Set("InventoryAccessModule", "BasicInventoryAccessModule");
        m_scene = new SceneHelpers().SetupScene("Object access region", UUID.Random(), 1000, 1000, 256, 256, config);
        SceneHelpers.SetupSceneModules(m_scene, config, new BasicInventoryAccessModule(), m_buySell);
        UserAccountHelpers.CreateUserWithInventory(m_scene, OwnerId);
        UserAccountHelpers.CreateUserWithInventory(m_scene, OtherId);
        m_scene.SceneObjectGroupDeleter.Enabled = false;
    }

    public void Dispose()
    {
        m_hierarchy.Root.RemoveAppender(m_capture);
        m_hierarchy.Root.Level = m_previousLevel;
    }

    private List<string> Lines()
        => m_capture.GetEvents().Select(e => e.RenderedMessage).Where(l => l.StartsWith("[OBJECT ACCESS]:")).ToList();

    private SceneObjectGroup Rez(string name, int localIdBase)
    {
        SceneObjectGroup sog = SceneHelpers.CreateSceneObject(1, OwnerId, name, localIdBase);
        m_scene.AddNewSceneObject(sog, false);
        return sog;
    }

    [Theory]
    [InlineData(DeRezAction.Take, "took")]
    [InlineData(DeRezAction.TakeCopy, "took a copy of")]
    [InlineData(DeRezAction.Delete, "deleted (to their trash)")]
    public void SomeoneElseActingOnAnObjectIsLogged(DeRezAction action, string verb)
    {
        SceneObjectGroup sog = Rez("Owner's build", 0x500);
        IClientAPI other = SceneHelpers.AddScenePresence(m_scene, OtherId).ControllingClient;

        m_scene.DeRezObjects(other, new List<uint> { sog.LocalId }, UUID.Zero, action, UUID.Zero);
        m_scene.SceneObjectGroupDeleter.InventoryDeQueueAndDelete();

        string line = Assert.Single(Lines());
        Assert.StartsWith("[OBJECT ACCESS]: ", line);
        Assert.Contains(OtherId.ToString(), line);
        Assert.Contains(" " + verb + " \"" + sog.Name + "\" " + sog.UUID, line);
        Assert.Contains("owned by", line);
        Assert.Contains(OwnerId.ToString(), line);
        Assert.Contains("creator", line);
    }

    [Fact]
    public void TheOwnerTakingTheirOwnObjectIsNotLogged()
    {
        SceneObjectGroup sog = Rez("Mine", 0x510);
        IClientAPI owner = SceneHelpers.AddScenePresence(m_scene, OwnerId).ControllingClient;

        m_scene.DeRezObjects(owner, new List<uint> { sog.LocalId }, UUID.Zero, DeRezAction.Take, UUID.Zero);
        m_scene.SceneObjectGroupDeleter.InventoryDeQueueAndDelete();

        Assert.Empty(Lines());
    }

    [Fact]
    public void DuplicatingSomeoneElsesObjectIsLogged()
    {
        SceneObjectGroup sog = Rez("Original", 0x520);
        SceneHelpers.AddScenePresence(m_scene, OtherId);

        Assert.NotNull(m_scene.SceneGraph.DuplicateObject(sog.LocalId, new Vector3(1, 0, 0), OtherId, UUID.Zero,
                Quaternion.Identity, false));

        string line = Assert.Single(Lines());
        Assert.Contains(OtherId.ToString(), line);
        Assert.Contains(" duplicated (the copy is theirs) \"" + sog.Name + "\" " + sog.UUID, line);
        Assert.Contains("owned by", line);
    }

    [Theory]
    [InlineData(SaleType.Original, "bought")]
    [InlineData(SaleType.Copy, "bought a copy of")]
    [InlineData(SaleType.Contents, "bought the contents of")]
    public void BuyingSomeoneElsesObjectIsLogged(SaleType sale, string verb)
    {
        SceneObjectGroup sog = Rez("For sale", 0x530 + (int)sale * 0x10);
        if (sale == SaleType.Contents)
            TaskInventoryHelpers.AddNotecard(m_scene.AssetService, sog.RootPart, "card", UUID.Random(), UUID.Random(), "hello");
        sog.RootPart.ObjectSaleType = (byte)sale;
        sog.RootPart.SalePrice = 25;
        IClientAPI buyer = SceneHelpers.AddScenePresence(m_scene, OtherId).ControllingClient;

        Assert.True(m_buySell.BuyObject(buyer, UUID.Zero, sog.LocalId, (byte)sale, 25));

        string line = Assert.Single(Lines());
        Assert.Contains(OtherId.ToString(), line);
        Assert.Contains(" " + verb + " \"" + sog.Name + "\" " + sog.UUID, line);
        Assert.Contains("owned by", line);
        Assert.Contains(OwnerId.ToString(), line);
        Assert.Contains("price 25", line);
    }
}
