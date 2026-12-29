using System.Reflection;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.Framework.Interfaces;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// [Confluence] Unlinked pieces are written back at once. 2026-12-29: paving tiles vanished from a region between two
/// restarts without a trace in the log. Unlinking deletes the whole linkset, contents included, from the database, and the
/// pieces came back only with a later backup, so a region that stopped before that lost all of them.
/// </summary>
// No process-wide state: each test has its own scene, so the class runs in parallel.
public class UnlinkIsSavedAtOnceTests
{
    /// <summary>Keeps rows as the database does: each prim with the linkset it was stored in, and its contents.</summary>
    public class Rows : DispatchProxy
    {
        public readonly Dictionary<UUID, UUID> Prims = new();
        public readonly Dictionary<UUID, int> Items = new();

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case nameof(ISimulationDataService.StoreObject):
                    var sog = (SceneObjectGroup)args![0]!;
                    foreach (SceneObjectPart p in sog.Parts)
                        Prims[p.UUID] = sog.UUID;
                    break;
                case nameof(ISimulationDataService.RemoveObject):
                    foreach (UUID id in Prims.Where(r => r.Value == (UUID)args![0]!).Select(r => r.Key).ToList())
                    {
                        Prims.Remove(id);
                        Items.Remove(id);
                    }
                    break;
                case nameof(ISimulationDataService.StorePrimInventory):
                    Items[(UUID)args![0]!] = ((ICollection<TaskInventoryItem>)args[1]!).Count;
                    break;
            }
            Type rt = method.ReturnType;
            return rt == typeof(void) || !rt.IsValueType ? null : Activator.CreateInstance(rt);
        }
    }

    [Theory]
    [InlineData(new[] { 1 }, 2)]          // one child leaves: the rest, and the child
    [InlineData(new[] { 0 }, 2)]          // the root leaves: the root, and the rest under a new root
    [InlineData(new[] { 0, 1, 2 }, 3)]    // all apart
    public void EveryPieceAndItsContentsAreInTheDatabaseRightAfterTheUnlink(int[] unlink, int groups)
    {
        Scene scene = new SceneHelpers().SetupScene();
        ISimulationDataService store = DispatchProxy.Create<ISimulationDataService, Rows>();
        typeof(Scene).GetField("m_SimulationDataService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(scene, store);
        var rows = (Rows)(object)store;

        ScenePresence owner = SceneHelpers.AddScenePresence(scene, UUID.Random());
        SceneObjectGroup sog = SceneHelpers.CreateSceneObject(3, owner.UUID, "tile", 0x10);
        scene.AddNewSceneObject(sog, true);
        SceneObjectPart[] parts = sog.Parts.OrderBy(p => p.LinkNum).ToArray();
        foreach (SceneObjectPart p in parts)
            TaskInventoryHelpers.AddNotecard(scene.AssetService, p, "note", UUID.Random(), UUID.Random(), "text");
        scene.ForceSceneObjectBackup(sog);
        Assert.Equal(3, rows.Prims.Count);

        scene.DelinkObjects(unlink.Select(i => parts[i].LocalId).ToList(), owner.ControllingClient);

        Assert.Equal(parts.Select(p => p.UUID).OrderBy(id => id), rows.Prims.Keys.OrderBy(id => id));
        foreach (SceneObjectPart p in parts)
        {
            Assert.Equal(p.ParentGroup.UUID, rows.Prims[p.UUID]);
            Assert.Equal(1, rows.Items[p.UUID]);
        }
        Assert.Equal(groups, rows.Prims.Values.Distinct().Count());
    }
}
