using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.App.Info;
using mRemoteNG.Connection;
using mRemoteNG.Freeterm.Sftp;
using mRemoteNG.Themes;
using mRemoteNG.UI.Controls;
using mRemoteNG.UI.Forms;
using mRemoteNG.UI.Freeterm.Toolbox;
using mRemoteNG.UI.Window;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// The file panel: shows the remote files of the active SSH session over SFTP and lets the
    /// user browse, download, upload, rename, delete and create folders.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class SftpWindow : BaseWindow
    {
        private const string GlyphUp = "";
        private const string GlyphHome = "";
        private const string GlyphRefresh = "";
        private const string GlyphDownload = "";
        private const string GlyphUpload = "";
        private const string GlyphNewFolder = "";
        private const string GlyphDelete = "";
        private const string GlyphFolder = "";
        private const string GlyphFile = "";

        private readonly ToolStrip _toolbar = new();
        private readonly ComboBox _txtPath = new();
        private readonly CheckBox _chkMonitor = new();
        private readonly Label _lblMonitor = new();
        private RemoteMonitor _monitor;
        private readonly ListView _list = new();
        private readonly Label _lblMessage = new();
        private readonly Button _btnConnect = new();
        private readonly Button _btnForget = new();
        private readonly FlowLayoutPanel _messagePanel = new();
        private readonly Label _lblStatus = new();
        private readonly ProgressBar _progress = new();
        private readonly Button _btnCancel = new();
        private readonly ImageList _icons = new();
        private readonly ContextMenuStrip _menu = new();
        private readonly List<Image> _ownedImages = new();
        private readonly KnownHostsStore _knownHosts;

        private ToolStripButton _btnUp, _btnHome, _btnRefresh, _btnDownload, _btnUpload, _btnNewFolder, _btnNewFile, _btnDelete;
        private ToolStripMenuItem _mnuDownload, _mnuRename, _mnuDelete, _mnuCopyPath, _mnuNewFolder, _mnuNewFile, _mnuEdit, _mnuPermissions, _mnuUpload, _mnuRefresh;

        private ConnectionInfo _connection;
        private ConnectionInfo _wanted;
        private string _stickyStatus;
        private SftpEndpoint _endpoint;
        private SftpSession _session;
        private string _path = "/";
        private string _lastDownloadFolder;
        private int _generation;
        private bool _busy;
        private CancellationTokenSource _transferCancel;
        private FreetermPalette _palette = FreetermPalette.Current();

        public SftpWindow()
        {
            DockAreas = DockAreas.DockLeft | DockAreas.DockRight | DockAreas.DockBottom | DockAreas.Float | DockAreas.Document;
            HideOnClose = true;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            SetFormText(FreetermStrings.SftpTitle);
            try { Icon = Properties.Resources.mRemoteNG_Icon; } catch (Exception) { /* cosmetic */ }

            _knownHosts = new KnownHostsStore(Path.Combine(SettingsFileInfo.SettingsPath ?? Path.GetTempPath(), "sftp_known_hosts.txt"));

            BuildLayout();
            ApplyPanelTheme();
            ThemeManager.getInstance().ThemeChanged += ApplyPanelTheme;
            ShowMessage(FreetermStrings.SftpNoSession, offerConnect: false);
        }

        #region Layout

        private void BuildLayout()
        {
            _toolbar.GripStyle = ToolStripGripStyle.Hidden;
            _toolbar.Dock = DockStyle.Top;
            _toolbar.RenderMode = ToolStripRenderMode.System;
            _toolbar.Padding = new Padding(2);
            _btnUp = AddToolButton(FreetermStrings.SftpUp, () => Navigate(RemotePath.Parent(_path)));
            _btnHome = AddToolButton(FreetermStrings.SftpHome, () => Navigate(_session?.HomeDirectory ?? "/"));
            _btnRefresh = AddToolButton(FreetermStrings.SftpRefresh, () => Navigate(_path));
            _toolbar.Items.Add(new ToolStripSeparator());
            _btnDownload = AddToolButton(FreetermStrings.SftpDownload, DownloadSelected);
            _btnUpload = AddToolButton(FreetermStrings.SftpUpload, UploadWithDialog);
            _btnNewFolder = AddToolButton(FreetermStrings.SftpNewFolder, NewFolder);
            _btnNewFile = AddToolButton(FreetermStrings.SftpNewFile, NewFile);
            _btnDelete = AddToolButton(FreetermStrings.SftpDelete, DeleteSelected);

            _txtPath.Dock = DockStyle.Top;
            _txtPath.DropDownStyle = ComboBoxStyle.DropDown;
            _txtPath.AccessibleName = FreetermStrings.SftpPath;
            // Picking an earlier folder from the list goes there at once.
            _txtPath.SelectionChangeCommitted += (_, _) =>
            {
                if (_txtPath.SelectedItem is string chosen) BeginInvoke(new Action(() => Navigate(chosen)));
            };
            _txtPath.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                Navigate(RemotePath.Normalize(_txtPath.Text));
            };

            _icons.ColorDepth = ColorDepth.Depth32Bit;
            _icons.ImageSize = new Size(16, 16);

            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.MultiSelect = true;
            _list.BorderStyle = BorderStyle.None;
            _list.SmallImageList = _icons;
            _list.AllowDrop = true;
            _list.Columns.Add(FreetermStrings.SftpName, 190);
            _list.Columns.Add(FreetermStrings.SftpSize, 70, HorizontalAlignment.Right);
            _list.Columns.Add(FreetermStrings.SftpModified, 120);
            _list.Columns.Add(FreetermStrings.SftpPermissions, 90);
            _list.ItemActivate += (_, _) => OpenSelected();
            _list.SelectedIndexChanged += (_, _) => UpdateCommands();
            _list.KeyDown += List_KeyDown;
            _list.DragEnter += (_, e) =>
                e.Effect = _session != null && !_busy && e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)
                    ? DragDropEffects.Copy
                    : DragDropEffects.None;
            _list.DragDrop += (_, e) =>
            {
                if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0) Upload(paths);
            };

            _mnuEdit = AddMenuItem(FreetermStrings.SftpEdit, EditSelected);
            _mnuDownload = AddMenuItem(FreetermStrings.SftpDownload, DownloadSelected);
            _mnuUpload = AddMenuItem(FreetermStrings.SftpUpload, UploadWithDialog);
            _menu.Items.Add(new ToolStripSeparator());
            _mnuRename = AddMenuItem(FreetermStrings.SftpRename, RenameSelected);
            _mnuDelete = AddMenuItem(FreetermStrings.SftpDelete, DeleteSelected);
            _mnuPermissions = AddMenuItem(FreetermStrings.SftpChangePermissions, ChangePermissions);
            _mnuNewFolder = AddMenuItem(FreetermStrings.SftpNewFolder, NewFolder);
            _mnuNewFile = AddMenuItem(FreetermStrings.SftpNewFile, NewFile);
            _menu.Items.Add(new ToolStripSeparator());
            _mnuCopyPath = AddMenuItem(FreetermStrings.SftpCopyPath, CopyPath);
            _mnuRefresh = AddMenuItem(FreetermStrings.SftpRefresh, () => Navigate(_path));
            _menu.Opening += (_, _) => UpdateCommands();
            _list.ContextMenuStrip = _menu;

            _lblMessage.AutoSize = true;
            _lblMessage.MaximumSize = new Size(260, 0);
            _lblMessage.Margin = new Padding(0, 0, 0, 10);
            ConfigureMessageButton(_btnConnect, FreetermStrings.Connect, primary: true);
            ConfigureMessageButton(_btnForget, FreetermStrings.SftpForgetHost, primary: false);
            _btnConnect.Click += (_, _) => ConnectWithPrompt();
            _btnForget.Click += (_, _) => ForgetHostAndRetry();
            _messagePanel.Dock = DockStyle.Fill;
            _messagePanel.FlowDirection = FlowDirection.TopDown;
            _messagePanel.WrapContents = false;
            _messagePanel.Padding = new Padding(14);
            _messagePanel.Controls.Add(_lblMessage);
            _messagePanel.Controls.Add(_btnConnect);
            _messagePanel.Controls.Add(_btnForget);

            TableLayoutPanel statusBar = new() { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 3, Padding = new Padding(4, 3, 4, 3) };
            statusBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            statusBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            statusBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _lblStatus.AutoSize = false;
            _lblStatus.AutoEllipsis = true;
            _lblStatus.Dock = DockStyle.Fill;
            _lblStatus.Height = 20;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            _progress.Dock = DockStyle.Fill;
            _progress.Height = 14;
            _progress.Visible = false;
            _btnCancel.Text = FreetermStrings.Cancel;
            _btnCancel.AutoSize = true;
            _btnCancel.Visible = false;
            _btnCancel.Margin = new Padding(4, 0, 0, 0);
            _btnCancel.Click += (_, _) => _transferCancel?.Cancel();
            statusBar.Controls.Add(_lblStatus, 0, 0);
            statusBar.Controls.Add(_progress, 1, 0);
            statusBar.Controls.Add(_btnCancel, 2, 0);
            _statusBar = statusBar;

            _chkMonitor.Text = FreetermStrings.SftpMonitor;
            _chkMonitor.AutoSize = true;
            _chkMonitor.Margin = new Padding(0, 0, 8, 0);
            _chkMonitor.CheckedChanged += (_, _) => UpdateMonitor();
            _lblMonitor.AutoSize = true;
            _lblMonitor.Margin = new Padding(0, 2, 0, 0);
            _monitorBar.Dock = DockStyle.Bottom;
            _monitorBar.AutoSize = true;
            _monitorBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _monitorBar.WrapContents = true;
            _monitorBar.Padding = new Padding(6, 4, 4, 2);
            _monitorBar.Controls.Add(_chkMonitor);
            _monitorBar.Controls.Add(_lblMonitor);

            // Dock order: the last control added claims its edge first.
            Controls.Add(_list);
            Controls.Add(_messagePanel);
            Controls.Add(_txtPath);
            Controls.Add(_toolbar);
            Controls.Add(_monitorBar);
            Controls.Add(statusBar);
        }

        private TableLayoutPanel _statusBar;
        private readonly FlowLayoutPanel _monitorBar = new();

        private ToolStripButton AddToolButton(string text, Action action)
        {
            ToolStripButton button = new() { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = text, AccessibleName = text, Text = text };
            button.Click += (_, _) => action();
            _toolbar.Items.Add(button);
            return button;
        }

        private ToolStripMenuItem AddMenuItem(string text, Action action)
        {
            ToolStripMenuItem item = new(text);
            item.Click += (_, _) => action();
            _menu.Items.Add(item);
            return item;
        }

        private static void ConfigureMessageButton(Button button, string text, bool primary)
        {
            button.Text = text;
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.Padding = new Padding(12, 5, 12, 5);
            button.Margin = new Padding(0, 0, 0, 8);
            button.Tag = primary;
            button.Visible = false;
        }

        private void ApplyPanelTheme()
        {
            _palette = FreetermPalette.Current();
            BackColor = _palette.Back;
            ForeColor = _palette.Text;
            _toolbar.BackColor = _palette.Back;
            _toolbar.ForeColor = _palette.Text;
            _list.BackColor = _palette.Back;
            _list.ForeColor = _palette.Text;
            _messagePanel.BackColor = _palette.Back;
            _lblMessage.ForeColor = _palette.Muted;
            _statusBar.BackColor = _palette.Surface;
            _lblStatus.ForeColor = _palette.Muted;
            _monitorBar.BackColor = _palette.Surface;
            _chkMonitor.ForeColor = _palette.Text;
            _lblMonitor.ForeColor = _palette.Muted;
            _palette.StyleInput(_txtPath);
            _palette.StyleButton(_btnConnect, primary: true);
            _palette.StyleButton(_btnForget);
            _palette.StyleButton(_btnCancel);

            foreach (Image image in _ownedImages) image.Dispose();
            _ownedImages.Clear();
            _icons.Images.Clear();
            _icons.Images.Add("folder", Own(FreetermToolbar.DrawGlyph(GlyphFolder, 16, _palette.Accent)));
            _icons.Images.Add("file", Own(FreetermToolbar.DrawGlyph(GlyphFile, 16, _palette.Muted)));

            (ToolStripButton Button, string Glyph)[] buttons =
            {
                (_btnUp, GlyphUp), (_btnHome, GlyphHome), (_btnRefresh, GlyphRefresh), (_btnDownload, GlyphDownload),
                (_btnUpload, GlyphUpload), (_btnNewFolder, GlyphNewFolder), (_btnNewFile, "\uE8A5"), (_btnDelete, GlyphDelete),
            };
            foreach ((ToolStripButton button, string glyph) in buttons)
                button.Image = Own(FreetermToolbar.DrawGlyph(glyph, 16, _palette.Text));
        }

        private Image Own(Image image)
        {
            _ownedImages.Add(image);
            return image;
        }

        #endregion

        #region Following the active session

        /// <summary>Points the panel at the session shown in the active tab.</summary>
        public void Follow(ConnectionInfo connection)
        {
            // A hidden panel opens no connection: it catches up when the user looks at it.
            _wanted = connection;
            if (Visible) Apply(connection);
        }

        /// <summary>
        /// Follows the session and, when it is an SSH session, shows the panel in the side pane
        /// without taking the keyboard from the terminal. A side pane the user folded away stays folded.
        /// </summary>
        public void FollowAndReveal(ConnectionInfo connection)
        {
            _wanted = connection;
            try
            {
                bool showing = DockPanel != null && !IsHidden && Pane != null && Pane.ActiveContent == this;
                if (SftpEndpoint.Supports(connection) && !showing) FrmMain.Default.RevealSidePanelQuietly(this);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("File panel: bringing the panel forward failed.", ex);
            }

            if (Visible) Apply(connection);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) Apply(_wanted);
        }

        private void Apply(ConnectionInfo connection)
        {
            if (ReferenceEquals(connection, _connection)) return;
            _connection = connection;
            Disconnect();

            if (connection == null)
            {
                ShowMessage(FreetermStrings.SftpNoSession, offerConnect: false);
                return;
            }

            if (!SftpEndpoint.Supports(connection))
            {
                ShowMessage(FreetermStrings.SftpNotSsh, offerConnect: false);
                return;
            }

            PuttyTerminalSettings terminal = null;
            try
            {
                string puttySession = connection.PuttySession ?? string.Empty;
                if (PuttyTerminalSettings.IsFreetermSession(puttySession)) terminal = new PuttySessionStore().Load(puttySession);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("File panel: reading the proxy settings failed.", ex);
            }

            _endpoint = SftpEndpoint.FromConnection(connection, terminal);
            if (_endpoint.JumpHost.Length > 0)
            {
                ShowMessage(string.Format(FreetermStrings.SftpJumpHost, _endpoint.JumpHost), offerConnect: false);
                return;
            }

            // Connect on our own only when nothing has to be asked; otherwise wait for the button.
            if (_endpoint.HasCredentials) Connect(_endpoint);
            else ShowMessage(FreetermStrings.SftpNeedsCredentials, offerConnect: true);
        }

        private void ConnectWithPrompt()
        {
            if (_endpoint == null) return;
            if (_endpoint.HasCredentials)
            {
                Connect(_endpoint);
                return;
            }

            using ConnectAsDialog dialog = new(_connection?.Name ?? _endpoint.Host, _endpoint.Username);
            if (dialog.ShowDialog(FrmMain.Default) != DialogResult.OK) return;
            Connect(_endpoint.WithCredentials(dialog.Username, dialog.Password));
        }

        private void ForgetHostAndRetry()
        {
            if (_endpoint == null) return;
            try { _knownHosts.Forget(_endpoint.Host, _endpoint.Port); }
            catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("File panel: forgetting the server failed.", ex); }
            ConnectWithPrompt();
        }

        private void Connect(SftpEndpoint endpoint)
        {
            Disconnect();
            int generation = _generation;
            ShowMessage(string.Format(FreetermStrings.SftpConnecting, endpoint.Host), offerConnect: false);
            SftpSession session = new(endpoint, _knownHosts);

            Task.Run(() =>
            {
                try
                {
                    session.Connect();
                    List<RemoteEntry> entries = session.List(session.HomeDirectory);
                    Post(generation, () =>
                    {
                        _session = session;
                        ShowEntries(session.HomeDirectory, entries);
                        UpdateMonitor();
                    }, session.Dispose);
                }
                catch (Exception ex)
                {
                    LogFailure("connecting to " + endpoint.Id, ex);
                    session.Dispose();
                    Post(generation, () =>
                    {
                        bool hostKey = ex is HostKeyChangedException;
                        string text = hostKey
                            ? string.Format(FreetermStrings.SftpHostKeyChanged, endpoint.Host)
                            : string.Format(FreetermStrings.SftpFailed, ex.Message);
                        ShowMessage(text, offerConnect: !hostKey, offerForget: hostKey);
                    });
                }
            });
        }

        private void Disconnect()
        {
            _generation++;
            _transferCancel?.Cancel();
            SftpSession old = _session;
            _session = null;
            _busy = false;
            if (old != null) Task.Run(old.Dispose);
            StopMonitor();
            _list.Items.Clear();
            EndProgress(string.Empty);
        }

        // Runs on the UI thread only if the panel still shows the session the work was started for.
        private void Post(int generation, Action action, Action whenStale = null)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                whenStale?.Invoke();
                return;
            }

            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (generation != _generation || IsDisposed)
                    {
                        whenStale?.Invoke();
                        return;
                    }

                    action();
                }));
            }
            catch (InvalidOperationException)
            {
                whenStale?.Invoke();
            }
        }

        #endregion

        #region Browsing

        private void ShowMessage(string text, bool offerConnect, bool offerForget = false)
        {
            _lblMessage.Text = text;
            _btnConnect.Visible = offerConnect;
            _btnForget.Visible = offerForget;
            _messagePanel.Visible = true;
            _list.Visible = false;
            _txtPath.Enabled = false;
            _lblStatus.Text = string.Empty;
            UpdateCommands();
        }

        private void ShowEntries(string path, List<RemoteEntry> entries)
        {
            _path = path;
            // The folder goes to the top of the history list; the list keeps the last fifteen.
            _txtPath.Items.Remove(path);
            _txtPath.Items.Insert(0, path);
            while (_txtPath.Items.Count > 15) _txtPath.Items.RemoveAt(_txtPath.Items.Count - 1);
            _txtPath.Text = path;
            _txtPath.Enabled = true;
            _messagePanel.Visible = false;
            _list.Visible = true;

            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                foreach (RemoteEntry entry in entries)
                {
                    ListViewItem item = new(entry.Name, entry.IsDirectory ? "folder" : "file") { Tag = entry };
                    item.SubItems.Add(entry.IsDirectory ? string.Empty : FormatSize(entry.Size));
                    item.SubItems.Add(entry.Modified.ToString("yyyy-MM-dd HH:mm"));
                    item.SubItems.Add(entry.Permissions);
                    _list.Items.Add(item);
                }
            }
            finally
            {
                _list.EndUpdate();
            }

            _lblStatus.Text = _stickyStatus ?? (entries.Count == 0 ? FreetermStrings.SftpDropHint : string.Format(FreetermStrings.SftpItems, entries.Count));
            _stickyStatus = null;
            UpdateCommands();
        }

        private void Navigate(string path)
        {
            SftpSession session = _session;
            if (session == null || _busy) return;
            int generation = _generation;
            _busy = true;
            _lblStatus.Text = string.Format(FreetermStrings.SftpLoading, path);
            UpdateCommands();

            Task.Run(() =>
            {
                try
                {
                    List<RemoteEntry> entries = session.List(path);
                    Post(generation, () =>
                    {
                        _busy = false;
                        ShowEntries(path, entries);
                    });
                }
                catch (Exception ex)
                {
                    LogFailure("listing " + path, ex);
                    Post(generation, () =>
                    {
                        _busy = false;
                        _txtPath.Text = _path;
                        _lblStatus.Text = string.Format(FreetermStrings.SftpFailed, ex.Message);
                        UpdateCommands();
                    });
                }
            });
        }

        private void OpenSelected()
        {
            RemoteEntry entry = SelectedEntries().FirstOrDefault();
            if (entry == null) return;
            if (entry.IsDirectory)
            {
                Navigate(entry.FullPath);
                return;
            }

            if (!entry.IsLink)
            {
                EditSelected();
                return;
            }

            // A link may point at a folder: ask the server before deciding what a double click does.
            SftpSession session = _session;
            if (session == null || _busy) return;
            int generation = _generation;
            Task.Run(() =>
            {
                bool directory;
                try { directory = session.IsDirectory(entry.FullPath); }
                catch (Exception) { directory = false; }
                Post(generation, () =>
                {
                    if (directory) Navigate(entry.FullPath);
                    else EditSelected();
                });
            });
        }

        private void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Back) { Navigate(RemotePath.Parent(_path)); e.Handled = true; }
            else if (e.KeyCode == Keys.F5) { Navigate(_path); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.Handled = true; }
            else if (e.KeyCode == Keys.F2) { RenameSelected(); e.Handled = true; }
        }

        private List<RemoteEntry> SelectedEntries() =>
            _list.SelectedItems.Cast<ListViewItem>().Select(item => item.Tag).OfType<RemoteEntry>().ToList();

        private void UpdateCommands()
        {
            bool ready = _session != null && !_busy && _list.Visible;
            int selected = ready ? _list.SelectedItems.Count : 0;
            _btnUp.Enabled = ready && _path != "/";
            _btnHome.Enabled = ready;
            _btnRefresh.Enabled = ready;
            _btnUpload.Enabled = ready;
            _btnNewFolder.Enabled = ready;
            _btnNewFile.Enabled = ready;
            _btnDownload.Enabled = selected > 0;
            _btnDelete.Enabled = selected > 0;
            _mnuDownload.Enabled = selected > 0;
            _mnuDelete.Enabled = selected > 0;
            _mnuRename.Enabled = selected == 1;
            _mnuCopyPath.Enabled = selected == 1;
            _mnuUpload.Enabled = ready;
            _mnuNewFolder.Enabled = ready;
            _mnuNewFile.Enabled = ready;
            _mnuEdit.Enabled = selected == 1;
            _mnuPermissions.Enabled = selected == 1;
            _mnuRefresh.Enabled = ready;
        }

        private static string FormatSize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
            return unit == 0 ? $"{bytes} B" : $"{value:0.#} {units[unit]}";
        }

        #endregion

        #region File operations

        private void DownloadSelected()
        {
            List<RemoteEntry> entries = SelectedEntries();
            SftpSession session = _session;
            if (entries.Count == 0 || session == null || _busy) return;

            using FolderBrowserDialog dialog = new() { Description = FreetermStrings.SftpChooseFolder, UseDescriptionForTitle = true };
            if (!string.IsNullOrEmpty(_lastDownloadFolder) && Directory.Exists(_lastDownloadFolder)) dialog.SelectedPath = _lastDownloadFolder;
            if (dialog.ShowDialog(FrmMain.Default) != DialogResult.OK) return;
            string folder = _lastDownloadFolder = dialog.SelectedPath;

            RunTransfer(session, FreetermStrings.SftpDownloading, (progress, cancel) =>
            {
                foreach (RemoteEntry entry in entries) session.Download(entry, folder, progress, cancel);
            }, refreshAfter: false);
        }

        private void UploadWithDialog()
        {
            if (_session == null || _busy) return;
            using OpenFileDialog dialog = new() { Multiselect = true, CheckFileExists = true };
            if (dialog.ShowDialog(FrmMain.Default) == DialogResult.OK) Upload(dialog.FileNames);
        }

        private void Upload(string[] localPaths)
        {
            SftpSession session = _session;
            if (session == null || _busy) return;
            string remoteFolder = _path;
            RunTransfer(session, FreetermStrings.SftpUploading, (progress, cancel) =>
            {
                foreach (string path in localPaths) session.Upload(path, remoteFolder, progress, cancel);
            }, refreshAfter: true);
        }

        private void RunTransfer(SftpSession session, string statusFormat, Action<Action<string, long, long>, CancellationToken> work, bool refreshAfter)
        {
            int generation = _generation;
            _busy = true;
            _transferCancel = new CancellationTokenSource();
            CancellationToken cancel = _transferCancel.Token;
            _progress.Value = 0;
            _progress.Visible = true;
            _btnCancel.Visible = true;
            UpdateCommands();

            long lastTick = 0;
            void Progress(string name, long done, long total)
            {
                // A callback per block would flood the UI: ten updates a second is plenty.
                long now = Environment.TickCount64;
                if (now - Interlocked.Read(ref lastTick) < 100 && done < total) return;
                Interlocked.Exchange(ref lastTick, now);
                int percent = total <= 0 ? 100 : (int)Math.Clamp(done * 100 / total, 0, 100);
                Post(generation, () =>
                {
                    _progress.Value = percent;
                    _lblStatus.Text = string.Format(statusFormat, name, percent);
                });
            }

            Task.Run(() =>
            {
                string result;
                try
                {
                    work(Progress, cancel);
                    result = FreetermStrings.SftpDone;
                }
                catch (OperationCanceledException)
                {
                    result = FreetermStrings.SftpCancelled;
                }
                catch (Exception ex)
                {
                    LogFailure("a transfer", ex);
                    result = string.Format(FreetermStrings.SftpFailed, ex.Message);
                }

                Post(generation, () =>
                {
                    _busy = false;
                    EndProgress(result);
                    if (refreshAfter) Navigate(_path);
                    else UpdateCommands();
                });
            });
        }

        private void EndProgress(string status)
        {
            _progress.Visible = false;
            _btnCancel.Visible = false;
            _lblStatus.Text = status;
            _transferCancel?.Dispose();
            _transferCancel = null;
        }

        // The status line only has room for the message; the log keeps the whole error for later.
        private static void LogFailure(string what, Exception ex) =>
            Runtime.MessageCollector.AddExceptionStackTrace("File panel: " + what + " failed.", ex);

        private void RunQuick(Action<SftpSession> work)
        {
            SftpSession session = _session;
            if (session == null || _busy) return;
            int generation = _generation;
            _busy = true;
            UpdateCommands();
            Task.Run(() =>
            {
                string error = null;
                try { work(session); }
                catch (Exception ex) { error = ex.Message; LogFailure("a file operation", ex); }
                Post(generation, () =>
                {
                    _busy = false;
                    // The listing is refreshed either way; an error stays on the status line afterwards.
                    if (error != null) _stickyStatus = string.Format(FreetermStrings.SftpFailed, error);
                    Navigate(_path);
                });
            });
        }

        private void NewFolder()
        {
            if (_session == null || _busy) return;
            string name = Ask(FreetermStrings.SftpNewFolder, FreetermStrings.SftpNewFolderPrompt, string.Empty);
            if (name == null) return;
            string target = RemotePath.Combine(_path, name);
            RunQuick(session => session.CreateDirectory(target));
        }

        private void NewFile()
        {
            if (_session == null || _busy) return;
            string name = Ask(FreetermStrings.SftpNewFile, FreetermStrings.SftpNewFilePrompt, string.Empty);
            if (name == null) return;
            string target = RemotePath.Combine(_path, name);
            RunQuick(session => session.CreateFile(target));
        }

        // Opens a remote text file in the editor; saving there writes it back to the server.
        private void EditSelected()
        {
            RemoteEntry entry = SelectedEntries().FirstOrDefault();
            SftpSession session = _session;
            if (entry == null || session == null || _busy) return;
            if (entry.IsDirectory)
            {
                Navigate(entry.FullPath);
                return;
            }

            int generation = _generation;
            string path = entry.FullPath;
            string title = $"{entry.Name} ({session.Endpoint.Host})";
            _lblStatus.Text = string.Format(FreetermStrings.SftpLoading, entry.Name);
            Task.Run(() =>
            {
                try
                {
                    byte[] content = session.ReadFile(path, TextDocument.MaxBytes);
                    Post(generation, () =>
                    {
                        try
                        {
                            TextEditorForm.OpenRemote(title, content, edited => Task.Run(() => session.WriteFile(path, edited)), FrmMain.Default);
                            _lblStatus.Text = string.Empty;
                        }
                        catch (Exception ex)
                        {
                            _lblStatus.Text = string.Format(FreetermStrings.SftpCannotEdit, ex.Message);
                        }
                    });
                }
                catch (Exception ex)
                {
                    LogFailure("opening " + path + " in the editor", ex);
                    Post(generation, () => _lblStatus.Text = string.Format(FreetermStrings.SftpCannotEdit, ex.Message));
                }
            });
        }

        private void ChangePermissions()
        {
            RemoteEntry entry = SelectedEntries().FirstOrDefault();
            if (entry == null || _session == null || _busy) return;
            string mode = Ask(FreetermStrings.SftpChangePermissions, string.Format(FreetermStrings.SftpPermissionsPrompt, entry.Name), SftpSession.ModeOf(entry.Permissions));
            if (mode == null) return;
            try { SftpSession.ParseMode(mode); }
            catch (FormatException ex)
            {
                _lblStatus.Text = string.Format(FreetermStrings.SftpFailed, ex.Message);
                return;
            }

            RunQuick(session => session.ChangePermissions(entry.FullPath, mode));
        }

        private void UpdateMonitor()
        {
            StopMonitor();
            SftpSession session = _session;
            if (!_chkMonitor.Checked || session == null) return;

            int generation = _generation;
            _lblMonitor.Text = FreetermStrings.ToolWorking;
            _monitor = new RemoteMonitor(session.Endpoint, _knownHosts, (stats, error) => Post(generation, () =>
            {
                if (stats != null)
                {
                    _lblMonitor.Text = stats.Describe();
                    return;
                }

                // Monitoring stopped on its own: say why and leave the box unticked.
                StopMonitor();
                _chkMonitor.Checked = false;
                _lblMonitor.Text = error ?? string.Empty;
            }));
        }

        private void StopMonitor()
        {
            _monitor?.Dispose();
            _monitor = null;
            _lblMonitor.Text = string.Empty;
        }

        private void RenameSelected()
        {
            RemoteEntry entry = SelectedEntries().FirstOrDefault();
            if (entry == null || _session == null || _busy) return;
            string name = Ask(FreetermStrings.SftpRename, FreetermStrings.SftpRenamePrompt, entry.Name);
            if (name == null || name == entry.Name) return;
            string target = RemotePath.Combine(RemotePath.Parent(entry.FullPath), name);
            RunQuick(session => session.Rename(entry.FullPath, target));
        }

        private void DeleteSelected()
        {
            List<RemoteEntry> entries = SelectedEntries();
            if (entries.Count == 0 || _session == null || _busy) return;

            string question = entries.Count == 1
                ? string.Format(FreetermStrings.SftpConfirmDeleteOne, entries[0].Name) + (entries[0].IsDirectory ? FreetermStrings.SftpFolderWarning : string.Empty)
                : string.Format(FreetermStrings.SftpConfirmDeleteMany, entries.Count);
            DialogResult answer = MessageBox.Show(FrmMain.Default, question, FreetermStrings.SftpDelete,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.OK) return;

            RunQuick(session =>
            {
                foreach (RemoteEntry entry in entries) session.Delete(entry);
            });
        }

        private void CopyPath()
        {
            RemoteEntry entry = SelectedEntries().FirstOrDefault();
            if (entry == null) return;
            try { Clipboard.SetText(entry.FullPath); }
            catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("File panel: copying the path failed.", ex); }
        }

        // A single file or folder name typed by the user; null when cancelled or not usable.
        private static string Ask(string title, string prompt, string value)
        {
            using FrmInputBox box = new(title, prompt, value);
            if (box.ShowDialog(FrmMain.Default) != DialogResult.OK) return null;
            string name = (box.returnValue ?? string.Empty).Trim();
            return name.Length == 0 || name.Contains('/') || name is "." or ".." ? null : name;
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemeManager.getInstance().ThemeChanged -= ApplyPanelTheme;
                _generation++;
                _transferCancel?.Cancel();
                _monitor?.Dispose();
                _session?.Dispose();
                _session = null;
                foreach (Image image in _ownedImages) image.Dispose();
                _ownedImages.Clear();
                _icons.Dispose();
                _menu.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
