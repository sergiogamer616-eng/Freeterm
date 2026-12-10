using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace mRemoteNG.Freeterm.Terminal
{
    /// <summary>A stretch of a line to draw in a palette colour.</summary>
    public readonly record struct HighlightSpan(int Start, int Length, int Color);

    /// <summary>
    /// Finds the words worth a colour in a line of terminal output: errors, warnings, information,
    /// successes, and network addresses. It only reports where they are; the text is never changed.
    /// </summary>
    public static class OutputHighlighter
    {
        public const int ErrorColor = 9, WarningColor = 11, InfoColor = 12, SuccessColor = 10, AddressColor = 13;

        private const string Octet = @"(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)";

        // One pass over the line; the group that matched tells the colour. Addresses come first so
        // that a MAC or an IP is never cut by a word rule.
        private static readonly Regex Pattern = new(
            @"(?<mac>(?<![0-9A-Fa-f:-])(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}(?![0-9A-Fa-f:-]))" +
            @"|(?<ip>(?<![\w.])" + Octet + @"(?:\." + Octet + @"){3}(?:/\d{1,2})?(?![\w]|\.\d))" +
            @"|(?<error>\b(?:errors?|fail(?:ed|ure|ures|s)?|fatal|critical|denied|refused|unreachable|panic|exception|false)\b)" +
            @"|(?<warning>\b(?:warnings?|warn|deprecated|timeout|timed out)\b)" +
            @"|(?<info>\b(?:info|information|notice|note)\b)" +
            @"|(?<success>\b(?:ok|success(?:ful|fully)?|succeeded|passed|done|true|enabled)\b)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

        private static readonly (string Group, int Color)[] Groups =
        {
            ("mac", AddressColor), ("ip", AddressColor), ("error", ErrorColor),
            ("warning", WarningColor), ("info", InfoColor), ("success", SuccessColor),
        };

        /// <summary>The spans of a line, in order and without overlaps. An empty list for most lines.</summary>
        public static IReadOnlyList<HighlightSpan> Find(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return Array.Empty<HighlightSpan>();
            List<HighlightSpan> spans = null;
            try
            {
                for (Match match = Pattern.Match(line); match.Success; match = match.NextMatch())
                {
                    foreach ((string group, int color) in Groups)
                    {
                        if (!match.Groups[group].Success) continue;
                        (spans ??= new List<HighlightSpan>()).Add(new HighlightSpan(match.Index, match.Length, color));
                        break;
                    }
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // A line that takes too long to examine is simply shown without colours.
                return Array.Empty<HighlightSpan>();
            }

            return (IReadOnlyList<HighlightSpan>)spans ?? Array.Empty<HighlightSpan>();
        }

        /// <summary>
        /// The colour of each column of a line, or null when the line has nothing to highlight.
        /// <see cref="TerminalColors.Default"/> marks the columns left alone.
        /// </summary>
        public static int[] ColorsFor(string line)
        {
            IReadOnlyList<HighlightSpan> spans = Find(line);
            if (spans.Count == 0) return null;
            int[] colors = new int[line.Length];
            Array.Fill(colors, TerminalColors.Default);
            foreach (HighlightSpan span in spans)
                for (int i = span.Start; i < span.Start + span.Length && i < colors.Length; i++) colors[i] = span.Color;
            return colors;
        }
    }
}
