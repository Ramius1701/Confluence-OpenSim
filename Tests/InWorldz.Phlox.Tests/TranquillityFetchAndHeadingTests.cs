/*
 * Tests for Tranquillity #655 (inventory folder fetch) and #619 (ground heading under a pitched mouselook view),
 * adapted from Tranquillity's NUnit/xunit tests to this project.
 */

using System.Xml.Linq;
using OpenMetaverse;
using OpenMetaverse.StructuredData;
using OpenSim.Capabilities.Handlers;
using OpenSim.Framework;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

public class TranquillityFetchAndHeadingTests
{
    private static readonly UUID User = new UUID("00000000-0000-0000-0000-000000000001");
    private static readonly UUID TestFolder = new UUID("f0000000-0000-0000-0000-00000000000f");

    // /My Inventory/Test Folder holds two links: one to a notecard, one to the Objects folder.
    private static Scene NewSceneWithLinks()
    {
        Scene scene = new SceneHelpers().SetupScene();
        scene.InventoryService.CreateUserInventory(User);
        UUID root = scene.InventoryService.GetRootFolder(User).ID;
        UUID objects = scene.InventoryService.GetFolderForType(User, FolderType.Object).ID;
        UUID notecards = scene.InventoryService.GetFolderForType(User, FolderType.Notecard).ID;

        var note = new InventoryItemBase(new UUID("20000000-0000-0000-0000-000000000002"), User)
        {
            AssetID = new UUID("a0000000-0000-0000-0000-00000000000a"), AssetType = (int)AssetType.Notecard,
            Folder = notecards, Name = "Test Notecard 2"
        };
        scene.InventoryService.AddItem(note);

        var folder = new InventoryFolderBase(TestFolder, "Test Folder", User, root) { Type = (short)FolderType.None };
        scene.InventoryService.AddFolder(folder);

        scene.InventoryService.AddItem(new InventoryItemBase(new UUID("40000000-0000-0000-0000-000000000004"), User)
        {
            AssetID = note.ID, AssetType = (int)AssetType.Link, Folder = TestFolder, Name = "Link to notecard"
        });
        scene.InventoryService.AddItem(new InventoryItemBase(new UUID("50000000-0000-0000-0000-000000000005"), User)
        {
            AssetID = objects, AssetType = (int)AssetType.LinkFolder, Folder = TestFolder, Name = "Link to Objects folder"
        });
        return scene;
    }

    private static string Request(FetchInvDescHandler handler, string body, UUID cachedMissing = default)
    {
        var req = new TestOSHttpRequest();
        var resp = new TestOSHttpResponse();
        using (var bad = new ExpiringKey<UUID>(5000))
        using (var ms = new MemoryStream(Utils.StringToBytes(body), false))
        {
            if (cachedMissing != UUID.Zero)
                bad.Add(cachedMissing);
            req.InputStream = ms;
            handler.FetchInventoryDescendentsRequest(req, resp, bad);
        }
        return OpenSim.Framework.Util.UTF8.GetString(resp.RawBuffer);
    }

    private static string Folder(UUID id, bool items = true, bool folders = true) =>
        $"<map><key>folder_id</key><uuid>{id}</uuid><key>owner_id</key><uuid>{User}</uuid>"
        + $"<key>fetch_items</key><boolean>{(items ? 1 : 0)}</boolean><key>fetch_folders</key><boolean>{(folders ? 1 : 0)}</boolean></map>";

    [Fact]
    public void AFolderOnlyFetchStillReportsTheFullChildCount()
    {
        Scene scene = NewSceneWithLinks();
        var handler = new FetchInvDescHandler(scene.InventoryService, null, scene);
        string body = "<llsd><map><key>folders</key><array>" + Folder(TestFolder, items: false) + "</array></map></llsd>";

        var map = (OSDMap)OSDParser.DeserializeLLSDXml(Request(handler, body));
        var category = (OSDMap)((OSDArray)map["folders"])[0];
        Assert.Equal(2, category["descendents"].AsInteger());
        Assert.Empty((OSDArray)category["items"]);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void MissingFoldersAndFoundFoldersComeBackInOneMap(bool includeFound, bool alreadyCached)
    {
        Scene scene = NewSceneWithLinks();
        var handler = new FetchInvDescHandler(scene.InventoryService, null, scene);
        UUID missing = UUID.Random();
        string body = "<llsd><map><key>folders</key><array>" + Folder(missing)
            + (includeFound ? Folder(TestFolder) : "") + "</array></map></llsd>";

        string xml = Request(handler, body, alreadyCached ? missing : UUID.Zero);
        XElement map = Assert.Single(XDocument.Parse(xml).Root.Elements());
        Assert.Equal("map", map.Name.LocalName);
        var fields = map.Elements("key").ToDictionary(k => k.Value, k => k.ElementsAfterSelf().First());
        Assert.Contains(missing.ToString(), fields["bad_folders"].Value);
        if (includeFound)
            Assert.Contains("Link to notecard", fields["folders"].Value);
        else
            Assert.Empty(fields["folders"].Elements());
    }

    [Theory]
    [InlineData(90f, 90f)]
    [InlineData(-90f, 60f)]
    [InlineData(120f, 0f)]
    public void GroundMovementKeepsItsHeadingWhenTheViewerPitches(float yaw, float pitch)
    {
        Scene scene = new SceneHelpers().SetupScene();
        ScenePresence avatar = SceneHelpers.AddScenePresence(scene, UUID.Random());
        Quaternion heading = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw * MathF.PI / 180);
        avatar.Rotation = heading * Quaternion.CreateFromAxisAngle(Vector3.UnitY, pitch * MathF.PI / 180);

        avatar.AddNewMovement(Vector3.UnitX, 1f);

        Vector3 actual = avatar.TargetVelocity;
        actual.Normalize();
        Vector3 expected = Vector3.UnitX * heading;
        Assert.True(Vector3.Distance(actual, expected) < 0.001f, $"Expected {expected}, got {actual}");
    }
}
