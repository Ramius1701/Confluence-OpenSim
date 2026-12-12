/*
 * [Confluence] (2026-12-13) An idle region ([RegionIdle], Tranquillity #780) runs at about one frame per second on
 * purpose. SimProtection must not read that as lag: no script suspension, no physics disable, no stuck-region
 * shutdown while the region idles, nor for IdleGraceSeconds after it wakes (the reported FPS lags behind).
 */

using System;
using Nini.Config;
using OpenMetaverse;
using OpenSim.Region.CoreModules.World.Region;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

public class SimProtectionIdleTests
{
    private long m_now = 1_000_000;

    private (TestScene Scene, SimProtectionModule Module, Func<int> Shutdowns) Rig()
    {
        var sceneConfig = new IniConfigSource();
        IConfig idle = sceneConfig.AddConfig("RegionIdle");
        idle.Set("Enabled", "true");
        idle.Set("IdleAfterSeconds", "60");
        idle.Set("IdleFrameRate", "0.5");
        TestScene scene = new SceneHelpers().SetupScene("Idle protected region", UUID.Random(), 1000, 1000, sceneConfig);
        scene.IdleClock = () => m_now;
        scene.Ready = true;   // a started region: the stuck-region check judges only those

        var config = new IniConfigSource();
        IConfig sp = config.AddConfig("SimProtection");
        sp.Set("Enabled", "true");
        sp.Set("RestartSimIfZeroFPS", "true");
        sp.Set("MinutesBeforeZeroFPSRestart", "1");
        var module = new SimProtectionModule();
        module.Initialise(config);
        module.AddRegion(scene);   // no RegionLoaded: no timer, the test drives the checks
        int shutdowns = 0;
        module.ShutdownSimulator = () => shutdowns++;
        return (scene, module, () => shutdowns);
    }

    private void Idle(Scene scene)
    {
        scene.EvaluateIdle();
        m_now += 61_000;
        scene.EvaluateIdle();
        Assert.True(scene.IsIdle);
    }

    [Fact]
    public void AnIdleRegionAtItsLowFrameRateIsNeverShutDown()
    {
        var (scene, module, shutdowns) = Rig();
        Idle(scene);
        DateTime t0 = DateTime.Now;
        for (int minute = 0; minute <= 10; minute++)
            module.CheckZeroFPS(0.4f, t0.AddMinutes(minute));
        Assert.Equal(0, shutdowns());
    }

    [Fact]
    public void TheGraceRunsFromTheLastIdleCheckAfterAWake()
    {
        var (scene, module, _) = Rig();
        Idle(scene);
        DateTime t0 = DateTime.Now;
        Assert.True(module.IdleOrJustWoke(t0));

        scene.WakeFromIdle("test");
        Assert.False(scene.IsIdle);
        Assert.True(module.IdleOrJustWoke(t0.AddSeconds(SimProtectionModule.IdleGraceSeconds - 1)));
        Assert.False(module.IdleOrJustWoke(t0.AddSeconds(SimProtectionModule.IdleGraceSeconds + 1)));
    }

    [Fact]
    public void AStuckRegionThatIsNotIdleIsStillShutDown()
    {
        var (_, module, shutdowns) = Rig();
        DateTime t0 = DateTime.Now;
        module.CheckZeroFPS(0f, t0);
        module.CheckZeroFPS(0f, t0.AddMinutes(1.1));
        Assert.Equal(1, shutdowns());
    }

    [Fact]
    public void ARegionThatNeverIdledHasNoGrace()
    {
        var (_, module, _) = Rig();
        Assert.False(module.IdleOrJustWoke(DateTime.Now));
    }
}
