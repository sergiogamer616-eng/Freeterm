using System;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Freeterm.Passwords;
using mRemoteNG.Tree.Root;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    internal enum MasterPasswordMode { Verify, Set, Change }

    /// <summary>Asks for the master password: to check it, to choose one, or to replace it.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class MasterPasswordDialog : ToolForm
    {
        private readonly MasterPasswordMode _mode;
        private readonly RootNodeInfo _root;
        private readonly TextBox _current = Secret(FreetermStrings.MasterCurrent);
        private readonly TextBox _new = Secret(FreetermStrings.MasterNew);
        private readonly TextBox _confirm = Secret(FreetermStrings.MasterConfirm);
        private readonly Label _error = new() { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(12, 0, 12, 0) };

        /// <summary>The password chosen in the "set" and "change" modes.</summary>
        public string NewPassword => _new.Text;

        public MasterPasswordDialog(MasterPasswordMode mode, RootNodeInfo root)
            : base(mode == MasterPasswordMode.Verify ? FreetermStrings.MasterVerifyTitle : FreetermStrings.MasterSetTitle, 460, mode == MasterPasswordMode.Verify ? 150 : 250)
        {
            _mode = mode;
            _root = root;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            Button ok = MakeButton(FreetermStrings.Ok, Accept, primary: true);
            Button cancel = MakeButton(FreetermStrings.Cancel, () => DialogResult = DialogResult.Cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.Add(MakeBar(DockStyle.Bottom, ok, cancel));
            Controls.Add(_error);
            if (mode != MasterPasswordMode.Verify)
            {
                Controls.Add(new Label
                {
                    Text = FreetermStrings.MasterForgetWarning, Dock = DockStyle.Top, AutoSize = false, Height = 52,
                    Padding = new Padding(12, 4, 12, 0), Tag = "muted",
                });
            }

            Controls.Add(mode switch
            {
                MasterPasswordMode.Verify => MakeFieldGrid((FreetermStrings.MasterCurrent, _current)),
                MasterPasswordMode.Set => MakeFieldGrid((FreetermStrings.MasterNew, _new), (FreetermStrings.MasterConfirm, _confirm)),
                _ => MakeFieldGrid((FreetermStrings.MasterCurrent, _current), (FreetermStrings.MasterNew, _new), (FreetermStrings.MasterConfirm, _confirm)),
            });
        }

        private static TextBox Secret(string name) => new() { UseSystemPasswordChar = true, AccessibleName = name };

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _error.ForeColor = Palette.Danger;
        }

        private void Accept()
        {
            if (_mode != MasterPasswordMode.Set && !PasswordVault.IsMaster(_root, _current.Text))
            {
                Fail(FreetermStrings.MasterWrong, _current);
                return;
            }

            if (_mode != MasterPasswordMode.Verify)
            {
                if (!PasswordVault.IsAcceptableMaster(_root, _new.Text))
                {
                    Fail(FreetermStrings.MasterEmpty, _new);
                    return;
                }

                if (_new.Text != _confirm.Text)
                {
                    Fail(FreetermStrings.MasterMismatch, _confirm);
                    return;
                }
            }

            DialogResult = DialogResult.OK;
        }

        private void Fail(string message, TextBox field)
        {
            _error.Text = message;
            field.SelectAll();
            field.Focus();
        }
    }
}
