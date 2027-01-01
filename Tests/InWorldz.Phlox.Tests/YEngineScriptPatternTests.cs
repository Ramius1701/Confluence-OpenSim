// [Confluence] A regular expression that a YEngine script supplied ran without any limit. (a+)+$ against thirty letters goes on for
// minutes: in osRegexIsMatch and the others on the script's thread, in an osListenRegex filter with the region's chat waiting.

using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.CoreModules.Scripting.WorldComm;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;
using Xunit;

namespace InWorldz.Phlox.Tests;

public class ScriptPatternTests
{
    private static TimeSpan Refused(Action call)
    {
        var sw = Stopwatch.StartNew();
        Assert.Throws<RegexMatchTimeoutException>(call);
        return sw.Elapsed;
    }

    [Fact]
    public void ABadPatternEndsSoon()
    {
        string victim = new string('a', 40) + "!";
        var p = new ScriptPattern("(a+)+$");
        Assert.True(Refused(() => p.IsMatch(victim)) < TimeSpan.FromSeconds(5));
        Assert.True(Refused(() => p.Matches(victim, 0)) < TimeSpan.FromSeconds(5));
        Assert.True(Refused(() => p.Replace(victim, "x", -1, 0)) < TimeSpan.FromSeconds(5));
    }

    /// <summary>Each match is quick here, all together take many seconds.</summary>
    [Fact]
    public void ManyQuickMatchesShareOneLimit()
    {
        string text = new string('a', 60000);
        var p = new ScriptPattern(".*q|.");
        Assert.True(Refused(() => p.Matches(text, 0)) < TimeSpan.FromSeconds(5));
        Assert.True(Refused(() => p.Replace(text, "x", -1, 0)) < TimeSpan.FromSeconds(5));
    }

    /// <summary>.NET does not look at the clock in these, so they are refused beforehand.</summary>
    [Fact]
    public void WhatTheClockDoesNotStopIsRefused()
    {
        Refused(() => new ScriptPattern("(?:(?:a?b?){1000}){100000}"));
        Refused(() => new ScriptPattern(new string('a', ScriptPattern.MaxLength + 1)));
        Refused(() => new ScriptPattern("(?:a?b?){900}").IsMatch(new string('c', 60000)));
        Assert.Throws<RegexMatchTimeoutException>(() => global::Phlox.ScriptEngine.ScriptRegex.Create("(?:(?:a?b?){1000}){100000}"));
    }

    [Theory]
    [InlineData("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")]
    [InlineData("(\\w+)\\s*=\\s*(\\d+)")]
    [InlineData("^(on|off|menu .*)$")]
    [InlineData("a{0}|b+?")]
    public void OrdinaryPatternsAnswerAsRegexDoes(string pattern)
    {
        string text = string.Join(" ", Enumerable.Range(0, 200).Select(i => "k" + i + " = " + i + " b " + Guid.NewGuid()));
        var p = new ScriptPattern(pattern);
        var r = new Regex(pattern);
        Assert.Equal(r.IsMatch(text), p.IsMatch(text));
        Assert.Equal(r.Matches(text, 5).Select(m => (m.Index, m.Value)), p.Matches(text, 5).Select(m => (m.Index, m.Value)));
        Assert.Equal(r.Replace(text, "<$0>", 3, 5), p.Replace(text, "<$0>", 3, 5));
        Assert.Equal(r.Replace(text, "<$1$$>", -1, 0), p.Replace(text, "<$1$$>", -1, 0));
    }

    [Fact]
    public void AnInvalidPatternIsStillAnArgumentError() => Assert.ThrowsAny<ArgumentException>(() => new ScriptPattern("(a"));
}

[Collection("phlox-yengine")]
public class YEngineScriptPatternTests
{
    private const int DebugChannel = 0x7FFFFFFF;
    private static readonly TimeSpan Cap = TimeSpan.FromSeconds(30);

    private static SchedulerHarness Harness()
        => new(cfg => cfg.AddConfig("OSSL").Set("OSFunctionThreatLevel", "Low"), withYEngine: true);

    private static string Heard(SchedulerHarness h) => string.Join(" | ", h.SaidOn.Select(s => s.Channel + ":" + s.Message));

    [Theory]
    [InlineData("(string)osRegexIsMatch(V, P)", "0", "osRegexIsMatch")]
    [InlineData("(string)llGetListLength(osMatchString(V, P, 0))", "0", "osMatchString")]
    [InlineData("(string)(osReplaceString(V, P, \"x\", -1, 0) == V)", "1", "osReplaceString")]
    public void ABadPatternIsAnsweredAndTheOwnerTold(string call, string answer, string function)
    {
        using var h = Harness();
        var part = SceneHelpers.AddSceneObject(h.Scene, "yengine prim", h.Prim.OwnerID).RootPart;
        SchedulerHarnessYEngine.Rez(h, part, "string V = \"" + new string('a', 40) + "!\"; string P = \"(a+)+$\";\n" +
            "default { state_entry() { llSay(0, \"r=\" + " + call + "); } }");
        Assert.True(h.PumpUntil(() => h.Said.Any(s => s.StartsWith("r=")), Cap), Heard(h));
        Assert.Contains("r=" + answer, h.Said);
        Assert.Contains(h.SaidOn, s => s.Channel == DebugChannel && s.Message.StartsWith(function + ": "));
    }

    [Fact]
    public void ABadListenFilterIsSwitchedOffAndTheOtherListenersHear()
    {
        using var h = Harness();
        string listener(string who, string listen) => "default { state_entry() { " + listen + "; llSay(0, \"" + who + " ready\"); } " +
            "listen(integer c, string n, key k, string m) { llSay(0, \"" + who + " heard \" + m); } }";
        foreach (string source in new[]
        {
            listener("bad", "osListenRegex(5, \"\", NULL_KEY, \"(a+)+$\", OS_LISTEN_REGEX_MESSAGE)"),
            listener("good", "osListenRegex(5, \"\", NULL_KEY, \"^a\", OS_LISTEN_REGEX_MESSAGE)"),
            listener("plain", "llListen(5, \"someone\", NULL_KEY, \"\")")
        })
            SchedulerHarnessYEngine.Rez(h, SceneHelpers.AddSceneObject(h.Scene, "prim", h.Prim.OwnerID).RootPart, source);
        Assert.True(h.PumpUntil(() => h.Said.Count(s => s.EndsWith(" ready")) == 3, Cap), Heard(h));

        string line = new string('a', 40) + "!";
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 5; i++)
            h.WorldComm.TryEnqueueMessage(5, "someone", UUID.Random(), line + i);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), "five lines took " + sw.Elapsed);

        Assert.True(h.PumpUntil(() => h.Said.Count(s => s.StartsWith("good heard")) == 5 && h.Said.Count(s => s.StartsWith("plain heard")) == 5, Cap), Heard(h));
        Assert.DoesNotContain(h.Said, s => s.StartsWith("bad heard"));
        Assert.Single(h.SaidOn, s => s.Channel == DebugChannel && s.Message.Contains("switched off"));
    }

    /// <summary>OpenSim 8b4ca91a8e: it was taken off the other event twice, and stayed on this one.</summary>
    [Fact]
    public void TheChatModuleLetsGoOfItsRegion()
    {
        Scene scene = new SceneHelpers().SetupScene();
        var module = new WorldCommModule();
        module.Initialise(new Nini.Config.IniConfigSource());
        int Handlers() => new[] { "OnChatFromClient", "OnChatBroadcast" }.Sum(e =>
            ((Delegate)typeof(EventManager).GetField(e, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(scene.EventManager))?.GetInvocationList().Count(d => d.Target == module) ?? 0);
        module.AddRegion(scene);
        Assert.Equal(2, Handlers());
        module.RemoveRegion(scene);
        Assert.Equal(0, Handlers());
    }
}
