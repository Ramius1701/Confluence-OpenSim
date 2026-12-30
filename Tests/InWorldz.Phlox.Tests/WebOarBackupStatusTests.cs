using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using Nini.Config;
using OpenMetaverse;
using OpenMetaverse.StructuredData;
using OpenSim.Framework;
using OpenSim.Framework.Servers;
using OpenSim.Framework.Servers.HttpServer;
using OpenSim.Region.CoreModules.World.Archiver;
using OpenSim.Region.CoreModules.World.Serialiser;
using OpenSim.Region.CoreModules.World.Terrain;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Server.Handlers.WebInterface;
using OpenSim.Services.Interfaces;
using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// [Confluence] The result of an OAR backup started from the web UI (2026-12-30). The page only said "queued"; now the
/// region reports running, finished, incomplete or failed, to a caller with the web console's secret.
/// </summary>
[Collection("MainServer")]
public class WebOarBackupStatusTests : SceneTestCase
{
    private const string Secret = "test-only-secret";
    private readonly string m_folder = Path.Combine(Path.GetTempPath(), "oarstatus-" + Guid.NewGuid().ToString("N"));
    private ArchiverModule m_archiver;
    private TestScene m_scene;

    public override void SetUp()
    {
        // Never started: the module only registers its handlers on it.
        if (MainServer.Instance is null)
        {
            var server = new BaseHttpServer(9987);
            MainServer.AddHttpServer(server);
            MainServer.Instance = server;
        }
        m_archiver = new ArchiverModule { WebBackupsFolder = m_folder };
        var config = new IniConfigSource();
        config.AddConfig("WebConsole").Set("Enabled", true);
        config.Configs["WebConsole"].Set("SharedSecret", Secret);
        m_scene = new SceneHelpers().SetupScene();
        SceneHelpers.SetupSceneModules(m_scene, config, m_archiver, new SerialiserModule(), new TerrainModule());
    }

    public override void Dispose()
    {
        if (Directory.Exists(m_folder))
            Directory.Delete(m_folder, true);
        else if (File.Exists(m_folder))
            File.Delete(m_folder);
        base.Dispose();
    }

    // Only the members the handlers use; the shared mock request has no HttpMethod.
    public class Request : DispatchProxy
    {
        public string Method = "GET";
        public NameValueCollection Headers = new();

        public static IOSHttpRequest Make(string method, string secret)
        {
            var r = Create<IOSHttpRequest, Request>();
            var self = (Request)(object)r;
            self.Method = method;
            if (secret != null)
                self.Headers["x-console-secret"] = secret;
            return r;
        }

        protected override object Invoke(MethodInfo m, object[] args) => m.Name switch
        {
            "get_HttpMethod" => Method,
            "get_Headers" => Headers,
            _ => throw new NotImplementedException(m.Name)
        };
    }

    /// <summary>The scene's asset service, but one asset cannot be read.</summary>
    public class FailingAssets : DispatchProxy
    {
        public IAssetService Inner;
        public string Bad;

        protected override object Invoke(MethodInfo m, object[] args)
        {
            if (m.Name == "Get" && args[0] is string id && id == Bad)
                throw new IOException("asset store is broken");
            return m.Invoke(Inner, args);
        }
    }

    private int Save()
    {
        var response = new TestOSHttpResponse();
        m_archiver.HandleSaveOarHttpRequest(Request.Make("POST", Secret), response);
        return response.StatusCode;
    }

    private OSDMap Status()
    {
        var response = new TestOSHttpResponse();
        m_archiver.HandleOarStatusHttpRequest(Request.Make("GET", Secret), response);
        Assert.Equal(200, response.StatusCode);
        return (OSDMap)OSDParser.DeserializeJson(Encoding.UTF8.GetString(response.RawBuffer));
    }

    private OSDMap WaitForEnd()
    {
        for (int i = 0; i < 600; i++)
        {
            OSDMap s = Status();
            if (s["state"].AsString() != "running")
                return s;
            Thread.Sleep(50);
        }
        throw new TimeoutException("the backup did not end");
    }

    private UUID AddObjectWithSound()
    {
        SceneObjectGroup sog = SceneHelpers.AddSceneObject(m_scene, "box", UUID.Random());
        UUID sound = UUID.Random();
        m_scene.AssetService.Store(new AssetBase(sound, "ding", (sbyte)AssetType.Sound, UUID.Zero.ToString()) { Data = new byte[] { 1, 2, 3 } });
        sog.RootPart.Sound = sound;
        return sound;
    }

    [Fact]
    public void AFinishedBackupReportsItsFileSizeAndAssets()
    {
        AddObjectWithSound();
        Assert.Equal("none", Status()["state"].AsString());
        Assert.Equal(200, Save());
        OSDMap s = WaitForEnd();

        Assert.Equal("finished", s["state"].AsString());
        var file = new FileInfo(s["path"].AsString());
        Assert.True(file.Exists);
        Assert.Equal(file.Length.ToString(), s["bytes"].AsString());
        Assert.True(s["assets"].AsInteger() >= 1);
        Assert.True(long.Parse(s["ended"].AsString()) >= long.Parse(s["started"].AsString()));
    }

    [Fact]
    public void AnAssetThatCannotBeReadMakesTheBackupIncomplete()
    {
        UUID sound = AddObjectWithSound();
        var proxy = DispatchProxy.Create<IAssetService, FailingAssets>();
        ((FailingAssets)(object)proxy).Inner = m_scene.AssetService;
        ((FailingAssets)(object)proxy).Bad = sound.ToString();
        typeof(Scene).GetField("m_AssetService", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(m_scene, proxy);
        Assert.Same(proxy, m_scene.AssetService);

        Save();
        OSDMap s = WaitForEnd();
        Assert.Equal("incomplete", s["state"].AsString());
        Assert.Contains("could not be saved", s["error"].AsString());
        Assert.True(File.Exists(s["path"].AsString()));
    }

    [Fact]
    public void ARegionThatIsClosingReportsAFailureAndLeavesNoFile()
    {
        typeof(Scene).GetField("m_shuttingDown", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(m_scene, true);
        Save();
        OSDMap s = WaitForEnd();
        Assert.Equal("failed", s["state"].AsString());
        Assert.Contains("closing", s["error"].AsString());
        Assert.Empty(Directory.GetFiles(m_folder));
    }

    [Fact]
    public void AFolderThatCannotBeMadeReportsAFailureAndTheNextBackupCanRun()
    {
        File.WriteAllText(m_folder, "in the way");
        Save();
        Assert.Equal("failed", Status()["state"].AsString());

        File.Delete(m_folder);
        Assert.Equal(200, Save());
        Assert.Equal("finished", WaitForEnd()["state"].AsString());
    }

    [Fact]
    public void ASecondBackupIsRefusedWhileOneRuns()
    {
        typeof(ArchiverModule).GetField("m_webSaveStatus", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(m_archiver, new OSDMap { ["state"] = "running" });
        Assert.Equal(409, Save());
        Assert.False(Directory.Exists(m_folder));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong")]
    public void TheStatusNeedsTheSecret(string given)
    {
        var response = new TestOSHttpResponse();
        m_archiver.HandleOarStatusHttpRequest(Request.Make("GET", given), response);
        Assert.Equal(403, response.StatusCode);
        Assert.Null(response.RawBuffer);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong")]
    public void ABackupNeedsTheSecret(string given)
    {
        var response = new TestOSHttpResponse();
        m_archiver.HandleSaveOarHttpRequest(Request.Make("POST", given), response);
        Assert.Equal(403, response.StatusCode);
        Assert.Equal("none", Status()["state"].AsString());
        Assert.False(Directory.Exists(m_folder));
    }

    // /OAR/Load replaced everything in the region for anyone who could reach its port (2026-12-30).
    [Fact]
    public void NoWebAddressLoadsAnOar()
    {
        var handlers = (System.Collections.IDictionary)typeof(BaseHttpServer)
            .GetField("m_simpleStreamHandlers", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(MainServer.Instance)!;
        var paths = new List<string>();
        foreach (object path in handlers.Keys)
            paths.Add((string)path);
        string handle = m_scene.RegionInfo.RegionHandle.ToString();
        Assert.Contains("/OAR/Save/" + handle, paths);
        Assert.Contains("/OAR/Status/" + handle, paths);
        Assert.DoesNotContain(paths, p => p.StartsWith("/OAR/Load", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void WithoutAConfiguredSecretNobodyGetsTheStatusOrABackup()
    {
        var module = new ArchiverModule();
        module.Initialise(new IniConfigSource());
        var response = new TestOSHttpResponse();
        module.HandleOarStatusHttpRequest(Request.Make("GET", ""), response);
        Assert.Equal(403, response.StatusCode);
        response = new TestOSHttpResponse();
        module.HandleSaveOarHttpRequest(Request.Make("POST", ""), response);
        Assert.Equal(403, response.StatusCode);
    }

    private static OSDMap Ended(string state, string error = "") => new()
    {
        ["state"] = state, ["ended"] = "1798614010000", ["path"] = @"S:\grid\Backups\Home_1.oar",
        ["bytes"] = "755216931", ["assets"] = 13530, ["missing"] = 1163, ["error"] = error
    };

    [Fact]
    public void OnlyAdminsSeeTheFolderAndTheError()
    {
        OSDMap admin = WebInterfaceServiceConnector.OarStatusForPage(Ended("finished"), true);
        Assert.Equal("Backup finished", admin["label"].AsString());
        Assert.Equal(@"S:\grid\Backups\Home_1.oar, 720.2 MB, 13,530 assets. 1,163 references were missing, damaged or not assets.",
            admin["detail"].AsString());
        Assert.StartsWith("Home_1.oar, ", WebInterfaceServiceConnector.OarStatusForPage(Ended("finished"), false)["detail"].AsString());

        OSDMap failed = Ended("failed", @"Access to S:\grid denied");
        Assert.Contains("denied", WebInterfaceServiceConnector.OarStatusForPage(failed, true)["detail"].AsString());
        Assert.DoesNotContain("S:", OSDParser.SerializeJsonString(WebInterfaceServiceConnector.OarStatusForPage(failed, false)));
    }

    [Fact]
    public void AnIncompleteBackupIsNotCalledFinished()
    {
        OSDMap page = WebInterfaceServiceConnector.OarStatusForPage(Ended("incomplete", "2 assets could not be saved"), false);
        Assert.Equal("Backup incomplete", page["label"].AsString());
        Assert.StartsWith("2 assets could not be saved. Home_1.oar", page["detail"].AsString());
        Assert.Equal("none", WebInterfaceServiceConnector.OarStatusForPage(new OSDMap(), true)["state"].AsString());
    }
}
