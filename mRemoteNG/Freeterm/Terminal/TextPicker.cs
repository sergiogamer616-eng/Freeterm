using System;
using System.Text.RegularExpressions;

namespace mRemoteNG.Freeterm.Terminal
{
    /// <summary>
    /// Finds what the mouse means on a line of the terminal: the web address under it, the word a
    /// double click selects and the line a triple click selects. Columns count from zero and the
    /// last column of a span is part of it; a span whose end is before its start is empty.
    /// </summary>
    public static class TextPicker
    {
        private static readonly Regex Link = new(@"(?:https?://|www\.)[^\s<>""'`{}|\\^\[\]]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Characters that are part of a "word" besides letters and digits, so that paths, file
        // names, addresses and options are picked whole.
        private const string WordSymbols = "_-./~:@%+=\\$#";

        /// <summary>The web address that covers the column, or null. An address typed without "http" gets it.</summary>
        public static (int Start, int End, string Url)? LinkAt(string text, int column)
        {
            if (string.IsNullOrEmpty(text) || column < 0 || column >= text.Length) return null;
            foreach (Match match in Link.Matches(text))
            {
                // The full stop, comma or bracket that closes the sentence is not part of the address.
                string url = match.Value.TrimEnd('.', ',', ';', ':', '!', '?');
                while (url.EndsWith(')') && !Balanced(url)) url = url[..^1].TrimEnd('.', ',', ';', ':', '!', '?');
                int end = match.Index + url.Length - 1;
                if (column < match.Index || column > end) continue;
                if (url.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) url = "http://" + url;
                return Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                    ? (match.Index, end, url)
                    : null;
            }

            return null;
        }

        private static bool Balanced(string url)
        {
            int open = 0;
            foreach (char c in url)
            {
                if (c == '(') open++;
                else if (c == ')' && --open < 0) return false;
            }

            return true;
        }

        /// <summary>What a double click on the column selects: a web address, a word, or the single symbol under it.</summary>
        public static (int Start, int End) WordAt(string text, int column)
        {
            if (string.IsNullOrEmpty(text) || column < 0 || column >= text.Length || char.IsWhiteSpace(text[column])) return (0, -1);
            if (LinkAt(text, column) is { } link) return (link.Start, link.End);
            if (!IsWordChar(text[column])) return (column, column);

            int start = column, end = column;
            while (start > 0 && IsWordChar(text[start - 1])) start--;
            while (end < text.Length - 1 && IsWordChar(text[end + 1])) end++;
            // "done." and "error:" are the words "done" and "error", unless the click was on the mark itself.
            while (end > column && text[end] is '.' or ':') end--;
            return (start, end);
        }

        /// <summary>What a triple click selects: the line without the blank space at its end.</summary>
        public static (int Start, int End) LineSpan(string text) => (0, (text ?? string.Empty).TrimEnd().Length - 1);

        private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || WordSymbols.IndexOf(c) >= 0;
    }
}
