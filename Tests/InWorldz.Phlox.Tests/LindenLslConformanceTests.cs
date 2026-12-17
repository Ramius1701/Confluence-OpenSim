/* Copyright (c) 2026 Confluence contributors
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/.
 */

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using InWorldz.Phlox.Glue;
using OpenMetaverse;
using OpenSim.Region.Framework.Scenes;
using OpenSim.Tests.Common;
using Xunit;
using Xunit.Abstractions;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// Linden Lab's own LSL conformance scripts (secondlife/slua, tests/conformance/*.lsl, MIT; copied unchanged into
/// Fixtures/LindenConformance from slua b253d5d611, 2026-12-14), run on both of our engines in a test region.
///
/// <para>Linden's harness (slua tests/LSL.test.cpp) gives each script a <c>print(x)</c> that yields x to the test,
/// which checks every value in order. Here each <c>print(x)</c> becomes a call that says <c>(string)(x)</c> on channel
/// 7 (split into pieces under the chat length limit and joined again), and <c>llOwnerSay</c> goes the same way,
/// because a test region has no owner to hear it. The expected values below are LSL.test.cpp's, case for case. A
/// number Linden checks as a number matches by value (2.0 and 2 are one); one it checks as a Lua integer
/// (<c>lua_type == LUA_TINTEGER</c>) must print as an integer.</para>
///
/// <para>The scripts that test with <c>checkTruth</c> or <c>ensure*</c> stop on their first failure by printing
/// <c>(string)(0/0)</c>; that one statement is removed here so a run lists every check that fails, not the first.
/// Nothing else in a script is changed.</para>
///
/// <para>Not taken: the tests of Linden's VM itself (Ares serialization of a running script, UUID interning, the
/// compiler's 4000-deep nesting, which would overflow the stack of Phlox's recursive parser and kill the test
/// process). The three Ares scripts still run here as plain scripts.</para>
/// </summary>
[Collection("phlox-yengine")]
public class LindenLslConformanceTests
{
    private const string Phlox = "Phlox", YEngine = "YEngine";
    private const int DebugChannel = 0x7FFFFFFF;

    private readonly ITestOutputHelper _out;
    public LindenLslConformanceTests(ITestOutputHelper o) => _out = o;

    /// <summary>What a script must do: say these values in order, or fail with an error.</summary>
    public sealed record Case(string File, string[] Expect = null, bool ExpectError = false, bool AresStyle = false,
        bool IgnoreOutput = false);

    // "=" in front: Linden checks a Lua integer, so the text must match exactly. "~": a number, matched by value.
    private static string[] Exact(params object[] v) => v.Select(x => "=" + Convert.ToString(x, CultureInfo.InvariantCulture)).ToArray();
    private static string[] Num(params double[] v) => v.Select(x => "~" + x.ToString("R", CultureInfo.InvariantCulture)).ToArray();
    private static string[] Str(params string[] v) => v.Select(x => "=" + x).ToArray();

    private static string[] ConcatExpect()
    {
        var e = new List<string>();
        e.Add(new string('1', 100));
        e.Add(string.Concat(Enumerable.Range(0, 300).Select(i => i.ToString())));
        e.Add(string.Concat(Enumerable.Range(0, 300).Reverse().Select(i => i + ",")));
        e.Add("1234"); e.Add("4,3,2,1,"); e.Add("123456"); e.Add("6,5,"); e.Add("65536");
        e.Add(string.Join(",", Enumerable.Range(0, 300)));
        e.Add(string.Concat(Enumerable.Range(0, 300).Reverse().Select(i => i + ",")));
        e.Add("1,2,3,4"); e.Add("4,3,2,1,"); e.Add("1,2,3,4,56"); e.Add("6,5,"); e.Add("78,1,2,3,4,56"); e.Add("8,7,");
        return Str(e.ToArray());
    }

    private const string Key1 = "00000000-0000-0000-0000-000000000001";

    public static readonly IReadOnlyDictionary<string, Case> Cases = new[]
    {
        new Case("cast.lsl", Str("5.000000hello!", "-2147483648", "-2147483648", "-2147483648")),
        new Case("incr_decr.lsl"),
        new Case("lval_to_lval.lsl", Num(2, 4, 4, 6, 2, 6, 2, 10, 10)),
        new Case("builtin.lsl", Str("foobarbaz")),
        new Case("add.lsl", Num(3).Concat(Str("foobar")).ToArray()),
        new Case("list_compare.lsl", Num(2, -2, 3, 0, 1, 2)),
        new Case("boolean_and_or.lsl", Exact(0, 0, 0, 1, 1, 1)),
        new Case("list_concat.lsl", Str("123456", "123foobar", "foobar123")),
        new Case("concat.lsl", ConcatExpect()),
        new Case("vector_cast.lsl", Str("<1.00000, 2.00000, 3.00000>", "<1.000000, 2.000000, 3.000000>")),
        new Case("bitwise.lsl", Num(2, unchecked((int)0xFFaaAAaa), 0xF0, 2, 3, 6, 0xF, 1, int.MinValue, 4, -4, -1)),
        new Case("comparison.lsl", Exact(1, 0, 1, 1, 0, 0, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 1)),
        new Case("self_assign_comparison.lsl"),
        new Case("if.lsl", Str("yes", "no", "yes")),
        new Case("for.lsl", Exact(0, 1, 2)),
        new Case("do_while.lsl", Num(0, 1, 2)),
        new Case("while.lsl", Num(1, 2)),
        new Case("mandelbrot.lsl", Str("P4", "10 10", "0x00000100078007C03FC0FF803FC007C007800100")),
        new Case("jump.lsl", Str("yay!", "2")),
        new Case("vectors.lsl", Str("<1.00000, 2.00000, 3.00000>")),
        new Case("quaternions.lsl", Str("<1.00000, 2.00000, 3.00000, 4.00000>", "<1.00000, 2.00000, 3.00000, 4.00000>",
            "<1142.99400, -673.36550, 16626.49000>", "<8310.14800, 90363.16000, 43793.37000>",
            "<-222272.60000, 354210.60000, -293349.60000>", "<-655386.60000, 306964.60000, -699282.70000, -293248.40000>",
            "<-9382.83300, -9259.14200, -493.94460, 617.16670>")),
        new Case("accessors.lsl", Str("3.000000", "4.000000")),
        new Case("mutate_accessors.lsl", Str("5.000000", "<5.00000, 2.00000, 3.00000>", "8.000000",
            "<1.00000, 2.00000, 3.00000, 8.00000>")),
        new Case("coord_incr.lsl", Str("2.000000", "3.000000", "<2.00000, 2.00000, 4.00000>", "2.000000", "3.000000",
            "<2.00000, 2.00000, 4.00000>")),
        new Case("float_precision.lsl"),
        new Case("list_operations.lsl"),
        new Case("string_operations.lsl"),
        new Case("unicode.lsl"),
        new Case("check_sl_helpers.lsl", Exact(2).Concat(Str("str_as_key", "key_as_key", "<1.00000, 2.00000, 3.00000, 4.00000>"))
            .Concat(Exact(1, 0, 1, 0, 1, 0)).Concat(Str(Key1, Key1)).ToArray()),
        new Case("conformance1.lsl", Str("All tests passed")),
        new Case("constant_arithmetic.lsl", Num(7, 2, 20, 2.5, 13, 6, 20, 3, 1, 5, 4, 10, 3)),
        new Case("conformance2.lsl", Str("Test succeeded")),
        new Case("simple_ares.lsl", AresStyle: true),
        new Case("ares_type.lsl", AresStyle: true),
        new Case("conformance2_yield.lsl", AresStyle: true),
        new Case("rk_issues.lsl"),
        new Case("longlist.lsl"),
        new Case("mul_assign_error.lsl", ExpectError: true),
        new Case("mul_assign_valid.lsl"),
        new Case("div_by_zero.lsl", ExpectError: true),
        new Case("float_div_by_zero_var.lsl", ExpectError: true),
        new Case("float_div_by_zero_k.lsl", ExpectError: true),
        new Case("float_div_by_zero_k_rev.lsl", ExpectError: true),
        new Case("vector_div_by_zero_k.lsl", ExpectError: true),
        new Case("vector_div_by_zero_var.lsl", ExpectError: true),
        new Case("zero_vector_div_by_zero.lsl", ExpectError: true),
        new Case("inf_div_inf.lsl", ExpectError: true),
        new Case("nothing.lsl"),
        new Case("many_strings_in_list.lsl", IgnoreOutput: true),
    }.ToDictionary(c => c.File);

    public static IEnumerable<object[]> Runs()
    {
        foreach (var file in Cases.Keys)
        {
            yield return new object[] { Phlox, file };
            yield return new object[] { YEngine, file };
        }
    }

    /// <summary>Every fixture has a case, so a script added by a later copy from slua is not silently skipped.</summary>
    [Fact]
    public void EveryFixtureHasACase()
    {
        var files = Directory.GetFiles(FixtureDir, "*.lsl").Select(Path.GetFileName).OrderBy(f => f).ToList();
        Assert.Equal(files, Cases.Keys.OrderBy(f => f).ToList());
    }

    /// <summary>
    /// Where an engine is known to differ from Second Life today: how many problems the run shows, and why. A run
    /// listed here passes while it shows exactly that many problems. More means a new difference crept in; fewer means
    /// a fix landed, so lower the number (or remove the entry when it reaches 0). Nothing is added here without a reason.
    /// </summary>
    public static readonly IReadOnlyDictionary<(string Engine, string File), (int Problems, string Why)> KnownDifferences =
        new Dictionary<(string, string), (int, string)>
        {
            // Phlox
            [(Phlox, "cast.lsl")] = (3, "(integer) of Inf/NaN gives 0, not -2147483648"),
            [(Phlox, "comparison.lsl")] = (5, "NaN comparisons do not follow Mono (nan == nan is TRUE in SL)"),
            [(Phlox, "float_precision.lsl")] = (9, "float temporaries are not narrowed to single precision"),
            [(Phlox, "lval_to_lval.lsl")] = (6, "float temporaries are not narrowed to single precision"),
            [(Phlox, "quaternions.lsl")] = (5, "rotation maths in single precision; Mono works in double"),
            [(Phlox, "for.lsl")] = (1, "compile: comma-separated expressions in a for() header"),
            [(Phlox, "conformance2.lsl")] = (1, "compile: a bare expression statement such as `l + 1;`"),
            [(Phlox, "conformance2_yield.lsl")] = (1, "compile: a bare expression statement such as `l + 1;`"),
            [(Phlox, "conformance1.lsl")] = (1, "compile: a float literal too big for a float (2.0e+99999)"),
            [(Phlox, "ares_type.lsl")] = (1, "keys and strings mixed up inside lists"),
            [(Phlox, "concat.lsl")] = (1, "runs out of memory where SL's 64 KB is enough"),
            [(Phlox, "list_operations.lsl")] = (5, "llList2* convert types SL does not (key->integer, string->vector...)"),
            [(Phlox, "float_div_by_zero_var.lsl")] = (1, "float division by zero gives Infinity, not Math Error"),
            [(Phlox, "float_div_by_zero_k.lsl")] = (1, "float division by zero gives Infinity, not Math Error"),
            [(Phlox, "float_div_by_zero_k_rev.lsl")] = (1, "float division by zero gives Infinity, not Math Error"),
            [(Phlox, "vector_div_by_zero_k.lsl")] = (1, "vector division by zero gives Infinity, not Math Error"),
            [(Phlox, "vector_div_by_zero_var.lsl")] = (1, "vector division by zero gives Infinity, not Math Error"),
            [(Phlox, "zero_vector_div_by_zero.lsl")] = (1, "vector division by zero gives NaN, not Math Error"),
            [(Phlox, "inf_div_inf.lsl")] = (1, "inf/inf gives NaN, not Math Error"),
            // YEngine
            [(YEngine, "cast.lsl")] = (2, "(integer) of Inf gives 2147483647 and of NaN 0, not -2147483648"),
            [(YEngine, "quaternions.lsl")] = (5, "vector * rotation wrong for a non-unit rotation; results differ from Mono in the last digits"),
            [(YEngine, "conformance1.lsl")] = (2, "posinf/neginf equality"),
            [(YEngine, "conformance2.lsl")] = (5, "(float)\"5.0a\" is 0; if(k) on an invalid key is TRUE; a zero rotation literal gets s = 1; -0.0 in list text"),
            [(YEngine, "conformance2_yield.lsl")] = (5, "(float)\"5.0a\" is 0; if(k) on an invalid key is TRUE; a zero rotation literal gets s = 1; -0.0 in list text"),
            [(YEngine, "float_precision.lsl")] = (1, "compile: a float literal with no decimal point (1e20)"),
            [(YEngine, "ares_type.lsl")] = (1, "compile: refuses a constant 1/0, which SL only fails at run time"),
            [(YEngine, "mul_assign_error.lsl")] = (1, "integer *= float runs instead of failing"),
            [(YEngine, "list_operations.lsl")] = (6, "llList2* convert types SL does not; llList2String float digits; llListReplaceList edge case"),
        };

    [Theory]
    [MemberData(nameof(Runs))]
    public void Script(string engine, string file)
    {
        var c = Cases[file];
        string source = Adapt(File.ReadAllText(Path.Combine(FixtureDir, file)));
        var run = engine == Phlox ? RunPhlox(source) : RunYEngine(source);
        _out.WriteLine($"{engine} {file}: printed [{string.Join(" | ", run.Printed.Select(Short))}]");
        if (run.Errors.Count > 0) _out.WriteLine("errors: " + string.Join(" | ", run.Errors));

        var problems = Problems(engine, file, c, run);
        string report = $"{engine} {file}: {problems.Count} problem(s)\n" + string.Join("\n", problems);
        if (KnownDifferences.TryGetValue((engine, file), out var known))
        {
            _out.WriteLine($"known difference ({known.Problems}): {known.Why}\n{report}");
            Assert.True(problems.Count == known.Problems, problems.Count < known.Problems
                ? $"{engine} {file} now shows {problems.Count} problem(s), baselined at {known.Problems}: lower the KnownDifferences entry (remove it at 0).\n{report}"
                : $"{engine} {file} shows more problems than its baseline of {known.Problems} ({known.Why}).\n{report}");
            return;
        }
        Assert.True(problems.Count == 0, report);
    }

    /// <summary>Every way a run differs from what Linden's harness expects, one line each.</summary>
    private static List<string> Problems(string engine, string file, Case c, Run run)
    {
        var problems = new List<string>();
        if (c.ExpectError)
        {
            if (run.Errors.Count == 0)
                problems.Add($"ran without the error Linden expects; it printed [{string.Join(" | ", run.Printed.Select(Short))}]");
            return problems;
        }
        if (run.Errors.Count > 0)
        {
            problems.Add("error: " + Short(string.Join(" | ", run.Errors)));
            return problems;
        }
        problems.AddRange(run.Printed.Where(p => p.Contains("FAILED", StringComparison.Ordinal)).Select(p => "check " + Short(p)));
        if (problems.Count > 0 || c.IgnoreOutput) return problems;

        if (c.AresStyle)
        {
            if (!(run.Printed.Count > 0 && run.Printed[^1] == "Test succeeded" &&
                  run.Printed.Take(run.Printed.Count - 1).All(p => p == "yield")))
                problems.Add($"[{string.Join(" | ", run.Printed.Select(Short))}]");
            return problems;
        }

        var expect = c.Expect ?? Array.Empty<string>();
        for (int i = 0; i < Math.Max(expect.Length, run.Printed.Count); i++)
        {
            string want = i < expect.Length ? expect[i] : null;
            string got = i < run.Printed.Count ? run.Printed[i] : null;
            if (want == null) { problems.Add($"#{i}: extra [{Short(got)}]"); continue; }
            if (got == null) { problems.Add($"#{i}: missing, want [{Short(want[1..])}]"); continue; }
            if (!Matches(want, got)) problems.Add($"#{i}: got [{Short(got)}] want [{Short(want[1..])}]");
        }
        return problems;
    }

    private static bool Matches(string want, string got)
    {
        string w = want[1..];
        if (got == w) return true;
        if (want[0] != '~') return false;
        return double.TryParse(got, NumberStyles.Float, CultureInfo.InvariantCulture, out double g)
               && double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out double e)
               && Math.Abs(g - e) <= 1e-6 * Math.Max(1, Math.Abs(e));
    }

    private static string Short(string s) => s == null ? "null" : s.Length <= 120 ? s : s[..60] + "...(" + s.Length + " chars)..." + s[^30..];

    // ── Adapting a script to an engine with no print() ──────────────────────────────────

    /// <summary>One line, so an error's line number is the fixture's plus one (two on YEngine, after its header). Says a value on channel 7 (channel 0 is slowed after 11 lines by OpenSim's LSL_Api) in pieces of 200
    /// characters (under the 1023-byte chat limit even at 4 bytes each).</summary>
    private const string Sink =
        "lslconf_p(string s) { integer n = llStringLength(s); integer i = 0; string tag = \"P|\"; " +
        "do { llSay(7, tag + llGetSubString(s, i, i + 199)); tag = \"C|\"; i += 200; } while (i < n); }\n";

    internal static string Adapt(string src)
    {
        src = src.Replace("llOwnerSay((string)(0/0));", ";");
        src = Regex.Replace(src, @"\bllOwnerSay\s*\(", "lslconf_p(");
        var sb = new StringBuilder();
        int pos = 0;
        foreach (Match m in Regex.Matches(src, @"(?<![A-Za-z0-9_])print\s*\("))
        {
            if (m.Index < pos || InStringOrComment(src, m.Index)) continue;
            int open = m.Index + m.Length - 1;
            int close = MatchingParen(src, open);
            sb.Append(src, pos, m.Index - pos);
            sb.Append("lslconf_p((string)(").Append(src, open + 1, close - open - 1).Append("))");
            pos = close + 1;
        }
        sb.Append(src, pos, src.Length - pos);
        return Sink + sb;
    }

    private static int MatchingParen(string s, int open)
    {
        int depth = 0;
        for (int i = open; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch == '"') { i++; while (i < s.Length && s[i] != '"') { if (s[i] == '\\') i++; i++; } continue; }
            if (ch == '(') depth++;
            else if (ch == ')' && --depth == 0) return i;
        }
        throw new InvalidOperationException("unbalanced print( at " + open);
    }

    private static bool InStringOrComment(string s, int at)
    {
        bool inStr = false;
        for (int i = 0; i < at; i++)
        {
            char ch = s[i];
            if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
            if (ch == '"') inStr = true;
            else if (ch == '/' && i + 1 < s.Length && s[i + 1] == '/') { int nl = s.IndexOf('\n', i); if (nl < 0 || nl >= at) return true; i = nl; }
            else if (ch == '/' && i + 1 < s.Length && s[i + 1] == '*') { int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal); if (end < 0 || end >= at) return true; i = end + 1; }
        }
        return inStr;
    }

    // ── Running ──────────────────────────────────────────────────────────────────────────

    private sealed class Run
    {
        public readonly List<string> Printed = new();
        public readonly List<string> Errors = new();
    }

    private static Run Collect(SchedulerHarness h, Run run)
    {
        foreach (var (ch, msg) in h.SaidOn)
        {
            if (ch == DebugChannel) run.Errors.Add(msg);
            else if (ch == 7 && msg.StartsWith("P|", StringComparison.Ordinal)) run.Printed.Add(msg[2..]);
            else if (ch == 7 && msg.StartsWith("C|", StringComparison.Ordinal) && run.Printed.Count > 0) run.Printed[^1] += msg[2..];
        }
        return run;
    }

    private static Run RunPhlox(string source)
    {
        var run = new Run();
        var compiled = PhloxCompiler.CompileTo(source, out var listener);
        if (compiled == null || listener.HasErrors())
        {
            run.Errors.Add("compile: " + (listener.HasErrors() ? listener.Report : "no script produced"));
            return run;
        }
        using var h = new SchedulerHarness();
        var item = h.RezScript(source);
        // Loaded, then state_entry (and any state it moves to) has run when the schedulers have nothing left to do.
        h.PumpUntil(() => h.RunStateOf(item) is not "(no interpreter)", TimeSpan.FromSeconds(60));
        h.PumpUntilIdle(TimeSpan.FromSeconds(60), quietRounds: 50);
        h.PumpFor(TimeSpan.FromMilliseconds(200));
        return Collect(h, run);
    }

    private static Run RunYEngine(string source)
    {
        var run = new Run();
        using var h = new SchedulerHarness(withYEngine: true);
        var part = h.Prim;
        var item = TaskInventoryHelpers.AddScript(h.Scene.AssetService, part, UUID.Random(), UUID.Random(), "yscript", "//YEngine:\n" + source);
        part.Inventory.CreateScriptInstance(item.ItemID, 0, false, h.YEngine.ScriptEngineName, 1);
        var errors = h.YEngine.GetScriptErrors(item.ItemID);
        if (errors.Count > 0)
        {
            run.Errors.Add("compile: " + string.Join(" | ", errors.Cast<object>()));
            return run;
        }
        part.ParentGroup.ResumeScripts();
        // YEngine runs on its own threads: wait until nothing new has been said for a second and a half.
        var cap = DateTime.UtcNow.AddSeconds(60);
        int last = -1; var quietSince = DateTime.UtcNow;
        while (DateTime.UtcNow < cap)
        {
            h.PumpOnce();
            int n = h.SaidOn.Count;
            if (n != last) { last = n; quietSince = DateTime.UtcNow; }
            else if ((DateTime.UtcNow - quietSince).TotalMilliseconds > 1500) break;
            Thread.Sleep(20);
        }
        return Collect(h, run);
    }

    private static string FixtureDir =>
        Path.Combine(Path.GetDirectoryName(typeof(LindenLslConformanceTests).Assembly.Location)!, "Fixtures", "LindenConformance");
}
