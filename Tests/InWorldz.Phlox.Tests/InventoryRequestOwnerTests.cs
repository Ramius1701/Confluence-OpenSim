// [Confluence] A viewer names the owner of an item it asks for. The region must go by the agent instead: with a
// changed viewer, anyone who knew an item's ID and owner could read it, or hand it out with a group notice.

#nullable enable annotations

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Nini.Config;
using OpenMetaverse;
using Xunit;

using OpenSim.Framework;
using OpenSim.Region.Framework.Interfaces;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Services.Interfaces;
using OpenSim.Tests.Common;
using V2 = OpenSim.Groups;
using Xml = OpenSim.Region.OptionalModules.Avatar.XmlRpcGroups;

namespace InWorldz.Phlox.Tests;

public class InventoryRequestOwnerTests
{
    private static readonly UUID GroupId = new("1f7c2f0e-61f4-4c39-9f0c-6a1f5d1b7a01");
    private static readonly UUID SenderId = new("1f7c2f0e-61f4-4c39-9f0c-6a1f5d1b7a02");
    private static readonly UUID OtherId = new("1f7c2f0e-61f4-4c39-9f0c-6a1f5d1b7a03");
    private static readonly UUID SendersItem = new("1f7c2f0e-61f4-4c39-9f0c-6a1f5d1b7a04");
    private static readonly UUID OthersItem = new("1f7c2f0e-61f4-4c39-9f0c-6a1f5d1b7a05");

    /// <summary>Answers with what the test sets, or nothing, and keeps every call.</summary>
    public class Recorder : DispatchProxy
    {
        public Dictionary<string, object?> Answers = new();
        public List<(string Name, object?[] Args)> Calls = new();
        public ManualResetEventSlim DetailsSent = new();

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            lock (Calls)
                Calls.Add((method!.Name, args ?? Array.Empty<object?>()));
            if (method.Name == nameof(IClientAPI.SendInventoryItemDetails))
                DetailsSent.Set();
            if (Answers.TryGetValue(method.Name, out object? answer))
                return answer;
            Type rt = method.ReturnType;
            return rt == typeof(void) || !rt.IsValueType ? null : Activator.CreateInstance(rt);
        }

        public object?[] ArgsOf(string name)
        {
            lock (Calls)
                return Calls.Single(c => c.Name == name).Args;
        }
    }

    private static T Fake<T>(out Recorder recorder) where T : class
    {
        T fake = DispatchProxy.Create<T, Recorder>();
        recorder = (Recorder)(object)fake;
        return fake;
    }

    private static Scene SceneWithAnItemForEach()
    {
        Scene scene = new SceneHelpers().SetupScene();
        foreach ((UUID owner, UUID id) in new[] { (SenderId, SendersItem), (OtherId, OthersItem) })
        {
            scene.InventoryService.CreateUserInventory(owner);
            Assert.True(scene.InventoryService.AddItem(new InventoryItemBase(id, owner)
            {
                Name = "thing",
                AssetID = UUID.Random(),
                AssetType = (int)AssetType.Object,
                InvType = (int)InventoryType.Object,
                Folder = scene.InventoryService.GetRootFolder(owner).ID,
                CreatorId = owner.ToString(),
                CurrentPermissions = (uint)OpenSim.Framework.PermissionMask.All,
            }));
            Assert.NotNull(scene.InventoryService.GetItem(owner, id));
        }
        return scene;
    }

    private static GridInstantMessage NoticeWith(UUID itemID, UUID ownerID)
    {
        string bucket = "<? LLSD/XML ?>\n<llsd><map><key>item_id</key><uuid>" + itemID
            + "</uuid><key>owner_id</key><uuid>" + ownerID + "</uuid></map></llsd>";
        return new GridInstantMessage
        {
            fromAgentID = SenderId.Guid,
            fromAgentName = "Test Sender",
            toAgentID = GroupId.Guid,
            dialog = (byte)InstantMessageDialog.GroupNotice,
            message = "subject|text",
            binaryBucket = Utils.StringToBytes(bucket),
        };
    }

    private static void SendNotice(Scene scene, GroupsModuleToTest module, GridInstantMessage im)
    {
        scene.RegisterModuleInterface(Fake<IMessageTransferModule>(out _));
        scene.RegisterModuleInterface(Fake<IUserManagement>(out _));
        IConfigSource config = new IniConfigSource();
        IConfig groups = config.AddConfig("Groups");
        groups.Set("Enabled", true);
        groups.Set("Module", module.Name);
        SceneHelpers.SetupSceneModules(scene, config, module.Module);
        ((TestClient)SceneHelpers.AddScenePresence(scene, SenderId).ControllingClient).HandleImprovedInstantMessage(im);
    }

    private record GroupsModuleToTest(string Name, object Module);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGroupNoticeCarriesOnlyTheSendersOwnItem(bool own)
    {
        Scene scene = SceneWithAnItemForEach();
        V2.IGroupsServicesConnector service = Fake<V2.IGroupsServicesConnector>(out Recorder recorder);
        recorder.Answers["GetAgentGroupMembership"] =
            new V2.ExtendedGroupMembershipData { GroupID = GroupId, GroupPowers = (ulong)GroupPowers.SendNotices };
        scene.RegisterModuleInterface(service);

        V2.GroupsModule module = new();
        SendNotice(scene, new(module.Name, module),
            own ? NoticeWith(SendersItem, SenderId) : NoticeWith(OthersItem, OtherId));

        object?[] args = recorder.ArgsOf("AddGroupNotice");
        Assert.Equal(own ? SendersItem : UUID.Zero, (UUID)args[9]!);
        Assert.Equal((own ? SenderId : UUID.Zero).ToString(), (string)args[10]!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnXmlRpcGroupNoticeCarriesOnlyTheSendersOwnItem(bool own)
    {
        Scene scene = SceneWithAnItemForEach();
        Xml.IGroupsServicesConnector service = Fake<Xml.IGroupsServicesConnector>(out Recorder recorder);
        recorder.Answers["GetAgentGroupMembership"] =
            new GroupMembershipData { GroupID = GroupId, GroupPowers = (ulong)GroupPowers.SendNotices };
        scene.RegisterModuleInterface(service);

        Xml.GroupsModule module = new();
        SendNotice(scene, new(module.Name, module),
            own ? NoticeWith(SendersItem, SenderId) : NoticeWith(OthersItem, OtherId));

        byte[] bucket = (byte[])recorder.ArgsOf("AddGroupNotice")[6]!;
        Assert.Equal(own ? 1 : 0, bucket[0]);
        if (own)
            Assert.Equal(SendersItem, new UUID(bucket, 34));
    }

    [Fact]
    public void AnItemRequestIsAnsweredOnlyWithTheAgentsOwnItems()
    {
        Scene scene = SceneWithAnItemForEach();
        IClientAPI client = Fake<IClientAPI>(out Recorder recorder);
        recorder.Answers["get_AgentId"] = SenderId;
        recorder.Answers["get_IsActive"] = true;

        new AsyncInventorySender(scene).HandleFetchInventory(
            client, new[] { SendersItem, OthersItem }, new[] { SenderId, OtherId });

        Assert.True(recorder.DetailsSent.Wait(TimeSpan.FromSeconds(10)));
        InventoryItemBase[] sent = (InventoryItemBase[])recorder.ArgsOf("SendInventoryItemDetails")[0]!;
        Assert.Equal(SendersItem, Assert.Single(sent).ID);
    }
}
