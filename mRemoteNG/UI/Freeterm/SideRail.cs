using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Themes;
using mRemoteNG.UI.Controls;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// The vertical tabs at the left edge of the main window: sessions, tools, macros, files and properties.
    /// Each tab shows its panel in the side pane and hides the one that was there, so the pane
    /// holds one panel at a time and needs no tab row of its own. Clicking the tab of the panel
    /// on screen folds the pane away.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class SideRail : Control
    {
        private const int LogicalWidth = 38;
        private const int LogicalCell = 38;
        private const int LogicalIcon = 20;

        private sealed record Tab(Func<DockContent> Panel, Func<string> Label, string Glyph, Button Button);

        private readonly DockPanel _dock;
        private readonly List<Tab> _tabs = new();
        private readonly List<Image> _ownedImages = new();
        private readonly ToolTip _tips = new();
        private readonly Timer _watch = new() { Interval = 300 };
        private FreetermPalette _palette = FreetermPalette.Current();
        private DockContent _shown;

        public SideRail(DockPanel dock)
        {
            _dock = dock ?? throw new ArgumentNullException(nameof(dock));
            Name = "freetermSideRail";
            Dock = DockStyle.Left;
            TabStop = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

            Add(() => AppWindows.TreeForm, () => FreetermStrings.Sessions, "");
            Add(() => AppWindows.ToolsForm, () => FreetermStrings.Tools, "");
            Add(() => AppWindows.MacrosForm, () => FreetermStrings.Macros, "");
            Add(() => AppWindows.SftpForm, () => FreetermStrings.SftpTitle, "");
            // The properties grid shares the side pane; without a tab of its own it would be left
            // behind as a second panel and the pane could never fold away.
            Add(() => AppWindows.ConfigForm, () => FreetermStrings.RailProperties, "");

            // Panels are also shown, hidden and moved by the docking library and by menus:
            // the highlighted tab follows what is really on screen.
            _watch.Tick += (_, _) => RefreshShown();
            _watch.Start();

            ThemeManager.getInstance().ThemeChanged += ApplyTheme;
            ApplyTheme();
        }

        private void Add(Func<DockContent> panel, Func<string> label, string glyph)
        {
            Button button = new()
            {
                FlatStyle = FlatStyle.Flat, TabStop = false, UseVisualStyleBackColor = false,
                ImageAlign = ContentAlignment.MiddleCenter, Text = string.Empty,
            };
            button.FlatAppearance.BorderSize = 0;
            Tab tab = new(panel, label, glyph, button);
            button.Click += (_, _) => Toggle(tab.Panel());
            button.Paint += (_, e) =>
            {
                if (!ReferenceEquals(Resolve(tab), _shown)) return;
                // The tab of the panel on screen carries an accent bar on its outer edge.
                using SolidBrush accent = new(_palette.Accent);
                e.Graphics.FillRectangle(accent, 0, 4, Math.Max(2, button.Width / 13), button.Height - 8);
            };
            _tabs.Add(tab);
            Controls.Add(button);
        }

        // The panels are created on first use by their owner; a failure there must not break the tabs.
        private static DockContent Resolve(Tab tab)
        {
            try { return tab.Panel(); }
            catch (Exception) { return null; }
        }

        public void ApplyLanguage()
        {
            foreach (Tab tab in _tabs)
            {
                string label = tab.Label();
                tab.Button.AccessibleName = string.Format(FreetermStrings.RailTab, label);
                _tips.SetToolTip(tab.Button, label);
            }
        }

        private void ApplyTheme()
        {
            _palette = FreetermPalette.Current();
            BackColor = _palette.Back;
            Rebuild();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Rebuild();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            Rebuild();
        }

        private void Rebuild()
        {
            float scale = (IsHandleCreated ? DeviceDpi : 96) / 96f;
            int width = (int)Math.Round(LogicalWidth * scale), cell = (int)Math.Round(LogicalCell * scale), icon = (int)Math.Round(LogicalIcon * scale);
            Width = width;

            List<Image> previous = new(_ownedImages);
            _ownedImages.Clear();
            int top = (int)Math.Round(4 * scale);
            foreach (Tab tab in _tabs)
            {
                bool shown = ReferenceEquals(Resolve(tab), _shown);
                Image image = FreetermToolbar.DrawGlyph(tab.Glyph, icon, shown ? _palette.Accent : _palette.Muted);
                _ownedImages.Add(image);
                tab.Button.Image = image;
                tab.Button.SetBounds(0, top, width, cell);
                tab.Button.BackColor = shown ? _palette.Surface : _palette.Back;
                tab.Button.FlatAppearance.MouseOverBackColor = _palette.SurfaceHover;
                tab.Button.FlatAppearance.MouseDownBackColor = _palette.Surface;
                top += cell + (int)Math.Round(2 * scale);
            }

            foreach (Image image in previous) image.Dispose();
            ApplyLanguage();
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using Pen border = new(_palette.Border);
            int x = _onRight ? 0 : Width - 1;
            e.Graphics.DrawLine(border, x, 0, x, Height);
        }

        #region Which panel is on screen

        private bool IsOurs(IDockContent content) => content is DockContent candidate && _tabs.Any(tab => ReferenceEquals(Resolve(tab), candidate));

        private static bool IsOnScreen(DockContent panel) =>
            panel is { IsDisposed: false, IsHidden: false } && panel.DockPanel != null && panel.Pane != null &&
            panel.DockState is not (DockState.Hidden or DockState.Unknown) && ReferenceEquals(panel.Pane.ActiveContent, panel);

        private void RefreshShown()
        {
            DockContent shown = _tabs.Select(Resolve).FirstOrDefault(IsOnScreen);
            if (ReferenceEquals(shown, _shown)) return;
            _shown = shown;
            Rebuild();
        }

        #endregion

        #region Side and visibility

        private bool _onRight;
        private DockContent _beforeHiding;

        /// <summary>Which edge of the window the tabs and their panel are on.</summary>
        public bool OnRight
        {
            get => _onRight;
            set
            {
                if (_onRight == value) return;
                _onRight = value;
                Dock = value ? DockStyle.Right : DockStyle.Left;
                try
                {
                    DockContent shown = _tabs.Select(Resolve).FirstOrDefault(panel => IsOnScreen(panel) && !panel.IsFloat);
                    if (shown != null) shown.DockState = SideState;
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionStackTrace("Side tabs: moving the side pane failed.", ex);
                }

                Invalidate(true);
            }
        }

        private DockState SideState => _onRight ? DockState.DockRight : DockState.DockLeft;

        /// <summary>Hides the tabs together with their panel, or brings both back.</summary>
        public void SetSidebarVisible(bool visible)
        {
            if (Visible == visible) return;
            try
            {
                if (!visible)
                {
                    _beforeHiding = _tabs.Select(Resolve).FirstOrDefault(panel => IsOnScreen(panel) && !panel.IsFloat);
                    _beforeHiding?.Hide();
                    Visible = false;
                }
                else
                {
                    Visible = true;
                    Reveal(_beforeHiding ?? AppWindows.TreeForm, activate: false);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Side tabs: showing or hiding the sidebar failed.", ex);
            }

            RefreshShown();
        }

        #endregion

        #region Showing panels

        /// <summary>
        /// Leaves one panel in the side pane after the saved layout has been loaded: layouts saved
        /// before the vertical tabs existed hold the panels as tabs of one pane.
        /// </summary>
        public void Normalize()
        {
            try
            {
                DockContent keep = _tabs.Select(Resolve).FirstOrDefault(IsOnScreen);
                if (keep != null) HideSiblings(keep);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Side tabs: tidying the side pane failed.", ex);
            }

            RefreshShown();
        }

        /// <summary>A click on a tab: show its panel, or fold the pane away when it is already showing.</summary>
        public void Toggle(DockContent panel)
        {
            if (panel == null) return;
            try
            {
                if (IsOnScreen(panel) && !panel.IsFloat) panel.Hide();
                else Reveal(panel);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Side tabs: switching panels failed.", ex);
            }

            RefreshShown();
        }

        /// <summary>Shows a panel in the side pane, in place of the one that is there.</summary>
        public void Reveal(DockContent panel, bool activate = true)
        {
            if (panel == null || panel.IsDisposed) return;
            try
            {
                DockContent current = _tabs.Select(Resolve).FirstOrDefault(other => !ReferenceEquals(other, panel) && IsOnScreen(other) && !other.IsFloat);
                bool placedElsewhere = panel.DockPanel != null && panel.Pane != null && current != null && !ReferenceEquals(panel.Pane, current.Pane) && !panel.IsHidden;

                if (current != null && !placedElsewhere) panel.Show(current.Pane, null);
                else if (panel.DockPanel != null) panel.Show(_dock);
                else panel.Show(_dock, SideState);

                // A panel last shown before the sidebar changed sides comes back on the old one.
                bool docked = panel.DockState == DockState.DockLeft || panel.DockState == DockState.DockRight;
                if (docked && panel.DockState != SideState) panel.DockState = SideState;

                HideSiblings(panel);
                if (activate) panel.Activate();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Side tabs: showing a panel failed.", ex);
            }

            RefreshShown();
        }

        /// <summary>True when one of the side panels is on screen, that is, the pane is not folded away.</summary>
        public bool IsOpen => _tabs.Select(Resolve).Any(IsOnScreen);

        private void HideSiblings(DockContent keep)
        {
            if (keep.Pane == null) return;
            foreach (IDockContent content in keep.Pane.Contents.ToList())
            {
                if (ReferenceEquals(content, keep) || !IsOurs(content)) continue;
                if (content is DockContent { IsHidden: false } sibling) sibling.Hide();
            }
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemeManager.getInstance().ThemeChanged -= ApplyTheme;
                _watch.Dispose();
                _tips.Dispose();
                foreach (Image image in _ownedImages) image.Dispose();
                _ownedImages.Clear();
            }

            base.Dispose(disposing);
        }
    }
}
