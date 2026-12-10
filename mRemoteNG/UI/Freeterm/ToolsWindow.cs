using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Themes;
using mRemoteNG.UI.Controls;
using mRemoteNG.UI.Freeterm.Toolbox;
using mRemoteNG.UI.Window;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>The tools panel: every tool of the catalog under its section, opened with a click.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class ToolsWindow : BaseWindow
    {
        private readonly ListView _list = new();
        private readonly ImageList _icons = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(16, 16) };
        private readonly List<Image> _ownedImages = new();
        private Font _sectionFont;

        public ToolsWindow()
        {
            DockAreas = DockAreas.DockLeft | DockAreas.DockRight | DockAreas.DockBottom | DockAreas.Float;
            HideOnClose = true;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            SetFormText(FreetermStrings.Tools);
            try { Icon = Properties.Resources.mRemoteNG_Icon; } catch (Exception) { /* cosmetic */ }

            _sectionFont = new Font(Font, FontStyle.Bold);
            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.HeaderStyle = ColumnHeaderStyle.None;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.BorderStyle = BorderStyle.None;
            _list.SmallImageList = _icons;
            _list.Activation = ItemActivation.OneClick;
            _list.Columns.Add(FreetermStrings.Tools, 220);
            _list.Resize += (_, _) => { if (_list.Columns.Count > 0) _list.Columns[0].Width = Math.Max(60, _list.ClientSize.Width - 4); };
            _list.ItemActivate += (_, _) =>
            {
                if (_list.SelectedItems.Count == 1 && _list.SelectedItems[0].Tag is ToolEntry tool) ToolCatalog.Launch(tool);
            };
            Controls.Add(_list);

            Fill();
            ThemeManager.getInstance().ThemeChanged += Fill;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            // Plugins load after the main window: list again so their tools appear.
            if (Visible) Fill();
        }

        private void Fill()
        {
            FreetermPalette palette = FreetermPalette.Current();
            BackColor = palette.Back;
            _list.BackColor = palette.Back;
            _list.ForeColor = palette.Text;

            foreach (Image image in _ownedImages) image.Dispose();
            _ownedImages.Clear();
            _icons.Images.Clear();

            _list.BeginUpdate();
            _list.Items.Clear();
            string section = null;
            foreach (ToolEntry tool in ToolCatalog.All())
            {
                if (tool.Section != section)
                {
                    section = tool.Section;
                    _list.Items.Add(new ListViewItem(section) { Font = _sectionFont, BackColor = palette.Surface, ForeColor = palette.Muted });
                }

                Image icon = FreetermToolbar.DrawGlyph(tool.Glyph, 16, palette.Accent);
                _ownedImages.Add(icon);
                _icons.Images.Add(icon);
                _list.Items.Add(new ListViewItem(tool.Name, _icons.Images.Count - 1) { Tag = tool, ForeColor = palette.Text });
            }

            _list.EndUpdate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemeManager.getInstance().ThemeChanged -= Fill;
                foreach (Image image in _ownedImages) image.Dispose();
                _ownedImages.Clear();
                _icons.Dispose();
                _sectionFont?.Dispose();
                _sectionFont = null;
            }

            base.Dispose(disposing);
        }
    }
}
