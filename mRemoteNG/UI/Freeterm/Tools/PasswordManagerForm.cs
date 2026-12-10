using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Freeterm;
using mRemoteNG.Freeterm.Passwords;
using mRemoteNG.Tree.Root;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>
    /// The saved passwords of the sessions file: which sessions have one, forgetting them, exporting
    /// them, the policy for new ones and the master password. Passwords are only shown or exported
    /// after the master password has been typed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class PasswordManagerForm : ToolForm
    {
        private const string Hidden = "••••••••";

        private readonly ListView _list = new();
        private readonly Label _warning = new() { Dock = DockStyle.Top, AutoSize = false, Height = 44, Padding = new Padding(12, 8, 12, 0) };
        private readonly Label _masterState = new() { AutoSize = true, Margin = new Padding(0, 6, 8, 0) };
        private readonly ComboBox _policy = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, AccessibleName = FreetermStrings.PasswordPolicy };
        private readonly Button _show, _delete, _deleteAll, _export, _setMaster, _removeMaster;
        private List<SavedPassword> _entries = new();
        private bool _revealed;

        public PasswordManagerForm() : base(FreetermStrings.PasswordManager, 860, 460)
        {
            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.BorderStyle = BorderStyle.None;
            _list.Columns.Add(FreetermStrings.Session, 250);
            _list.Columns.Add(FreetermStrings.ToolColProtocol, 90);
            _list.Columns.Add(FreetermStrings.Username, 150);
            _list.Columns.Add(FreetermStrings.Host, 190);
            _list.Columns.Add(FreetermStrings.Password, 150);
            _list.SelectedIndexChanged += (_, _) => UpdateButtons();

            _show = MakeButton(FreetermStrings.PasswordsShow, ToggleShow, primary: true);
            _delete = MakeButton(FreetermStrings.PasswordsDelete, DeleteSelected);
            _deleteAll = MakeButton(FreetermStrings.PasswordsDeleteAll, DeleteAll);
            _export = MakeButton(FreetermStrings.PasswordsExport, Export);
            _setMaster = MakeButton(FreetermStrings.MasterSet, SetOrChangeMaster);
            _removeMaster = MakeButton(FreetermStrings.MasterRemove, RemoveMaster);

            _policy.Items.AddRange(new object[] { FreetermStrings.PolicyAsk, FreetermStrings.PolicyAlways, FreetermStrings.PolicyNever });
            _policy.SelectedIndex = (int)FreetermSettings.Current.PasswordPolicy;
            _policy.SelectedIndexChanged += (_, _) => SavePolicy();

            Controls.Add(_list);
            Controls.Add(MakeBar(DockStyle.Top, _show, _delete, _deleteAll, _export));
            Controls.Add(_warning);
            Controls.Add(MakeBar(DockStyle.Bottom, _masterState, _setMaster, _removeMaster));
            Controls.Add(MakeBar(DockStyle.Bottom, MakeLabel(FreetermStrings.PasswordPolicy), _policy, MakeButton(FreetermStrings.Close, Close)));
            Reload();
        }

        private static RootNodeInfo Root() =>
            Runtime.ConnectionsService.ConnectionTreeModel?.RootNodes.OfType<RootNodeInfo>().FirstOrDefault(root => root is not RootPuttySessionsNodeInfo);

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _warning.ForeColor = Palette.Danger;
        }

        private void Reload()
        {
            RootNodeInfo root = Root();
            _entries = PasswordVault.List(Runtime.ConnectionsService.ConnectionTreeModel?.RootNodes);
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (SavedPassword entry in _entries)
            {
                ListViewItem item = new(new[] { entry.Path, entry.Protocol, entry.Username, entry.Host, _revealed ? entry.Connection.Password : Hidden }) { Tag = entry };
                _list.Items.Add(item);
            }

            _list.EndUpdate();

            bool master = PasswordVault.HasMaster(root);
            _warning.Text = FreetermStrings.PasswordsNoMasterWarning;
            _warning.Visible = !master && _entries.Count > 0;
            _masterState.Text = master ? FreetermStrings.MasterIsSet : FreetermStrings.MasterNotSet;
            _setMaster.Text = master ? FreetermStrings.MasterChange : FreetermStrings.MasterSet;
            _removeMaster.Visible = master;
            _show.Text = _revealed ? FreetermStrings.PasswordsHide : FreetermStrings.PasswordsShow;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            _delete.Enabled = _list.SelectedItems.Count > 0;
            _deleteAll.Enabled = _show.Enabled = _export.Enabled = _entries.Count > 0;
            _setMaster.Enabled = Root() != null;
        }

        private void SavePolicy()
        {
            FreetermSettings.Current.PasswordPolicy = (PasswordSavePolicy)_policy.SelectedIndex;
            try { FreetermSettings.Current.Save(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError(ex); }
        }

        /// <summary>
        /// The gate in front of showing and exporting: the master password has to be typed. Without
        /// one there is nothing to check against, so nothing is shown and defining it is offered.
        /// </summary>
        private bool Unlock()
        {
            RootNodeInfo root = Root();
            if (!PasswordVault.HasMaster(root))
            {
                DialogResult answer = MessageBox.Show(this, FreetermStrings.PasswordsNeedMaster, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer == DialogResult.Yes && root != null) SetOrChangeMaster();
                return false;
            }

            using MasterPasswordDialog dialog = new(MasterPasswordMode.Verify, root);
            return dialog.ShowDialog(this) == DialogResult.OK;
        }

        private void ToggleShow()
        {
            if (!_revealed && !Unlock()) return;
            _revealed = !_revealed;
            Reload();
        }

        private void DeleteSelected()
        {
            List<SavedPassword> selected = _list.SelectedItems.Cast<ListViewItem>().Select(item => (SavedPassword)item.Tag).ToList();
            if (selected.Count == 0) return;
            string question = string.Format(FreetermStrings.PasswordsDeleteConfirm, selected.Count);
            if (MessageBox.Show(this, question, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            Forget(selected);
        }

        private void DeleteAll()
        {
            if (_entries.Count == 0) return;
            string question = string.Format(FreetermStrings.PasswordsDeleteAllConfirm, _entries.Count);
            if (MessageBox.Show(this, question, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            Forget(_entries);
        }

        private void Forget(List<SavedPassword> entries)
        {
            int cleared = PasswordVault.Clear(entries);
            Runtime.ConnectionsService.SaveConnectionsAsync();
            Runtime.MessageCollector.AddMessage(Messages.MessageClass.InformationMsg, $"Freeterm passwords: {cleared} saved password(s) removed.", true);
            Reload();
        }

        private void Export()
        {
            if (_entries.Count == 0 || !Unlock()) return;
            if (MessageBox.Show(this, FreetermStrings.PasswordsExportWarning, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            using SaveFileDialog dialog = new() { Filter = "CSV (*.csv)|*.csv", FileName = "freeterm-passwords.csv", OverwritePrompt = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(dialog.FileName, PasswordVault.ToCsv(_entries), new UTF8Encoding(true));
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.InformationMsg, $"Freeterm passwords: {_entries.Count} entries exported.", true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ShowError(ex);
            }
        }

        private void SetOrChangeMaster()
        {
            RootNodeInfo root = Root();
            if (root == null) return;
            MasterPasswordMode mode = PasswordVault.HasMaster(root) ? MasterPasswordMode.Change : MasterPasswordMode.Set;
            using MasterPasswordDialog dialog = new(mode, root);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            PasswordVault.SetMaster(root, dialog.NewPassword);
            Runtime.ConnectionsService.SaveConnectionsAsync();
            Runtime.MessageCollector.AddMessage(Messages.MessageClass.InformationMsg, "Freeterm passwords: master password set.", true);
            _revealed = false;
            Reload();
        }

        private void RemoveMaster()
        {
            RootNodeInfo root = Root();
            if (!PasswordVault.HasMaster(root)) return;
            using (MasterPasswordDialog dialog = new(MasterPasswordMode.Verify, root))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
            }

            if (MessageBox.Show(this, FreetermStrings.MasterRemoveConfirm, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            PasswordVault.RemoveMaster(root);
            Runtime.ConnectionsService.SaveConnectionsAsync();
            Runtime.MessageCollector.AddMessage(Messages.MessageClass.InformationMsg, "Freeterm passwords: master password removed.", true);
            _revealed = false;
            Reload();
        }
    }
}
