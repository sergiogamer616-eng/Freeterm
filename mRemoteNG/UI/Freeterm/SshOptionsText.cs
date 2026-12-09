using System;
using System.Collections.Generic;
using System.Text;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// The SSH options of a session as the session dialog shows them: three common switches
    /// lifted out of the free-text PuTTY argument string, and whatever else it contains.
    /// </summary>
    public sealed class SshOptionsText
    {
        public bool X11Forwarding { get; set; }
        public bool Compression { get; set; }
        public string PrivateKeyPath { get; set; } = string.Empty;
        public string Extra { get; set; } = string.Empty;

        /// <summary>Splits a PuTTY argument string into the known switches and the rest.</summary>
        public static SshOptionsText Parse(string options)
        {
            SshOptionsText result = new();
            List<string> rest = new();
            List<string> tokens = Tokenize(options ?? string.Empty);

            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i];
                switch (token)
                {
                    case "-X":
                        result.X11Forwarding = true;
                        break;
                    case "-C":
                        result.Compression = true;
                        break;
                    case "-i" when i + 1 < tokens.Count && result.PrivateKeyPath.Length == 0:
                        result.PrivateKeyPath = tokens[++i];
                        break;
                    default:
                        rest.Add(Quote(token));
                        break;
                }
            }

            result.Extra = string.Join(" ", rest);
            return result;
        }

        /// <summary>Builds the PuTTY argument string back from the dialog's fields.</summary>
        public override string ToString()
        {
            List<string> parts = new();
            if (X11Forwarding) parts.Add("-X");
            if (Compression) parts.Add("-C");
            string key = (PrivateKeyPath ?? string.Empty).Trim().Trim('"');
            if (key.Length > 0) parts.Add("-i " + Quote(key));
            string extra = (Extra ?? string.Empty).Trim();
            if (extra.Length > 0) parts.Add(extra);
            return string.Join(" ", parts);
        }

        private static string Quote(string token) =>
            token.Length == 0 || token.IndexOf(' ') >= 0 ? "\"" + token + "\"" : token;

        // Whitespace separates tokens; double quotes group a token that contains spaces.
        private static List<string> Tokenize(string text)
        {
            List<string> tokens = new();
            StringBuilder current = new();
            bool quoted = false;
            bool any = false;

            foreach (char c in text)
            {
                if (c == '"')
                {
                    quoted = !quoted;
                    any = true;
                }
                else if (char.IsWhiteSpace(c) && !quoted)
                {
                    if (any) tokens.Add(current.ToString());
                    current.Clear();
                    any = false;
                }
                else
                {
                    current.Append(c);
                    any = true;
                }
            }

            if (any) tokens.Add(current.ToString());
            return tokens;
        }
    }
}
