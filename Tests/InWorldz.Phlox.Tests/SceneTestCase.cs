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
        TestHelpers.DisableLogging();
        SetUp();
    }

    public virtual void SetUp() { }

    public virtual void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>For tests that change Util.FireAndForgetMethod, which every scene in the test process shares.</summary>
[CollectionDefinition("fire-and-forget", DisableParallelization = true)]
public class FireAndForgetCollection { }
