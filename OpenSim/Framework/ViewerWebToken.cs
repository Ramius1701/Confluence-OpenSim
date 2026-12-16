/*
 * Copyright (c) Contributors, http://opensimulator.org/
 * See CONTRIBUTORS.TXT for a full list of copyright holders.
 *
 * Redistribution and use in source and binary forms, with or without
 * modification, are permitted provided that the following conditions are met:
 *     * Redistributions of source code must retain the above copyright
 *       notice, this list of conditions and the following disclaimer.
 *     * Redistributions in binary form must reproduce the above copyright
 *       notice, this list of conditions and the following disclaimer in the
 *       documentation and/or other materials provided with the distribution.
 *     * Neither the name of the OpenSimulator Project nor the
 *       names of its contributors may be used to endorse or promote products
 *       derived from this software without specific prior written permission.
 *
 * THIS SOFTWARE IS PROVIDED BY THE DEVELOPERS ``AS IS'' AND ANY
 * EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
 * WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
 * DISCLAIMED. IN NO EVENT SHALL THE CONTRIBUTORS BE LIABLE FOR ANY
 * DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
 * (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
 * LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
 * ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
 * (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
 * SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
 */

using System;
using System.Security.Cryptography;
using OpenMetaverse;

namespace OpenSim.Framework
{
    /// <summary>
    /// The token the login server gives the viewer as "search_token". Viewers put it into the
    /// search URL ([AUTH_TOKEN]), so the website can sign the resident in inside the viewer's
    /// own browser without a password.
    ///
    /// The token is the agent ID, the login session ID and an HMAC of both, keyed with a random
    /// secret that lives only in this process. Login and the website must therefore run in the
    /// same Robust process; tokens issued before a Robust restart stop working (the resident
    /// relogs, or signs in on the page). The website also checks that the session is still live,
    /// so a token is worthless once the resident logs out.
    /// </summary>
    public static class ViewerWebToken
    {
        private static readonly byte[] s_key = RandomNumberGenerator.GetBytes(32);
        private const int MacBytes = 16;

        public static string Issue(UUID agentId, UUID sessionId)
        {
            byte[] ids = Ids(agentId, sessionId);
            return Convert.ToHexString(ids).ToLowerInvariant() + Convert.ToHexString(Mac(ids)).ToLowerInvariant();
        }

        public static bool TryRead(string token, out UUID agentId, out UUID sessionId)
        {
            agentId = UUID.Zero;
            sessionId = UUID.Zero;
            if (string.IsNullOrEmpty(token) || token.Length != (32 + MacBytes) * 2)
                return false;

            byte[] raw;
            try
            {
                raw = Convert.FromHexString(token);
            }
            catch (FormatException)
            {
                return false;
            }

            byte[] ids = new byte[32];
            Array.Copy(raw, 0, ids, 0, 32);
            byte[] mac = new byte[MacBytes];
            Array.Copy(raw, 32, mac, 0, MacBytes);
            if (!CryptographicOperations.FixedTimeEquals(mac, Mac(ids)))
                return false;

            agentId = new UUID(ids, 0);
            sessionId = new UUID(ids, 16);
            return true;
        }

        private static byte[] Ids(UUID agentId, UUID sessionId)
        {
            byte[] ids = new byte[32];
            agentId.ToBytes(ids, 0);
            sessionId.ToBytes(ids, 16);
            return ids;
        }

        private static byte[] Mac(byte[] ids)
        {
            byte[] full = HMACSHA256.HashData(s_key, ids);
            byte[] mac = new byte[MacBytes];
            Array.Copy(full, mac, MacBytes);
            return mac;
        }
    }
}
