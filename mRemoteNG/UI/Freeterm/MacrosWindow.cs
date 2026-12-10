using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.App.Info;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Freeterm.Macros;
using mRemoteNG.Themes;
using mRemoteNG.UI.Forms;
using mRemoteNG.UI.Freeterm.Toolbox;
using mRemoteNG.UI.Window;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// The macros panel: records what is typed in the active terminal, keeps the recordings
    /// and plays them back into whichever terminal is active.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class MacrosWindow : BaseWindow
    {
        private readonly Button _record = new();
        private readonly Button _stopPlay = new();
        private readonly ListView _list = new();
        private readonly Label _status = new();
        private readonly ContextMenuStrip _menu = new();
        private readonly System.Windows.Forms.Timer _tick = new() { Interval = 300 };
        private readonly MacroStore _store;
        private List<Macro> _macros = new();
        private MacroRecorder _recorder;
        private CancellationTokenSource _playing;
        private FreetermPalette _palette = FreetermPalette.Current();

        public MacrosWindow()
        {
            DockAreas = DockAreas.DockLeft | DockAreas.DockRight | DockAreas.DockBottom | DockAreas.Float;
            HideOnClose = true;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            SetFormText(FreetermStrings.Macros);
            try { Icon = Properties.Resources.mRemoteNG_Icon; } catch (Exception) { /* cosmetic */ }

            _store = new MacroStore(Path.Combine(SettingsFileInfo.SettingsPath ?? Path.GetTempPath(), "freeterm_macros.json"));
            try { _macros = _store.Load(); }
            catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Macros: the saved macros could not be read.", ex); }

            foreach (Button button in new[] { _record, _stopPlay })
            {
                button.Dock = DockStyle.Top;
                button.Height = 32;
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(8, 0, 8, 0);
            }

            SetRecordLabel(recording: false);
            _record.Click += (_, _) => ToggleRecording();
            _stopPlay.Text = "\u25A0  " + FreetermStrings.MacroStopPlaying;
            _stopPlay.AccessibleName = FreetermStrings.MacroStopPlaying;
            _stopPlay.Visible = false;
            _stopPlay.Click += (_, _) => _playing?.Cancel();

            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.HeaderStyle = ColumnHeaderStyle.None;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.MultiSelect = false;
            _list.BorderStyle = BorderStyle.None;
            _list.LabelEdit = true;
            _list.Columns.Add(FreetermStrings.Macros, 200);
            _list.Resize += (_, _) => { if (_list.Columns.Count > 0) _list.Columns[0].Width = Math.Max(60, _list.ClientSize.Width - 4); };
            _list.ItemActivate += (_, _) => PlaySelected();
            _list.AfterLabelEdit += List_AfterLabelEdit;
            _list.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.Handled = true; }
                else if (e.KeyCode == Keys.F2) { _list.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.BeginEdit(); e.Handled = true; }
            };

            _menu.Items.Add(FreetermStrings.MacroRun, null, (_, _) => PlaySelected());
            _menu.Items.Add(FreetermStrings.MacroEdit, null, (_, _) => EditSelected());
            _menu.Items.Add(FreetermStrings.SftpRename, null, (_, _) => _list.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.BeginEdit());
            _menu.Items.Add(FreetermStrings.SftpDelete, null, (_, _) => DeleteSelected());
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(FreetermStrings.MacroNew, null, (_, _) => NewMacro());
            _menu.Opening += (_, _) =>
            {
                bool selected = Selected != null;
                for (int i = 0; i < 4; i++) _menu.Items[i].Enabled = selected;
            };
            _list.ContextMenuStrip = _menu;

            _status.Dock = DockStyle.Bottom;
            _status.AutoSize = false;
            _status.Height = 54;
            _status.Padding = new Padding(8, 6, 8, 6);
            _status.Text = FreetermStrings.MacroHint;

            // Dock order: the last control added claims its edge first.
            Controls.Add(_list);
            Controls.Add(_stopPlay);
            Controls.Add(_record);
            Controls.Add(_status);

            _tick.Tick += (_, _) =>
            {
                if (_recorder is { IsRecording: true })
                    _status.Text = string.Format(FreetermStrings.MacroRecording, _recorder.KeyCount);
            };

            ApplyPanelTheme();
            ThemeManager.getInstance().ThemeChanged += ApplyPanelTheme;
            Fill();
        }

        private Macro Selected => _list.SelectedItems.Count == 1 ? _list.SelectedItems[0].Tag as Macro : null;

        private void ApplyPanelTheme()
        {
            _palette = FreetermPalette.Current();
            BackColor = _palette.Back;
            ForeColor = _palette.Text;
            _list.BackColor = _palette.Back;
            _list.ForeColor = _palette.Text;
            _status.BackColor = _palette.Surface;
            _status.ForeColor = _palette.Muted;
            _palette.StyleButton(_record, primary: _recorder != null);
            _palette.StyleButton(_stopPlay);
        }

        private void Fill()
        {
            Macro selected = Selected;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (Macro macro in _macros)
                _list.Items.Add(new ListViewItem(macro.Name) { Tag = macro, Selected = ReferenceEquals(macro, selected) });
            _list.EndUpdate();
        }

        private void Persist()
        {
            try { _store.Save(_macros); }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Macros: saving failed.", ex);
                _status.Text = string.Format(FreetermStrings.SftpFailed, ex.Message);
            }
        }

        /// <summary>The terminal of the active tab, or null when the active tab is not a PuTTY terminal.</summary>
        private static PuttyBase ActiveTerminal()
        {
            ConnectionInfo connection = FrmMain.Default.SelectedConnection;
            if (connection?.OpenConnections == null) return null;
            PuttyBase found = null;
            foreach (ProtocolBase protocol in connection.OpenConnections)
            {
                if (protocol is not PuttyBase putty || putty.PuttyHandle == IntPtr.Zero) continue;
                // The same session can be open in two tabs: the one on screen wins.
                if (putty.InterfaceControl is { Visible: true }) return putty;
                found = putty;
            }

            return found;
        }

        #region Recording

        // The symbol is decoration: screen readers and UI automation get the plain words.
        private void SetRecordLabel(bool recording)
        {
            string words = recording ? FreetermStrings.MacroStopRecording : FreetermStrings.MacroRecord;
            _record.Text = (recording ? "\u25A0  " : "\u25CF  ") + words;
            _record.AccessibleName = words;
        }

        private void ToggleRecording()
        {
            if (_recorder != null)
            {
                FinishRecording();
                return;
            }

            PuttyBase terminal = ActiveTerminal();
            if (terminal == null)
            {
                _status.Text = FreetermStrings.MacroNoTerminal;
                return;
            }

            try
            {
                _recorder = new MacroRecorder(terminal.PuttyHandle);
                _recorder.Start();
            }
            catch (Exception ex)
            {
                _recorder?.Dispose();
                _recorder = null;
                _status.Text = string.Format(FreetermStrings.SftpFailed, ex.Message);
                return;
            }

            SetRecordLabel(recording: true);
            _palette.StyleButton(_record, primary: true);
            _status.Text = string.Format(FreetermStrings.MacroRecording, 0);
            _tick.Start();
            // Hand the keyboard back to the terminal so typing can start at once.
            try { terminal.Focus(); }
            catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Macros: focusing the terminal failed.", ex); }
        }

        private void FinishRecording()
        {
            _tick.Stop();
            List<MacroStep> steps = _recorder.Stop();
            _recorder.Dispose();
            _recorder = null;
            SetRecordLabel(recording: false);
            _palette.StyleButton(_record);

            if (steps.Count == 0)
            {
                _status.Text = FreetermStrings.MacroNothingRecorded;
                return;
            }

            using FrmInputBox box = new(FreetermStrings.MacroSaveTitle, FreetermStrings.MacroNamePrompt, MacroStore.UniqueName(_macros, "Macro"));
            if (box.ShowDialog(FrmMain.Default) != DialogResult.OK)
            {
                _status.Text = FreetermStrings.MacroDiscarded;
                return;
            }

            Macro macro = new() { Name = MacroStore.UniqueName(_macros, box.returnValue), Script = MacroScript.Format(steps) };
            _macros.Add(macro);
            Persist();
            Fill();
            _status.Text = string.Format(FreetermStrings.MacroSaved, macro.Name);
        }

        #endregion

        #region Playing and editing

        private void PlaySelected()
        {
            Macro macro = Selected;
            if (macro == null || _playing != null || _recorder != null) return;

            PuttyBase terminal = ActiveTerminal();
            if (terminal == null)
            {
                _status.Text = FreetermStrings.MacroNoTerminal;
                return;
            }

            List<MacroStep> steps;
            try { steps = MacroScript.Parse(macro.Script); }
            catch (FormatException ex)
            {
                _status.Text = string.Format(FreetermStrings.SftpFailed, ex.Message);
                return;
            }

            IntPtr window = terminal.PuttyHandle;
            _playing = new CancellationTokenSource();
            CancellationToken cancel = _playing.Token;
            _stopPlay.Visible = true;
            _status.Text = string.Format(FreetermStrings.MacroPlaying, macro.Name);
            try { terminal.Focus(); } catch (Exception) { /* playing does not need the focus */ }

            Task.Run(() =>
            {
                string result;
                try
                {
                    MacroPlayer.Play(window, steps, cancel);
                    result = FreetermStrings.SftpDone;
                }
                catch (OperationCanceledException) { result = FreetermStrings.SftpCancelled; }
                catch (Exception ex) { result = string.Format(FreetermStrings.SftpFailed, ex.Message); }

                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        _playing?.Dispose();
                        _playing = null;
                        _stopPlay.Visible = false;
                        _status.Text = result;
                    }));
                }
                catch (InvalidOperationException) { /* the panel is gone */ }
            });
        }

        private void NewMacro()
        {
            Macro macro = new() { Name = MacroStore.UniqueName(_macros, "Macro") };
            using MacroEditDialog dialog = new(macro);
            if (dialog.ShowDialog(FrmMain.Default) != DialogResult.OK) return;
            macro.Name = MacroStore.UniqueName(_macros, macro.Name);
            _macros.Add(macro);
            Persist();
            Fill();
        }

        private void EditSelected()
        {
            Macro macro = Selected;
            if (macro == null) return;
            using MacroEditDialog dialog = new(macro);
            if (dialog.ShowDialog(FrmMain.Default) != DialogResult.OK) return;
            Persist();
            Fill();
        }

        private void DeleteSelected()
        {
            Macro macro = Selected;
            if (macro == null) return;
            string question = string.Format(FreetermStrings.MacroConfirmDelete, macro.Name);
            if (MessageBox.Show(FrmMain.Default, question, FreetermStrings.Macros, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            _macros.Remove(macro);
            Persist();
            Fill();
        }

        private void List_AfterLabelEdit(object sender, LabelEditEventArgs e)
        {
            if (e.Label == null) return;
            string name = e.Label.Trim();
            if (name.Length == 0 || _list.Items[e.Item].Tag is not Macro macro)
            {
                e.CancelEdit = true;
                return;
            }

            if (_macros.Any(other => !ReferenceEquals(other, macro) && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                e.CancelEdit = true;
                _status.Text = FreetermStrings.MacroNameTaken;
                return;
            }

            macro.Name = name;
            Persist();
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemeManager.getInstance().ThemeChanged -= ApplyPanelTheme;
                _tick.Dispose();
                _recorder?.Dispose();
                _playing?.Cancel();
                _menu.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Name and script of a macro, with the list of keys that can be written in braces.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class MacroEditDialog : ToolForm
    {
        private readonly Macro _macro;
        private readonly TextBox _name = new();
        private readonly TextBox _script = new()
        {
            Multiline = true, AcceptsReturn = true, AcceptsTab = false, WordWrap = false, ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill, Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point),
        };

        public MacroEditDialog(Macro macro) : base(FreetermStrings.MacroEdit, 620, 440)
        {
            _macro = macro;
            _name.Text = macro.Name;
            _script.Text = TextDocument.Normalize(macro.Script, "\r\n");

            Button ok = MakeButton(FreetermStrings.TunnelSave, Accept, primary: true);
            Button cancel = MakeButton(FreetermStrings.Cancel, () => DialogResult = DialogResult.Cancel);
            CancelButton = cancel;

            Panel scriptPanel = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 8) };
            scriptPanel.Controls.Add(_script);
            Label help = MakeLabel(FreetermStrings.MacroSyntax, muted: true);
            help.MaximumSize = new Size(590, 0);

            Controls.Add(scriptPanel);
            Controls.Add(MakeFieldGrid((FreetermStrings.SftpName, _name)));
            Controls.Add(MakeBar(DockStyle.Bottom, ok, cancel));
            Controls.Add(MakeBar(DockStyle.Bottom, help));
        }

        private void Accept()
        {
            string name = _name.Text.Trim();
            if (name.Length == 0)
            {
                ShowError(FreetermStrings.MacroNeedsName);
                return;
            }

            try { MacroScript.Parse(_script.Text); }
            catch (FormatException ex)
            {
                ShowError(ex.Message);
                return;
            }

            _macro.Name = name;
            _macro.Script = _script.Text;
            DialogResult = DialogResult.OK;
        }
    }
}
