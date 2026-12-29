/* Copyright (c) 2026 Legion Builds
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/.
 */

using System.Reflection;
using Nini.Config;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.Framework.Interfaces;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Services.Interfaces;
using OpenSim.Tests.Common;
using Xunit;

namespace OpenSim.Region.OptionalModules.World.NPC.Tests;

public class NPCQuotaTests : InWorldz.Phlox.Tests.SceneTestCase
{
    [Fact]
    public void RootNpcCount_DoesNotIncludeHumanAvatars()
    {
        TestScene scene = new SceneHelpers().SetupScene();
        SceneHelpers.AddScenePresence(scene, TestHelpers.ParseTail(0x1));
        SceneHelpers.AddScenePresence(scene, TestHelpers.ParseTail(0x2));

        Assert.Equal(2, scene.GetRootAgentCount());
        Assert.Equal(0, scene.GetRootNPCCount());
    }

    /// <summary>
    /// [Confluence] The avatar limit takes the NPCs off the count of everyone here. It asks the scene graph, whose NPC
    /// count was always right, so this passes without the fix too; it guards against the limit being lost.
    /// </summary>
    [Fact]
    public void AFullRegionRefusesAnotherAvatar()
    {
        TestScene scene = new SceneHelpers().SetupScene();
        scene.RegionInfo.RegionSettings.AgentLimit = 2;
        // Without a permissions module everyone is a god and an estate manager, and those may enter a full region.
        scene.Permissions.OnIsAdministrator += _ => false;
        scene.Permissions.OnIsEstateManager += _ => false;
        SceneHelpers.AddScenePresence(scene, TestHelpers.ParseTail(0x1));
        UUID visitor = TestHelpers.ParseTail(0x9);

        Assert.True(scene.CheckLandPositionAccess(visitor, true, true, true, new Vector3(128, 128, 30), out string reason), reason);

        SceneHelpers.AddScenePresence(scene, TestHelpers.ParseTail(0x2));

        Assert.False(scene.CheckLandPositionAccess(visitor, true, true, true, new Vector3(128, 128, 30), out reason));
        Assert.Equal("The region is full", reason);
    }
}
