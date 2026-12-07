/* Copyright (c) Contributors, http://opensimulator.org/ (BSD-3-Clause, see LICENSE.txt).
 * The three sample payloads are opensim-master's (OpenSim/Region/Framework/Scenes/Tests/KeyframeMotionSerializationTests.cs,
 * d3fa3d3b44); that NUnit fixture is not built here, so its checks run here with Confluence's KFM1 case added.
 */

using System;
using System.IO;
using OpenSim.Region.Framework.Scenes;
using Xunit;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// KeyframeMotion data arrives in object XML from other regions, hypergrid visitors and OARs, so it is read without
/// BinaryFormatter. Three formats must load: opensim-master's format 1 ("KFM" + byte 1), the old BinaryFormatter data
/// (decoded by NrbfReader, nothing instantiated), and Confluence's own KFM1 ("KFM1" + uint 1), written from 2026-08-08
/// until the 2026-12-08 merge. All three are saved again as format 1.
/// </summary>
public class KeyframeMotionFormatTests
{
    private const string LegacyNrbf =
            "AAEAAAD/////AQAAAAAAAAAMAgAAAE9PcGVuU2ltLlJlZ2lvbi5GcmFtZXdvcmssIFZlcnNpb249MC45LjMuMSwgQ3VsdHVy" +
            "ZT1uZXV0cmFsLCBQdWJsaWNLZXlUb2tlbj1udWxsDAMAAABJT3Blbk1ldGF2ZXJzZVR5cGVzLCBWZXJzaW9uPTAuMC4wLjAs" +
            "IEN1bHR1cmU9bmV1dHJhbCwgUHVibGljS2V5VG9rZW49bnVsbAUBAAAALk9wZW5TaW0uUmVnaW9uLkZyYW1ld29yay5TY2Vu" +
            "ZXMuS2V5ZnJhbWVNb3Rpb24LAAAAFG1fc2VyaWFsaXplZFBvc2l0aW9uDm1fYmFzZVBvc2l0aW9uDm1fYmFzZVJvdGF0aW9u" +
            "Dm1fY3VycmVudEZyYW1lCG1fZnJhbWVzC21fa2V5ZnJhbWVzBm1fbW9kZQZtX2RhdGEJbV9ydW5uaW5nDG1faXRlcmF0aW9u" +
            "cwttX3NraXBMb29wcwQEBAQDBAQEAAAAFU9wZW5NZXRhdmVyc2UuVmVjdG9yMwMAAAAVT3Blbk1ldGF2ZXJzZS5WZWN0b3Iz" +
            "AwAAABhPcGVuTWV0YXZlcnNlLlF1YXRlcm5pb24DAAAAN09wZW5TaW0uUmVnaW9uLkZyYW1ld29yay5TY2VuZXMuS2V5ZnJh" +
            "bWVNb3Rpb24rS2V5ZnJhbWUCAAAArQFTeXN0ZW0uQ29sbGVjdGlvbnMuR2VuZXJpYy5MaXN0YDFbW09wZW5TaW0uUmVnaW9u" +
            "LkZyYW1ld29yay5TY2VuZXMuS2V5ZnJhbWVNb3Rpb24rS2V5ZnJhbWUsIE9wZW5TaW0uUmVnaW9uLkZyYW1ld29yaywgVmVy" +
            "c2lvbj0wLjkuMy4xLCBDdWx0dXJlPW5ldXRyYWwsIFB1YmxpY0tleVRva2VuPW51bGxdXTlPcGVuU2ltLlJlZ2lvbi5GcmFt" +
            "ZXdvcmsuU2NlbmVzLktleWZyYW1lTW90aW9uK0tleWZyYW1lW10CAAAAN09wZW5TaW0uUmVnaW9uLkZyYW1ld29yay5TY2Vu" +
            "ZXMuS2V5ZnJhbWVNb3Rpb24rUGxheU1vZGUCAAAAOU9wZW5TaW0uUmVnaW9uLkZyYW1ld29yay5TY2VuZXMuS2V5ZnJhbWVN" +
            "b3Rpb24rRGF0YUZvcm1hdAIAAAABCAgCAAAABfz///8VT3Blbk1ldGF2ZXJzZS5WZWN0b3IzAwAAAAFYAVkBWgAAAAsLCwMA" +
            "AAAAAAFDAAD+QgAA0EEB+/////z///8AAABDAAAAQwAAyEEF+v///xhPcGVuTWV0YXZlcnNlLlF1YXRlcm5pb24EAAAAAVgB" +
            "WQFaAVcAAAAACwsLCwMAAAAAAAAAAAAAABXvwz5eg2w/Bfn///83T3BlblNpbS5SZWdpb24uRnJhbWV3b3JrLlNjZW5lcy5L" +
            "ZXlmcmFtZU1vdGlvbitLZXlmcmFtZQcAAAAIUG9zaXRpb24IUm90YXRpb24NU3RhcnRSb3RhdGlvbgZUaW1lTVMJVGltZVRv" +
            "dGFsD0FuZ3VsYXJWZWxvY2l0eQ1TdGFydFBvc2l0aW9uAwQEAAAEBHVTeXN0ZW0uTnVsbGFibGVgMVtbT3Blbk1ldGF2ZXJz" +
            "ZS5WZWN0b3IzLCBPcGVuTWV0YXZlcnNlVHlwZXMsIFZlcnNpb249MC4wLjAuMCwgQ3VsdHVyZT1uZXV0cmFsLCBQdWJsaWNL" +
            "ZXlUb2tlbj1udWxsXV0YT3Blbk1ldGF2ZXJzZS5RdWF0ZXJuaW9uAwAAABhPcGVuTWV0YXZlcnNlLlF1YXRlcm5pb24DAAAA" +
            "CAgVT3Blbk1ldGF2ZXJzZS5WZWN0b3IzAwAAABVPcGVuTWV0YXZlcnNlLlZlY3RvcjMDAAAAAgAAAAoB+P////r///8AAAAA" +
            "Fe/DPgAAAABeg2w/Aff////6////AAAAAAAAAADzBDU/8wQ1P/QBAADuAgAAAfb////8////AAAAAAAAAAAAAAAAAfX////8" +
            "////AIABQwAA/EIAAOJBCQwAAAAJDQAAAAXy////N09wZW5TaW0uUmVnaW9uLkZyYW1ld29yay5TY2VuZXMuS2V5ZnJhbWVN" +
            "b3Rpb24rUGxheU1vZGUBAAAAB3ZhbHVlX18ACAIAAAADAAAABfH///85T3BlblNpbS5SZWdpb24uRnJhbWV3b3JrLlNjZW5l" +
            "cy5LZXlmcmFtZU1vdGlvbitEYXRhRm9ybWF0AQAAAAd2YWx1ZV9fAAgCAAAAAwAAAAEHAAAAAwAAAAQMAAAArQFTeXN0ZW0u" +
            "Q29sbGVjdGlvbnMuR2VuZXJpYy5MaXN0YDFbW09wZW5TaW0uUmVnaW9uLkZyYW1ld29yay5TY2VuZXMuS2V5ZnJhbWVNb3Rp" +
            "b24rS2V5ZnJhbWUsIE9wZW5TaW0uUmVnaW9uLkZyYW1ld29yaywgVmVyc2lvbj0wLjkuMy4xLCBDdWx0dXJlPW5ldXRyYWws" +
            "IFB1YmxpY0tleVRva2VuPW51bGxdXQMAAAAGX2l0ZW1zBV9zaXplCF92ZXJzaW9uBAAAOU9wZW5TaW0uUmVnaW9uLkZyYW1l" +
            "d29yay5TY2VuZXMuS2V5ZnJhbWVNb3Rpb24rS2V5ZnJhbWVbXQIAAAAICAkQAAAAAgAAAAIAAAAHDQAAAAABAAAAAwAAAAQ3" +
            "T3BlblNpbS5SZWdpb24uRnJhbWV3b3JrLlNjZW5lcy5LZXlmcmFtZU1vdGlvbitLZXlmcmFtZQIAAAAB7/////n///8B7v//" +
            "//z///8AAMA/AAAAwAAAUEAB7f////r///8AAAAAAAAAAPMENT/zBDU/Aez////6////AAAAAAAAAAAAAAAAAACAP9AHAADQ" +
            "BwAAAev////8////AAAAAAAAAAAAAAA/Aer////8////AAAAQwAAAEMAAMhBAen////5////CgHo////+v///wAAAAAV78M+" +
            "AAAAAF6DbD8B5/////r///8AAAAAAAAAAPMENT/zBDU/9AEAAO4CAAAB5v////z///8AAAAAAAAAAAAAAAAB5f////z///8A" +
            "gAFDAAD8QgAA4kEB5P////n///8B4/////z///8AAMC/AAAAQAAAUMAKAeL////6////AAAAAAAAAAAAAAAAAAAAAOgDAADo" +
            "AwAAAeH////8////AAAAAAAAAAAAAAAAAeD////8////AAAAAAAAAAAAAAAABxAAAAAAAQAAAAQAAAAEN09wZW5TaW0uUmVn" +
            "aW9uLkZyYW1ld29yay5TY2VuZXMuS2V5ZnJhbWVNb3Rpb24rS2V5ZnJhbWUCAAAAAd/////5////CgHe////+v///wAAAAAV" +
            "78M+AAAAAF6DbD8B3f////r///8AAAAAAAAAAPMENT/zBDU/9AEAAO4CAAAB3P////z///8AAAAAAAAAAAAAAAAB2/////z/" +
            "//8AgAFDAAD8QgAA4kEB2v////n///8B2f////z///8AAMC/AAAAQAAAUMAKAdj////6////AAAAAAAAAAAAAAAAAAAAAOgD" +
            "AADoAwAAAdf////8////AAAAAAAAAAAAAAAAAdb////8////AAAAAAAAAAAAAAAAAdX////5////CgoB1P////r///8AAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAB0/////z///8AAAAAAAAAAAAAAAAB0v////z///8AAAAAAAAAAAAAAAAB0f////n///8K" +
            "CgHQ////+v///wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAHP/////P///wAAAAAAAAAAAAAAAAHO/////P///wAAAAAAAAAA" +
            "AAAAAAs=";

        // The same motion in the current format, as written by Serialize().
    private const string Format1 =
            "S0ZNAQAAAUMAAP5CAADQQQAAAEMAAABDAADIQQAAAAAAAAAAFe/DPl6DbD8CAAAAABXvwz4AAAAAXoNsPwAAAAAAAAAA8wQ1" +
            "P/MENT/0AQAA7gIAAAAAAAAAAAAAAAAAAACAAUMAAPxCAADiQQIAAAACAAAAABXvwz4AAAAAXoNsPwAAAAAAAAAA8wQ1P/ME" +
            "NT/0AQAA7gIAAAAAAAAAAAAAAAAAAACAAUMAAPxCAADiQQEAAMC/AAAAQAAAUMAAAAAAAAAAAAAAAAAAAAAA6AMAAOgDAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADAAAAAwAAwD8AAADAAABQQAAAAAAAAAAA8wQ1P/MENT8AAAAAAAAAAAAAAAAAAIA/" +
            "0AcAANAHAAAAAAAAAAAAAAAAAD8AAABDAAAAQwAAyEECAAAAABXvwz4AAAAAXoNsPwAAAAAAAAAA8wQ1P/MENT/0AQAA7gIA" +
            "AAAAAAAAAAAAAAAAAACAAUMAAPxCAADiQQEAAMC/AAAAQAAAUMAAAAAAAAAAAAAAAAAAAAAA6AMAAOgDAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAADAAAAAwAAAAEHAAAAAwAAAA==";

        // A BinaryFormatter payload of a foreign [Serializable] type whose deserialization
        // constructor runs code. The old FromData() would construct it before the cast failed.
    private const string ForeignTypePayload =
            "AAEAAAD/////AQAAAAAAAAAMAgAAAEBiZmhhcm5lc3MsIFZlcnNpb249MS4wLjAuMCwgQ3VsdHVyZT1uZXV0cmFsLCBQdWJs" +
            "aWNLZXlUb2tlbj1udWxsBQEAAAAMTWFya2VyR2FkZ2V0AQAAAAFwAQIAAAAGAwAAAAF4Cw==";

    [Fact]
    public void LegacyBinaryFormatterDataIsDecodedAndSavedAsFormat1()
    {
        KeyframeMotion m = KeyframeMotion.FromData(null, Convert.FromBase64String(LegacyNrbf));
        Assert.NotNull(m);
        Assert.Equal(KeyframeMotion.DataFormat.Translation | KeyframeMotion.DataFormat.Rotation, m.Data);
        Assert.Equal(Format1, Convert.ToBase64String(m.Serialize()));
    }

    [Fact]
    public void Format1RoundTrips()
    {
        KeyframeMotion m = KeyframeMotion.FromData(null, Convert.FromBase64String(Format1));
        Assert.NotNull(m);
        Assert.Equal(Format1, Convert.ToBase64String(m.Serialize()));
    }

    [Fact]
    public void AForeignTypeIsRefused()
        => Assert.Null(KeyframeMotion.FromData(null, Convert.FromBase64String(ForeignTypePayload)));

    [Fact]
    public void ConfluenceKfm1IsDecodedAndSavedAsFormat1()
    {
        byte[] kfm1 = ToConfluenceKfm1(Convert.FromBase64String(Format1));
        KeyframeMotion m = KeyframeMotion.FromData(null, kfm1);
        Assert.NotNull(m);
        Assert.Equal(Format1, Convert.ToBase64String(m.Serialize()));
    }

    [Fact]
    public void EveryTruncationOfEitherFormatIsRefused()
    {
        byte[] f1 = Convert.FromBase64String(Format1);
        byte[] kfm1 = ToConfluenceKfm1(f1);
        foreach (byte[] good in new[] { f1, kfm1 })
            for (int len = 1; len < good.Length; ++len)
                Assert.True(KeyframeMotion.FromData(null, good.AsSpan(0, len).ToArray()) is null, "length " + len);
    }

    [Fact]
    public void AnUnknownKfm1VersionIsRefused()
    {
        byte[] kfm1 = ToConfluenceKfm1(Convert.FromBase64String(Format1));
        kfm1[4] = 2;
        Assert.Null(KeyframeMotion.FromData(null, kfm1));
    }

    // Rewrites format 1 ("KFM" + byte 1, one flags byte per keyframe) as Confluence KFM1 ("KFM1" + uint 1, two bools).
    private static byte[] ToConfluenceKfm1(byte[] f1)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(new byte[] { (byte)'K', (byte)'F', (byte)'M', (byte)'1' });
        bw.Write(1u);
        int p = 4;
        void Copy(int n) { bw.Write(f1, p, n); p += n; }
        void Keyframe()
        {
            byte flags = f1[p++];
            bw.Write((flags & 1) != 0);
            if ((flags & 1) != 0) Copy(12);
            bw.Write((flags & 2) != 0);
            if ((flags & 2) != 0) Copy(16);
            Copy(16 + 4 + 4 + 12 + 12);
        }
        Copy(12 + 12 + 16);
        Keyframe();
        int frames = BitConverter.ToInt32(f1, p); Copy(4);
        for (int i = 0; i < frames; ++i) Keyframe();
        int keyframes = BitConverter.ToInt32(f1, p); Copy(4);
        for (int i = 0; i < keyframes; ++i) Keyframe();
        Copy(f1.Length - p);
        bw.Flush();
        return ms.ToArray();
    }
}
