using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Themes;
using mRemoteNG.UI.Window;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// The start tab: the product name and the three things a user does first.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class HomeWindow : BaseWindow
    {
        private readonly Label _title = new();
        private readonly Label _tagline = new();
        private readonly Label _hint = new();
        private readonly Button _newSession = new();
        private readonly Button _showSessions = new();
        private readonly Button _settings = new();
        private readonly FlowLayoutPanel _column = new();
        private readonly FlowLayoutPanel _actions = new();

        public event EventHandler NewSessionRequested;
        public event EventHandler ShowSessionsRequested;
        public event EventHandler SettingsRequested;

        public HomeWindow()
        {
            DockAreas = DockAreas.Document;
            HideOnClose = true;
            Icon = Properties.Resources.mRemoteNG_Icon;
            AutoScroll = true;
            Padding = new Padding(56, 48, 56, 32);

            _title.AutoSize = true;
            _title.Text = "Freeterm";
            _title.Font = new Font("Segoe UI Semibold", 26F, FontStyle.Regular, GraphicsUnit.Point);
            _title.Margin = new Padding(0, 0, 0, 2);

            _tagline.AutoSize = true;
            _tagline.Font = new Font("Segoe UI", 11F, FontStyle.Regular, GraphicsUnit.Point);
            _tagline.Margin = new Padding(3, 0, 0, 28);

            _actions.AutoSize = true;
            _actions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _actions.FlowDirection = FlowDirection.LeftToRight;
            _actions.WrapContents = true;
            _actions.Margin = new Padding(0, 0, 0, 28);
            foreach (Button button in new[] { _newSession, _showSessions, _settings })
            {
                button.AutoSize = true;
                button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                button.FlatStyle = FlatStyle.Flat;
                button.Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point);
                button.Padding = new Padding(16, 8, 16, 8);
                button.Margin = new Padding(3, 0, 9, 9);
                button.Cursor = Cursors.Hand;
                button.UseVisualStyleBackColor = false;
                _actions.Controls.Add(button);
            }

            _newSession.Click += (s, e) => NewSessionRequested?.Invoke(this, EventArgs.Empty);
            _showSessions.Click += (s, e) => ShowSessionsRequested?.Invoke(this, EventArgs.Empty);
            _settings.Click += (s, e) => SettingsRequested?.Invoke(this, EventArgs.Empty);

            _hint.AutoSize = true;
            _hint.MaximumSize = new Size(560, 0);
            _hint.Font = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            _hint.Margin = new Padding(3, 0, 0, 0);

            _column.Dock = DockStyle.Fill;
            _column.FlowDirection = FlowDirection.TopDown;
            _column.WrapContents = false;
            _column.AutoScroll = true;
            _column.Controls.Add(_title);
            _column.Controls.Add(_tagline);
            _column.Controls.Add(_actions);
            _column.Controls.Add(_hint);
            Controls.Add(_column);

            ApplyLanguage();
            ApplyHomeTheme();
            ThemeManager.getInstance().ThemeChanged += ApplyHomeTheme;
        }

        public void ApplyLanguage()
        {
            SetFormText(FreetermStrings.Home);
            _tagline.Text = FreetermStrings.HomeTagline;
            _newSession.Text = FreetermStrings.HomeNewSession;
            _showSessions.Text = FreetermStrings.HomeShowSessions;
            _settings.Text = FreetermStrings.HomeSettings;
            _hint.Text = FreetermStrings.HomeHint;
        }

        private void ApplyHomeTheme()
        {
            ThemeManager themeManager = ThemeManager.getInstance();
            Color back = SystemColors.Window;
            if (themeManager.ActiveAndExtended)
            {
                Color themed = themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
                if (!themed.IsEmpty && themed.A != 0) back = themed;
            }

            bool dark = back.GetBrightness() < 0.5f;
            Color text = dark ? Color.FromArgb(236, 239, 244) : Color.FromArgb(24, 28, 36);
            Color muted = dark ? Color.FromArgb(160, 168, 180) : Color.FromArgb(88, 96, 108);
            Color accent = dark ? Color.FromArgb(45, 212, 160) : Color.FromArgb(12, 138, 104);
            Color accentHover = dark ? Color.FromArgb(84, 224, 180) : Color.FromArgb(9, 116, 88);
            Color accentText = dark ? Color.FromArgb(10, 28, 24) : Color.White;
            Color surface = dark ? Lighten(back, 14) : Lighten(back, -10);
            Color surfaceHover = dark ? Lighten(back, 26) : Lighten(back, -20);
            Color border = dark ? Lighten(back, 40) : Lighten(back, -44);

            BackColor = back;
            ForeColor = text;
            _column.BackColor = back;
            _actions.BackColor = back;
            _title.ForeColor = text;
            _tagline.ForeColor = muted;
            _hint.ForeColor = muted;

            StyleButton(_newSession, accent, accentHover, accentText, accent);
            StyleButton(_showSessions, surface, surfaceHover, text, border);
            StyleButton(_settings, surface, surfaceHover, text, border);
        }

        private static void StyleButton(Button button, Color back, Color hover, Color text, Color border)
        {
            button.BackColor = back;
            button.ForeColor = text;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = border;
            button.FlatAppearance.MouseOverBackColor = hover;
            button.FlatAppearance.MouseDownBackColor = back;
        }

        private static Color Lighten(Color color, int amount) => Color.FromArgb(
            Math.Clamp(color.R + amount, 0, 255),
            Math.Clamp(color.G + amount, 0, 255),
            Math.Clamp(color.B + amount, 0, 255));

        protected override void Dispose(bool disposing)
        {
            if (disposing) ThemeManager.getInstance().ThemeChanged -= ApplyHomeTheme;
            base.Dispose(disposing);
        }
    }
}
