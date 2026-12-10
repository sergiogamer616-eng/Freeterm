using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace mRemoteNG.Freeterm.Macros
{
    public enum MacroStepKind { Text, Key, Control, Wait }

    public enum MacroKey
    {
        Enter, Tab, Escape, Backspace, Delete, Insert, Up, Down, Left, Right, Home, End, PageUp, PageDown,
        F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    }

    /// <summary>One thing a macro does: type text, press a key, press Ctrl plus a letter, or wait.</summary>
    public readonly record struct MacroStep(MacroStepKind Kind, string Text = "", MacroKey Key = MacroKey.Enter, char Letter = '\0', int Milliseconds = 0)
    {
        public static MacroStep Type(string text) => new(MacroStepKind.Text, Text: text);
        public static MacroStep Press(MacroKey key) => new(MacroStepKind.Key, Key: key);
        public static MacroStep Ctrl(char letter) => new(MacroStepKind.Control, Letter: char.ToUpperInvariant(letter));
        public static MacroStep Pause(int milliseconds) => new(MacroStepKind.Wait, Milliseconds: milliseconds);
    }

    /// <summary>A named sequence of keystrokes, kept as editable text (see <see cref="MacroScript"/>).</summary>
    public sealed class Macro
    {
        public string Name { get; set; } = string.Empty;
        public string Script { get; set; } = string.Empty;
    }

    /// <summary>
    /// The text form of a macro. Plain characters are typed as they are; keys are written in
    /// braces: {ENTER}, {TAB}, {ESC}, {UP}, {F5}, {CTRL+C}, {WAIT 500}. A literal brace is doubled
    /// ("{{", "}}"). Line breaks in the text only make it readable and are not typed.
    /// </summary>
    public static class MacroScript
    {
        public const int MaxWaitMilliseconds = 60_000;

        private static readonly Dictionary<string, MacroKey> KeyNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ENTER"] = MacroKey.Enter, ["RETURN"] = MacroKey.Enter, ["TAB"] = MacroKey.Tab, ["ESC"] = MacroKey.Escape,
            ["ESCAPE"] = MacroKey.Escape, ["BACKSPACE"] = MacroKey.Backspace, ["BS"] = MacroKey.Backspace,
            ["DELETE"] = MacroKey.Delete, ["DEL"] = MacroKey.Delete, ["INSERT"] = MacroKey.Insert, ["INS"] = MacroKey.Insert,
            ["UP"] = MacroKey.Up, ["DOWN"] = MacroKey.Down, ["LEFT"] = MacroKey.Left, ["RIGHT"] = MacroKey.Right,
            ["HOME"] = MacroKey.Home, ["END"] = MacroKey.End, ["PGUP"] = MacroKey.PageUp, ["PAGEUP"] = MacroKey.PageUp,
            ["PGDN"] = MacroKey.PageDown, ["PAGEDOWN"] = MacroKey.PageDown,
        };

        private static readonly Dictionary<MacroKey, string> KeyTokens = new()
        {
            [MacroKey.Enter] = "ENTER", [MacroKey.Tab] = "TAB", [MacroKey.Escape] = "ESC", [MacroKey.Backspace] = "BACKSPACE",
            [MacroKey.Delete] = "DELETE", [MacroKey.Insert] = "INSERT", [MacroKey.Up] = "UP", [MacroKey.Down] = "DOWN",
            [MacroKey.Left] = "LEFT", [MacroKey.Right] = "RIGHT", [MacroKey.Home] = "HOME", [MacroKey.End] = "END",
            [MacroKey.PageUp] = "PGUP", [MacroKey.PageDown] = "PGDN",
        };

        /// <summary>Reads a script. An unknown or unfinished token is a <see cref="FormatException"/> that names it.</summary>
        public static List<MacroStep> Parse(string script)
        {
            List<MacroStep> steps = new();
            StringBuilder text = new();
            script ??= string.Empty;

            void FlushText()
            {
                if (text.Length == 0) return;
                steps.Add(MacroStep.Type(text.ToString()));
                text.Clear();
            }

            for (int i = 0; i < script.Length; i++)
            {
                char c = script[i];
                if (c is '\r' or '\n') continue;
                if (c == '}')
                {
                    if (i + 1 < script.Length && script[i + 1] == '}') i++;
                    text.Append('}');
                    continue;
                }

                if (c != '{')
                {
                    text.Append(c);
                    continue;
                }

                if (i + 1 < script.Length && script[i + 1] == '{')
                {
                    text.Append('{');
                    i++;
                    continue;
                }

                int close = script.IndexOf('}', i + 1);
                if (close < 0) throw new FormatException($"The token that starts at position {i + 1} is not closed with \"}}\".");
                string token = script.Substring(i + 1, close - i - 1).Trim();
                FlushText();
                steps.Add(ParseToken(token));
                i = close;
            }

            FlushText();
            return steps;
        }

        private static MacroStep ParseToken(string token)
        {
            if (KeyNames.TryGetValue(token, out MacroKey key)) return MacroStep.Press(key);

            if (token.Length is 2 or 3 && char.ToUpperInvariant(token[0]) == 'F' && int.TryParse(token.AsSpan(1), out int function) && function is >= 1 and <= 12)
                return MacroStep.Press(MacroKey.F1 + (function - 1));

            if (token.StartsWith("CTRL+", StringComparison.OrdinalIgnoreCase) && token.Length == 6)
            {
                char letter = char.ToUpperInvariant(token[5]);
                // Ctrl with one of these produces a control character (code minus 64).
                if (letter is >= '@' and <= '_') return MacroStep.Ctrl(letter);
            }

            if (token.StartsWith("WAIT", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(token.AsSpan(4).Trim(), out int milliseconds) && milliseconds is >= 0 and <= MaxWaitMilliseconds)
                return MacroStep.Pause(milliseconds);

            throw new FormatException($"\"{{{token}}}\" is not a known key.");
        }

        /// <summary>Writes steps as a script, starting a new line after each Enter so it reads like a list of commands.</summary>
        public static string Format(IEnumerable<MacroStep> steps)
        {
            StringBuilder script = new();
            foreach (MacroStep step in steps)
            {
                switch (step.Kind)
                {
                    case MacroStepKind.Text:
                        script.Append((step.Text ?? string.Empty).Replace("{", "{{").Replace("}", "}}"));
                        break;
                    case MacroStepKind.Key:
                        script.Append('{').Append(KeyTokens.TryGetValue(step.Key, out string name) ? name : step.Key.ToString().ToUpperInvariant()).Append('}');
                        if (step.Key == MacroKey.Enter) script.Append("\r\n");
                        break;
                    case MacroStepKind.Control:
                        script.Append("{CTRL+").Append(step.Letter).Append('}');
                        break;
                    case MacroStepKind.Wait:
                        script.Append("{WAIT ").Append(step.Milliseconds).Append('}');
                        break;
                }
            }

            return script.ToString();
        }
    }

    /// <summary>The saved macros, kept as a JSON file in the settings folder.</summary>
    public sealed class MacroStore
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
        private readonly string _path;

        public MacroStore(string path) => _path = path ?? throw new ArgumentNullException(nameof(path));

        public List<Macro> Load()
        {
            if (!File.Exists(_path)) return new List<Macro>();
            return JsonSerializer.Deserialize<List<Macro>>(File.ReadAllText(_path), Options) ?? new List<Macro>();
        }

        public void Save(IEnumerable<Macro> macros)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path)) ?? ".");
            string temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(macros.ToList(), Options));
            File.Move(temporary, _path, overwrite: true);
        }

        /// <summary>A name not used yet: "Macro", "Macro 2", "Macro 3"…</summary>
        public static string UniqueName(IEnumerable<Macro> macros, string wanted)
        {
            HashSet<string> taken = new(macros.Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
            wanted = string.IsNullOrWhiteSpace(wanted) ? "Macro" : wanted.Trim();
            if (!taken.Contains(wanted)) return wanted;
            for (int i = 2; ; i++)
            {
                string candidate = $"{wanted} {i}";
                if (!taken.Contains(candidate)) return candidate;
            }
        }
    }
}
