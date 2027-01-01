// [Confluence] Taking, returning or wearing an object saves it to an inventory first. When that failed the object was deleted all
// the same and was lost: the item, if one was made at all, had no content. The fix follows OpenSim-Tranquillity #832/#833.

using System.Reflection;
using Nini.Config;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.CoreModules.Avatar.Attachments;
using OpenSim.Region.CoreModules.Framework.InventoryAccess;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Services.Interfaces;
using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

/// <summary>A service whose calls the test can answer itself.</summary>
public class AnswerProxy<T> : DispatchProxy where T : class
{
    private T m_inner;
    private Func<MethodInfo, object[], (bool Answered, object Answer)> m_answer;

    public static T Wrap(T inner, Func<MethodInfo, object[], (bool, object)> answer)
    {
        T proxy = Create<T, AnswerProxy<T>>();
        var p = (AnswerProxy<T>)(object)proxy;
        p.m_inner = inner;
        p.m_answer = answer;
        return proxy;
    }

    protected override object Invoke(MethodInfo method, object[] args)
    {
        var (answered, answer) = m_answer(method, args);
        return answered ? answer : method.Invoke(m_inner, args);
    }
}

public class FailedTakeTests
{
    private readonly UUID m_owner = UUID.Random(), m_other = UUID.Random();
    private readonly TestScene m_scene;
    private readonly AttachmentsModule m_attachments = new();

    /// <summary>What the asset service answers for a store: null lets it store, "throw" makes it throw.</summary>
    private string m_storeAnswer;
    private bool m_itemsRefused;
    private Action m_duringStore;
    private AssetBase m_stored;
    private readonly List<InventoryItemBase> m_added = new();

    public FailedTakeTests()
    {
        IConfigSource config = new IniConfigSource();
        config.AddConfig("Modules").Set("InventoryAccessModule", "BasicInventoryAccessModule");
        config.AddConfig("Attachments").Set("Enabled", true);
        m_scene = new SceneHelpers().SetupScene("Failed take region", UUID.Random(), 1000, 1000, 256, 256, config);
        SceneHelpers.SetupSceneModules(m_scene, config, new BasicInventoryAccessModule(), m_attachments);
        UserAccountHelpers.CreateUserWithInventory(m_scene, m_owner);
        UserAccountHelpers.CreateUserWithInventory(m_scene, m_other);
        m_scene.SceneObjectGroupDeleter.Enabled = false;   // on the test's own thread

        Replace("m_AssetService", AnswerProxy<IAssetService>.Wrap(m_scene.AssetService, (m, a) =>
        {
            if (m.Name != nameof(IAssetService.Store)) return (false, null);
            m_stored = (AssetBase)a[0];
            m_duringStore?.Invoke();
            if (m_storeAnswer == "throw") throw new InvalidOperationException("no asset service");
            return (m_storeAnswer is not null, m_storeAnswer);
        }));
        Replace("m_InventoryService", AnswerProxy<IInventoryService>.Wrap(m_scene.InventoryService, (m, a) =>
        {
            if (m.Name != nameof(IInventoryService.AddItem)) return (false, null);
            if (!m_itemsRefused) m_added.Add((InventoryItemBase)a[0]);
            return (m_itemsRefused, false);
        }));
    }

    private void Replace(string field, object service)
        => typeof(Scene).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(m_scene, service);

    private SceneObjectGroup Rez(UUID owner, string name = "Box")
    {
        SceneObjectGroup sog = SceneHelpers.CreateSceneObject(2, owner, name, 0x500);
        foreach (SceneObjectPart p in sog.Parts) p.UUID = UUID.Random();
        m_scene.AddNewSceneObject(sog, true);
        return sog;
    }

    private IClientAPI Client(UUID agent) => SceneHelpers.AddScenePresence(m_scene, agent).ControllingClient;

    private void DeRez(IClientAPI client, DeRezAction action, params SceneObjectGroup[] groups)
        => m_scene.DeRezObjects(client, groups.Select(g => g.LocalId).ToList(), UUID.Zero, action, UUID.Zero);

    private int ItemsOf(UUID user, string name) => m_added.Count(i => i.Owner == user && i.Name.StartsWith(name)
        && m_scene.InventoryService.GetItem(user, i.ID)?.AssetID == m_stored.FullID);

    private void AssertHere(SceneObjectGroup sog)
    {
        Assert.False(sog.IsDeleted);
        Assert.False(sog.IsDeletePending);
        Assert.True(sog.Backup, "the region no longer saves it");
        Assert.Same(sog, m_scene.GetSceneObjectGroup(sog.UUID));
        Assert.NotNull(m_scene.GetSceneObjectPart(sog.LocalId));
    }

    private void AssertGone(SceneObjectGroup sog)
    {
        Assert.True(sog.IsDeletedForGood);
        Assert.Null(m_scene.GetSceneObjectGroup(sog.UUID));
    }

    [Theory]
    [InlineData("", DeRezAction.Take)]
    [InlineData("00000000-0000-0000-0000-000000000000", DeRezAction.Take)]
    [InlineData("throw", DeRezAction.Take)]
    [InlineData("", DeRezAction.Delete)]
    public void AnObjectWhoseContentCannotBeSavedStaysAndCanBeTakenLater(string answer, DeRezAction action)
    {
        IClientAPI client = Client(m_owner);
        SceneObjectGroup sog = Rez(m_owner);

        m_storeAnswer = answer;
        DeRez(client, action, sog);
        AssertHere(sog);
        Assert.Equal(0, ItemsOf(m_owner, "Box"));

        m_storeAnswer = null;
        DeRez(client, action, sog);
        AssertGone(sog);
        Assert.Equal(1, ItemsOf(m_owner, "Box"));
    }

    [Fact]
    public void AnObjectIsKeptWhenTheInventoryRefusesTheItem()
    {
        SceneObjectGroup sog = Rez(m_owner);
        m_itemsRefused = true;
        DeRez(Client(m_owner), DeRezAction.Take, sog);
        AssertHere(sog);
    }

    [Fact]
    public void AReturnedObjectStaysWhenItCannotBeSaved()
    {
        SceneObjectGroup sog = Rez(m_owner);
        m_storeAnswer = "";
        DeRez(null, DeRezAction.Return, sog);
        AssertHere(sog);

        m_storeAnswer = null;
        m_itemsRefused = true;
        DeRez(null, DeRezAction.Return, sog);
        AssertHere(sog);

        m_itemsRefused = false;
        DeRez(null, DeRezAction.Return, sog);
        AssertGone(sog);
        Assert.Equal(1, ItemsOf(m_owner, "Box"));
    }

    /// <summary>A visitor who left things behind, or an account that is gone: a land owner must still get rid of them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnObjectWhoseOwnerHasNoInventoryHereCanStillBeReturned(bool nobody)
    {
        SceneObjectGroup sog = Rez(nobody ? UUID.Zero : UUID.Random());
        DeRez(null, DeRezAction.Return, sog);
        AssertGone(sog);
    }

    [Fact]
    public void WhatFailsForOneOwnerDoesNotKeepTheOthersObjects()
    {
        SceneObjectGroup mine = Rez(m_owner, "Mine"), theirs = Rez(m_other, "Theirs");
        m_duringStore = () => m_storeAnswer = m_stored.Name.StartsWith("Mine") ? "" : null;
        DeRez(null, DeRezAction.Return, mine, theirs);
        AssertHere(mine);
        AssertGone(theirs);
        Assert.Equal(1, ItemsOf(m_other, "Theirs"));
    }

    [Fact]
    public void ASecondTakeWhileTheFirstWaitsDoesNothing()
    {
        IClientAPI client = Client(m_owner);
        SceneObjectGroup sog = Rez(m_owner);
        m_duringStore = () =>
        {
            m_duringStore = null;
            Assert.True(sog.IsDeletePending);
            Assert.False(sog.IsDeletedForGood);
            DeRez(client, DeRezAction.Take, sog);
        };
        DeRez(client, DeRezAction.Take, sog);
        AssertGone(sog);
        Assert.Equal(1, ItemsOf(m_owner, "Box"));
    }

    /// <summary>A take that comes while another is being worked on must not be left in the queue.</summary>
    [Fact]
    public void ATakeThatComesDuringAnotherIsAlsoDone()
    {
        IClientAPI client = Client(m_owner);
        SceneObjectGroup first = Rez(m_owner, "First"), second = Rez(m_owner, "Second");
        m_duringStore = () => { m_duringStore = null; DeRez(client, DeRezAction.Take, second); };
        DeRez(client, DeRezAction.Take, first);
        AssertGone(first);
        AssertGone(second);
    }

    [Fact]
    public void TakingACopyLeavesTheObjectsForceAndStoresNone()
    {
        SceneObjectGroup sog = Rez(m_owner);
        sog.RootPart.SetForce(new Vector3(1, 2, 3));
        sog.RootPart.SetTorque(new Vector3(4, 5, 6), false);
        DeRez(Client(m_owner), DeRezAction.TakeCopy, sog);
        AssertHere(sog);
        Assert.Equal(new Vector3(1, 2, 3), sog.RootPart.Force);
        Assert.Equal(new Vector3(4, 5, 6), sog.RootPart.Torque);
        string xml = Utils.BytesToString(m_stored.Data);
        Assert.Contains("<Force><X>0</X><Y>0</Y><Z>0</Z></Force><Torque><X>0</X><Y>0</Y><Z>0</Z></Torque>", xml);
    }

    [Fact]
    public void AnObjectThatCannotBeSavedIsNotAttached()
    {
        ScenePresence sp = SceneHelpers.AddScenePresence(m_scene, m_owner);
        SceneObjectGroup sog = Rez(m_owner);
        Vector3 pos = sog.AbsolutePosition;

        m_storeAnswer = "";
        Assert.False(m_attachments.AttachObject(sp, sog, (uint)AttachmentPoint.Chest, false, true, true, UUID.Zero));
        AssertHere(sog);
        Assert.Equal(0u, sog.AttachmentPoint);
        Assert.False(sog.IsAttachment);
        Assert.Equal(pos, sog.AbsolutePosition);
        Assert.Empty(sp.GetAttachments());

        m_storeAnswer = null;
        Assert.True(m_attachments.AttachObject(sp, sog, (uint)AttachmentPoint.Chest, false, true, true, UUID.Zero));
        Assert.Same(sog, Assert.Single(sp.GetAttachments()));
        Assert.Equal(1, ItemsOf(m_owner, "Box"));
    }
}
