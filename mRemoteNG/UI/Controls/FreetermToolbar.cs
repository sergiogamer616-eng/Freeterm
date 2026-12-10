using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.App;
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
        private const string GlyphSessions = "";
        private const string GlyphFiles = "\uE8B7";
        private const string GlyphMacros = "\uE945";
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
        private readonly ToolStripButton _btnSessions;
        private readonly ToolStripButton _btnFiles;
        private readonly ToolStripDropDownButton _btnTools;
        private readonly ToolStripButton _btnMacros;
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
            _btnSessions = AddButton(GlyphSessions, (_, _) => ShowSessions());
            _btnFiles = AddButton(GlyphFiles, (_, _) => _mainForm.ShowFilePanel());

            _btnTools = new ToolStripDropDownButton { ShowDropDownArrow = false };
            _btnTools.DropDownOpening += (_, _) => BuildToolsMenu();
            // A placeholder so the drop-down opens the first time; replaced when it opens.
            _btnTools.DropDownItems.Add(new ToolStripMenuItem());
            Register(_btnTools, GlyphTools);
            _btnMacros = AddButton(GlyphMacros, (_, _) => _mainForm.ShowSidePanel(AppWindows.MacrosForm));

            _btnMultiExec = AddButton(GlyphMultiExec, (_, _) => _mainForm.ToggleMultiSshToolbar());
            Items.Add(new ToolStripSeparator());
            _btnSettings = AddButton(GlyphSettings, (_, _) => AppWindows.Show(WindowType.Options));
            _btnHelp = AddButton(GlyphHelp, (_, _) => ShowAbout());

            _btnExit = AddButton(GlyphExit, (_, _) => _mainForm.Close());
            _btnExit.Alignment = ToolStripItemAlignment.Right;

            _hoverTimer.Tick += HoverTimer_Tick;

            ApplyLanguage();
            ApplyTheme();
        }

        #region Public surface

        public void ApplyLanguage()
        {
            SetText(_btnSession, FreetermStrings.Session, FreetermStrings.SessionTip);
            SetText(_btnSessions, FreetermStrings.Sessions, FreetermStrings.SessionsTip);
            SetText(_btnFiles, FreetermStrings.Files, FreetermStrings.FilesTip);
            SetText(_btnTools, FreetermStrings.Tools, FreetermStrings.ToolsTip);
            SetText(_btnMacros, FreetermStrings.Macros, FreetermStrings.MacrosTip);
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
            int iconSize = (int)Math.Round(LogicalIconSize * scale);
            int minWidth = (int)Math.Round(LogicalMinButtonWidth * scale);
            int buttonHeight = (int)Math.Round((LogicalHeight - 8) * scale);
            int textPadding = (int)Math.Round(18 * scale);

            SuspendLayout();
            try
            {
                ImageScalingSize = new Size(iconSize, iconSize);
                Height = (int)Math.Round(LogicalHeight * scale);
                Padding = new Padding((int)Math.Round(6 * scale), (int)Math.Round(4 * scale), (int)Math.Round(6 * scale), (int)Math.Round(4 * scale));

                List<Image> previous = [.. _ownedImages];
                _ownedImages.Clear();

                foreach ((ToolStripItem item, string glyph) in _glyphs)
                {
                    Image image = DrawGlyph(glyph, iconSize, item == _btnExit ? Accent : ForeColor);
                    _ownedImages.Add(image);
                    item.Image = image;
                    item.AutoSize = false;
                    // Wide enough for the whole label: a clipped label is worse than an uneven row.
                    int textWidth = TextRenderer.MeasureText(item.Text ?? string.Empty, item.Font).Width;
                    item.Size = new Size(Math.Max(minWidth, textWidth + textPadding), buttonHeight);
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
                AppWindows.TreeForm.Show(_mainForm.pnlDock);
                AppWindows.TreeForm.Activate();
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

        private void BuildToolsMenu()
        {
            ToolStripItemCollection items = _btnTools.DropDownItems;
            // The drop-down is its own window with its own renderer; give it the toolbar's colours.
            _btnTools.DropDown.Renderer = new FreetermMenuRenderer(this);
            _btnTools.DropDown.BackColor = MenuBack;
            _btnTools.DropDown.ForeColor = ForeColor;
            foreach (ToolStripItem old in items.Cast<ToolStripItem>().ToList()) old.Dispose();
            items.Clear();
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
    /// Paints the toolbar's drop-down menus. The icon column is filled with the menu colour by
    /// hand: the stock renderer leaves it light under a dark theme, which hides light icons.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class FreetermMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly FreetermToolbar _toolbar;

        public FreetermMenuRenderer(FreetermToolbar toolbar) : base(new FreetermMenuColors(toolbar))
        {
            _toolbar = toolbar;
            RoundedEdges = false;
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            using SolidBrush brush = new(_toolbar.MenuBack);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using SolidBrush brush = new(_toolbar.MenuBack);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }
    }

    /// <summary>
    /// Paints the Freeterm toolbar flat: no gradients or borders, a rounded fill that fades
    /// in under the pointer, and a thin accent line under the hovered button.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class FreetermToolbarRenderer : ToolStripProfessionalRenderer
    {
        private readonly FreetermToolbar _toolbar;

        public FreetermToolbarRenderer(FreetermToolbar toolbar)
        {
            _toolbar = toolbar;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip != _toolbar)
            {
                base.OnRenderToolStripBackground(e);
                return;
            }

            using SolidBrush brush = new(_toolbar.BackColor);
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
            if (e.ToolStrip == _toolbar) e.TextColor = _toolbar.ForeColor;
            base.OnRenderItemText(e);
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
