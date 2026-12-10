/* Copyright (c) 2026 Legion Builds
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/.
 */

using Xunit;

using OpenSim.Server.Base;

// [Confluence] Tranquillity #721 tests, ported (the login-connector case needs Tranquillity's server host, not ported).
namespace InWorldz.Phlox.Tests;

/// <summary>
/// A plugin is named "[arg@...]file.dll[:ClassName]", and the file may be a full Windows path. The names are only
/// text here, so these run the same on every platform.
/// </summary>
public class PluginNameTests
{
    [Theory]
    [InlineData(@"C:\dir\x.dll", @"C:\dir\x.dll", "")]
    [InlineData("C:/dir/x.dll", "C:/dir/x.dll", "")]
    [InlineData(@"C:\dir\x.dll:Class", @"C:\dir\x.dll", "Class")]
    [InlineData("/dir/x.dll", "/dir/x.dll", "")]
    [InlineData("/dir/x.dll:Class", "/dir/x.dll", "Class")]
    [InlineData("x.dll", "x.dll", "")]
    [InlineData("x.dll:Class", "x.dll", "Class")]
    public void APluginNameSplitsIntoFileAndClass(string name, string file, string className)
    {
        string dllName = name;

        string[] args = ServerUtils.SplitPluginName(ref dllName, out string actualClass);

        Assert.Equal((file, className), (dllName, actualClass));
        Assert.Empty(args);
    }

    [Theory]
    [InlineData(@"arg@C:\dir\x.dll", @"C:\dir\x.dll", "")]
    [InlineData(@"arg@C:\dir\x.dll:Class", @"C:\dir\x.dll", "Class")]
    [InlineData("arg@x.dll:Class", "x.dll", "Class")]
    public void ArgumentsInFrontOfThePluginNameAreReturnedSeparately(string name, string file, string className)
    {
        string dllName = name;

        string[] args = ServerUtils.SplitPluginName(ref dllName, out string actualClass);

        Assert.Equal((file, className), (dllName, actualClass));
        Assert.Equal(["arg"], args);
    }

}
