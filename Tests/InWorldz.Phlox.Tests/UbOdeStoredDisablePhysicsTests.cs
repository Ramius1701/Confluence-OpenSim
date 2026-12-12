/* Copyright (c) 2026 Legion Builds
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/.
 *
 * [Confluence] Tranquillity #599 (Tests/OpenSim.Region.CoreModules.Tests/Physics/UbOdeStoredDisablePhysicsTests.cs),
 * adapted to Confluence's ubOde namespaces and ODEScene constructor.
 */

using System;
using Nini.Config;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.Framework.Interfaces;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Region.PhysicsModule.ubOde;
using OpenSim.Region.PhysicsModule.ubODEMeshing;
using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// The region's stored DisablePhysics setting (the estate tools' "Disable Physics") decides Scene.PhysicsEnabled when
/// the scene is made. The ubODE module, loaded after that, leaves it as the scene set it.
/// </summary>
public class UbOdeStoredDisablePhysicsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RegionLoaded_StoredDisablePhysics_KeepsTheScenesSetting(bool disablePhysics)
    {
        var helpers = new SceneHelpers();
        UUID id = UUID.Random();
        helpers.SimDataService.StoreRegionSettings(new RegionSettings { RegionUUID = id, DisablePhysics = disablePhysics });
        TestScene scene = helpers.SetupScene("Unit test region", id, 1000, 1000);
        // what the scene read from the stored setting; since opensim-master c65a5d916f the engine switches physics on
        Assert.Equal(!disablePhysics, scene.PhysicsEnabledOption);

        IConfigSource config = new IniConfigSource();
        IConfig startup = config.AddConfig("Startup");
        startup.Set("physics", "ubODE");
        startup.Set("meshing", "ubODEMeshmerizer");
        config.AddConfig("Mesh");
        config.AddConfig("ODEPhysicsSettings");

        INonSharedRegionModule mesher = new ubMeshmerizer();
        mesher.Initialise(config);
        mesher.AddRegion(scene);
        mesher.RegionLoaded(scene);

        // The module's Initialise loads and checks the native library; the scene is then made as its AddRegion does.
        // (The test scene already has BasicPhysics as its PhysicsScene, so the ODE scene is held here directly.)
        Type moduleType = typeof(ODEScene).Assembly
            .GetType("OpenSim.Region.PhysicsModule.ubOde.ubOdeModule", throwOnError: true)!;
        var module = (INonSharedRegionModule)Activator.CreateInstance(moduleType)!;
        module.Initialise(config);
        var ode = new ODEScene(scene, config, "ubODE", "test", false);
        try
        {
            ode.RegionLoaded();

            Assert.Equal(!disablePhysics, scene.PhysicsEnabled);
        }
        finally
        {
            ode.Dispose();
        }
    }

    // [Confluence] (2026-12-13) The region's Disable Physics changed at runtime (region tools, SimProtection) goes through
    // the scene-commands module, which must set the region's own switch too: a region that started disabled could
    // otherwise never have physics switched back on until a restart.
    [Fact]
    public void RuntimeToggle_ReenablesPhysicsInARegionThatStartedDisabled()
    {
        var helpers = new SceneHelpers();
        UUID id = UUID.Random();
        helpers.SimDataService.StoreRegionSettings(new RegionSettings { RegionUUID = id, DisablePhysics = true });
        TestScene scene = helpers.SetupScene("Unit test region", id, 1000, 1000);

        scene.PhysicsEnabled = true;                 // an engine switching physics on at start
        Assert.False(scene.PhysicsEnabled);          // the stored Disable Physics wins

        var commands = new OpenSim.Region.OptionalModules.Avatar.Attachments.SceneCommandsModule();
        commands.Initialise(new IniConfigSource());
        commands.AddRegion(scene);
        commands.SetSceneDebugOptions(new Dictionary<string, string> { ["physics"] = "true" });
        Assert.True(scene.PhysicsEnabled);

        commands.SetSceneDebugOptions(new Dictionary<string, string> { ["physics"] = "false" });
        Assert.False(scene.PhysicsEnabled);
    }
}
