using System;
using System.IO;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.Freeterm.Toolbox;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>Creates an SSH key pair and saves it as OpenSSH/PEM, PuTTY .ppk and public key files.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class KeyGenForm : ToolForm
    {
        private readonly ComboBox _type = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        private readonly TextBox _comment = new() { Text = Environment.UserName + "@" + Environment.MachineName };
        private readonly TextBox _public = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
        private readonly Label _fingerprint = new() { AutoSize = true, Tag = "muted" };
        private readonly Button _generate, _savePrivate, _savePpk, _savePublic, _copy;
        private GeneratedSshKey _key;

        private static readonly (string Name, SshKeyType Type)[] Types =
        {
            ("Ed25519", SshKeyType.Ed25519), ("RSA 4096", SshKeyType.Rsa4096), ("RSA 3072", SshKeyType.Rsa3072), ("RSA 2048", SshKeyType.Rsa2048),
            ("ECDSA P-256", SshKeyType.EcdsaP256), ("ECDSA P-384", SshKeyType.EcdsaP384), ("ECDSA P-521", SshKeyType.EcdsaP521),
        };

        public KeyGenForm() : base(FreetermStrings.ToolKeyGen, 640, 400)
        {
            foreach ((string name, _) in Types) _type.Items.Add(name);
            _type.SelectedIndex = 0;

            _generate = MakeButton(FreetermStrings.KeyGenGenerate, Generate, primary: true);
            _savePrivate = MakeButton(FreetermStrings.KeyGenSavePrivate, () => SaveText(_key.PrivateKey, "id_" + SuggestedName(), string.Empty));
            _savePpk = MakeButton(FreetermStrings.KeyGenSavePpk, () => SaveText(_key.PuttyKey, "id_" + SuggestedName() + ".ppk", "PuTTY (*.ppk)|*.ppk"));
            _savePublic = MakeButton(FreetermStrings.KeyGenSavePublic, () => SaveText(_key.PublicKey + "\n", "id_" + SuggestedName() + ".pub", string.Empty));
            _copy = MakeButton(FreetermStrings.KeyGenCopyPublic, () => Clipboard.SetText(_key.PublicKey));

            Panel publicPanel = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 8) };
            publicPanel.Controls.Add(_public);

            Controls.Add(publicPanel);
            Controls.Add(MakeBar(DockStyle.Top, MakeLabel(FreetermStrings.KeyGenPublicLabel, muted: true)));
            Controls.Add(MakeFieldGrid((FreetermStrings.KeyGenType, _type), (FreetermStrings.KeyGenComment, _comment)));
            Controls.Add(MakeBar(DockStyle.Bottom, _generate, _savePrivate, _savePpk, _savePublic, _copy));
            Controls.Add(MakeBar(DockStyle.Bottom, _fingerprint));
            _fingerprint.Text = FreetermStrings.KeyGenHint;
            UpdateButtons();
        }

        private string SuggestedName() => Types[_type.SelectedIndex].Type switch
        {
            SshKeyType.Ed25519 => "ed25519",
            SshKeyType.Rsa2048 or SshKeyType.Rsa3072 or SshKeyType.Rsa4096 => "rsa",
            _ => "ecdsa",
        };

        private void UpdateButtons()
        {
            foreach (Button button in new[] { _savePrivate, _savePpk, _savePublic, _copy }) button.Enabled = _key != null;
        }

        private void Generate()
        {
            SshKeyType type = Types[_type.SelectedIndex].Type;
            string comment = _comment.Text;
            _generate.Enabled = false;
            _fingerprint.Text = FreetermStrings.ToolWorking;
            Task.Run(() =>
            {
                GeneratedSshKey key = null;
                Exception error = null;
                try { key = SshKeyGenerator.Generate(type, comment); }
                catch (Exception ex) { error = ex; }
                Ui(() =>
                {
                    _generate.Enabled = true;
                    if (error != null)
                    {
                        _fingerprint.Text = string.Empty;
                        ShowError(error);
                        return;
                    }

                    _key = key;
                    _public.Text = key.PublicKey;
                    _fingerprint.Text = key.Fingerprint;
                    UpdateButtons();
                });
            });
        }

        private void SaveText(string text, string suggestedName, string filter)
        {
            using SaveFileDialog dialog = new() { FileName = suggestedName, OverwritePrompt = true };
            if (filter.Length > 0) dialog.Filter = filter;
            string sshFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
            if (Directory.Exists(sshFolder)) dialog.InitialDirectory = sshFolder;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(dialog.FileName, text, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
        }
    }
}
