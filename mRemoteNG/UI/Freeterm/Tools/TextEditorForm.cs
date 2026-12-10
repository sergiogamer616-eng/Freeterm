using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>The text of a file as the editor shows it, with what is needed to write it back unchanged in form.</summary>
    internal sealed class TextDocument
    {
        public const int MaxBytes = 8 * 1024 * 1024;

        public string Text { get; init; } = string.Empty;
        public bool HasBom { get; init; }
        /// <summary>"\n" or "\r\n": the line ending found in the file, used again when saving.</summary>
        public string LineEnding { get; init; } = Environment.NewLine;

        public static TextDocument FromBytes(byte[] bytes)
        {
            if (bytes.Length > MaxBytes) throw new IOException("The file is larger than 8 MB.");
            if (bytes.Take(8000).Contains((byte)0)) throw new IOException("The file is not text.");
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            string ending = text.Contains("\r\n") ? "\r\n" : text.Contains('\n') ? "\n" : Environment.NewLine;
            return new TextDocument { Text = Normalize(text, "\r\n"), HasBom = bom, LineEnding = ending };
        }

        public byte[] ToBytes(string editedText)
        {
            byte[] body = new UTF8Encoding(false).GetBytes(Normalize(editedText, LineEnding));
            if (!HasBom) return body;
            byte[] withBom = new byte[body.Length + 3];
            withBom[0] = 0xEF; withBom[1] = 0xBB; withBom[2] = 0xBF;
            Buffer.BlockCopy(body, 0, withBom, 3, body.Length);
            return withBom;
        }

        internal static string Normalize(string text, string ending) =>
            (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", ending);
    }

    /// <summary>
    /// A plain text editor. Edits local files, and files handed over by the file panel, which
    /// supplies the function that writes the text back to the server.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class TextEditorForm : ToolForm
    {
        private readonly TextBox _text = new();
        private readonly Label _status = new() { AutoSize = true, Tag = "muted" };
        private readonly MenuStrip _menu = new();
        private readonly TextBox _find = new() { Width = 180 };
        private readonly FlowLayoutPanel _findBar;
        private TextDocument _document = new();
        private string _path;
        private string _remoteName;
        private Func<byte[], Task> _remoteSave;
        private bool _dirty;
        private bool _loading;
        private bool _saving;

        public TextEditorForm() : base(FreetermStrings.ToolTextEditor, 820, 600)
        {
            ShowInTaskbar = true;

            _text.Multiline = true;
            _text.AcceptsTab = true;
            _text.AcceptsReturn = true;
            _text.WordWrap = false;
            _text.ScrollBars = ScrollBars.Both;
            _text.MaxLength = 0;
            _text.Dock = DockStyle.Fill;
            _text.BorderStyle = BorderStyle.None;
            _text.Font = new Font("Consolas", 10.5F, FontStyle.Regular, GraphicsUnit.Point);
            _text.HideSelection = false;
            _text.TextChanged += (_, _) => { if (!_loading) { _dirty = true; UpdateTitle(); } };
            _text.KeyUp += (_, _) => UpdateStatus();
            _text.MouseUp += (_, _) => UpdateStatus();

            ToolStripMenuItem file = new(FreetermStrings.EditorFile);
            file.DropDownItems.Add(Item(FreetermStrings.EditorNew, Keys.Control | Keys.N, NewDocument));
            file.DropDownItems.Add(Item(FreetermStrings.EditorOpen, Keys.Control | Keys.O, OpenWithDialog));
            file.DropDownItems.Add(Item(FreetermStrings.EditorSave, Keys.Control | Keys.S, () => Save()));
            file.DropDownItems.Add(Item(FreetermStrings.EditorSaveAs, Keys.Control | Keys.Shift | Keys.S, () => SaveAs()));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item(FreetermStrings.Close, Keys.None, Close));

            ToolStripMenuItem edit = new(FreetermStrings.EditorEdit);
            edit.DropDownItems.Add(Item(FreetermStrings.EditorFind, Keys.Control | Keys.F, ShowFind));
            edit.DropDownItems.Add(Item(FreetermStrings.EditorFindNext, Keys.F3, FindNext));
            edit.DropDownItems.Add(Item(FreetermStrings.EditorSelectAll, Keys.Control | Keys.A, _text.SelectAll));
            ToolStripMenuItem wrap = Item(FreetermStrings.EditorWordWrap, Keys.None, null);
            wrap.CheckOnClick = true;
            wrap.CheckedChanged += (_, _) => _text.WordWrap = wrap.Checked;
            edit.DropDownItems.Add(wrap);

            _menu.Items.Add(file);
            _menu.Items.Add(edit);
            MainMenuStrip = _menu;

            _find.Margin = new Padding(0, 3, 8, 0);
            _find.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; FindNext(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; _findBar.Visible = false; _text.Focus(); }
            };
            _findBar = MakeBar(DockStyle.Top, MakeLabel(FreetermStrings.EditorFind), _find, MakeButton(FreetermStrings.EditorFindNext, FindNext));
            _findBar.Visible = false;

            Controls.Add(_text);
            Controls.Add(_findBar);
            Controls.Add(_menu);
            Controls.Add(MakeBar(DockStyle.Bottom, _status));
            UpdateTitle();
            UpdateStatus();
        }

        private static ToolStripMenuItem Item(string text, Keys shortcut, Action action)
        {
            ToolStripMenuItem item = new(text);
            if (shortcut != Keys.None) item.ShortcutKeys = shortcut;
            if (action != null) item.Click += (_, _) => action();
            return item;
        }

        /// <summary>Opens a local file in a new editor window.</summary>
        public static void OpenFile(string path, IWin32Window owner)
        {
            TextEditorForm editor = new();
            try
            {
                editor.LoadLocal(path);
                editor.Show(owner);
            }
            catch
            {
                editor.Dispose();
                throw;
            }
        }

        /// <summary>Opens text that lives somewhere else; <paramref name="save"/> writes the edited bytes back there.</summary>
        public static void OpenRemote(string name, byte[] content, Func<byte[], Task> save, IWin32Window owner)
        {
            TextEditorForm editor = new();
            try
            {
                editor._remoteName = name;
                editor._remoteSave = save;
                editor.SetDocument(TextDocument.FromBytes(content));
                editor.Show(owner);
            }
            catch
            {
                editor.Dispose();
                throw;
            }
        }

        private void LoadLocal(string path)
        {
            SetDocument(TextDocument.FromBytes(File.ReadAllBytes(path)));
            _path = path;
            UpdateTitle();
        }

        private void SetDocument(TextDocument document)
        {
            _loading = true;
            try
            {
                _document = document;
                _text.Text = document.Text;
                _text.Select(0, 0);
            }
            finally
            {
                _loading = false;
            }

            _dirty = false;
            UpdateTitle();
            UpdateStatus();
        }

        private void NewDocument()
        {
            if (!ConfirmDiscard()) return;
            _path = null;
            _remoteName = null;
            _remoteSave = null;
            SetDocument(new TextDocument());
        }

        private void OpenWithDialog()
        {
            if (!ConfirmDiscard()) return;
            using OpenFileDialog dialog = new() { CheckFileExists = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                _remoteName = null;
                _remoteSave = null;
                LoadLocal(dialog.FileName);
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
        }

        private bool Save()
        {
            if (_saving) return false;
            if (_remoteSave != null)
            {
                SaveRemote();
                return false; // finishes later; the window stays open
            }

            if (_path == null) return SaveAs();
            try
            {
                File.WriteAllBytes(_path, _document.ToBytes(_text.Text));
                _dirty = false;
                UpdateTitle();
                _status.Text = FreetermStrings.EditorSaved;
                return true;
            }
            catch (Exception ex)
            {
                ShowError(ex);
                return false;
            }
        }

        private bool SaveAs()
        {
            using SaveFileDialog dialog = new() { FileName = Path.GetFileName(_path ?? _remoteName ?? string.Empty), OverwritePrompt = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;
            _path = dialog.FileName;
            _remoteName = null;
            _remoteSave = null;
            return Save();
        }

        private async void SaveRemote()
        {
            _saving = true;
            _status.Text = FreetermStrings.EditorSaving;
            string snapshot = _text.Text;
            try
            {
                await _remoteSave(_document.ToBytes(snapshot));
                if (IsDisposed) return;
                // Typing went on while the upload ran: only a text identical to what was sent is "saved".
                _dirty = _text.Text != snapshot;
                UpdateTitle();
                _status.Text = FreetermStrings.EditorSavedRemote;
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                _status.Text = string.Empty;
                ShowError(string.Format(FreetermStrings.SftpFailed, ex.Message));
            }
            finally
            {
                _saving = false;
            }
        }

        private bool ConfirmDiscard()
        {
            if (!_dirty) return true;
            DialogResult answer = MessageBox.Show(this, FreetermStrings.EditorDiscard, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            return answer == DialogResult.OK;
        }

        private void ShowFind()
        {
            _findBar.Visible = true;
            if (_text.SelectionLength > 0 && !_text.SelectedText.Contains('\n')) _find.Text = _text.SelectedText;
            _find.Focus();
            _find.SelectAll();
        }

        private void FindNext()
        {
            string wanted = _find.Text;
            if (wanted.Length == 0) { ShowFind(); return; }
            string text = _text.Text;
            int from = Math.Min(text.Length, _text.SelectionStart + _text.SelectionLength);
            int index = text.IndexOf(wanted, from, StringComparison.CurrentCultureIgnoreCase);
            if (index < 0) index = text.IndexOf(wanted, 0, StringComparison.CurrentCultureIgnoreCase);
            if (index < 0)
            {
                _status.Text = string.Format(FreetermStrings.EditorNotFound, wanted);
                return;
            }

            _text.Select(index, wanted.Length);
            _text.ScrollToCaret();
            UpdateStatus();
        }

        private void UpdateTitle()
        {
            string name = _remoteName ?? (_path != null ? Path.GetFileName(_path) : FreetermStrings.EditorUntitled);
            Text = (_dirty ? "* " : string.Empty) + name + " - " + FreetermStrings.ToolTextEditor;
        }

        private void UpdateStatus()
        {
            int position = _text.SelectionStart;
            int line = _text.GetLineFromCharIndex(position);
            int column = position - _text.GetFirstCharIndexFromLine(line);
            string ending = _document.LineEnding == "\n" ? "LF" : "CRLF";
            _status.Text = string.Format(FreetermStrings.EditorPosition, line + 1, column + 1) + "   UTF-8   " + ending;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !ConfirmDiscard()) e.Cancel = true;
            base.OnFormClosing(e);
        }
    }
}
