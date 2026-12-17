/* Copyright (c) 2026 Confluence contributors
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/.
 */

using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.CoreModules.World.Land;
using OpenSim.Region.CoreModules.World.Permissions;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;
using Xunit;
using PermissionMask = OpenSim.Framework.PermissionMask;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// <c>[Permissions] take_copy_restricted</c>: when on, only an object's owner, a friend the owner lets modify their
/// objects, or a god may end up with a copy of it, whatever its everyone-copy bit says. That covers Duplicate
/// (shift-drag) as well as Take Copy; before 2026-12-18 Duplicate ignored the setting. Off, both follow the object's
/// permissions as before. Real DefaultPermissionsModule and LandManagementModule; the one parcel belongs to the copier,
/// so rez rights never decide the answer.
/// </summary>
public class TakeCopyRestrictedTests
{
    private static readonly UUID Owner = new("00000000-0000-0000-0000-7c0000000001");
    private static readonly UUID Copier = new("00000000-0000-0000-0000-7c0000000002");

    private sealed class Rig : IDisposable
    {
        public SchedulerHarness H;
        public SceneObjectGroup Obj;
        public ScenePresence CopierSp, OwnerSp;
        public void Dispose() => H.Dispose();
    }

    private static Rig NewRig(bool restricted)
    {
        var h = new SchedulerHarness(cfg =>
        {
            cfg.Configs["Startup"].Set("serverside_object_permissions", "true");
            cfg.Configs["Startup"].Set("take_copy_restricted", restricted ? "true" : "false");
        });
        var lmm = new LandManagementModule();
        SceneHelpers.SetupSceneModules(h.Scene, h.Config, lmm, new DefaultPermissionsModule());
        var land = new LandObject(Copier, false, h.Scene);
        land.SetLandBitmap(land.GetSquareLandBitmap(0, 0, (int)Constants.RegionSize, (int)Constants.RegionSize));
        lmm.AddLandObject(land);

        // Everyone may move, copy and transfer it: without the setting any passer-by may take a copy.
        var sog = SceneHelpers.CreateSceneObject(1, Owner, "tcr-", 0x7c00);
        const uint All = (uint)(PermissionMask.Move | PermissionMask.Modify | PermissionMask.Copy | PermissionMask.Transfer);
        foreach (var p in sog.Parts)
        {
            p.BaseMask = p.OwnerMask = p.NextOwnerMask = (uint)PermissionMask.All;
            p.EveryoneMask = All & ~(uint)PermissionMask.Modify;
        }
        sog.AbsolutePosition = new Vector3(128, 128, 25);
        h.Scene.AddNewSceneObject(sog, false);

        return new Rig
        {
            H = h, Obj = sog,
            CopierSp = SceneHelpers.AddScenePresence(h.Scene, Copier),
            OwnerSp = SceneHelpers.AddScenePresence(h.Scene, Owner),
        };
    }

    [Fact]
    public void OffAPasserByMayTakeACopyAndDuplicate()
    {
        using var r = NewRig(restricted: false);
        Assert.True(r.H.Scene.Permissions.CanTakeCopyObject(r.Obj, r.CopierSp));
        Assert.True(r.H.Scene.Permissions.CanDuplicateObject(r.Obj, Copier));
    }

    [Fact]
    public void OnAPasserByMayNeitherTakeACopyNorDuplicate()
    {
        using var r = NewRig(restricted: true);
        Assert.False(r.H.Scene.Permissions.CanTakeCopyObject(r.Obj, r.CopierSp));
        Assert.False(r.H.Scene.Permissions.CanDuplicateObject(r.Obj, Copier));
    }

    [Fact]
    public void OnTheOwnerStillDuplicates()
    {
        using var r = NewRig(restricted: true);
        Assert.True(r.H.Scene.Permissions.CanDuplicateObject(r.Obj, Owner));
    }
}
