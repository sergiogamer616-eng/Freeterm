using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Freeterm;
using mRemoteNG.Freeterm.Passwords;
using mRemoteNG.Themes;
using mRemoteNG.UI.Forms;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>
    /// Freeterm's settings in one window with tabs: General, Terminal, X11, SSH, Display, Toolbar and
    /// Misc. Nothing changes until OK. The options inherited from mRemoteNG stay reachable from Misc.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class SettingsDialog : ToolForm
    {
        private readonly FrmMain _main;
        private readonly FreetermSettings _settings = FreetermSettings.Current;
        private readonly PuttySessionStore _puttyStore = new();
        private readonly List<(Button Header, Control Page)> _tabs = new();
        private readonly FlowLayoutPanel _headers = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 8, 8, 0), Tag = "surface" };
        private readonly Panel _pages = new() { Dock = DockStyle.Fill };

        // General
        private readonly CheckBox _home = Check(FreetermStrings.SettingsOpenHome);
        private readonly ComboBox _policy = Combo(FreetermStrings.PasswordPolicy, 220);
        // Terminal
        private PuttyTerminalSettings _terminal;
        private readonly Button _font = new() { AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
        private readonly Button _foreground = Swatch(FreetermStrings.TextColor);
        private readonly Button _background = Swatch(FreetermStrings.BackgroundColor);
        private readonly CheckBox _highlight = Check(FreetermStrings.SettingsHighlight);
        private readonly CheckBox _log = Check(FreetermStrings.SettingsLogToFolder);
        private readonly TextBox _logFolder = new() { Width = 380, AccessibleName = FreetermStrings.SettingsLogFolder };
        // X11
        private readonly CheckBox _xserver = Check(FreetermStrings.SettingsStartXServer);
        // SSH
        private readonly NumericUpDown _keepAlive = new() { Minimum = 0, Maximum = 3600, Width = 70, AccessibleName = FreetermStrings.SettingsKeepAlive };
        private readonly CheckBox _sftp = Check(FreetermStrings.SettingsSftpPanel);
        private readonly CheckBox _sftpSwitch = Check(FreetermStrings.SettingsSftpSwitch);
        private readonly CheckBox _monitoring = Check(FreetermStrings.SettingsMonitoring);
        // Display
        private readonly ComboBox _theme = Combo(FreetermStrings.SettingsTheme, 220);
        private readonly CheckBox _menuBar = Check(FreetermStrings.SettingsMenuBar);
        private readonly CheckBox _buttonsBar = Check(FreetermStrings.SettingsButtonsBar);
        private readonly ComboBox _buttonMode = Combo(FreetermStrings.SettingsButtonSize, 240);
        private readonly CheckBox _sidebar = Check(FreetermStrings.ViewSidebarShow);
        private readonly ComboBox _sidebarSide = Combo(FreetermStrings.ViewSidebar, 240);
        // Toolbar
        private readonly CheckedListBox _buttons = new() { Width = 300, Height = 260, CheckOnClick = true, IntegralHeight = false, AccessibleName = FreetermStrings.SettingsToolbarButtons };
        private List<string> _buttonIds = new();

        public SettingsDialog(FrmMain main) : base(FreetermStrings.SettingsTitle, 720, 480)
        {
            _main = main;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            Button ok = MakeButton(FreetermStrings.Ok, Accept, primary: true);
            Button cancel = MakeButton(FreetermStrings.Cancel, () => DialogResult = DialogResult.Cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(_pages);
            Controls.Add(_headers);
            Controls.Add(MakeBar(DockStyle.Bottom, ok, cancel));

            AddTab("General", GeneralPage());
            AddTab("Terminal", TerminalPage());
            AddTab("X11", X11Page());
            AddTab("SSH", SshPage());
            AddTab("Display", DisplayPage());
            AddTab("Toolbar", ToolbarPage());
            AddTab("Misc", MiscPage());
            LoadValues();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ShowTab(0);
            PaintSwatches();
        }

        #region Tabs

        private void AddTab(string caption, Control page)
        {
            int index = _tabs.Count;
            Button header = MakeButton(caption, () => ShowTab(index));
            header.Margin = new Padding(0, 0, 4, 0);
            header.AccessibleName = caption;
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            _headers.Controls.Add(header);
            _pages.Controls.Add(page);
            _tabs.Add((header, page));
        }

        private void ShowTab(int index)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                _tabs[i].Page.Visible = i == index;
                Palette.StyleButton(_tabs[i].Header, i == index);
            }
        }

        private static FlowLayoutPanel Page(params Control[] rows)
        {
            FlowLayoutPanel page = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(16, 14, 16, 8) };
            page.Controls.AddRange(rows);
            return page;
        }

        private static FlowLayoutPanel Row(params Control[] controls)
        {
            FlowLayoutPanel row = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
            row.Controls.AddRange(controls);
            return row;
        }

        private static CheckBox Check(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 2, 0, 8) };

        private static ComboBox Combo(string name, int width) => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name };

        private static Button Swatch(string name) => new() { Width = 54, Height = 24, FlatStyle = FlatStyle.Flat, AccessibleName = name, Margin = new Padding(0, 2, 16, 0) };

        private static Label Note(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(0, 0, 0, 10), Tag = "muted" };

        private Control GeneralPage() => Page(
            _home,
            Row(MakeLabel(FreetermStrings.PasswordPolicy), _policy),
            Row(MakeButton(FreetermStrings.PasswordManager + "…", OpenPasswordManager)));

        private Control TerminalPage()
        {
            _font.Click += (_, _) => PickFont();
            _foreground.Click += (_, _) => PickColor(true);
            _background.Click += (_, _) => PickColor(false);
            return Page(
                Note(FreetermStrings.SettingsTerminalNote),
                Row(MakeLabel(FreetermStrings.Font), _font),
                Row(MakeLabel(FreetermStrings.TextColor), _foreground, MakeLabel(FreetermStrings.BackgroundColor), _background),
                _highlight,
                _log,
                Row(_logFolder, MakeButton(FreetermStrings.Browse, PickLogFolder)));
        }

        private Control X11Page()
        {
            bool installed = XServerLauncher.FindExecutable() != null;
            _xserver.Enabled = installed;
            return installed ? Page(_xserver) : Page(_xserver, Note(FreetermStrings.SettingsXServerMissing));
        }

        private Control SshPage() => Page(
            Row(MakeLabel(FreetermStrings.SettingsKeepAlive), _keepAlive),
            Note(FreetermStrings.SettingsKeepAliveNote),
            _sftp, _sftpSwitch, _monitoring);

        private Control DisplayPage()
        {
            List<Control> rows = new();
            if (ThemeManager.getInstance().ThemingActive)
            {
                rows.Add(Row(MakeLabel(FreetermStrings.SettingsTheme), _theme));
                rows.Add(Note(FreetermStrings.SettingsThemeNote));
            }

            rows.AddRange(new Control[]
            {
                _menuBar, _buttonsBar,
                Row(MakeLabel(FreetermStrings.SettingsButtonSize), _buttonMode),
                _sidebar,
                Row(MakeLabel(FreetermStrings.ViewSidebar), _sidebarSide),
            });
            // With both bars hidden there would be no way back, so one of the two always stays on.
            _menuBar.CheckedChanged += (_, _) => { if (!_menuBar.Checked) _buttonsBar.Checked = true; };
            _buttonsBar.CheckedChanged += (_, _) => { if (!_buttonsBar.Checked) _menuBar.Checked = true; };
            return Page(rows.ToArray());
        }

        private Control ToolbarPage()
        {
            FlowLayoutPanel moves = new() { FlowDirection = FlowDirection.TopDown, AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
            Button up = MakeButton(FreetermStrings.SettingsMoveUp, () => MoveButton(-1));
            Button down = MakeButton(FreetermStrings.SettingsMoveDown, () => MoveButton(1));
            Button reset = MakeButton(FreetermStrings.SettingsToolbarReset, () => FillButtons(null));
            foreach (Button button in new[] { up, down, reset }) button.Margin = new Padding(0, 0, 0, 8);
            moves.Controls.AddRange(new Control[] { up, down, reset });
            return Page(Note(FreetermStrings.SettingsToolbarNote), Row(_buttons, moves));
        }

        private Control MiscPage() => Page(
            Note(FreetermStrings.SettingsClassicNote),
            Row(MakeButton(FreetermStrings.SettingsClassic, OpenClassicOptions)));

        #endregion

        #region Values

        private void LoadValues()
        {
            FreetermViewSettings view = _main.ViewSettings;

            _home.Checked = _settings.OpenHomeAtStartup;
            _policy.Items.AddRange(new object[] { FreetermStrings.PolicyAsk, FreetermStrings.PolicyAlways, FreetermStrings.PolicyNever });
            _policy.SelectedIndex = (int)_settings.PasswordPolicy;

            try { _terminal = _puttyStore.LoadDefaults(); }
            catch (Exception ex)
            {
                _terminal = new PuttyTerminalSettings();
                Runtime.MessageCollector.AddExceptionStackTrace("Settings: reading the terminal defaults failed.", ex);
            }

            ShowFont();
            _highlight.Checked = _settings.HighlightOutput;
            _log.Checked = _settings.TerminalLogEnabled;
            _logFolder.Text = _settings.TerminalLogFolder;

            _xserver.Checked = _settings.StartXServerAtStartup;

            _keepAlive.Value = Math.Clamp(_settings.SshKeepAliveSeconds, 0, 3600);
            _sftp.Checked = _settings.SftpPanelEnabled;
            _sftpSwitch.Checked = _settings.SftpAutoSwitch;
            _sftpSwitch.Enabled = _sftp.Checked;
            _sftp.CheckedChanged += (_, _) => _sftpSwitch.Enabled = _sftp.Checked;
            _monitoring.Checked = view.ShowStatusBar;

            ThemeManager themes = ThemeManager.getInstance();
            if (themes.ThemingActive)
            {
                foreach (ThemeInfo theme in themes.LoadThemes().OrderBy(theme => theme.Name)) _theme.Items.Add(theme.Name);
                _theme.SelectedItem = Properties.OptionsThemePage.Default.ThemeName;
                if (_theme.SelectedIndex < 0) _theme.SelectedItem = themes.ActiveTheme?.Name;
            }

            _menuBar.Checked = view.ShowMenuBar;
            _buttonsBar.Checked = view.ShowButtonsBar;
            _buttonMode.Items.AddRange(new object[] { FreetermStrings.ViewCaptions, FreetermStrings.ViewStandard, FreetermStrings.ViewSmall });
            _buttonMode.SelectedIndex = (int)view.ButtonMode;
            _sidebar.Checked = view.ShowSidebar;
            _sidebarSide.Items.AddRange(new object[] { FreetermStrings.ViewSidebarLeft, FreetermStrings.ViewSidebarRight });
            _sidebarSide.SelectedIndex = view.SidebarOnRight ? 1 : 0;

            FillButtons(_settings.ToolbarButtons);
        }

        // Shown buttons first, in their order, then the hidden ones unchecked.
        private void FillButtons(IEnumerable<string> saved)
        {
            List<string> shown = FreetermSettings.NormalizeToolbar(saved);
            _buttonIds = shown.Concat(FreetermSettings.StandardToolbar.Where(id => !shown.Contains(id))).ToList();
            _buttons.Items.Clear();
            foreach (string id in _buttonIds) _buttons.Items.Add(_main.ToolbarCaption(id), shown.Contains(id));
        }

        private void MoveButton(int step)
        {
            int from = _buttons.SelectedIndex, to = from + step;
            if (from < 0 || to < 0 || to >= _buttonIds.Count) return;
            bool wasChecked = _buttons.GetItemChecked(from);
            object caption = _buttons.Items[from];
            string id = _buttonIds[from];
            _buttons.Items.RemoveAt(from);
            _buttonIds.RemoveAt(from);
            _buttons.Items.Insert(to, caption);
            _buttonIds.Insert(to, id);
            _buttons.SetItemChecked(to, wasChecked);
            _buttons.SelectedIndex = to;
        }

        private void ShowFont() => _font.Text = $"{_terminal.FontName}, {_terminal.FontSize}";

        private void PaintSwatches()
        {
            _foreground.BackColor = _terminal.Foreground;
            _background.BackColor = _terminal.Background;
            _foreground.FlatAppearance.BorderColor = _background.FlatAppearance.BorderColor = Palette.Border;
        }

        private void PickFont()
        {
            using FontDialog dialog = new() { FixedPitchOnly = true, ShowEffects = false, AllowVerticalFonts = false };
            try { dialog.Font = new Font(_terminal.FontName, _terminal.FontSize); } catch (ArgumentException) { /* font not installed */ }
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            _terminal.FontName = dialog.Font.Name;
            _terminal.FontSize = Math.Clamp((int)Math.Round(dialog.Font.SizeInPoints), 6, 72);
            ShowFont();
        }

        private void PickColor(bool foreground)
        {
            using ColorDialog dialog = new() { Color = foreground ? _terminal.Foreground : _terminal.Background, FullOpen = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (foreground) _terminal.Foreground = dialog.Color;
            else _terminal.Background = dialog.Color;
            PaintSwatches();
        }

        private void PickLogFolder()
        {
            using FolderBrowserDialog dialog = new() { SelectedPath = _logFolder.Text };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            _logFolder.Text = dialog.SelectedPath;
            _log.Checked = true;
        }

        private void OpenPasswordManager()
        {
            using PasswordManagerForm passwords = new();
            passwords.ShowDialog(this);
            _policy.SelectedIndex = (int)_settings.PasswordPolicy;
        }

        private void OpenClassicOptions()
        {
            DialogResult = DialogResult.Cancel;
            AppWindows.Show(WindowType.Options);
        }

        private void Accept()
        {
            string folder = _logFolder.Text.Trim();
            if (_log.Checked && (folder.Length == 0 || !Directory.Exists(folder)))
            {
                ShowTab(1);
                ShowError(FreetermStrings.SettingsLogFolderMissing);
                return;
            }

            try
            {
                _settings.OpenHomeAtStartup = _home.Checked;
                _settings.PasswordPolicy = (PasswordSavePolicy)_policy.SelectedIndex;
                _settings.HighlightOutput = _highlight.Checked;
                _settings.TerminalLogEnabled = _log.Checked;
                _settings.TerminalLogFolder = folder;
                _settings.StartXServerAtStartup = _xserver.Checked;
                _settings.SshKeepAliveSeconds = (int)_keepAlive.Value;
                _settings.SftpPanelEnabled = _sftp.Checked;
                _settings.SftpAutoSwitch = _sftpSwitch.Checked;
                List<string> shown = _buttonIds.Where((_, index) => _buttons.GetItemChecked(index)).ToList();
                _settings.ToolbarButtons = FreetermSettings.NormalizeToolbar(shown);
                _settings.Save();

                // The terminal defaults live where the terminal reads them: a saved session of their own.
                _terminal.LogToFile = _log.Checked;
                _terminal.LogFile = _log.Checked ? PuttySessionStore.LogFileIn(folder) : string.Empty;
                _puttyStore.SaveDefaults(_terminal, _settings.SshKeepAliveSeconds);

                FreetermViewSettings view = _main.ViewSettings;
                view.ShowMenuBar = _menuBar.Checked;
                view.ShowButtonsBar = _buttonsBar.Checked;
                view.ButtonMode = (ToolbarButtonMode)_buttonMode.SelectedIndex;
                view.ShowSidebar = _sidebar.Checked;
                view.SidebarOnRight = _sidebarSide.SelectedIndex == 1;
                view.ShowStatusBar = _monitoring.Checked;
                _main.ApplyViewSettings(save: true);
                _main.ApplyFreetermSettings();

                if (_theme.SelectedItem is string theme && theme != Properties.OptionsThemePage.Default.ThemeName)
                {
                    ThemeInfo chosen = ThemeManager.getInstance().getTheme(theme);
                    Properties.OptionsThemePage.Default.ThemeName = theme;
                    if (chosen != null) Properties.OptionsThemePage.Default.IsActiveThemeDark = ThemeManager.IsThemeDark(chosen);
                    Properties.OptionsThemePage.Default.Save();
                    MessageBox.Show(this, FreetermStrings.SettingsThemeRestart, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Saving the Freeterm settings failed.", ex);
                ShowError(ex);
                return;
            }

            DialogResult = DialogResult.OK;
        }

        #endregion
    }
}
