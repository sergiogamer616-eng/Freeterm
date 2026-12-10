using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.UI.Forms;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>
    /// Base of Freeterm's tool windows: an ordinary resizable window that takes its colours from
    /// the active theme. Controls are themed by type when the window loads; a button whose
    /// <c>Tag</c> is <c>true</c> is the primary one, a label whose <c>Tag</c> is "muted" is secondary text.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal class ToolForm : Form
    {
        private static readonly Dictionary<string, Form> Open = new();

        protected FreetermPalette Palette { get; private set; } = FreetermPalette.Current();

        public ToolForm(string title, int width, int height)
        {
            Text = title;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(width, height);
            MinimumSize = new Size(Math.Min(width, 360), Math.Min(height, 240));
            ShowInTaskbar = false;
            KeyPreview = true;
            try { Icon = Properties.Resources.mRemoteNG_Icon; } catch (Exception) { /* cosmetic */ }
        }

        /// <summary>Shows the one window of a tool, creating it the first time and bringing it forward afterwards.</summary>
        public static void ShowSingle(string key, Func<Form> create)
        {
            try
            {
                if (Open.TryGetValue(key, out Form existing) && !existing.IsDisposed)
                {
                    if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
                    existing.Activate();
                    return;
                }

                Form form = create();
                Open[key] = form;
                form.FormClosed += (_, _) => Open.Remove(key);
                form.Show(FrmMain.Default);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace($"Freeterm tools: opening \"{key}\" failed.", ex);
                MessageBox.Show(FrmMain.Default, ex.Message, FreetermStrings.Tools, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyPalette();
            CenterOnOwner();
        }

        // "Centre on parent" only works for modal windows, so a tool window is placed by hand.
        private void CenterOnOwner()
        {
            if (Modal || Owner == null || Owner.WindowState == FormWindowState.Minimized) return;
            Rectangle area = Screen.FromControl(Owner).WorkingArea;
            Rectangle owner = Owner.Bounds;
            int x = owner.Left + (owner.Width - Width) / 2, y = owner.Top + (owner.Height - Height) / 2;
            Location = new Point(Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - Width)), Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - Height)));
        }

        protected void ApplyPalette()
        {
            Palette = FreetermPalette.Current();
            BackColor = Palette.Back;
            ForeColor = Palette.Text;
            Theme(this, Palette);
        }

        internal static void Theme(Control root, FreetermPalette palette)
        {
            foreach (Control control in root.Controls)
            {
                switch (control)
                {
                    case Button button:
                        palette.StyleButton(button, button.Tag is true);
                        break;
                    case TextBox or ComboBox or NumericUpDown:
                        palette.StyleInput(control);
                        break;
                    case ListView or TreeView or RichTextBox or ListBox:
                        control.BackColor = palette.Back;
                        control.ForeColor = palette.Text;
                        break;
                    case Label label:
                        label.ForeColor = Equals(label.Tag, "muted") ? palette.Muted : palette.Text;
                        break;
                    case ToolStrip strip:
                        strip.BackColor = palette.Surface;
                        strip.ForeColor = palette.Text;
                        strip.RenderMode = ToolStripRenderMode.System;
                        foreach (ToolStripItem item in strip.Items) item.ForeColor = palette.Text;
                        break;
                    default:
                        control.BackColor = Equals(control.Tag, "surface") ? palette.Surface : palette.Back;
                        control.ForeColor = palette.Text;
                        break;
                }

                if (control.HasChildren && control is not (ToolStrip or NumericUpDown or ComboBox)) Theme(control, palette);
            }
        }

        protected static Button MakeButton(string text, Action onClick, bool primary = false)
        {
            Button button = new()
            {
                Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 8, 0), Tag = primary,
            };
            button.Click += (_, _) => onClick();
            return button;
        }

        protected static Label MakeLabel(string text, bool muted = false) => new()
        {
            Text = text, AutoSize = true, Margin = new Padding(0, 6, 8, 0), Tag = muted ? "muted" : null,
        };

        /// <summary>A left-to-right strip of controls docked to an edge.</summary>
        protected static FlowLayoutPanel MakeBar(DockStyle dock, params Control[] controls)
        {
            FlowLayoutPanel bar = new()
            {
                Dock = dock, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true, Padding = new Padding(8, 8, 8, 8), Tag = "surface",
            };
            bar.Controls.AddRange(controls);
            return bar;
        }

        /// <summary>A two-column grid of "label: control" rows; the second column takes the spare width.</summary>
        protected static TableLayoutPanel MakeFieldGrid(params (string Label, Control Field)[] rows)
        {
            TableLayoutPanel grid = new()
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, Padding = new Padding(12, 10, 12, 4),
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach ((string label, Control field) in rows)
            {
                int row = grid.RowCount++;
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 10, 0) }, 0, row);
                field.Margin = new Padding(0, 3, 0, 5);
                if (field is TextBox or ComboBox) field.Dock = DockStyle.Fill;
                grid.Controls.Add(field, 1, row);
            }

            return grid;
        }

        protected void ShowError(Exception ex) => ShowError(ex.Message);

        protected void ShowError(string message) =>
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);

        /// <summary>Runs on the UI thread unless the window is gone.</summary>
        protected void Ui(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(() => { if (!IsDisposed) action(); })); }
            catch (InvalidOperationException) { /* closing */ }
        }
    }
}
