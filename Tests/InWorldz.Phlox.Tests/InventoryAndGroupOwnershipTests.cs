/* Copyright (c) 2026 Utopia Skye, LLC
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/.
 */

// [Confluence] The inventory, group notice and web login key tests of OpenSim-Tranquillity 36addaea0a, 0d3a91a4f5 and
// 1b01e53a6d, moved into the Phlox test project, with ours for folders, partly refused batches and the owner a viewer names.

using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Nini.Config;
using OpenMetaverse;
using OpenSim.Capabilities.Handlers;
using OpenSim.Data;
using OpenSim.Data.Null;
using OpenSim.Framework;
using OpenSim.Groups;
using OpenSim.Services.AuthenticationService;
using OpenSim.Services.InventoryService;
using OpenSim.Tests.Common;
using OpenSim.Tests.Common.Mock;
using Xunit;

namespace InWorldz.Phlox.Tests;

public class InventoryAndGroupOwnershipTests : OpenSimTestCase
{
    private readonly XInventoryService m_inv;
    private readonly UUID m_owner = UUID.Random(), m_other = UUID.Random();
    private readonly UUID m_root, m_otherRoot, m_dest;

    public InventoryAndGroupOwnershipTests()
    {
        IniConfigSource config = new();
        config.AddConfig("InventoryService").Set("StorageProvider", "OpenSim.Tests.Common.dll:TestXInventoryDataPlugin");
        m_inv = new XInventoryService(config);
        Assert.True(m_inv.CreateUserInventory(m_owner));
        Assert.True(m_inv.CreateUserInventory(m_other));
        m_root = m_inv.GetRootFolder(m_owner).ID;
        m_otherRoot = m_inv.GetRootFolder(m_other).ID;
        m_dest = AddFolder(m_owner, m_root);
    }

    private UUID AddFolder(UUID owner, UUID parent)
    {
        InventoryFolderBase f = Folder(UUID.Random(), owner, parent);
        Assert.True(m_inv.AddFolder(f));
        return f.ID;
    }

    private static InventoryFolderBase Folder(UUID id, UUID owner, UUID parent) =>
        new() { ID = id, ParentID = parent, Owner = owner, Name = "f", Type = (short)FolderType.None, Version = 1 };

    private static InventoryItemBase Item(UUID owner, UUID folder) => new(UUID.Random(), owner)
    {
        Folder = folder,
        AssetID = UUID.Random(),
        AssetType = (int)AssetType.Object,
        InvType = (int)InventoryType.Object,
        CreatorIdentification = owner.ToString(),
        Name = "secure item"
    };

    private UUID AddItem(UUID folder)
    {
        InventoryItemBase item = Item(m_owner, folder);
        Assert.True(m_inv.AddItem(item));
        return item.ID;
    }

    [Fact]
    public void AnotherResidentCannotReadMoveOrDeleteAnItem()
    {
        UUID id = AddItem(m_root);

        Assert.Null(m_inv.GetItem(m_other, id));
        Assert.Empty(m_inv.GetFolderItems(m_other, m_root));
        Assert.Empty(m_inv.GetFolderContent(m_other, m_root).Items);
        Assert.Empty(m_inv.GetFolderContent(m_other, m_root).Folders);
        Assert.False(m_inv.MoveItems(m_other, [new InventoryItemBase(id, m_owner) { Folder = m_dest }]));
        Assert.False(m_inv.MoveItems(m_other, [new InventoryItemBase(id, m_other) { Folder = m_otherRoot }]));
        Assert.False(m_inv.DeleteItems(m_other, [id]));
        Assert.False(m_inv.DeleteItems(UUID.Zero, [id]));
        Assert.Equal(m_root, m_inv.GetItem(m_owner, id).Folder);
    }

    [Fact]
    public void TheOwnerReadsMovesAndDeletes()
    {
        UUID id = AddItem(m_root);

        Assert.True(m_inv.MoveItems(m_owner, [new InventoryItemBase(id, m_owner) { Folder = m_dest }]));
        Assert.Single(m_inv.GetFolderContent(m_owner, m_dest).Items);
        Assert.NotNull(m_inv.GetItem(UUID.Zero, id));   // a read that names nobody still goes by ID
        Assert.True(m_inv.DeleteItems(m_owner, [id]));
        Assert.Null(m_inv.GetItem(m_owner, id));
    }

    [Fact]
    public void ARefusedItemDoesNotHoldBackTheRestOfAMove()
    {
        UUID id = AddItem(m_root);

        Assert.False(m_inv.MoveItems(m_owner,
            [new InventoryItemBase(UUID.Random(), m_owner) { Folder = m_dest }, new InventoryItemBase(id, m_owner) { Folder = m_dest }]));
        Assert.Equal(m_dest, m_inv.GetItem(m_owner, id).Folder);
    }

    [Fact]
    public void AnItemGoesOnlyIntoItsOwnersFolder()
    {
        Assert.False(m_inv.AddItem(Item(m_owner, m_otherRoot)));
        Assert.False(m_inv.AddItem(Item(m_owner, UUID.Random())));
        Assert.False(m_inv.AddItem(Item(m_owner, UUID.Zero)));
    }

    [Fact]
    public void AnotherResidentsFolderCannotBeReplacedMovedOrDeleted()
    {
        UUID trash = m_inv.GetFolderForType(m_owner, FolderType.Trash).ID;
        UUID binned = AddFolder(m_owner, trash);
        UUID item = AddItem(binned);
        UUID mine = AddFolder(m_other, m_otherRoot);

        // the viewer chooses a new folder's ID
        Assert.False(m_inv.AddFolder(Folder(binned, m_other, m_otherRoot)));
        Assert.False(m_inv.UpdateFolder(Folder(binned, m_other, m_otherRoot)));
        Assert.False(m_inv.MoveFolder(Folder(binned, m_other, m_otherRoot)));
        Assert.False(m_inv.MoveFolder(Folder(mine, m_other, m_root)));
        m_inv.DeleteFolders(m_other, [binned]);
        Assert.False(m_inv.PurgeFolder(new InventoryFolderBase(binned, m_other)));

        Assert.Equal(trash, m_inv.GetFolder(m_owner, binned).ParentID);
        Assert.NotNull(m_inv.GetItem(m_owner, item));

        Assert.True(m_inv.MoveFolder(Folder(mine, m_other, m_inv.GetFolderForType(m_other, FolderType.Trash).ID)));
        Assert.True(m_inv.PurgeFolder(new InventoryFolderBase(trash, m_owner)));
        Assert.Null(m_inv.GetFolder(m_owner, binned));
        Assert.Null(m_inv.GetItem(m_owner, item));
    }

    private string Fetch(ExpiringKey<UUID> bad, UUID folder, UUID namedOwner, UUID agent)
    {
        string request = "<llsd><map><key>folders</key><array><map><key>fetch_folders</key><integer>1</integer>"
            + "<key>fetch_items</key><boolean>1</boolean><key>folder_id</key><uuid>" + folder
            + "</uuid><key>owner_id</key><uuid>" + namedOwner
            + "</uuid><key>sort_order</key><integer>1</integer></map></array></map></llsd>";
        TestOSHttpRequest req = new();
        TestOSHttpResponse resp = new();
        using MemoryStream ms = new(Utils.StringToBytes(request), false);
        req.InputStream = ms;
        new FetchInvDescHandler(m_inv, null, null).FetchInventoryDescendentsRequest(req, resp, bad, agent);
        return OpenSim.Framework.Util.UTF8.GetString(resp.RawBuffer);
    }

    [Fact]
    public void NamingTheOwnerInAFetchDoesNotOpenTheirFolderAndDoesNotSpoilItForThem()
    {
        AddItem(m_dest);
        using ExpiringKey<UUID> bad = new(5000);

        string stranger = Fetch(bad, m_dest, m_owner, m_other);
        Assert.Contains("bad_folders", stranger);
        Assert.DoesNotContain("secure item", stranger);

        string owner = Fetch(bad, m_dest, m_owner, m_owner);
        Assert.DoesNotContain("bad_folders", owner);
        Assert.Contains("secure item", owner);
    }

    [Fact]
    public void GroupNoticesAreForMembers()
    {
        TestGroupsDataPlugin data = new(string.Empty, string.Empty);
        HGGroupsService service = (HGGroupsService)RuntimeHelpers.GetUninitializedObject(typeof(HGGroupsService));
        typeof(GroupsServiceBase).GetField("m_Database", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(service, data);
        UUID group = UUID.Random(), notice = UUID.Random();
        string member = UUID.Random().ToString();
        data.StoreMember(new MembershipData { GroupID = group, PrincipalID = member, Data = [] });
        data.StoreNotice(new NoticeData
        {
            GroupID = group,
            NoticeID = notice,
            Data = new Dictionary<string, string>
            {
                ["FromName"] = "member", ["Subject"] = "private", ["Message"] = "member-only notice",
                ["HasAttachment"] = "0", ["TMStamp"] = "1"
            }
        });

        Assert.Null(service.GetGroupNotice(UUID.Random().ToString(), notice));
        Assert.Null(service.GetGroupNotice(UUID.ZeroString, notice));
        Assert.NotNull(service.GetGroupNotice(member, notice));
        Assert.Empty(service.GetGroupNotices(UUID.Random().ToString(), group));
        Assert.Single(service.GetGroupNotices(member, group));

        // a home grid's check of a notice names no agent and must keep working
        Assert.True(service.VerifyNotice(notice, group));
        Assert.False(service.VerifyNotice(notice, UUID.Random()));
    }

    [Fact]
    public void AWebLoginKeyIsUsedOnce()
    {
        UUID principal = UUID.Random(), key = UUID.Random();
        NullAuthenticationData data = new(string.Empty, "auth");
        data.Store(new AuthenticationData
        {
            PrincipalID = principal,
            Data = new Dictionary<string, object>
            {
                ["accountType"] = "UserAccount", ["webLoginKey"] = key.ToString(), ["passwordHash"] = "", ["passwordSalt"] = ""
            }
        });
        IniConfigSource config = new();
        config.AddConfig("AuthenticationService").Set("StorageProvider", "OpenSim.Data.Null.dll:NullAuthenticationData");
        WebkeyAuthenticationService service = new(config);

        // a new password leaves the key as it is
        Assert.True(service.SetPassword(principal, "new"));

        int let = 0;
        System.Threading.Tasks.Parallel.For(0, 16, _ =>
        {
            if (service.Authenticate(principal, key.ToString(), 30).Length > 0)
                System.Threading.Interlocked.Increment(ref let);
        });
        Assert.Equal(1, let);
        Assert.Equal(UUID.Zero.ToString(), data.Get(principal).Data["webLoginKey"]);
    }
}
