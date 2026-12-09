using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>Asks for the user name and password to use for one connection only.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class ConnectAsDialog : Form
    {
        private readonly TextBox _txtUser = new();
        private readonly TextBox _txtPassword = new();
        private readonly Button _btnOk = new();
        private readonly Button _btnCancel = new();

        public string Username => _txtUser.Text.Trim();
        public string Password => _txtPassword.Text;

        public ConnectAsDialog(string sessionName, string currentUser)
        {
            FreetermPalette palette = FreetermPalette.Current();

            Text = string.Format(FreetermStrings.ConnectAsTitle, sessionName);
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(380, 170);
            Padding = new Padding(16);
            BackColor = palette.Back;
            ForeColor = palette.Text;

            TableLayoutPanel grid = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _txtUser.Text = currentUser ?? string.Empty;
            _txtPassword.UseSystemPasswordChar = true;
            AddRow(grid, palette, FreetermStrings.Username, _txtUser);
            AddRow(grid, palette, FreetermStrings.Password, _txtPassword);

            FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            foreach ((Button button, string text, bool primary) in new[] { (_btnCancel, FreetermStrings.Cancel, false), (_btnOk, FreetermStrings.Connect, true) })
            {
                button.Text = text;
                button.AutoSize = true;
                button.MinimumSize = new Size(96, 0);
                button.Padding = new Padding(14, 6, 14, 6);
                button.Margin = new Padding(8, 0, 0, 0);
                palette.StyleButton(button, primary);
                buttons.Controls.Add(button);
            }

            _btnOk.DialogResult = DialogResult.OK;
            _btnCancel.DialogResult = DialogResult.Cancel;
            AcceptButton = _btnOk;
            CancelButton = _btnCancel;

            Controls.Add(grid);
            Controls.Add(buttons);
        }

        private static void AddRow(TableLayoutPanel grid, FreetermPalette palette, string label, Control input)
        {
            int row = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = palette.Text, Margin = new Padding(0, 0, 14, 10) }, 0, row);
            palette.StyleInput(input);
            input.Dock = DockStyle.Fill;
            input.Margin = new Padding(0, 0, 0, 10);
            grid.Controls.Add(input, 1, row);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { Themes.ThemeManager.getInstance().ApplyThemeToTitleBar(this); } catch (Exception) { /* cosmetic */ }
        }
    }
}
