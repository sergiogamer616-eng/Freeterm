using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Connection;
using mRemoteNG.Container;
using mRemoteNG.Freeterm;
using mRemoteNG.Resources.Language;
using mRemoteNG.Themes;
using mRemoteNG.UI.Forms;
using mRemoteNG.UI.Freeterm;
using mRemoteNG.UI.Freeterm.Toolbox;

namespace mRemoteNG.UI.Controls
{
    /// <summary>
    /// Freeterm's main toolbar: a row of large icon-over-label buttons for the most used
    /// actions. Icons are glyphs of the Windows icon font, drawn at the current DPI and in
    /// the current theme's colours, so no image assets are needed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class FreetermToolbar : ToolStrip
    {
        // Glyphs shared by "Segoe Fluent Icons" (Windows 11) and "Segoe MDL2 Assets" (Windows 10).
        private const string GlyphSession = "";
        private const string GlyphServers = "\uE968";
        private const string GlyphStar = "\uE734";
        private const string GlyphView = "\uE890";
        private const string GlyphSplit = "\uE8A9";
        private const string GlyphTunneling = "\uE8AB";
        private const string GlyphXServer = "\uE7F4";
        private const string GlyphTools = "";
        private const string GlyphMultiExec = "";
        private const string GlyphSettings = "";
        private const string GlyphHelp = "";
        private const string GlyphExit = "";

        private const int LogicalIconSize = 26;
        private const int LogicalMinButtonWidth = 64;
        private const int LogicalHeight = 62;

        // Hover is seen many times a day: keep the fade short and let it leave faster than it arrives.
        private const double HoverInMs = 120;
        private const double HoverOutMs = 80;

        private readonly FrmMain _mainForm;
        private readonly System.Windows.Forms.Timer _hoverTimer = new() { Interval = 15 };
        private readonly Dictionary<ToolStripItem, HoverState> _hover = new();
        private readonly List<(ToolStripItem Item, string Glyph)> _glyphs = [];
        private readonly List<Image> _ownedImages = [];
        private readonly List<Image> _menuImages = [];
        private Font _sectionFont;

        private readonly ToolStripButton _btnSession;
        private readonly ToolStripButton _btnServers;
        private readonly ToolStripDropDownButton _btnTools;
        private readonly ToolStripDropDownButton _btnSessions;
        private readonly ToolStripDropDownButton _btnView;
        private readonly ToolStripDropDownButton _btnSplit;
        private readonly ToolStripButton _btnTunneling;
        private readonly ToolStripButton _btnXServer;
        private ToolbarButtonMode _buttonMode = ToolbarButtonMode.Captions;
        private readonly ToolStripButton _btnMultiExec;
        private readonly ToolStripButton _btnSettings;
        private readonly ToolStripButton _btnHelp;
        private readonly ToolStripButton _btnExit;

        private DateTime _lastTick = DateTime.UtcNow;

        internal Color Accent { get; private set; } = Color.FromArgb(45, 212, 160);
        internal Color HoverFill { get; private set; } = Color.FromArgb(40, 255, 255, 255);
        internal Color PressedFill { get; private set; } = Color.FromArgb(70, 255, 255, 255);
        internal Color SeparatorColor { get; private set; } = Color.FromArgb(40, 255, 255, 255);
        internal Color MenuBack { get; private set; } = SystemColors.Menu;
        internal Color MenuHover { get; private set; } = SystemColors.MenuHighlight;
        internal Color MenuBorder { get; private set; } = SystemColors.ControlDark;

        public FreetermToolbar(FrmMain mainForm)
        {
            _mainForm = mainForm ?? throw new ArgumentNullException(nameof(mainForm));

            Name = "freetermToolbar";
            Dock = DockStyle.Top;
            AutoSize = false;
            GripStyle = ToolStripGripStyle.Hidden;
            CanOverflow = true;
            Stretch = true;
            ShowItemToolTips = true;
            Renderer = new FreetermToolbarRenderer(this);

            _btnSession = AddButton(GlyphSession, (_, _) => NewSession());
            // Same order as the bar this one is modelled on: session, servers, tools, sessions,
            // view, split, MultiExec, tunnelling, settings, help; X server and exit at the far end.
            _btnServers = AddButton(GlyphServers, (_, _) => ToolForm.ShowSingle("servers", () => new ServersForm()));
            _btnTools = AddDropDown(GlyphTools, BuildToolsMenu);
            _btnSessions = AddDropDown(GlyphStar, BuildSessionsMenu);
            _btnView = AddDropDown(GlyphView, BuildViewMenu);
            _btnSplit = AddDropDown(GlyphSplit, BuildSplitMenu);
            _btnMultiExec = AddButton(GlyphMultiExec, (_, _) => _mainForm.ToggleMultiSshToolbar());
            _btnTunneling = AddButton(GlyphTunneling, (_, _) => ToolForm.ShowSingle("tunnels", () => new TunnelsForm()));
            Items.Add(new ToolStripSeparator());
            _btnSettings = AddButton(GlyphSettings, (_, _) => _mainForm.ShowFreetermSettings());
            _btnHelp = AddButton(GlyphHelp, (_, _) => ShowAbout());

            _btnExit = AddButton(GlyphExit, (_, _) => _mainForm.Close());
            _btnExit.Alignment = ToolStripItemAlignment.Right;
            // Right-aligned items are laid out from the edge inwards: added second, it sits left of Exit.
            _btnXServer = AddButton(GlyphXServer, (_, _) => ToggleXServer());
            _btnXServer.Alignment = ToolStripItemAlignment.Right;

            _hoverTimer.Tick += HoverTimer_Tick;
            _separator = Items.OfType<ToolStripSeparator>().First();
            _buttonsById = new Dictionary<string, ToolStripItem>
            {
                ["session"] = _btnSession, ["servers"] = _btnServers, ["tools"] = _btnTools, ["sessions"] = _btnSessions,
                ["view"] = _btnView, ["split"] = _btnSplit, ["multiexec"] = _btnMultiExec, ["tunneling"] = _btnTunneling,
                ["settings"] = _btnSettings, ["help"] = _btnHelp, ["xserver"] = _btnXServer, ["exit"] = _btnExit,
            };

            ApplyLanguage();
            ApplyTheme();
        }

        #region Public surface

        private readonly ToolStripSeparator _separator;
        private readonly Dictionary<string, ToolStripItem> _buttonsById;

        /// <summary>The caption of a button, for the settings window that lets the user pick and order them.</summary>
        internal string CaptionOf(string id) => _buttonsById.TryGetValue(id, out ToolStripItem item) ? item.Text : id;

        /// <summary>
        /// Shows these buttons in this order and hides the rest. The X server and Exit buttons stay
        /// at the far end; the separator stays in front of the settings button.
        /// </summary>
        internal void ApplyButtons(IEnumerable<string> order)
        {
            List<string> ids = mRemoteNG.Freeterm.FreetermSettings.NormalizeToolbar(order);
            SuspendLayout();
            try
            {
                Items.Clear();
                foreach (string id in ids.Where(id => _buttonsById[id].Alignment != ToolStripItemAlignment.Right))
                {
                    if (id == "settings" && Items.Count > 0) Items.Add(_separator);
                    Items.Add(_buttonsById[id]);
                }

                // Right-aligned items are laid out from the edge inwards, so the last of the list goes in first.
                foreach (string id in ids.Where(id => _buttonsById[id].Alignment == ToolStripItemAlignment.Right).Reverse())
                    Items.Add(_buttonsById[id]);
            }
            finally
            {
                ResumeLayout();
            }

            RebuildLayout();
        }

        public void ApplyLanguage()
        {
            SetText(_btnSession, FreetermStrings.Session, FreetermStrings.SessionTip);
            SetText(_btnSessions, FreetermStrings.Sessions, FreetermStrings.SessionsTip);
            SetText(_btnServers, FreetermStrings.Servers, FreetermStrings.ServersTip);
            SetText(_btnView, FreetermStrings.View, FreetermStrings.ViewTip);
            SetText(_btnSplit, FreetermStrings.Split, FreetermStrings.SplitTip);
            SetText(_btnTunneling, FreetermStrings.Tunneling, FreetermStrings.TunnelingTip);
            SetText(_btnXServer, FreetermStrings.XServer, FreetermStrings.XServerTip);
            SetText(_btnTools, FreetermStrings.Tools, FreetermStrings.ToolsTip);
            SetText(_btnMultiExec, FreetermStrings.MultiExec, FreetermStrings.MultiExecTip);
            SetText(_btnSettings, FreetermStrings.Settings, FreetermStrings.SettingsTip);
            SetText(_btnHelp, FreetermStrings.Help, FreetermStrings.HelpTip);
            SetText(_btnExit, FreetermStrings.Exit, FreetermStrings.ExitTip);
            RebuildLayout();
        }

        public void ApplyTheme()
        {
            ThemeManager themeManager = ThemeManager.getInstance();
            Color back = SystemColors.Control;
            if (themeManager.ActiveAndExtended)
            {
                Color themed = themeManager.ActiveTheme.ExtendedPalette.getColor("CommandBarMenuDefault_Background");
                if (!themed.IsEmpty && themed.A != 0) back = themed;
            }

            bool dark = back.GetBrightness() < 0.5f;
            BackColor = back;
            ForeColor = dark ? Color.FromArgb(232, 236, 242) : Color.FromArgb(28, 32, 40);
            // The bright accent washes out on a light bar, so it gets a deeper tone there.
            Accent = dark ? Color.FromArgb(45, 212, 160) : Color.FromArgb(12, 138, 104);
            HoverFill = dark ? Color.FromArgb(36, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0);
            PressedFill = dark ? Color.FromArgb(64, 255, 255, 255) : Color.FromArgb(48, 0, 0, 0);
            SeparatorColor = dark ? Color.FromArgb(44, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0);

            MenuBack = Shift(back, dark ? 10 : -6);
            MenuHover = Shift(back, dark ? 34 : -28);
            MenuBorder = Shift(back, dark ? 48 : -60);

            RebuildLayout();
        }

        private static Color Shift(Color color, int amount) => Color.FromArgb(
            Math.Clamp(color.R + amount, 0, 255),
            Math.Clamp(color.G + amount, 0, 255),
            Math.Clamp(color.B + amount, 0, 255));

        internal double GetHoverAmount(ToolStripItem item) =>
            _hover.TryGetValue(item, out HoverState state) ? EaseOut(state.Progress) : 0;

        #endregion

        #region Layout and icons

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RebuildLayout();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            RebuildLayout();
        }

        private float DpiScale => (IsHandleCreated ? DeviceDpi : 96) / 96f;

        private void RebuildLayout()
        {
            float scale = DpiScale;
            bool captions = _buttonMode == ToolbarButtonMode.Captions;
            bool small = _buttonMode == ToolbarButtonMode.Small;
            int logicalHeight = captions ? LogicalHeight : small ? 34 : 46;
            int iconSize = (int)Math.Round((small ? 18 : LogicalIconSize) * scale);
            int minWidth = (int)Math.Round((captions ? LogicalMinButtonWidth : logicalHeight) * scale);
            int buttonHeight = (int)Math.Round((logicalHeight - 8) * scale);
            int textPadding = (int)Math.Round(18 * scale);

            SuspendLayout();
            try
            {
                ImageScalingSize = new Size(iconSize, iconSize);
                Height = (int)Math.Round(logicalHeight * scale);
                Padding = new Padding((int)Math.Round(6 * scale), (int)Math.Round(4 * scale), (int)Math.Round(6 * scale), (int)Math.Round(4 * scale));

                List<Image> previous = [.. _ownedImages];
                _ownedImages.Clear();

                foreach ((ToolStripItem item, string glyph) in _glyphs)
                {
                    Image image = DrawGlyph(glyph, iconSize, item == _btnExit ? Accent : ForeColor);
                    _ownedImages.Add(image);
                    item.Image = image;
                    item.AutoSize = false;
                    item.DisplayStyle = captions ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Image;
                    // Wide enough for the whole label: a clipped label is worse than an uneven row.
                    int textWidth = captions ? TextRenderer.MeasureText(item.Text ?? string.Empty, item.Font).Width + textPadding : 0;
                    item.Size = new Size(Math.Max(minWidth, textWidth), buttonHeight);
                    item.ForeColor = ForeColor;
                }

                foreach (Image image in previous) image.Dispose();
            }
            finally
            {
                ResumeLayout(true);
            }

            Invalidate();
        }

        internal static Bitmap DrawGlyph(string glyph, int size, Color color)
        {
            Bitmap bitmap = new(size, size);
            using Graphics graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.Transparent);
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            using Font font = CreateIconFont(size * 0.80f);
            using SolidBrush brush = new(color);
            using StringFormat format = new(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap,
            };
            graphics.DrawString(glyph, font, brush, new RectangleF(0, 0, size, size), format);
            return bitmap;
        }

        private static Font CreateIconFont(float pixelSize)
        {
            foreach (string family in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                Font font = new(family, pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
                // GDI+ silently substitutes a missing family; only keep the font if it is the one asked for.
                if (string.Equals(font.Name, family, StringComparison.OrdinalIgnoreCase)) return font;
                font.Dispose();
            }

            return new Font("Segoe UI Symbol", pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        /// <summary>Captions under the icons, icons only, or small icons only.</summary>
        internal ToolbarButtonMode ButtonMode
        {
            get => _buttonMode;
            set
            {
                if (_buttonMode == value) return;
                _buttonMode = value;
                RebuildLayout();
            }
        }

        private ToolStripDropDownButton AddDropDown(string glyph, Action build)
        {
            ToolStripDropDownButton button = new() { ShowDropDownArrow = false };
            button.DropDownOpening += (_, _) =>
            {
                try { build(); }
                catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Freeterm toolbar: building a menu failed.", ex); }
            };
            // A placeholder so the drop-down opens the first time; replaced when it opens.
            button.DropDownItems.Add(new ToolStripMenuItem());
            Register(button, glyph);
            return button;
        }

        private ToolStripButton AddButton(string glyph, EventHandler onClick)
        {
            ToolStripButton button = new();
            button.Click += onClick;
            Register(button, glyph);
            return button;
        }

        private void Register(ToolStripItem item, string glyph)
        {
            item.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            item.TextImageRelation = TextImageRelation.ImageAboveText;
            item.ImageScaling = ToolStripItemImageScaling.None;
            item.Margin = new Padding(1, 0, 1, 0);
            item.MouseEnter += (_, _) => SetHoverTarget(item, true);
            item.MouseLeave += (_, _) => SetHoverTarget(item, false);
            _glyphs.Add((item, glyph));
            Items.Add(item);
        }

        private static void SetText(ToolStripItem item, string text, string toolTip)
        {
            item.Text = text;
            item.ToolTipText = toolTip;
            item.AccessibleName = text;
            item.AccessibleDescription = toolTip;
        }

        #endregion

        #region Hover fade

        private sealed class HoverState
        {
            public double Progress;
            public bool Target;
        }

        private void SetHoverTarget(ToolStripItem item, bool hovered)
        {
            if (!_hover.TryGetValue(item, out HoverState state))
            {
                state = new HoverState();
                _hover[item] = state;
            }

            state.Target = hovered;

            // Honour the Windows "show animations" setting: no fade, just the end state.
            if (!SystemInformation.UIEffectsEnabled || !SystemInformation.IsMenuAnimationEnabled)
            {
                state.Progress = hovered ? 1 : 0;
                Invalidate(item.Bounds);
                return;
            }

            if (_hoverTimer.Enabled) return;
            _lastTick = DateTime.UtcNow;
            _hoverTimer.Start();
        }

        private void HoverTimer_Tick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double elapsed = Math.Min((now - _lastTick).TotalMilliseconds, 50);
            _lastTick = now;

            bool anyMoving = false;
            foreach (KeyValuePair<ToolStripItem, HoverState> pair in _hover)
            {
                HoverState state = pair.Value;
                double goal = state.Target ? 1 : 0;
                if (Math.Abs(state.Progress - goal) < 0.001) continue;

                double step = elapsed / (state.Target ? HoverInMs : HoverOutMs);
                state.Progress = state.Target
                    ? Math.Min(1, state.Progress + step)
                    : Math.Max(0, state.Progress - step);
                if (Math.Abs(state.Progress - goal) >= 0.001) anyMoving = true;
                Invalidate(pair.Key.Bounds);
            }

            if (!anyMoving) _hoverTimer.Stop();
        }

        private static double EaseOut(double t)
        {
            double inverse = 1 - Math.Clamp(t, 0, 1);
            return 1 - inverse * inverse * inverse;
        }

        #endregion

        #region Actions

        internal void NewSession()
        {
            SessionActions.NewSession();
        }

        internal void ShowSessions()
        {
            try
            {
                _mainForm.ShowSidePanel(AppWindows.TreeForm);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Freeterm toolbar: showing the sessions panel failed.", ex);
            }
        }

        private void ShowAbout()
        {
            try
            {
                if (frmAbout.Instance == null || frmAbout.Instance.IsDisposed)
                    frmAbout.Instance = new frmAbout();
                frmAbout.Instance.Show(_mainForm.pnlDock);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Freeterm toolbar: showing the about window failed.", ex);
            }
        }

        // Empties a drop-down and gives it the menu colours; every menu is rebuilt each time it opens.
        private ToolStripItemCollection ResetMenu(ToolStripDropDownButton button)
        {
            ToolStripItemCollection items = button.DropDownItems;
            button.DropDown.BackColor = MenuBack;
            button.DropDown.ForeColor = ForeColor;
            foreach (ToolStripItem old in items.Cast<ToolStripItem>().ToList()) old.Dispose();
            items.Clear();
            return items;
        }

        private ToolStripMenuItem MenuItem(string text, Action onClick, bool isChecked = false)
        {
            ToolStripMenuItem item = new(text) { ForeColor = ForeColor, Checked = isChecked };
            item.Click += (_, _) =>
            {
                try { onClick(); }
                catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Freeterm toolbar: \"" + text + "\" failed.", ex); }
            };
            return item;
        }

        // Headers use the menu's own font: nothing to dispose when the menu is rebuilt.
        private ToolStripLabel MenuHeader(string text) => new(text) { ForeColor = Accent };

        private void BuildSessionsMenu()
        {
            ToolStripItemCollection items = ResetMenu(_btnSessions);
            items.Add(MenuItem(FreetermStrings.SessionsPanel, ShowSessions));
            items.Add(new ToolStripSeparator());

            mRemoteNG.Tools.ConnectionsTreeToMenuItemsConverter converter = new()
            {
                MouseUpEventHandler = (sender, e) =>
                {
                    // A folder only opens its sub-menu; a session connects.
                    if (e.Button != MouseButtons.Left || sender is not ToolStripMenuItem { Tag: ConnectionInfo connection } || connection is ContainerInfo) return;
                    _btnSessions.HideDropDown();
                    Runtime.ConnectionInitiator.OpenConnection(connection);
                },
            };
            // ReSharper disable once CoVariantArrayConversion
            items.AddRange(converter.CreateToolStripDropDownItems(Runtime.ConnectionsService.ConnectionTreeModel).ToArray());
        }

        private void BuildViewMenu()
        {
            ToolStripItemCollection items = ResetMenu(_btnView);
            FreetermViewSettings view = _mainForm.ViewSettings;

            void Bars(bool menu, bool buttons) { view.ShowMenuBar = menu; view.ShowButtonsBar = buttons; _mainForm.ApplyViewSettings(save: true); }
            void Mode(ToolbarButtonMode mode) { view.ButtonMode = mode; _mainForm.ApplyViewSettings(save: true); }

            items.Add(MenuHeader(FreetermStrings.ViewBars));
            items.Add(MenuItem(FreetermStrings.ViewMenuOnly, () => Bars(true, false), view.ShowMenuBar && !view.ShowButtonsBar));
            items.Add(MenuItem(FreetermStrings.ViewButtonsOnly, () => Bars(false, true), !view.ShowMenuBar && view.ShowButtonsBar));
            items.Add(MenuItem(FreetermStrings.ViewBoth, () => Bars(true, true), view.ShowMenuBar && view.ShowButtonsBar));
            items.Add(new ToolStripSeparator());
            items.Add(MenuHeader(FreetermStrings.ViewButtons));
            items.Add(MenuItem(FreetermStrings.ViewSmall, () => Mode(ToolbarButtonMode.Small), view.ButtonMode == ToolbarButtonMode.Small));
            items.Add(MenuItem(FreetermStrings.ViewStandard, () => Mode(ToolbarButtonMode.Standard), view.ButtonMode == ToolbarButtonMode.Standard));
            items.Add(MenuItem(FreetermStrings.ViewCaptions, () => Mode(ToolbarButtonMode.Captions), view.ButtonMode == ToolbarButtonMode.Captions));
            items.Add(new ToolStripSeparator());
            items.Add(MenuHeader(FreetermStrings.ViewSidebar));
            items.Add(MenuItem(FreetermStrings.ViewSidebarShow, () => { view.ShowSidebar = !view.ShowSidebar; _mainForm.ApplyViewSettings(save: true); }, view.ShowSidebar));
            items.Add(MenuItem(FreetermStrings.ViewSidebarLeft, () => { view.SidebarOnRight = false; _mainForm.ApplyViewSettings(save: true); }, !view.SidebarOnRight));
            items.Add(MenuItem(FreetermStrings.ViewSidebarRight, () => { view.SidebarOnRight = true; _mainForm.ApplyViewSettings(save: true); }, view.SidebarOnRight));
            items.Add(new ToolStripSeparator());
            items.Add(MenuItem(FreetermStrings.ViewStatusBar, () => { view.ShowStatusBar = !view.ShowStatusBar; _mainForm.ApplyViewSettings(save: true); }, view.ShowStatusBar));
        }

        private void BuildSplitMenu()
        {
            ToolStripItemCollection items = ResetMenu(_btnSplit);
            items.Add(MenuItem(FreetermStrings.SplitSingle, () => _mainForm.SplitTerminals(SplitMode.Single)));
            items.Add(MenuItem(FreetermStrings.SplitSideBySide, () => _mainForm.SplitTerminals(SplitMode.SideBySide)));
            items.Add(MenuItem(FreetermStrings.SplitStacked, () => _mainForm.SplitTerminals(SplitMode.Stacked)));
            items.Add(MenuItem(FreetermStrings.SplitFour, () => _mainForm.SplitTerminals(SplitMode.Four)));
        }

        private void ToggleXServer()
        {
            try
            {
                ToolCatalog.ToggleXServer();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Freeterm toolbar: the X server could not be switched.", ex);
                MessageBox.Show(_mainForm, ex.Message, FreetermStrings.XServer, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BuildToolsMenu()
        {
            ToolStripItemCollection items = ResetMenu(_btnTools);
            foreach (Image image in _menuImages) image.Dispose();
            _menuImages.Clear();

            // Freeterm's own tools first, under the same sections as the tools panel.
            string section = null;
            Font sectionFont = new(_btnTools.DropDown.Font, FontStyle.Bold);
            _btnTools.DropDown.Closed -= DisposeSectionFont;
            _btnTools.DropDown.Closed += DisposeSectionFont;
            _sectionFont = sectionFont;
            foreach (ToolEntry tool in ToolCatalog.All())
            {
                if (tool.Section != section)
                {
                    section = tool.Section;
                    if (items.Count > 0) items.Add(new ToolStripSeparator());
                    items.Add(new ToolStripLabel(section) { Font = sectionFont, ForeColor = Accent });
                }

                ToolEntry entry = tool;
                Image icon = DrawGlyph(tool.Glyph, 16, ForeColor);
                _menuImages.Add(icon);
                ToolStripMenuItem toolItem = new(tool.Name) { Image = icon, ForeColor = ForeColor };
                toolItem.Click += (_, _) => ToolCatalog.Launch(entry);
                items.Add(toolItem);
            }

            items.Add(new ToolStripSeparator());
            ToolStripMenuItem toolsPanel = new(FreetermStrings.ToolsPanel) { ForeColor = ForeColor };
            toolsPanel.Click += (_, _) => _mainForm.ShowSidePanel(AppWindows.ToolsForm);
            items.Add(toolsPanel);

            ToolStripMenuItem externalTools = new(Language.ExternalTool) { ForeColor = ForeColor };
            externalTools.Click += (_, _) => AppWindows.Show(WindowType.ExternalApps);
            items.Add(externalTools);

            try
            {
                foreach (var plugin in Runtime.PluginService.GetToolsMenuPlugins().OrderBy(plugin => plugin.ToolWindow.SortOrder))
                {
                    // The port scanner already has its place in the Network section above.
                    if (plugin.Id == "mRp.PortScan") continue;
                    string pluginId = plugin.Id;
                    ToolStripMenuItem item = new(plugin.ToolWindow.MenuText) { Image = plugin.ToolWindow.Icon, ForeColor = ForeColor };
                    item.Click += (_, _) => Runtime.PluginService.ShowToolWindow(pluginId);
                    items.Add(item);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Freeterm toolbar: listing the plugin tools failed.", ex);
            }
        }

        private void DisposeSectionFont(object sender, ToolStripDropDownClosedEventArgs e)
        {
            // The labels are rebuilt, with a new font, every time the menu opens.
            Font font = _sectionFont;
            _sectionFont = null;
            if (font == null) return;
            foreach (ToolStripItem item in _btnTools.DropDownItems)
                if (ReferenceEquals(item.Font, font)) item.Font = _btnTools.DropDown.Font;
            font.Dispose();
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (Image image in _menuImages) image.Dispose();
                _menuImages.Clear();
                _sectionFont?.Dispose();
                _hoverTimer.Stop();
                _hoverTimer.Dispose();
                foreach (Image image in _ownedImages) image.Dispose();
                _ownedImages.Clear();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Colours for the toolbar's drop-down menus, taken from the toolbar's current theme.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class FreetermMenuColors : ProfessionalColorTable
    {
        private readonly FreetermToolbar _toolbar;

        public FreetermMenuColors(FreetermToolbar toolbar)
        {
            _toolbar = toolbar;
            UseSystemColors = false;
        }

        public override Color ToolStripDropDownBackground => _toolbar.MenuBack;
        public override Color ImageMarginGradientBegin => _toolbar.MenuBack;
        public override Color ImageMarginGradientMiddle => _toolbar.MenuBack;
        public override Color ImageMarginGradientEnd => _toolbar.MenuBack;
        public override Color MenuBorder => _toolbar.MenuBorder;
        public override Color MenuItemBorder => _toolbar.MenuHover;
        public override Color MenuItemSelected => _toolbar.MenuHover;
        public override Color MenuItemSelectedGradientBegin => _toolbar.MenuHover;
        public override Color MenuItemSelectedGradientEnd => _toolbar.MenuHover;
        public override Color SeparatorDark => _toolbar.MenuBorder;
        public override Color SeparatorLight => _toolbar.MenuBack;
    }

    /// <summary>
    /// Paints the Freeterm toolbar flat: no gradients or borders, a rounded fill that fades
    /// in under the pointer, and a thin accent line under the hovered button.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class FreetermToolbarRenderer : ToolStripProfessionalRenderer
    {
        private readonly FreetermToolbar _toolbar;

        // A button's own drop-down is painted by its toolbar's renderer, not by the renderer set on
        // the drop-down, so this class also paints the menus and carries their colours.
        public FreetermToolbarRenderer(FreetermToolbar toolbar) : base(new FreetermMenuColors(toolbar))
        {
            _toolbar = toolbar;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using SolidBrush brush = new(e.ToolStrip == _toolbar ? _toolbar.BackColor : _toolbar.MenuBack);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        // The stock icon column stays light under a dark theme, which hides light icons.
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            using SolidBrush brush = new(_toolbar.MenuBack);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip != _toolbar)
            {
                base.OnRenderToolStripBorder(e);
                return;
            }

            using Pen pen = new(_toolbar.SeparatorColor);
            int y = e.ToolStrip.Height - 1;
            e.Graphics.DrawLine(pen, 0, y, e.ToolStrip.Width, y);
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) => PaintItem(e);

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e) => PaintItem(e);

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // Menu items made elsewhere (the saved sessions) come with the system's dark text.
            if (e.ToolStrip == _toolbar) e.TextColor = _toolbar.ForeColor;
            else if (e.Item.Enabled) e.TextColor = e.Item is ToolStripLabel ? _toolbar.Accent : _toolbar.ForeColor;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = _toolbar.ForeColor;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            if (e.ToolStrip != _toolbar)
            {
                base.OnRenderSeparator(e);
                return;
            }

            using Pen pen = new(_toolbar.SeparatorColor);
            int x = e.Item.Width / 2;
            int inset = e.Item.Height / 4;
            e.Graphics.DrawLine(pen, x, inset, x, e.Item.Height - inset);
        }

        private void PaintItem(ToolStripItemRenderEventArgs e)
        {
            if (e.ToolStrip != _toolbar)
            {
                return;
            }

            ToolStripItem item = e.Item;
            bool pressed = item.Pressed || (item is ToolStripDropDownItem dropDown && dropDown.DropDown.Visible);
            double hover = pressed ? 1 : _toolbar.GetHoverAmount(item);
            if (hover <= 0) return;

            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle bounds = new(1, 1, item.Width - 2, item.Height - 2);
            Color fill = pressed ? _toolbar.PressedFill : _toolbar.HoverFill;
            using (GraphicsPath path = RoundedRectangle(bounds, Math.Max(4, item.Height / 9)))
            using (SolidBrush brush = new(Color.FromArgb((int)(fill.A * hover), fill)))
            {
                graphics.FillPath(brush, path);
            }

            // A short accent underline fades in with the fill.
            int lineWidth = item.Width / 3;
            int thickness = Math.Max(2, item.Height / 26);
            Rectangle line = new((item.Width - lineWidth) / 2, item.Height - thickness - 2, lineWidth, thickness);
            using SolidBrush accent = new(Color.FromArgb((int)(255 * hover), _toolbar.Accent));
            graphics.FillRectangle(accent, line);
        }

        private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            int diameter = Math.Max(2, radius * 2);
            GraphicsPath path = new();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
