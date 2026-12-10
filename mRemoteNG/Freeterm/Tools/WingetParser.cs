using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace mRemoteNG.Freeterm.Toolbox
{
    public sealed record WingetPackage(string Name, string Id, string Version, string Source);

    /// <summary>
    /// Reads the table printed by <c>winget search</c> and <c>winget list</c>. The column titles
    /// are translated by Windows, so columns are found by position: name, id and version are
    /// the first three, the source is the last.
    /// </summary>
    public static partial class WingetParser
    {
        [GeneratedRegex(@"\S+(?: \S+)*")]
        private static partial Regex ColumnTitle();

        [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]*$")]
        private static partial Regex SafeId();

        public static List<WingetPackage> Parse(string output)
        {
            List<WingetPackage> packages = new();
            // The progress spinner is drawn with carriage returns: what counts is what follows the last one.
            List<string> lines = (output ?? string.Empty).Split('\n')
                .Select(line => line.TrimEnd('\r')).Select(line => line[(line.LastIndexOf('\r') + 1)..]).ToList();

            int rule = lines.FindIndex(line => line.Length >= 10 && line.All(c => c == '-'));
            if (rule < 1) return packages;
            List<int> starts = ColumnTitle().Matches(lines[rule - 1]).Select(match => match.Index).ToList();
            if (starts.Count < 3) return packages;

            for (int i = rule + 1; i < lines.Count; i++)
            {
                string line = lines[i];
                if (line.Length <= starts[2]) continue;
                string Cell(int column)
                {
                    int from = starts[column];
                    if (from >= line.Length) return string.Empty;
                    int to = column + 1 < starts.Count ? Math.Min(starts[column + 1], line.Length) : line.Length;
                    return line[from..to].Trim();
                }

                string id = Cell(1);
                if (!IsSafeId(id)) continue; // a truncated id ("…") or a footer line
                packages.Add(new WingetPackage(Cell(0), id, Cell(2), starts.Count > 3 ? Cell(starts.Count - 1) : string.Empty));
            }

            return packages;
        }

        /// <summary>True when an id can be handed to winget on a command line as it is.</summary>
        public static bool IsSafeId(string id) => !string.IsNullOrEmpty(id) && id.Length <= 200 && SafeId().IsMatch(id);
    }
}
