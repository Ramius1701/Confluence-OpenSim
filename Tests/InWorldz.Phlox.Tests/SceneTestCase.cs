using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// [Confluence] The base of the scene tests ported from Tranquillity: its OpenSimTestCase is made for xunit, ours for
/// NUnit. SetUp runs before each test and Dispose after it.
/// </summary>
public abstract class SceneTestCase : IDisposable
{
    protected SceneTestCase()
    {
        SetUp();
    }

    public virtual void SetUp() { }

    public virtual void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>For tests that change Util.FireAndForgetMethod, which every scene in the test process shares.</summary>
[CollectionDefinition("fire-and-forget", DisableParallelization = true)]
public class FireAndForgetCollection { }

/// <summary>
/// Turns log output off once, before any test. It resets log4net for the whole process and takes every appender off, so doing
/// it for each scene test lost the lines that a test in another collection was capturing at that moment.
/// </summary>
internal static class QuietLog
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Initialize() => TestHelpers.DisableLogging();
}

public class SceneTestCaseLogTests
{
    private sealed class AnyScene : SceneTestCase { }

    [Xunit.Fact]
    public void ASceneTestLeavesTheLogCaptureOfAnotherTestAlone()
    {
        var root = ((log4net.Repository.Hierarchy.Hierarchy)log4net.LogManager.GetRepository(typeof(TestHelpers).Assembly)).Root;
        var capture = new log4net.Appender.MemoryAppender { Name = "log capture" };
        root.AddAppender(capture);
        try
        {
            using var other = new AnyScene();
            Xunit.Assert.Same(capture, root.GetAppender(capture.Name));
        }
        finally { root.RemoveAppender(capture); }
    }
}
