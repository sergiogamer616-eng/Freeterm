using System;
using System.Collections.Generic;

namespace mRemoteNG.Freeterm.Toolbox
{
    public enum DiffKind { Same, Removed, Added }

    public readonly record struct DiffLine(DiffKind Kind, string Text, int LeftNumber, int RightNumber);

    /// <summary>Line by line comparison of two texts (longest common subsequence).</summary>
    public static class LineDiff
    {
        /// <summary>Above this many cell comparisons the middle part is reported as replaced instead of aligned.</summary>
        private const long MaxCells = 25_000_000;

        public static string[] SplitLines(string text) =>
            (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        public static List<DiffLine> Compare(string left, string right) => Compare(SplitLines(left), SplitLines(right));

        public static List<DiffLine> Compare(IReadOnlyList<string> left, IReadOnlyList<string> right)
        {
            List<DiffLine> result = new();

            // Equal lines at both ends are the common case and cost nothing to skip.
            int start = 0;
            while (start < left.Count && start < right.Count && left[start] == right[start]) start++;
            int endLeft = left.Count, endRight = right.Count;
            while (endLeft > start && endRight > start && left[endLeft - 1] == right[endRight - 1]) { endLeft--; endRight--; }

            for (int i = 0; i < start; i++) result.Add(new DiffLine(DiffKind.Same, left[i], i + 1, i + 1));

            int n = endLeft - start, m = endRight - start;
            if ((long)n * m > MaxCells)
            {
                for (int i = 0; i < n; i++) result.Add(new DiffLine(DiffKind.Removed, left[start + i], start + i + 1, 0));
                for (int j = 0; j < m; j++) result.Add(new DiffLine(DiffKind.Added, right[start + j], 0, start + j + 1));
            }
            else
            {
                // lengths[i, j] = length of the common subsequence of left[i..] and right[j..].
                int[,] lengths = new int[n + 1, m + 1];
                for (int i = n - 1; i >= 0; i--)
                    for (int j = m - 1; j >= 0; j--)
                        lengths[i, j] = left[start + i] == right[start + j]
                            ? lengths[i + 1, j + 1] + 1
                            : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);

                int a = 0, b = 0;
                while (a < n && b < m)
                {
                    if (left[start + a] == right[start + b])
                    {
                        result.Add(new DiffLine(DiffKind.Same, left[start + a], start + a + 1, start + b + 1));
                        a++; b++;
                    }
                    else if (lengths[a + 1, b] >= lengths[a, b + 1])
                    {
                        result.Add(new DiffLine(DiffKind.Removed, left[start + a], start + a + 1, 0));
                        a++;
                    }
                    else
                    {
                        result.Add(new DiffLine(DiffKind.Added, right[start + b], 0, start + b + 1));
                        b++;
                    }
                }

                for (; a < n; a++) result.Add(new DiffLine(DiffKind.Removed, left[start + a], start + a + 1, 0));
                for (; b < m; b++) result.Add(new DiffLine(DiffKind.Added, right[start + b], 0, start + b + 1));
            }

            for (int i = 0; endLeft + i < left.Count; i++)
                result.Add(new DiffLine(DiffKind.Same, left[endLeft + i], endLeft + i + 1, endRight + i + 1));
            return result;
        }
    }
}
