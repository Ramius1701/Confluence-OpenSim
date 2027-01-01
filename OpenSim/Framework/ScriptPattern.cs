/* [Confluence] The bounds on repeats (ScriptPatternRules) are from Halcyon 10.1.1,
 * src/Halcyon.Region/Framework/Scenes/ScriptPatternRules.cs:
 * Copyright (c) InWorldz Halcyon Developers. All rights reserved.
 *
 * Redistribution and use in source and binary forms, with or without
 * modification, are permitted provided that the following conditions are met:
 *     * Redistributions of source code must retain the above copyright
 *       notice, this list of conditions and the following disclaimer.
 *     * Redistributions in binary form must reproduce the above copyright
 *       notice, this list of conditions and the following disclaimer in the
 *       documentation and/or other materials provided with the distribution.
 *     * Neither the name of the copyright holder nor the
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
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace OpenSim.Framework
{
    /// <summary>
    /// A regular expression that a script supplies. A bad one can go on for minutes, and several scripts wait for it
    /// meanwhile, so one call has about a quarter of a second. What takes longer, or is refused beforehand because .NET would
    /// not stop it in time, throws <see cref="RegexMatchTimeoutException"/> with a message for the script's owner. A
    /// pattern that is no regular expression throws <see cref="ArgumentException"/>, as Regex does.
    /// </summary>
    public sealed class ScriptPattern
    {
        /// <summary>For one match, and for all the matches of one call together.</summary>
        public static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(250);

        /// <summary>Making an expression has no time limit of its own, and takes longer with its length.</summary>
        public const int MaxLength = 4096;

        private readonly Regex m_regex;
        private readonly long m_weight;

        public ScriptPattern(string pattern)
        {
            if (pattern is not null && pattern.Length > MaxLength)
                throw new RegexMatchTimeoutException($"the regular expression is longer than {MaxLength} characters");
            m_regex = new Regex(pattern, RegexOptions.None, Limit);
            if (ScriptPatternRules.RepeatsTooMuch(pattern))
                throw new RegexMatchTimeoutException("the regular expression repeats too much");
            m_weight = ScriptPatternRules.Weight(pattern);
        }

        public bool IsMatch(string text)
        {
            CheckText(text);
            try { return m_regex.IsMatch(text); }
            catch (RegexMatchTimeoutException) { throw TookTooLong(); }
        }

        /// <summary>All matches from <paramref name="start"/> on.</summary>
        public List<Match> Matches(string text, int start)
        {
            CheckText(text);
            List<Match> found = new();
            long started = Stopwatch.GetTimestamp();
            try
            {
                for (Match match = m_regex.Match(text, start); match.Success; match = match.NextMatch())
                {
                    found.Add(match);
                    CheckTime(started);
                }
            }
            catch (RegexMatchTimeoutException) { throw TookTooLong(); }
            return found;
        }

        /// <summary>As Regex.Replace: at most <paramref name="count"/> matches from <paramref name="start"/> on, all if it is -1.</summary>
        public string Replace(string text, string replacement, int count, int start)
        {
            CheckText(text);
            long started = Stopwatch.GetTimestamp();
            try
            {
                return m_regex.Replace(text, match =>
                {
                    CheckTime(started);
                    return match.Result(replacement);
                }, count, start);
            }
            catch (RegexMatchTimeoutException) { throw TookTooLong(); }
        }

        private void CheckText(string text)
        {
            if (text is not null && ScriptPatternRules.TooHeavyFor(m_weight, text.Length))
                throw new RegexMatchTimeoutException("the regular expression repeats too much for a text this long");
        }

        private static void CheckTime(long started)
        {
            if (Stopwatch.GetElapsedTime(started) > Limit)
                throw TookTooLong();
        }

        private static RegexMatchTimeoutException TookTooLong() => new("the regular expression took too long");
    }

    /// <summary>
    /// What is refused whatever the limits of length and time: counted repeats that multiply to too much, and a repeating
    /// expression against a text too long for it. .NET does not look at the clock while a counted group goes round without
    /// consuming anything, so a match's time limit does not hold such a pattern: <c>(?:(?:a?b?){1000}){100000}</c> runs for
    /// seconds and takes gigabytes against one letter.
    /// </summary>
    public static class ScriptPatternRules
    {
        /// <summary>
        /// The most the least counts of a pattern's counted repeats may multiply to. Halcyon measured about 0.2 s and 260 MB
        /// for the costliest pattern of 2,048 characters it found at this figure; the cost grows with it.
        /// </summary>
        public const int MaxRepeatProduct = 1000;

        /// <summary>
        /// The most a pattern's weight (<see cref="Weight"/>) times the length of a text may be. Within the cap on counted
        /// repeats the work .NET does between two looks at the clock, and the memory it takes, still grow with the length of
        /// the text when the expression repeats anything but one certain character. Halcyon measured about 0.26 s and 260 MB.
        /// </summary>
        public const long MaxWeightTimesTextLength = 4_500_000;

        /// <summary>
        /// Whether the least counts of the <c>{n}</c>, <c>{n,}</c> and <c>{n,m}</c>, multiplied together, are over
        /// <see cref="MaxRepeatProduct"/>. A count directly after what is certainly one character that consumes text is left
        /// out, since a match of those reads the clock. Every other one is multiplied in, nested or not: counting too much
        /// is safe.
        /// </summary>
        public static bool RepeatsTooMuch(string expression)
        {
            return CountProduct(expression) > MaxRepeatProduct;
        }

        /// <summary>
        /// Zero when the expression repeats nothing but single certain characters, however long it is; otherwise the product
        /// of its counts times its length. In doubt a <c>*</c>, <c>+</c>, <c>?</c> or <c>{</c> counts as a repeat.
        /// </summary>
        public static long Weight(string expression)
        {
            for (int i = 1; i < expression.Length; i++)
            {
                // Not a repeat of anything: the "(?" of a group, the mark after a quantifier, or a literal after one.
                if ("*+?{".IndexOf(expression[i]) < 0 || expression[i - 1] == '(' || "*+?}".IndexOf(expression[i - 1]) >= 0
                    || FollowsOneCharacter(expression, i))
                    continue;
                return Math.Min(CountProduct(expression), MaxRepeatProduct + 1) * expression.Length;
            }
            return 0;
        }

        public static bool TooHeavyFor(long weight, int textLength)
        {
            return weight * Math.Max(textLength, 1) > MaxWeightTimesTextLength;
        }

        private static long CountProduct(string expression)
        {
            long product = 1;
            for (int i = 0; i < expression.Length; i++)
            {
                if (expression[i] != '{' || FollowsOneCharacter(expression, i) || !TryReadCount(expression, i + 1, out long least))
                    continue;
                product *= Math.Max(least, 1);
                if (product > MaxRepeatProduct)
                    return MaxRepeatProduct + 1;
            }
            return product;
        }

        private static bool TryReadCount(string expression, int i, out long least)
        {
            least = 0;
            int digits = i;
            for (; i < expression.Length && char.IsAsciiDigit(expression[i]); i++)
                least = Math.Min(least * 10 + (expression[i] - '0'), MaxRepeatProduct + 1);
            if (i == digits || i == expression.Length)
                return false;
            if (expression[i] == ',')
            {
                i++;
                while (i < expression.Length && char.IsAsciiDigit(expression[i]))
                    i++;
            }
            return i < expression.Length && expression[i] == '}';
        }

        /// <summary>
        /// Whether what stands before the brace is certainly one character that consumes text: a <c>]</c>, a <c>.</c>, an
        /// ASCII letter with no backslash before it, or <c>\d \D \w \W \s \S</c>.
        /// </summary>
        private static bool FollowsOneCharacter(string expression, int brace)
        {
            if (brace == 0)
                return false;
            char before = expression[brace - 1];
            if (before == ']' || before == '.')
                return true;
            if (!char.IsAsciiLetter(before))
                return false;
            bool escaped = brace >= 2 && expression[brace - 2] == '\\';
            return !escaped || "dDwWsS".IndexOf(before) >= 0;
        }
    }
}
