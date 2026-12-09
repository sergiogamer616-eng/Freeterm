using System;
using System.IO;
using System.Runtime.Versioning;
using mRemoteNG.App;
using mRemoteNG.App.Info;
using mRemoteNG.Messages;
using mRemoteNG.UI.Freeterm;

namespace mRemoteNG.Freeterm
{
    /// <summary>Prepares a session's SSH options for the embedded terminal just before it starts.</summary>
    [SupportedOSPlatform("windows")]
    public static class SshKeyOptions
    {
        /// <summary>
        /// Replaces a private key that is not a .ppk with its converted copy. If the key cannot
        /// be converted the options are returned unchanged and the reason is shown to the user.
        /// </summary>
        public static string WithUsableKey(string sshOptions)
        {
            if (string.IsNullOrWhiteSpace(sshOptions)) return sshOptions;

            SshOptionsText options = SshOptionsText.Parse(sshOptions);
            string keyPath = Environment.ExpandEnvironmentVariables((options.PrivateKeyPath ?? string.Empty).Trim());
            if (keyPath.Length == 0) return sshOptions;

            try
            {
                if (!File.Exists(keyPath))
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, $"SSH private key not found: {keyPath}");
                    return sshOptions;
                }

                PpkKeyCache cache = new(Path.Combine(SettingsFileInfo.SettingsPath ?? Path.GetTempPath(), "ConvertedKeys"));
                string usable = cache.GetPpkFor(keyPath);
                if (string.Equals(usable, options.PrivateKeyPath, StringComparison.OrdinalIgnoreCase)) return sshOptions;

                options.PrivateKeyPath = usable;
                return options.ToString();
            }
            catch (KeyConversionException ex)
            {
                string reason = ex.Problem == KeyConversionProblem.PassphraseProtected
                    ? "it is protected with a passphrase, which is not supported yet. Convert it to .ppk with PuTTYgen, or use a key without passphrase."
                    : ex.Message;
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, $"The SSH private key {keyPath} could not be used: {reason}");
                return sshOptions;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, $"The SSH private key {keyPath} could not be read: {ex.Message}");
                return sshOptions;
            }
        }
    }
}
