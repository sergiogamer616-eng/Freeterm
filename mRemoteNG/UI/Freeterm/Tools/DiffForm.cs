using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.Freeterm.Toolbox;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>Compares two text files line by line, or two folders file by file.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class DiffForm : ToolForm
    {
        private readonly TextBox _left = new() { Width = 300 };
        private readonly TextBox _right = new() { Width = 300 };
        private readonly CheckBox _onlyChanges = new() { AutoSize = true, Margin = new Padding(0, 5, 8, 0) };
        private readonly ListView _list = new();
        private readonly Label _status = new() { AutoSize = true, Tag = "muted" };
        private List<string[]> _rows = new();
        private List<DiffKind> _kinds = new();

        public DiffForm() : base(FreetermStrings.ToolDiff, 980, 640)
        {
            ShowInTaskbar = true;
            _onlyChanges.Text = FreetermStrings.DiffOnlyChanges;
            _onlyChanges.CheckedChanged += (_, _) => Fill();

            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.BorderStyle = BorderStyle.None;
            _list.Font = new Font("Consolas", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;

            foreach (TextBox box in new[] { _left, _right })
            {
                box.Margin = new Padding(0, 3, 4, 0);
                box.AllowDrop = true;
                box.DragEnter += (_, e) => e.Effect = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                box.DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) box.Text = paths[0]; };
            }

            Controls.Add(_list);
            Controls.Add(MakeBar(DockStyle.Top,
                _left, MakeButton("…", () => Browse(_left)),
                _right, MakeButton("…", () => Browse(_right)),
                MakeButton(FreetermStrings.DiffCompare, Compare, primary: true), _onlyChanges));
            Controls.Add(MakeBar(DockStyle.Bottom, _status));
            _status.Text = FreetermStrings.DiffHint;
        }

        private void Browse(TextBox target)
        {
            using OpenFileDialog dialog = new() { CheckFileExists = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.FileName;
        }

        private void Compare()
        {
            string left = _left.Text.Trim().Trim('"'), right = _right.Text.Trim().Trim('"');
            bool folders = Directory.Exists(left) && Directory.Exists(right);
            if (!folders && !(File.Exists(left) && File.Exists(right)))
            {
                ShowError(FreetermStrings.DiffNeedsTwo);
                return;
            }

            _status.Text = FreetermStrings.ToolWorking;
            Task.Run(() =>
            {
                try
                {
                    (List<string[]> rows, List<DiffKind> kinds) = folders ? CompareFolders(left, right) : CompareFiles(left, right);
                    Ui(() =>
                    {
                        _rows = rows;
                        _kinds = kinds;
                        _list.Columns.Clear();
                        if (folders)
                        {
                            _list.Columns.Add(FreetermStrings.DiffResult, 150);
                            _list.Columns.Add(FreetermStrings.SftpName, 760);
                        }
                        else
                        {
                            _list.Columns.Add("#", 55, HorizontalAlignment.Right);
                            _list.Columns.Add("#", 55, HorizontalAlignment.Right);
                            _list.Columns.Add(string.Empty, 24);
                            _list.Columns.Add(FreetermStrings.DiffText, 800);
                        }

                        Fill();
                    });
                }
                catch (Exception ex)
                {
                    Ui(() => { _status.Text = string.Empty; ShowError(ex); });
                }
            });
        }

        private static (List<string[]>, List<DiffKind>) CompareFiles(string left, string right)
        {
            string a = TextDocument.FromBytes(File.ReadAllBytes(left)).Text;
            string b = TextDocument.FromBytes(File.ReadAllBytes(right)).Text;
            List<string[]> rows = new();
            List<DiffKind> kinds = new();
            foreach (DiffLine line in LineDiff.Compare(a, b))
            {
                string mark = line.Kind == DiffKind.Removed ? "-" : line.Kind == DiffKind.Added ? "+" : string.Empty;
                rows.Add(new[]
                {
                    line.LeftNumber > 0 ? line.LeftNumber.ToString() : string.Empty,
                    line.RightNumber > 0 ? line.RightNumber.ToString() : string.Empty,
                    mark, line.Text.Replace("\t", "    "),
                });
                kinds.Add(line.Kind);
            }

            return (rows, kinds);
        }

        private static (List<string[]>, List<DiffKind>) CompareFolders(string left, string right)
        {
            static Dictionary<string, string> Files(string root) => Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .ToDictionary(path => Path.GetRelativePath(root, path), path => path, StringComparer.OrdinalIgnoreCase);

            Dictionary<string, string> a = Files(left), b = Files(right);
            List<string[]> rows = new();
            List<DiffKind> kinds = new();
            foreach (string name in a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                bool inLeft = a.TryGetValue(name, out string pathA), inRight = b.TryGetValue(name, out string pathB);
                if (inLeft && inRight)
                {
                    bool same = SameContent(pathA, pathB);
                    rows.Add(new[] { same ? FreetermStrings.DiffSame : FreetermStrings.DiffDifferent, name });
                    // A changed file is shown in the "removed" colour so it stands out from the identical ones.
                    kinds.Add(same ? DiffKind.Same : DiffKind.Removed);
                }
                else
                {
                    rows.Add(new[] { inLeft ? FreetermStrings.DiffOnlyLeft : FreetermStrings.DiffOnlyRight, name });
                    kinds.Add(DiffKind.Added);
                }
            }

            return (rows, kinds);
        }

        private static bool SameContent(string a, string b)
        {
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            using FileStream streamA = File.OpenRead(a), streamB = File.OpenRead(b);
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(streamA), SHA256.HashData(streamB));
        }

        private void Fill()
        {
            Color removed = Palette.Dark ? Color.FromArgb(84, 36, 40) : Color.FromArgb(255, 220, 220);
            Color added = Palette.Dark ? Color.FromArgb(30, 72, 48) : Color.FromArgb(214, 245, 220);
            int changes = 0;
            List<ListViewItem> items = new();
            for (int i = 0; i < _rows.Count; i++)
            {
                DiffKind kind = _kinds[i];
                if (kind != DiffKind.Same) changes++;
                else if (_onlyChanges.Checked) continue;
                ListViewItem item = new(_rows[i]);
                if (kind != DiffKind.Same) item.BackColor = kind == DiffKind.Removed ? removed : added;
                items.Add(item);
            }

            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Items.AddRange(items.ToArray());
            _list.EndUpdate();
            _status.Text = changes == 0 ? FreetermStrings.DiffIdentical : string.Format(FreetermStrings.DiffChanges, changes);
        }
    }
}
