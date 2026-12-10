using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.UI.Controls;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// Creates or edits one session: a row of session types, the basic address fields and a
    /// few tabs of settings. Only settings that the connection engine really applies are shown.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class SessionDialog : Form
    {
        private sealed record SessionType(string Label, ProtocolType Protocol, string Glyph);

        private static readonly SessionType[] Types =
        {
            new("SSH", ProtocolType.SSH2, ""),
            new("Telnet", ProtocolType.Telnet, ""),
            new("RDP", ProtocolType.RDP, ""),
            new("VNC", ProtocolType.VNC, ""),
            new("WSL", ProtocolType.WSL, ""),
            new("PowerShell", ProtocolType.PowerShell, ""),
            new("Browser", ProtocolType.HTTPS, ""),
            new("Rlogin", ProtocolType.Rlogin, ""),
            new("Raw", ProtocolType.RAW, ""),
            new("Shell", ProtocolType.Terminal, "\uE7C4"),
        };

        private readonly ConnectionInfo _connection;
        private readonly FreetermPalette _palette = FreetermPalette.Current();
        private readonly List<RadioButton> _typeButtons = new();
        private readonly List<Image> _images = new();
        private readonly List<(Button Header, Panel Page)> _tabs = new();

        private readonly Label _lblHost = new();
        private readonly TextBox _txtHost = new();
        private readonly TextBox _txtUser = new();
        private readonly TextBox _txtPassword = new();
        private readonly NumericUpDown _numPort = new();
        private readonly Label _lblPort = new();
        private readonly Label _lblError = new();

        private readonly CheckBox _chkX11 = new();
        private readonly CheckBox _chkCompression = new();
        private readonly TextBox _txtCommand = new();
        private readonly TextBox _txtKey = new();
        private readonly Button _btnBrowseKey = new();
        private readonly Label _lblKeyHint = new();
        private readonly TextBox _txtExtra = new();

        private readonly ComboBox _cboJump = new();
        private readonly ComboBox _cboProxyType = new();
        private readonly TextBox _txtProxyHost = new();
        private readonly NumericUpDown _numProxyPort = new();
        private readonly TextBox _txtProxyUser = new();

        private readonly Button _btnFont = new();
        private readonly Button _btnForeground = new();
        private readonly Button _btnBackground = new();
        private readonly Label _lblPreview = new();
        private readonly ComboBox _cboTerminalType = new();
        private readonly CheckBox _chkBackspace = new();
        private readonly CheckBox _chkOwnTerminal = new();
        private readonly CheckBox _chkLog = new();
        private readonly TextBox _txtLog = new();
        private readonly Button _btnBrowseLog = new();
        private readonly Label _lblForeignSession = new();
        private readonly Button _btnTabColor = new();
        private readonly Button _btnTabColorClear = new();

        private readonly PuttySessionStore _puttyStore = new();
        private PuttyTerminalSettings _terminal = new();
        private bool _terminalManaged = true;
        private string _tabColor = string.Empty;
        private Button _hdrTerminal;

        private readonly TextBox _txtName = new();
        private readonly ComboBox _cboIcon = new();
        private readonly TextBox _txtPanel = new();
        private readonly TextBox _txtComments = new();

        private readonly FlowLayoutPanel _tabHeaders = new();
        private readonly Panel _tabHost = new();
        private readonly Button _btnOk = new();
        private readonly Button _btnCancel = new();

        private Button _hdrSsh;
        private Button _hdrNetwork;
        private Button _hdrBookmark;
        private Button _selectedHeader;
        private ProtocolType _protocol;
        private bool _portTouched;
        private bool _isNew;
        private string _initialIcon = string.Empty;
        private bool _loading;

        /// <param name="connection">The session to fill in. Its values are only changed when the user accepts.</param>
        /// <param name="isNew">True for a session that does not exist yet.</param>
        public SessionDialog(ConnectionInfo connection, bool isNew)
        {
            _connection = connection ?? throw new ArgumentNullException(nameof(connection));

            Text = isNew ? FreetermStrings.SessionDialogNew : FreetermStrings.SessionDialogEdit;
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(900, 580);
            Padding = new Padding(16);
            BackColor = _palette.Back;
            ForeColor = _palette.Text;
            try { Icon = Properties.Resources.mRemoteNG_Icon; } catch (Exception) { /* cosmetic */ }

            BuildLayout();
            LoadFrom(connection, isNew);

            AcceptButton = _btnOk;
            CancelButton = _btnCancel;
        }

        #region Layout

        private void BuildLayout()
        {
            TableLayoutPanel root = new()
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                BackColor = _palette.Back,
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // types
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // basic
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // tab headers
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // tab pages
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // error
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // buttons

            root.Controls.Add(BuildTypeRow(), 0, 0);
            root.Controls.Add(BuildBasicRow(), 0, 1);

            _tabHeaders.AutoSize = true;
            _tabHeaders.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _tabHeaders.WrapContents = false;
            _tabHeaders.Margin = new Padding(0, 14, 0, 0);
            root.Controls.Add(_tabHeaders, 0, 2);

            _tabHost.Dock = DockStyle.Fill;
            _tabHost.Margin = new Padding(0);
            _tabHost.Padding = new Padding(14);
            _tabHost.BackColor = _palette.Surface;
            root.Controls.Add(_tabHost, 0, 3);

            _hdrSsh = AddTab(FreetermStrings.TabSsh, BuildSshPage());
            _hdrTerminal = AddTab(FreetermStrings.TabTerminal, BuildTerminalPage());
            _hdrNetwork = AddTab(FreetermStrings.TabNetwork, BuildNetworkPage());
            _hdrBookmark = AddTab(FreetermStrings.TabBookmark, BuildBookmarkPage());

            _lblError.AutoSize = true;
            _lblError.ForeColor = _palette.Danger;
            _lblError.Margin = new Padding(0, 8, 0, 0);
            _lblError.Visible = false;
            root.Controls.Add(_lblError, 0, 4);

            FlowLayoutPanel buttons = new()
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 12, 0, 0),
            };
            ConfigureActionButton(_btnCancel, FreetermStrings.Cancel, primary: false);
            ConfigureActionButton(_btnOk, FreetermStrings.Ok, primary: true);
            _btnCancel.DialogResult = DialogResult.Cancel;
            _btnOk.Click += (_, _) => Accept();
            buttons.Controls.Add(_btnCancel);
            buttons.Controls.Add(_btnOk);
            root.Controls.Add(buttons, 0, 5);

            Controls.Add(root);
        }

        private Control BuildTypeRow()
        {
            FlowLayoutPanel row = new()
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = new Padding(0),
            };

            int iconSize = LogicalToDeviceUnits(22);
            foreach (SessionType type in Types)
            {
                Bitmap image = FreetermToolbar.DrawGlyph(type.Glyph, iconSize, _palette.Text);
                _images.Add(image);
                RadioButton button = new()
                {
                    Appearance = Appearance.Button,
                    FlatStyle = FlatStyle.Flat,
                    Text = type.Label,
                    Image = image,
                    TextImageRelation = TextImageRelation.ImageAboveText,
                    TextAlign = ContentAlignment.BottomCenter,
                    ImageAlign = ContentAlignment.TopCenter,
                    Size = new Size(84, 60),
                    Margin = new Padding(0, 0, 2, 2),
                    Tag = type,
                    BackColor = _palette.Back,
                    ForeColor = _palette.Text,
                    UseVisualStyleBackColor = false,
                };
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = _palette.Back;
                button.FlatAppearance.CheckedBackColor = _palette.SurfaceHover;
                button.FlatAppearance.MouseOverBackColor = _palette.Surface;
                button.CheckedChanged += (sender, _) =>
                {
                    RadioButton changed = (RadioButton)sender;
                    changed.FlatAppearance.BorderColor = changed.Checked ? _palette.Accent : _palette.Back;
                    if (changed.Checked) OnTypeChosen((SessionType)changed.Tag);
                };
                _typeButtons.Add(button);
                row.Controls.Add(button);
            }

            return row;
        }

        private Control BuildBasicRow()
        {
            // Fixed row heights: an auto-sized grid here left a band of empty space under the inputs.
            TableLayoutPanel grid = new()
            {
                AutoSize = false,
                Dock = DockStyle.Top,
                Height = 58,
                ColumnCount = 4,
                RowCount = 2,
                Margin = new Padding(0, 10, 0, 0),
            };
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 13));

            _lblHost.Text = FreetermStrings.Host;
            _lblPort.Text = FreetermStrings.Port;
            grid.Controls.Add(FieldLabel(_lblHost), 0, 0);
            grid.Controls.Add(FieldLabel(new Label { Text = FreetermStrings.Username }), 1, 0);
            grid.Controls.Add(FieldLabel(new Label { Text = FreetermStrings.Password }), 2, 0);
            grid.Controls.Add(FieldLabel(_lblPort), 3, 0);

            // Names for screen readers and UI automation: a text box has no caption of its own.
            _txtHost.AccessibleName = FreetermStrings.Host;
            _txtUser.AccessibleName = FreetermStrings.Username;
            _txtPassword.AccessibleName = FreetermStrings.Password;
            _numPort.AccessibleName = FreetermStrings.Port;
            _txtKey.AccessibleName = FreetermStrings.PrivateKey;
            _txtCommand.AccessibleName = FreetermStrings.ExecuteCommand;
            _txtExtra.AccessibleName = FreetermStrings.ExtraSshOptions;
            _txtName.AccessibleName = FreetermStrings.SessionName;
            _txtComments.AccessibleName = FreetermStrings.Comments;

            _txtPassword.UseSystemPasswordChar = true;
            if (NeverSavePasswords) _txtPassword.PlaceholderText = FreetermStrings.PolicyNeverHint;
            _numPort.Minimum = 1;
            _numPort.Maximum = 65535;
            _numPort.ValueChanged += (_, _) => { if (!_loading) _portTouched = true; };
            _txtHost.TextChanged += (_, _) => ClearError();

            grid.Controls.Add(Input(_txtHost), 0, 1);
            grid.Controls.Add(Input(_txtUser), 1, 1);
            grid.Controls.Add(Input(_txtPassword), 2, 1);
            grid.Controls.Add(Input(_numPort), 3, 1);
            return grid;
        }

        private Panel BuildSshPage()
        {
            TableLayoutPanel grid = PageGrid();

            _chkX11.Text = FreetermStrings.X11Forwarding;
            _chkCompression.Text = FreetermStrings.Compression;
            FlowLayoutPanel checks = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, 0, 8) };
            foreach (CheckBox check in new[] { _chkX11, _chkCompression })
            {
                check.AutoSize = true;
                check.ForeColor = _palette.Text;
                check.Margin = new Padding(0, 0, 24, 0);
                checks.Controls.Add(check);
            }

            AddRow(grid, null, checks);
            AddRow(grid, FreetermStrings.ExecuteCommand, Input(_txtCommand));

            TableLayoutPanel keyRow = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
            keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _btnBrowseKey.Text = FreetermStrings.Browse;
            _btnBrowseKey.AutoSize = true;
            _btnBrowseKey.Margin = new Padding(6, 0, 0, 6);
            _palette.StyleButton(_btnBrowseKey);
            _btnBrowseKey.Click += (_, _) => BrowseKey();
            _txtKey.TextChanged += (_, _) => UpdateKeyHint();
            keyRow.Controls.Add(Input(_txtKey), 0, 0);
            keyRow.Controls.Add(_btnBrowseKey, 1, 0);
            AddRow(grid, FreetermStrings.PrivateKey, keyRow);

            _lblKeyHint.Text = FreetermStrings.PrivateKeyHint;
            _lblKeyHint.AutoSize = true;
            _lblKeyHint.MaximumSize = new Size(520, 0);
            _lblKeyHint.ForeColor = _palette.Muted;
            _lblKeyHint.Margin = new Padding(0, 0, 0, 8);
            AddRow(grid, null, _lblKeyHint);

            AddRow(grid, FreetermStrings.ExtraSshOptions, Input(_txtExtra));
            return Page(grid);
        }

        private Panel BuildNetworkPage()
        {
            TableLayoutPanel grid = PageGrid();
            _cboJump.DropDownStyle = ComboBoxStyle.DropDown;
            AddRow(grid, FreetermStrings.JumpHost, Input(_cboJump));
            AddRow(grid, null, new Label
            {
                Text = FreetermStrings.JumpHostHint,
                AutoSize = true,
                MaximumSize = new Size(520, 0),
                ForeColor = _palette.Muted,
                Margin = new Padding(0, 0, 0, 14),
            });

            _cboProxyType.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboProxyType.Items.AddRange(new object[] { FreetermStrings.ProxyNone, "SOCKS 4", "SOCKS 5", "HTTP" });
            _cboProxyType.SelectedIndexChanged += (_, _) => UpdateProxyEnabled();
            _numProxyPort.Minimum = 1;
            _numProxyPort.Maximum = 65535;
            AddRow(grid, FreetermStrings.Proxy, Input(_cboProxyType));
            AddRow(grid, FreetermStrings.ProxyHost, Input(_txtProxyHost));
            AddRow(grid, FreetermStrings.ProxyPort, Input(_numProxyPort));
            AddRow(grid, FreetermStrings.ProxyUser, Input(_txtProxyUser));
            return Page(grid);
        }

        private Panel BuildTerminalPage()
        {
            TableLayoutPanel grid = PageGrid();

            _lblForeignSession.AutoSize = true;
            _lblForeignSession.MaximumSize = new Size(640, 0);
            _lblForeignSession.ForeColor = _palette.Muted;
            _lblForeignSession.Margin = new Padding(0, 0, 0, 10);
            _lblForeignSession.Visible = false;
            AddRow(grid, null, _lblForeignSession);

            ConfigureInlineButton(_btnFont);
            _btnFont.Click += (_, _) => ChooseFont();
            AddRow(grid, FreetermStrings.Font, _btnFont);

            FlowLayoutPanel colours = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
            ConfigureInlineButton(_btnForeground);
            ConfigureInlineButton(_btnBackground);
            _btnForeground.Text = FreetermStrings.TextColor;
            _btnBackground.Text = FreetermStrings.BackgroundColor;
            _btnForeground.Click += (_, _) => ChooseColour(foreground: true);
            _btnBackground.Click += (_, _) => ChooseColour(foreground: false);
            colours.Controls.Add(_btnForeground);
            colours.Controls.Add(_btnBackground);
            AddRow(grid, null, colours);

            _lblPreview.AutoSize = false;
            _lblPreview.Size = new Size(420, 44);
            _lblPreview.TextAlign = ContentAlignment.MiddleLeft;
            _lblPreview.Padding = new Padding(8, 0, 0, 0);
            _lblPreview.Margin = new Padding(0, 0, 0, 10);
            _lblPreview.Text = "user@server:~$ ls -la";
            AddRow(grid, FreetermStrings.Preview, _lblPreview);

            _cboTerminalType.DropDownStyle = ComboBoxStyle.DropDown;
            _cboTerminalType.Items.AddRange(new object[] { "xterm", "xterm-256color", "vt100", "vt220", "linux", "putty" });
            AddRow(grid, FreetermStrings.TerminalType, Input(_cboTerminalType));

            _chkBackspace.Text = FreetermStrings.BackspaceCtrlH;
            _chkBackspace.AutoSize = true;
            _chkBackspace.ForeColor = _palette.Text;
            _chkBackspace.Margin = new Padding(0, 0, 0, 8);
            AddRow(grid, null, _chkBackspace);

            _chkOwnTerminal.Text = FreetermStrings.UseOwnTerminal;
            _chkOwnTerminal.AccessibleName = FreetermStrings.UseOwnTerminal;
            _chkOwnTerminal.AutoSize = true;
            _chkOwnTerminal.ForeColor = _palette.Text;
            _chkOwnTerminal.Margin = new Padding(0, 0, 0, 8);
            AddRow(grid, null, _chkOwnTerminal);

            _chkLog.Text = FreetermStrings.LogToFile;
            _chkLog.AutoSize = true;
            _chkLog.ForeColor = _palette.Text;
            _chkLog.Margin = new Padding(0, 0, 0, 4);
            _chkLog.CheckedChanged += (_, _) => UpdateLogEnabled();
            AddRow(grid, null, _chkLog);

            TableLayoutPanel logRow = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
            logRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            logRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _btnBrowseLog.Text = FreetermStrings.Browse;
            _btnBrowseLog.AutoSize = true;
            _btnBrowseLog.Margin = new Padding(6, 0, 0, 6);
            _palette.StyleButton(_btnBrowseLog);
            _btnBrowseLog.Click += (_, _) => BrowseLog();
            logRow.Controls.Add(Input(_txtLog), 0, 0);
            logRow.Controls.Add(_btnBrowseLog, 1, 0);
            AddRow(grid, null, logRow);

            return Page(grid);
        }

        private void ConfigureInlineButton(Button button)
        {
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.Padding = new Padding(10, 3, 10, 3);
            button.Margin = new Padding(0, 0, 8, 8);
            _palette.StyleButton(button);
        }

        private Panel BuildBookmarkPage()
        {
            TableLayoutPanel grid = PageGrid();
            _cboIcon.DropDownStyle = ComboBoxStyle.DropDownList;
            AddRow(grid, FreetermStrings.SessionName, Input(_txtName));
            AddRow(grid, FreetermStrings.Icon, Input(_cboIcon));
            AddRow(grid, FreetermStrings.Panel, Input(_txtPanel));
            AddRow(grid, FreetermStrings.Comments, Input(_txtComments));

            FlowLayoutPanel tabColour = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
            ConfigureInlineButton(_btnTabColor);
            ConfigureInlineButton(_btnTabColorClear);
            _btnTabColor.Text = FreetermStrings.Choose;
            _btnTabColorClear.Text = FreetermStrings.Clear;
            _btnTabColor.Click += (_, _) => ChooseTabColour();
            _btnTabColorClear.Click += (_, _) => { _tabColor = string.Empty; UpdateTabColourButton(); };
            tabColour.Controls.Add(_btnTabColor);
            tabColour.Controls.Add(_btnTabColorClear);
            AddRow(grid, FreetermStrings.TabColor, tabColour);
            return Page(grid);
        }

        private Button AddTab(string title, Panel page)
        {
            Button header = new()
            {
                Text = title,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(12, 5, 12, 5),
                Margin = new Padding(0, 0, 2, 0),
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                TabStop = false,
            };
            header.FlatAppearance.BorderSize = 0;
            header.Click += (_, _) => SelectTab(header);
            _tabHeaders.Controls.Add(header);

            page.Dock = DockStyle.Fill;
            page.Visible = false;
            _tabHost.Controls.Add(page);
            _tabs.Add((header, page));
            return header;
        }

        private void SelectTab(Button header)
        {
            _selectedHeader = header;
            foreach ((Button tabHeader, Panel page) in _tabs)
            {
                bool selected = tabHeader == header;
                page.Visible = selected;
                tabHeader.BackColor = selected ? _palette.Surface : _palette.Back;
                tabHeader.ForeColor = selected ? _palette.Text : _palette.Muted;
                tabHeader.FlatAppearance.MouseOverBackColor = _palette.Surface;
            }
        }

        private TableLayoutPanel PageGrid()
        {
            TableLayoutPanel grid = new()
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                BackColor = _palette.Surface,
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return grid;
        }

        private Panel Page(Control content)
        {
            Panel page = new() { BackColor = _palette.Surface, AutoScroll = true };
            page.Controls.Add(content);
            return page;
        }

        private void AddRow(TableLayoutPanel grid, string label, Control control)
        {
            int row = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (label != null)
            {
                grid.Controls.Add(new Label
                {
                    Text = label,
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    ForeColor = _palette.Text,
                    Margin = new Padding(0, 0, 14, 8),
                }, 0, row);
            }

            grid.Controls.Add(control, 1, row);
        }

        private Label FieldLabel(Label label)
        {
            label.AutoSize = true;
            label.ForeColor = _palette.Muted;
            label.Margin = new Padding(0, 0, 8, 3);
            return label;
        }

        private Control Input(Control control)
        {
            _palette.StyleInput(control);
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(0, 0, 8, 8);
            return control;
        }

        private void ConfigureActionButton(Button button, string text, bool primary)
        {
            button.Text = text;
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.MinimumSize = new Size(96, 0);
            button.Padding = new Padding(14, 6, 14, 6);
            button.Margin = new Padding(8, 0, 0, 0);
            _palette.StyleButton(button, primary);
        }

        #endregion

        #region Data

        private void LoadFrom(ConnectionInfo connection, bool isNew)
        {
            _loading = true;
            _isNew = isNew;
            try
            {
                // A new session starts as SSH: it is what this tool is opened for most often.
                _protocol = isNew ? ProtocolType.SSH2 : connection.Protocol;

                _txtHost.Text = connection.Hostname ?? string.Empty;
                _txtUser.Text = connection.Username ?? string.Empty;
                _txtPassword.Text = NeverSavePasswords ? string.Empty : connection.Password ?? string.Empty;
                int port = isNew ? DefaultPort(_protocol) : connection.Port;
                _numPort.Value = Math.Clamp(port, 1, 65535);
                _portTouched = !isNew && port != DefaultPort(_protocol);

                SshOptionsText ssh = SshOptionsText.Parse(connection.SSHOptions);
                _chkX11.Checked = ssh.X11Forwarding;
                _chkCompression.Checked = ssh.Compression;
                _txtKey.Text = ssh.PrivateKeyPath;
                _txtExtra.Text = ssh.Extra;
                _txtCommand.Text = connection.OpeningCommand ?? string.Empty;

                _cboJump.Items.Add(FreetermStrings.None);
                try
                {
                    foreach (string name in Runtime.ConnectionsService.ConnectionTreeModel.GetRecursiveChildList()
                                 .Where(other => other != connection && other.Protocol == ProtocolType.SSH2 && !string.IsNullOrWhiteSpace(other.Name))
                                 .Select(other => other.Name).Distinct().OrderBy(name => name))
                        _cboJump.Items.Add(name);
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionStackTrace("Session dialog: listing the saved SSH sessions failed.", ex);
                }

                string jump = connection.SSHTunnelConnectionName ?? string.Empty;
                _cboJump.Text = jump.Length == 0 ? FreetermStrings.None : jump;

                _txtName.Text = isNew ? string.Empty : connection.Name ?? string.Empty;
                foreach (string icon in ConnectionIcon.Icons) _cboIcon.Items.Add(icon);
                string currentIcon = connection.Icon ?? string.Empty;
                if (currentIcon.Length > 0 && !_cboIcon.Items.Contains(currentIcon)) _cboIcon.Items.Add(currentIcon);
                if (currentIcon.Length > 0) _cboIcon.SelectedItem = currentIcon;
                _initialIcon = currentIcon;
                _txtPanel.Text = connection.Panel ?? string.Empty;
                _tabColor = connection.TabColor ?? string.Empty;
                UpdateTabColourButton();

                // Terminal and proxy settings live in a PuTTY saved session. Freeterm manages its own
                // ("Freeterm-<id>") and leaves alone one the user picked by hand.
                string puttySession = connection.PuttySession ?? string.Empty;
                _terminalManaged = puttySession.Length == 0 ||
                                   puttySession.Equals("Default Settings", StringComparison.OrdinalIgnoreCase) ||
                                   PuttyTerminalSettings.IsFreetermSession(puttySession);
                try
                {
                    if (PuttyTerminalSettings.IsFreetermSession(puttySession)) _terminal = _puttyStore.Load(puttySession);
                    else if (_terminalManaged) _terminal = _puttyStore.LoadDefaults();
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionStackTrace("Session dialog: reading the terminal settings failed.", ex);
                }

                if (!_terminalManaged)
                {
                    _lblForeignSession.Text = string.Format(FreetermStrings.ForeignPuttySession, puttySession);
                    _lblForeignSession.Visible = true;
                }

                _cboTerminalType.Text = _terminal.TerminalType;
                _chkBackspace.Checked = _terminal.BackspaceSendsCtrlH;
                // A new session uses the own terminal unless it is unticked here.
                _chkOwnTerminal.Checked = isNew || connection.TerminalBackend == mRemoteNG.Connection.Protocol.Terminal.TerminalBackend.Freeterm;
                _chkLog.Checked = _terminal.LogToFile;
                _txtLog.Text = _terminal.LogFile;
                _cboProxyType.SelectedIndex = (int)_terminal.ProxyType;
                _txtProxyHost.Text = _terminal.ProxyHost;
                _numProxyPort.Value = Math.Clamp(_terminal.ProxyPort, 1, 65535);
                _txtProxyUser.Text = _terminal.ProxyUser;
                UpdateTerminalPreview();
                UpdateLogEnabled();
                UpdateProxyEnabled();
                foreach (Control control in new Control[] { _btnFont, _btnForeground, _btnBackground, _cboTerminalType, _chkBackspace, _chkLog, _txtLog, _btnBrowseLog, _cboProxyType, _txtProxyHost, _numProxyPort, _txtProxyUser })
                    if (!_terminalManaged) control.Enabled = false;
                _txtComments.Text = connection.Description ?? string.Empty;

                RadioButton match = _typeButtons.FirstOrDefault(button => ((SessionType)button.Tag).Protocol == _protocol)
                                    ?? _typeButtons.FirstOrDefault(button => IsSameFamily(((SessionType)button.Tag).Protocol, _protocol));
                if (match != null) match.Checked = true;
                else ApplyTypeToFields();

                UpdateKeyHint();
            }
            finally
            {
                _loading = false;
            }
        }

        private static bool IsSameFamily(ProtocolType shown, ProtocolType actual) =>
            (shown == ProtocolType.SSH2 && actual == ProtocolType.SSH1) ||
            (shown == ProtocolType.HTTPS && actual == ProtocolType.HTTP);

        private void OnTypeChosen(SessionType type)
        {
            bool keepProtocol = _loading && IsSameFamily(type.Protocol, _protocol);
            if (!keepProtocol) _protocol = type.Protocol;

            if (!_loading && !_portTouched)
            {
                _loading = true;
                _numPort.Value = Math.Clamp(DefaultPort(_protocol), 1, 65535);
                _loading = false;
            }

            ApplyTypeToFields();
        }

        private void ApplyTypeToFields()
        {
            bool ssh = _protocol is ProtocolType.SSH2 or ProtocolType.SSH1;
            bool local = _protocol is ProtocolType.WSL or ProtocolType.PowerShell or ProtocolType.Terminal;

            _lblHost.Text = _protocol == ProtocolType.WSL ? FreetermStrings.Distribution : FreetermStrings.Host;
            _numPort.Enabled = !local;
            _lblPort.Enabled = !local;
            _txtPassword.Enabled = _protocol != ProtocolType.WSL && !NeverSavePasswords;
            _chkOwnTerminal.Visible = _protocol == ProtocolType.SSH2;

            bool putty = IsPuttyProtocol(_protocol);
            _hdrSsh.Visible = ssh;
            _hdrTerminal.Visible = putty;
            _hdrNetwork.Visible = putty;
            _cboJump.Enabled = ssh;
            // Control.Visible reads false until the form is shown, so the selection is tracked here.
            bool selectedGone = (_selectedHeader == _hdrSsh && !ssh) ||
                                ((_selectedHeader == _hdrTerminal || _selectedHeader == _hdrNetwork) && !putty);
            if (_selectedHeader == null || selectedGone)
                SelectTab(ssh ? _hdrSsh : putty ? _hdrTerminal : _hdrBookmark);

            ClearError();
        }

        // With the "never save" policy the box is switched off: a password typed there would be thrown away.
        private static bool NeverSavePasswords =>
            mRemoteNG.Freeterm.FreetermSettings.Current.PasswordPolicy == mRemoteNG.Freeterm.Passwords.PasswordSavePolicy.Never;

        private bool AskToStorePassword() =>
            MessageBox.Show(this, FreetermStrings.PolicyAskQuestion, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        private static int DefaultPort(ProtocolType protocol) => protocol switch
        {
            ProtocolType.SSH1 or ProtocolType.SSH2 => 22,
            ProtocolType.Telnet => 23,
            ProtocolType.RDP => 3389,
            ProtocolType.VNC => 5900,
            ProtocolType.Rlogin => 513,
            ProtocolType.RAW => 23,
            ProtocolType.HTTP => 80,
            ProtocolType.HTTPS => 443,
            _ => 22,
        };

        private static bool IsPuttyProtocol(ProtocolType protocol) =>
            protocol is ProtocolType.SSH1 or ProtocolType.SSH2 or ProtocolType.Telnet or ProtocolType.Rlogin or ProtocolType.RAW;

        private void ChooseFont()
        {
            using FontDialog dialog = new() { FixedPitchOnly = true, ShowEffects = false, AllowVerticalFonts = false };
            try { dialog.Font = new Font(_terminal.FontName, _terminal.FontSize, FontStyle.Regular, GraphicsUnit.Point); }
            catch (Exception) { /* an unknown font just means the dialog opens on its default */ }
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            _terminal.FontName = dialog.Font.Name;
            _terminal.FontSize = Math.Clamp((int)Math.Round(dialog.Font.SizeInPoints), 6, 72);
            UpdateTerminalPreview();
        }

        private void ChooseColour(bool foreground)
        {
            using ColorDialog dialog = new() { FullOpen = true, Color = foreground ? _terminal.Foreground : _terminal.Background };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (foreground) _terminal.Foreground = dialog.Color;
            else _terminal.Background = dialog.Color;
            UpdateTerminalPreview();
        }

        private void UpdateTerminalPreview()
        {
            _btnFont.Text = $"{_terminal.FontName}, {_terminal.FontSize} pt";
            _lblPreview.BackColor = _terminal.Background;
            _lblPreview.ForeColor = _terminal.Foreground;
            try { _lblPreview.Font = new Font(_terminal.FontName, _terminal.FontSize, FontStyle.Regular, GraphicsUnit.Point); }
            catch (Exception) { /* keep the previous preview font */ }
        }

        private void UpdateLogEnabled()
        {
            bool enabled = _terminalManaged && _chkLog.Checked;
            _txtLog.Enabled = enabled;
            _btnBrowseLog.Enabled = enabled;
        }

        private void UpdateProxyEnabled()
        {
            bool enabled = _terminalManaged && _cboProxyType.SelectedIndex > 0;
            _txtProxyHost.Enabled = enabled;
            _numProxyPort.Enabled = enabled;
            _txtProxyUser.Enabled = enabled;
        }

        private void BrowseLog()
        {
            using SaveFileDialog dialog = new() { Filter = FreetermStrings.LogFiles, OverwritePrompt = false };
            if (dialog.ShowDialog(this) == DialogResult.OK) _txtLog.Text = dialog.FileName;
        }

        private void ChooseTabColour()
        {
            using ColorDialog dialog = new() { FullOpen = true };
            try { if (_tabColor.Length > 0) dialog.Color = ColorTranslator.FromHtml(_tabColor); }
            catch (Exception) { /* an unreadable stored colour just means no starting colour */ }
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            _tabColor = ColorTranslator.ToHtml(Color.FromArgb(dialog.Color.R, dialog.Color.G, dialog.Color.B));
            UpdateTabColourButton();
        }

        private void UpdateTabColourButton()
        {
            Color? colour = null;
            try { if (_tabColor.Length > 0) colour = ColorTranslator.FromHtml(_tabColor); }
            catch (Exception) { /* shown as "no colour" */ }

            if (colour.HasValue)
            {
                _btnTabColor.BackColor = colour.Value;
                _btnTabColor.ForeColor = colour.Value.GetBrightness() < 0.55f ? Color.White : Color.Black;
                _btnTabColor.Text = _tabColor;
            }
            else
            {
                _palette.StyleButton(_btnTabColor);
                _btnTabColor.Text = FreetermStrings.Choose;
            }

            _btnTabColorClear.Enabled = colour.HasValue;
        }

        private static string IconFor(ProtocolType protocol) => protocol switch
        {
            ProtocolType.SSH1 or ProtocolType.SSH2 => "SSH",
            ProtocolType.Telnet => "Telnet",
            ProtocolType.RDP => "Remote Desktop",
            ProtocolType.WSL => "WSL",
            ProtocolType.PowerShell => "PowerShell",
            ProtocolType.HTTP or ProtocolType.HTTPS => "Web Server",
            _ => string.Empty,
        };

        private void BrowseKey()
        {
            using OpenFileDialog dialog = new() { Filter = FreetermStrings.KeyFiles, CheckFileExists = true };
            try
            {
                string current = _txtKey.Text.Trim().Trim('"');
                if (current.Length > 0) dialog.InitialDirectory = System.IO.Path.GetDirectoryName(current);
            }
            catch (Exception) { /* an odd path just means no starting folder */ }

            if (dialog.ShowDialog(this) == DialogResult.OK) _txtKey.Text = dialog.FileName;
        }

        private void UpdateKeyHint()
        {
            string key = _txtKey.Text.Trim().Trim('"');
            // The only thing worth flagging while typing is a path that does not exist.
            bool missing = key.Length > 0 && !System.IO.File.Exists(Environment.ExpandEnvironmentVariables(key));
            _lblKeyHint.ForeColor = missing ? _palette.Danger : _palette.Muted;
        }

        private void ClearError()
        {
            _lblError.Visible = false;
            _lblError.Text = string.Empty;
        }

        private void Accept()
        {
            string host = _txtHost.Text.Trim();
            bool hostOptional = _protocol is ProtocolType.WSL or ProtocolType.PowerShell or ProtocolType.Terminal;
            if (host.Length == 0 && !hostOptional)
            {
                _lblError.Text = FreetermStrings.HostRequired;
                _lblError.Visible = true;
                _txtHost.Focus();
                return;
            }

            bool ssh = _protocol is ProtocolType.SSH2 or ProtocolType.SSH1;
            string user = _txtUser.Text.Trim();
            string name = _txtName.Text.Trim();
            if (name.Length == 0)
                name = host.Length == 0 ? _typeButtons.First(button => button.Checked).Text : (user.Length > 0 && ssh ? $"{host} ({user})" : host);

            _connection.Protocol = _protocol;
            _connection.Hostname = host;
            _connection.Username = user;
            if (_txtPassword.Enabled)
            {
                // A password that was already stored, or an emptied box, is not a new decision to take.
                string typed = _txtPassword.Text;
                bool newlyTyped = typed.Length > 0 && typed != (_connection.Password ?? string.Empty);
                if (!newlyTyped || mRemoteNG.Freeterm.Passwords.PasswordVault.ShouldStore(mRemoteNG.Freeterm.FreetermSettings.Current.PasswordPolicy, AskToStorePassword))
                    _connection.Password = typed;
            }
            if (_numPort.Enabled) _connection.Port = (int)_numPort.Value;
            _connection.Name = name;

            if (ssh)
            {
                SshOptionsText options = new()
                {
                    X11Forwarding = _chkX11.Checked,
                    Compression = _chkCompression.Checked,
                    PrivateKeyPath = _txtKey.Text,
                    Extra = _txtExtra.Text,
                };
                _connection.SSHOptions = options.ToString();
                _connection.OpeningCommand = _txtCommand.Text.Trim();
                string jump = _cboJump.Text.Trim();
                _connection.SSHTunnelConnectionName = jump == FreetermStrings.None ? string.Empty : jump;
            }

            // Which terminal shows the session: PuTTY unless Freeterm's own one is ticked (SSH only).
            bool ownTerminal = _protocol == ProtocolType.SSH2 && _chkOwnTerminal.Checked;
            bool wasOwnTerminal = _connection.TerminalBackend == mRemoteNG.Connection.Protocol.Terminal.TerminalBackend.Freeterm;
            if (ownTerminal != wasOwnTerminal)
            {
                _connection.Inheritance.TerminalBackend = false;
                _connection.TerminalBackend = ownTerminal
                    ? mRemoteNG.Connection.Protocol.Terminal.TerminalBackend.Freeterm
                    : mRemoteNG.Connection.Protocol.Terminal.TerminalBackend.PuttyNg;
            }

            if (IsPuttyProtocol(_protocol) && _terminalManaged)
            {
                _terminal.TerminalType = _cboTerminalType.Text.Trim();
                _terminal.BackspaceSendsCtrlH = _chkBackspace.Checked;
                _terminal.LogToFile = _chkLog.Checked && _txtLog.Text.Trim().Length > 0;
                _terminal.LogFile = _txtLog.Text.Trim();
                _terminal.ProxyType = (TerminalProxyType)Math.Max(0, _cboProxyType.SelectedIndex);
                _terminal.ProxyHost = _txtProxyHost.Text.Trim();
                _terminal.ProxyPort = (int)_numProxyPort.Value;
                _terminal.ProxyUser = _txtProxyUser.Text.Trim();

                // Only sessions that changed something get a PuTTY saved session of their own.
                string ownSession = PuttyTerminalSettings.SessionNameFor(_connection.ConstantID);
                try
                {
                    if (!_terminal.IsDefault(_puttyStore.LoadDefaults()) || _puttyStore.Exists(ownSession))
                    {
                        _puttyStore.Save(ownSession, _terminal);
                        _connection.PuttySession = ownSession;
                    }
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionStackTrace("Session dialog: saving the terminal settings failed.", ex);
                }
            }

            _connection.TabColor = _tabColor;

            string chosenIcon = _cboIcon.SelectedItem as string ?? string.Empty;
            // A new session whose icon was left alone gets the icon of its type.
            if (_isNew && chosenIcon == _initialIcon)
            {
                string typeIcon = IconFor(_protocol);
                if (typeIcon.Length > 0 && ConnectionIcon.Icons.Contains(typeIcon)) chosenIcon = typeIcon;
            }

            if (chosenIcon.Length > 0) _connection.Icon = chosenIcon;
            string panel = _txtPanel.Text.Trim();
            if (panel.Length > 0) _connection.Panel = panel;
            _connection.Description = _txtComments.Text.Trim();

            DialogResult = DialogResult.OK;
            Close();
        }

        #endregion

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { Themes.ThemeManager.getInstance().ApplyThemeToTitleBar(this); } catch (Exception) { /* cosmetic */ }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _txtHost.Focus();
            _txtHost.SelectAll();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (Image image in _images) image.Dispose();
                _images.Clear();
            }

            base.Dispose(disposing);
        }
    }
}
