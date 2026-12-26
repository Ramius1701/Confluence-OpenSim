// [Confluence] Work a region does not need to repeat for what arrives in it (Tranquillity #611 and #660).

#nullable enable annotations

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Nini.Config;
using OpenMetaverse;
using Xunit;

using OpenSim.Framework;
using OpenSim.Region.CoreModules.Avatar.Attachments;
using OpenSim.Region.CoreModules.Framework.UserManagement;
using OpenSim.Region.Framework.Interfaces;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Services.Interfaces;
using OpenSim.Tests.Common;

namespace InWorldz.Phlox.Tests;

public class ArrivalLookupTests
{
    private static readonly UUID CreatorId = new("2c8b1d64-0f0a-4d0e-8a35-7d4be1c9a001");

    /// <summary>Answers with what the test sets, and counts the calls.</summary>
    public class Counter : DispatchProxy
    {
        public Func<string, object?[], object?> Answer = (_, _) => null;
        public List<(string Name, object?[] Args)> Calls = new();

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            lock (Calls)
                Calls.Add((method!.Name, args ?? Array.Empty<object?>()));
            Type rt = method.ReturnType;
            return Answer(method.Name, args ?? Array.Empty<object?>())
                ?? (rt == typeof(void) || !rt.IsValueType ? null : Activator.CreateInstance(rt));
        }
    }

    private static void SetField(object target, Type type, string name, object value) =>
        type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACreatorWithoutAnAccountIsLookedUpOnceUntilTheyArrive(bool batchFirst)
    {
        Scene scene = new SceneHelpers().SetupScene();
        IConfigSource config = new IniConfigSource();
        config.AddConfig("Modules").Set("UserManagementModule", "BasicUserManagementModule");
        UserManagementModule names = new();
        SceneHelpers.SetupSceneModules(scene, config, names);

        UserAccount? account = null;
        IUserAccountService accounts = DispatchProxy.Create<IUserAccountService, Counter>();
        Counter counter = (Counter)(object)accounts;
        counter.Answer = (name, _) => name switch
        {
            nameof(IUserAccountService.GetUserAccount) => account,
            nameof(IUserAccountService.GetUserAccounts) =>
                account == null ? new List<UserAccount>() : new List<UserAccount> { account },
            _ => null,
        };
        SetField(names, typeof(UserManagementModule), "m_userAccountService", accounts);
        int Lookups() => counter.Calls.Count(c => c.Name.StartsWith("GetUserAccount"));
        UserData Known() => names.GetKnownUsers(new[] { CreatorId.ToString() }, UUID.Zero).Single();

        names.AddCreatorUser(CreatorId, ";Jane Maker");
        if (batchFirst)
            Assert.Equal("Jane", Known().FirstName);
        Assert.Equal("Jane Maker", names.GetUserName(CreatorId));
        Assert.True(names.IsLocalGridUser(CreatorId));
        Assert.Equal("Jane", Known().FirstName);
        Assert.Equal(1, Lookups());

        // They sign in after all: the account is read, with its display name.
        account = new UserAccount(UUID.Zero, CreatorId, "Jane", "Maker", "") { DisplayName = "Janey" };
        names.AddUser(CreatorId, "Jane", "Maker", string.Empty);
        Assert.Equal("Janey", Known().DisplayName);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void OnlyAnAttachmentThatArrivedSkipsTheRegionStoreDelete(bool arriving, int deletes)
    {
        Scene scene = new SceneHelpers().SetupScene();
        scene.RegisterModuleInterface(DispatchProxy.Create<IInventoryAccessModule, Counter>());
        IConfigSource config = new IniConfigSource();
        AttachmentsModule attachments = new();
        SceneHelpers.SetupSceneModules(scene, config, attachments);
        ScenePresence sp = SceneHelpers.AddScenePresence(scene, CreatorId);

        ISimulationDataService store = DispatchProxy.Create<ISimulationDataService, Counter>();
        SetField(scene, typeof(Scene), "m_SimulationDataService", store);

        SceneObjectGroup worn = SceneHelpers.CreateSceneObject(1, sp.UUID, "worn", 0x10);
        worn.RootPart.Shape.State = (byte)AttachmentPoint.Chest;
        worn.RootPart.Shape.LastAttachPoint = (byte)AttachmentPoint.Chest;
        worn.AttachmentPoint = (uint)AttachmentPoint.Chest;
        Assert.True(worn.IsAttachmentCheckFull());

        Assert.True(scene.AddSceneObject(worn, arriving));
        Assert.Contains(worn, sp.GetAttachments());
        Assert.Equal(deletes, ((Counter)(object)store).Calls.Count(
            c => c.Name == nameof(ISimulationDataService.RemoveObject) && (UUID)c.Args[0]! == worn.UUID));
    }
}
