#region Usings
using Microsoft.Win32;
using mRemoteNG.App;
using mRemoteNG.App.Info;
using mRemoteNG.App.Initialization;
using mRemoteNG.Config;
using mRemoteNG.Config.Connections;
using mRemoteNG.Config.DataProviders;
using mRemoteNG.Config.Putty;
using mRemoteNG.Config.Settings;
using mRemoteNG.Connection;
using mRemoteNG.Messages;
using mRemoteNG.Messages.MessageWriters;
using mRemoteNG.Themes;
using mRemoteNG.Tools;
using mRemoteNG.UI.Menu;
using mRemoteNG.UI.Tabs;
using mRemoteNG.UI.TaskDialog;
using mRemoteNG.UI.Window;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.UI.Panels;
using WeifenLuo.WinFormsUI.Docking;
using mRemoteNG.UI.Controls;
using System.Linq;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;
using mRemoteNG.Config.Settings.Registry;
using mRemoteNG.Security;
using System.Threading; // ADDED
#endregion

// ReSharper disable MemberCanBePrivate.Global

namespace mRemoteNG.UI.Forms
{
    [SupportedOSPlatform("windows")]
    public partial class FrmMain
    {
        // CHANGED: lazy, thread-safe, STA-enforced initialization
        private static readonly Lazy<FrmMain> s_default =
            new(InitializeOnSta, LazyThreadSafetyMode.ExecutionAndPublication);

        public static FrmMain Default => GetDefault();

        // The thread is checked before the Lazy runs. In ExecutionAndPublication mode a Lazy keeps
        // the exception its factory throws, so one call from the wrong thread would otherwise
        // leave FrmMain.Default failing for the rest of the process, whatever thread asks next.
        private static FrmMain GetDefault()
        {
            if (!s_default.IsValueCreated && !CanBeCreatedOnThisThread())
                throw new ThreadStateException("FrmMain must be created on an STA thread.");
            return s_default.Value;
        }

        private static bool CanBeCreatedOnThisThread()
        {
            return Thread.CurrentThread.GetApartmentState() == ApartmentState.STA ||
                   SynchronizationContext.Current is WindowsFormsSynchronizationContext;
        }

        public static bool IsCreated => s_default.IsValueCreated;

        private static FrmMain InitializeOnSta()
        {
            // Enforce STA to avoid OLE/WinForms threading violations
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            {
                // If we're already on a WinForms UI thread with a sync context, marshal to it
                if (SynchronizationContext.Current is WindowsFormsSynchronizationContext ctx)
                {
                    FrmMain created = null;
                    ctx.Send(_ => created = new FrmMain(), null);
                    return created!;
                }

                throw new ThreadStateException("FrmMain must be created on an STA thread.");
            }

            return new FrmMain();
        }

        private static ClipboardchangeEventHandler _clipboardChangedEvent;
        private bool _inSizeMove;
        private bool _inMouseActivate;
        private IntPtr _fpChainedWindowHandle;
        private bool _usingSqlServer;
        private string _connectionsFileName;
        private bool _showFullPathInTitle;
        private readonly AdvancedWindowMenu _advancedWindowMenu;
        private ConnectionInfo _selectedConnection;
        private readonly IList<IMessageWriter> _messageWriters = [];
        private readonly ThemeManager _themeManager;
        private readonly FileBackupPruner _backupPruner = new();
        public static FrmOptions OptionsForm;

        /// <summary>
        /// Recreates the OptionsForm if it has been disposed.
        /// This method should be called when OptionsForm is in an invalid state.
        /// </summary>
        public static void RecreateOptionsForm()
        {
            Logger.Instance.Log?.Debug("[FrmMain.RecreateOptionsForm] Recreating OptionsForm");

            // Dispose the old form if it exists
            if (OptionsForm != null && !OptionsForm.IsDisposed)
            {
                Logger.Instance.Log?.Debug("[FrmMain.RecreateOptionsForm] Disposing old OptionsForm");
                OptionsForm.Dispose();
            }

            // Create a new instance
            OptionsForm = new FrmOptions();
            Logger.Instance.Log?.Debug("[FrmMain.RecreateOptionsForm] New OptionsForm created");
        }

        protected override bool ProcessCmdKey(ref System.Windows.Forms.Message msg, Keys keyData)
        {
            if (keyData == (Keys.Alt | Keys.Menu))
            {
                if (!msMain.Visible)
                {
                    msMain.Visible = true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        internal FullscreenHandler Fullscreen { get; set; }

        //Added theming support
        private readonly ToolStripRenderer _toolStripProfessionalRenderer = new ToolStripProfessionalRenderer();
        private readonly FreetermToolbar _freetermToolbar;
        private readonly mRemoteNG.UI.Freeterm.SideRail _sideRail;
        private readonly mRemoteNG.UI.Freeterm.HostStatusBar _hostBar;
        private readonly mRemoteNG.UI.Freeterm.TerminalZoom _terminalZoom;
        private mRemoteNG.UI.Freeterm.HomeWindow _homeWindow;

        private FrmMain()
        {
            _showFullPathInTitle = Properties.OptionsAppearancePage.Default.ShowCompleteConsPathInTitle;
            InitializeComponent();
            Icon = Properties.Resources.mRemoteNG_Icon;

            // Freeterm's large-button toolbar sits between the menu and the docking area.
            // It is added behind pnlDock in z-order so it docks to the top first.
            _freetermToolbar = new FreetermToolbar(this);
            tsContainer.ContentPanel.Controls.Add(_freetermToolbar);
            // Docking goes from the back of the z-order to the front: the toolbar takes the full
            // width first, then the vertical tabs take the left edge under it.
            _sideRail = new mRemoteNG.UI.Freeterm.SideRail(pnlDock);
            tsContainer.ContentPanel.Controls.Add(_sideRail);
            _sideRail.SendToBack();
            // The status bar spans the whole width under everything, so it docks before the tabs.
            _hostBar = new mRemoteNG.UI.Freeterm.HostStatusBar();
            _hostBar.CloseRequested += (_, _) =>
            {
                ViewSettings.ShowStatusBar = false;
                ApplyViewSettings(save: true);
            };
            tsContainer.ContentPanel.Controls.Add(_hostBar);
            _hostBar.SendToBack();
            _freetermToolbar.SendToBack();
            _terminalZoom = new mRemoteNG.UI.Freeterm.TerminalZoom(this);
            // With the buttons bar hidden its View menu is out of reach: the classic View menu brings it back.
            ToolStripMenuItem restoreButtons = new(mRemoteNG.UI.Freeterm.FreetermStrings.ViewRestoreButtons);
            restoreButtons.Click += (_, _) =>
            {
                ViewSettings.ShowButtonsBar = true;
                ApplyViewSettings(save: true);
            };
            viewMenu.DropDownItems.Add(restoreButtons);

            Screen targetScreen = (Screen.AllScreens.Length > 1) ? Screen.AllScreens[1] : Screen.AllScreens[0];

            Rectangle viewport = targetScreen.WorkingArea;
            
            // normally it should be screens[1] however due DPI apply 1 size "same" as default with 100%
            this.Left = viewport.Left + (targetScreen.Bounds.Size.Width / 2) - (this.Width / 2);
            this.Top = viewport.Top + (targetScreen.Bounds.Size.Height / 2) - (this.Height / 2);

            Fullscreen = new FullscreenHandler(this);

            //Theming support
            _themeManager = ThemeManager.getInstance();
            vsToolStripExtender.DefaultRenderer = _toolStripProfessionalRenderer;
            ApplyTheme();

            _advancedWindowMenu = new AdvancedWindowMenu(this);
        }

        #region Properties

        public FormWindowState PreviousWindowState { get; set; }

        public bool IsClosing { get; private set; }

        public bool AreWeUsingSqlServerForSavingConnections
        {
            get => _usingSqlServer;
            set
            {
                if (_usingSqlServer == value)
                {
                    return;
                }

                _usingSqlServer = value;
                UpdateWindowTitle();
            }
        }

        public string ConnectionsFileName
        {
            get => _connectionsFileName;
            set
            {
                if (_connectionsFileName == value)
                {
                    return;
                }

                _connectionsFileName = value;
                UpdateWindowTitle();
            }
        }

        public bool ShowFullPathInTitle
        {
            get => _showFullPathInTitle;
            set
            {
                if (_showFullPathInTitle == value)
                {
                    return;
                }

                _showFullPathInTitle = value;
                UpdateWindowTitle();
            }
        }

        public ConnectionInfo SelectedConnection
        {
            get => _selectedConnection;
            set
            {
                if (_selectedConnection == value)
                {
                    return;
                }

                _selectedConnection = value;
                UpdateWindowTitle();
                try { PlaceHostBar(); _hostBar?.Follow(value); }
                catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Updating the status bar failed.", ex); }
                try
                {
                    mRemoteNG.Freeterm.FreetermSettings options = mRemoteNG.Freeterm.FreetermSettings.Current;
                    if (options.SftpPanelEnabled && options.SftpAutoSwitch) AppWindows.SftpForm.FollowAndReveal(value);
                    else if (options.SftpPanelEnabled) AppWindows.SftpForm.Follow(value);
                }
                catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Updating the file panel failed.", ex); }
            }
        }

        #endregion

        #region Startup & Shutdown

        private void FrmMain_Load(object sender, EventArgs e)
        {
            MessageCollector messageCollector = Runtime.MessageCollector;

            SettingsLoader settingsLoader = new(this, messageCollector, _quickConnectToolStrip, _externalToolsToolStrip, _multiSshToolStrip, msMain);
            settingsLoader.LoadSettings();
            // A step of its own: LoadSettings stops at its first failure, and this must not depend on the rest.
            OptionPasswords.ProtectStoredPasswords(messageCollector);

            MessageCollectorSetup.SetupMessageCollector(messageCollector, _messageWriters);
            MessageCollectorSetup.BuildMessageWritersFromSettings(_messageWriters);
            _ = AppWindows.ErrorsForm.lvErrorCollector.Handle;
            MessageCollectorSetup.WriteCollectedMessages(messageCollector, _messageWriters);
 
            Startup.Instance.InitializeProgram(messageCollector);
            Runtime.PluginService.LoadPlugins();
 
            SetMenuDependencies();

            // Must be set before LoadPanelsFromXml(): on a first run with no saved pnlLayout.xml,
            // LoadPanelsFromXml() falls back to SetDefaultLayout() -> EnsureGeneralPanel() ->
            // PanelAdder.AddPanel(), which adds the new panel to Runtime.WindowList — a
            // NullReferenceException if that list hasn't been created yet.
            Runtime.WindowList = [];

            DockPanelLayoutLoader uiLoader = new(this, messageCollector);
            uiLoader.LoadPanelsFromXml();

            LockToolbarPositions(Properties.Settings.Default.LockToolbars);
            Properties.Settings.Default.PropertyChanged += OnApplicationSettingChanged;

            _themeManager.ThemeChanged += ApplyTheme;
            ProgramRoot.UiCultureChanged += OnUiCultureChanged;

            _fpChainedWindowHandle = NativeMethods.SetClipboardViewer(Handle);

            if (Properties.App.Default.ResetPanels)
                SetDefaultLayout();
            else
                SetLayout();

            ShowHidePanelTabs();
            if (mRemoteNG.Freeterm.FreetermSettings.Current.OpenHomeAtStartup) ShowHome();
            _sideRail.Normalize();
            ViewSettings = mRemoteNG.Freeterm.FreetermViewSettings.Load(ViewSettingsPath);
            ApplyViewSettings(save: false);
            ApplyFreetermSettings();
            StartXServerIfWanted();
            // Not started yet: PuTTY's mid-session settings dialog has no "Load" button, so the zoom
            // cannot apply a new font size this way. Until it can, Ctrl + wheel is left to the terminal.

            Runtime.ConnectionsService.ConnectionsLoaded += ConnectionsServiceOnConnectionsLoaded;
            Runtime.ConnectionsService.ConnectionsSaved += ConnectionsServiceOnConnectionsSaved;

            // Initialize panel binding for Connections and Config panels
            UI.Panels.PanelBinder.Instance.Initialize();

            AppWindows.TreeForm.Focus();

            PuttySessionsManager.Instance.StartWatcher();

            Startup.Instance.CreateConnectionsProvider(messageCollector);

            _advancedWindowMenu.BuildAdditionalMenuItems();
            SystemEvents.DisplaySettingsChanged += _advancedWindowMenu.OnDisplayChanged;
            ApplyLanguage();
            toolsMenu.RefreshPluginItems();

            Opacity = 1;
            //Fix MagicRemove , revision on panel strategy for mdi

            pnlDock.ShowDocumentIcon = true;

            if (Properties.OptionsStartupExitPage.Default.StartMinimized)
            {
                WindowState = FormWindowState.Minimized;
                if (Properties.OptionsAppearancePage.Default.MinimizeToTray)
                    ShowInTaskbar = false;
            }
            if (Properties.OptionsStartupExitPage.Default.StartFullScreen)
            {
                Fullscreen.Value = true;
            }

            OptionsForm = new FrmOptions();

            EnsureGeneralPanel();
            ShowHidePanelTabs();

            if (!Properties.OptionsTabsPanelsPage.Default.CreateEmptyPanelOnStartUp)
            {
                return;
            }

            string panelName = !string.IsNullOrEmpty(Properties.OptionsTabsPanelsPage.Default.StartUpPanelName)
                ? Properties.OptionsTabsPanelsPage.Default.StartUpPanelName
                : PanelAdder.DefaultPanelName;

            PanelAdder panelAdder = new();
            if (!panelAdder.DoesPanelExist(panelName))
                panelAdder.AddPanel(panelName);
        }

        private void ApplyLanguage()
        {
            fileMenu.ApplyLanguage();
            sessionsMenu.ApplyLanguage();
            viewMenu.ApplyLanguage();
            toolsMenu.ApplyLanguage();
            helpMenu.ApplyLanguage();
            _freetermToolbar?.ApplyLanguage();
            _sideRail?.ApplyLanguage();
            if (_homeWindow != null && !_homeWindow.IsDisposed) _homeWindow.ApplyLanguage();
        }

        internal void RefreshUiLanguage()
        {
            if (IsDisposed)
                return;

            if (InvokeRequired)
            {
                Invoke(new MethodInvoker(RefreshUiLanguage));
                return;
            }

            ApplyLanguage();
            UpdateWindowTitle();
            AppWindows.TreeForm?.RefreshUiLanguage();
            AppWindows.ConfigForm?.RefreshUiLanguage();
            AppWindows.ErrorsForm?.RefreshUiLanguage();
            AppWindows.UpdateForm?.RefreshUiLanguage();
            AppWindows.OptionsFormWindow?.RefreshUiLanguage();
            Runtime.NotificationAreaIcon?.RefreshUiLanguage();
        }

        private void OnApplicationSettingChanged(object sender, PropertyChangedEventArgs propertyChangedEventArgs)
        {
            switch (propertyChangedEventArgs.PropertyName)
            {
                case nameof(Properties.Settings.LockToolbars):
                    LockToolbarPositions(Properties.Settings.Default.LockToolbars);
                    break;
                case nameof(Properties.Settings.ViewMenuExternalTools):
                    LockToolbarPositions(Properties.Settings.Default.LockToolbars);
                    break;
                case nameof(Properties.Settings.ViewMenuMessages):
                    LockToolbarPositions(Properties.Settings.Default.LockToolbars);
                    break;
                case nameof(Properties.Settings.ViewMenuMultiSSH):
                    LockToolbarPositions(Properties.Settings.Default.LockToolbars);
                    break;
                case nameof(Properties.Settings.ViewMenuQuickConnect):
                    LockToolbarPositions(Properties.Settings.Default.LockToolbars);
                    break;
                default:
                    return;
            }
        }

        private void LockToolbarPositions(bool shouldBeLocked)
        {
            ToolStrip[] toolbars = [_quickConnectToolStrip, _multiSshToolStrip, _externalToolsToolStrip, msMain];
            foreach (ToolStrip toolbar in toolbars)
            {
                toolbar.GripStyle = shouldBeLocked ? ToolStripGripStyle.Hidden : ToolStripGripStyle.Visible;
            }
        }

        private void ConnectionsServiceOnConnectionsLoaded(object? sender, ConnectionsLoadedEventArgs connectionsLoadedEventArgs)
        {
            UpdateWindowTitle();
            AdoptOwnTerminal(connectionsLoadedEventArgs);
        }

        // The own terminal became the usual one for SSH: the sessions saved before that move to it, once.
        private static void AdoptOwnTerminal(ConnectionsLoadedEventArgs loaded)
        {
            try
            {
                mRemoteNG.Freeterm.FreetermSettings settings = mRemoteNG.Freeterm.FreetermSettings.Current;
                if (settings.OwnTerminalAdopted || loaded.NewSourceIsDatabase || loaded.NewConnectionTreeModel == null) return;
                // An empty tree is a first start or a file that could not be read; wait for real sessions.
                var sessions = loaded.NewConnectionTreeModel.GetRecursiveChildList();
                if (sessions.Count == 0) return;
                int changed = mRemoteNG.Freeterm.Terminal.OwnTerminalSupport.Adopt(sessions);
                settings.OwnTerminalAdopted = true;
                settings.Save();
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"Freeterm terminal: {changed} SSH session(s) moved to the own terminal.", true);
                if (changed > 0) Runtime.ConnectionsService.SaveConnectionsAsync();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Freeterm terminal: moving the SSH sessions to the own terminal failed.", ex);
            }
        }

        private void ConnectionsServiceOnConnectionsSaved(object sender, ConnectionsSavedEventArgs connectionsSavedEventArgs)
        {
            if (connectionsSavedEventArgs.UsingDatabase)
                return;

            _backupPruner.PruneBackupFiles(connectionsSavedEventArgs.ConnectionFileName, Properties.OptionsBackupPage.Default.BackupFileKeepCount);
        }

        private void SetMenuDependencies()
        {
            fileMenu.TreeWindow = AppWindows.TreeForm;

            viewMenu.TsExternalTools = _externalToolsToolStrip;
            viewMenu.TsQuickConnect = _quickConnectToolStrip;
            viewMenu.TsMultiSsh = _multiSshToolStrip;
            viewMenu.FullscreenHandler = Fullscreen;
            viewMenu.MainForm = this;

            toolsMenu.MainForm = this;
            toolsMenu.CredentialProviderCatalog = Runtime.CredentialProviderCatalog;
        }

        // Apply the dark/light title bar before the window is shown to avoid a white flash.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _themeManager.ApplyThemeToTitleBar(this);
        }

        //Theming support
        private void ApplyTheme()
        {
            try
            {
                ApplyThemeCore();
            }
            finally
            {
                _freetermToolbar?.ApplyTheme();
            }
        }

        private void ApplyThemeCore()
        {
            _themeManager.ApplyThemeToTitleBar(this);

            if (!_themeManager.ThemingActive)
            {
                pnlDock.Theme = _themeManager.DefaultTheme.Theme;
                return;
            }

            try
            {
                // this will always throw when turning themes on from
                // the options menu.
                pnlDock.Theme = _themeManager.ActiveTheme.Theme;
            }
            catch (Exception)
            {
                // intentionally ignore exception
            }

            // Persist settings when rebuilding UI
            try
            {
                vsToolStripExtender.SetStyle(msMain, _themeManager.ActiveTheme.Version, _themeManager.ActiveTheme.Theme);
                vsToolStripExtender.SetStyle(_quickConnectToolStrip, _themeManager.ActiveTheme.Version, _themeManager.ActiveTheme.Theme);
                vsToolStripExtender.SetStyle(_externalToolsToolStrip, _themeManager.ActiveTheme.Version, _themeManager.ActiveTheme.Theme);
                vsToolStripExtender.SetStyle(_multiSshToolStrip, _themeManager.ActiveTheme.Version, _themeManager.ActiveTheme.Theme);

                if (!_themeManager.ActiveAndExtended) return;
                tsContainer.TopToolStripPanel.BackColor = _themeManager.ActiveTheme.ExtendedPalette.getColor("CommandBarMenuDefault_Background");
                BackColor = _themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
                ForeColor = _themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Foreground");
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Error applying theme", ex, MessageClass.WarningMsg);
            }
        }

        private async void FrmMain_Shown(object sender, EventArgs e)
        {
            // Bring the main window to the front before showing any startup dialogs.
            Activate();
            BringToFront();
            NativeMethods.SetForegroundWindow(Handle);

            // Close the splash screen now that the main window is already visible, then
            // prompt for the profile password before the connection set is loaded.
            ProgramRoot.CloseSplash();
            new CredsAndConsSetup().LoadCredsAndCons();

            PromptForUpdatesPreference();
            await CheckForUpdates();
        }

        private void PromptForUpdatesPreference()
        {
            if (!CommonRegistrySettings.AllowCheckForUpdates) return;
            if (!CommonRegistrySettings.AllowCheckForUpdatesAutomatical) return;

            if (Properties.OptionsUpdatesPage.Default.CheckForUpdatesAsked) return;

            // If the user has already explicitly disabled automatic updates via settings, don't ask again
            if (!Properties.OptionsUpdatesPage.Default.CheckForUpdatesOnStartup)
            {
                Properties.OptionsUpdatesPage.Default.CheckForUpdatesAsked = true;
                Properties.OptionsUpdatesPage.Default.Save();
                return;
            }

            string[] commandButtons =
            [
                Language.AskUpdatesCommandRecommended,
                Language.AskUpdatesCommandCustom,
                Language.AskUpdatesCommandAskLater
            ];

            CTaskDialog.ShowTaskDialogBox(this, GeneralAppInfo.ProductName, Language.AskUpdatesMainInstruction, string.Format(Language.AskUpdatesContent, GeneralAppInfo.ProductName), "", "", "", "", string.Join(" | ", commandButtons), ETaskDialogButtons.None, ESysIcons.Question, ESysIcons.Question);

            if (CTaskDialog.CommandButtonResult == 0)
            {
                // Use Recommended Settings: enable automatic updates with the default frequency
                Properties.OptionsUpdatesPage.Default.CheckForUpdatesOnStartup = true;
                if (Properties.OptionsUpdatesPage.Default.CheckForUpdatesFrequencyDays < 1)
                    Properties.OptionsUpdatesPage.Default.CheckForUpdatesFrequencyDays = 14;
                Properties.OptionsUpdatesPage.Default.CheckForUpdatesAsked = true;
                Properties.OptionsUpdatesPage.Default.Save();
            }
            else if (CTaskDialog.CommandButtonResult == 1)
            {
                // Customize: let the user configure update settings manually, then open Options
                Properties.OptionsUpdatesPage.Default.CheckForUpdatesAsked = true;
                Properties.OptionsUpdatesPage.Default.Save();
                AppWindows.Show(WindowType.Options);
                if (AppWindows.OptionsFormWindow != null)
                    AppWindows.OptionsFormWindow.SetActivatedPage(Language.Updates);
            }
            // For "Ask Later" (button 2), CheckForUpdatesAsked remains false so the dialog will show again next startup
        }

        private async Task CheckForUpdates()
        {
            if (!CommonRegistrySettings.AllowCheckForUpdates) return;
            if (!CommonRegistrySettings.AllowCheckForUpdatesAutomatical) return;

            if (!Properties.OptionsUpdatesPage.Default.CheckForUpdatesOnStartup) return;
            if (Properties.OptionsUpdatesPage.Default.CheckForUpdatesFrequencyDays == 0) return;

            DateTime nextUpdateCheck = Convert.ToDateTime(Properties.OptionsUpdatesPage.Default.CheckForUpdatesLastCheck.Add(TimeSpan.FromDays(Convert.ToDouble(Properties.OptionsUpdatesPage.Default.CheckForUpdatesFrequencyDays))));

            if (!Properties.OptionsUpdatesPage.Default.UpdatePending && DateTime.UtcNow <= nextUpdateCheck) return;
            if (!IsHandleCreated)
                CreateHandle(); // Make sure the handle is created so that InvokeRequired returns the correct result

            await Startup.Instance.CheckForUpdate();
        }

        private void OnUiCultureChanged(object? sender, EventArgs e)
        {
            RefreshUiLanguage();
        }

        private void FrmMain_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (Properties.OptionsAppearancePage.Default.CloseToTray)
            {
                Runtime.NotificationAreaIcon ??= new NotificationAreaIcon();

                if (WindowState == FormWindowState.Normal || WindowState == FormWindowState.Maximized)
                {
                    Hide();
                    WindowState = FormWindowState.Minimized;
                    e.Cancel = true;
                    return;
                }
            }

            if (!(Runtime.WindowList == null || Runtime.WindowList.Count == 0))
            {
                int openConnections = CountOpenConnections(pnlDock.Contents);

                if (ShouldConfirmExit(Properties.Settings.Default.ConfirmCloseConnection, openConnections))
                {
                    DialogResult result = CTaskDialog.MessageBox(this, Application.ProductName, Language.ConfirmExitMainInstruction, "", "", "", Language.CheckboxDoNotShowThisMessageAgain, ETaskDialogButtons.YesNo, ESysIcons.Question, ESysIcons.Question);
                    if (CTaskDialog.VerificationChecked)
                    {
                        Properties.Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseEnum.Never;
                    }

                    if (result == DialogResult.No)
                    {
                        e.Cancel = true;
                        return;
                    }
                }
            }

            // Changed options would otherwise be lost without a question (#3249)
            if (AppWindows.OptionsFormWindow?.ConfirmUnsavedChanges() == false)
            {
                e.Cancel = true;
                return;
            }

            ProgramRoot.UiCultureChanged -= OnUiCultureChanged;

            IsClosing = true;

            if (Runtime.WindowList != null)
            {
                foreach (BaseWindow window in Runtime.WindowList)
                {
                    window.Close();
                }
            }

            Hide();

            NativeMethods.ChangeClipboardChain(Handle, _fpChainedWindowHandle);
            SystemEvents.DisplaySettingsChanged -= _advancedWindowMenu.OnDisplayChanged;
            _terminalZoom?.Dispose();
            try { mRemoteNG.UI.Freeterm.Toolbox.ServersForm.StopAll(); }
            catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Stopping the embedded servers failed.", ex); }
            try { mRemoteNG.UI.Freeterm.Toolbox.TunnelsForm.StopAll(); }
            catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Stopping the SSH tunnels failed.", ex); }
            Shutdown.Cleanup(_quickConnectToolStrip, _externalToolsToolStrip, _multiSshToolStrip, this);

            Shutdown.StartUpdate();

            Debug.Print("[END] - " + Convert.ToString(DateTime.Now, CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Counts the connection tabs in the connection panels. Other documents, like the
        /// Options window, are shown in the same panel and stay there when hidden.
        /// </summary>
        internal static int CountOpenConnections(IEnumerable<IDockContent> panels)
        {
            int openConnections = 0;
            foreach (IDockContent dc in panels)
            {
                if (dc is not ConnectionWindow cw) continue;
                if (cw.Controls.Count < 1) continue;
                if (cw.Controls[0] is not DockPanel dp) continue;
                openConnections += dp.Contents.OfType<ConnectionTab>().Count();
            }
            return openConnections;
        }

        internal static bool ShouldConfirmExit(int confirmCloseConnection, int openConnections)
        {
            if (openConnections < 1) return false;

            return confirmCloseConnection switch
            {
                (int)ConfirmCloseEnum.All or (int)ConfirmCloseEnum.Exit => true,
                (int)ConfirmCloseEnum.Multiple => openConnections > 1,
                _ => false
            };
        }

        #endregion

        #region Timer

        private void TmrAutoSave_Tick(object sender, EventArgs e)
        {
            Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg, "Doing AutoSave");
            Runtime.ConnectionsService.SaveConnectionsAsync();
        }

        #endregion

        #region Window Overrides and DockPanel Stuff

        private void FrmMain_ResizeBegin(object sender, EventArgs e)
        {
            _inSizeMove = true;
        }

        private void FrmMain_Resize(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized)
            {
                if (!Properties.OptionsAppearancePage.Default.MinimizeToTray) return;
                Runtime.NotificationAreaIcon ??= new NotificationAreaIcon();

                Hide();
            }
            else
            {
                PreviousWindowState = WindowState;
            }
        }

        private void FrmMain_ResizeEnd(object sender, EventArgs e)
        {
            _inSizeMove = false;
            // This handles activations from clicks that started a size/move operation
            ActivateConnection();
        }

        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            // Listen for and handle operating system messages
            try
            {
                // ReSharper disable once SwitchStatementMissingSomeCases
                switch (m.Msg)
                {
                    case NativeMethods.WM_MOUSEACTIVATE:
                        _inMouseActivate = true;
                        break;
                    case NativeMethods.WM_ACTIVATEAPP:
                        Control candidateTabToFocus = FromChildHandle(NativeMethods.WindowFromPoint(MousePosition))
                                               ?? GetChildAtScreenPoint(this, MousePosition);
                        if (candidateTabToFocus is InterfaceControl) candidateTabToFocus.Parent.Focus();
                        _inMouseActivate = false;
                        break;
                    case NativeMethods.WM_ACTIVATE:
                        // Only handle this msg if it was triggered by a click
                        if (NativeMethods.LOWORD(m.WParam) == NativeMethods.WA_CLICKACTIVE)
                        {
                            Control controlThatWasClicked = FromChildHandle(NativeMethods.WindowFromPoint(MousePosition))
                                                     ?? GetChildAtScreenPoint(this, MousePosition);
                            if (controlThatWasClicked != null)
                            {
                                if (controlThatWasClicked is TreeView ||
                                    controlThatWasClicked is ComboBox ||
                                    controlThatWasClicked is MrngTextBox ||
                                    controlThatWasClicked is FrmMain)
                                {
                                    controlThatWasClicked.Focus();
                                }
                                else if (controlThatWasClicked.CanSelect ||
                                         controlThatWasClicked is MenuStrip ||
                                         controlThatWasClicked is ToolStrip)
                                {
                                    // Simulate a mouse event since one wasn't generated by Windows
                                    SimulateClick(controlThatWasClicked);
                                    controlThatWasClicked.Focus();
                                }
                                else if (controlThatWasClicked is AutoHideStripBase)
                                {
                                    // only focus the autohide toolstrip
                                    controlThatWasClicked.Focus();
                                }
                                else
                                {
                                    // This handles activations from clicks that did not start a size/move operation
                                    ActivateConnection();
                                }
                            }
                        }
                        break;
                    case NativeMethods.WM_WINDOWPOSCHANGED:
                        // Ignore this message if the window wasn't activated
                        NativeMethods.WINDOWPOS windowPos =
                            (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(NativeMethods.WINDOWPOS));
                        if ((windowPos.flags & NativeMethods.SWP_NOACTIVATE) == 0)
                        {
                            if (!_inMouseActivate && !_inSizeMove)
                                ActivateConnection();
                        }
                        break;
                    case NativeMethods.WM_SYSCOMMAND:
                        if (m.WParam == new IntPtr(0))
                            ShowHideMenu();
                        Screen screen = _advancedWindowMenu.GetScreenById(m.WParam.ToInt32());
                        if (screen != null)
                        {
                            Screens.SendFormToScreen(screen);
                            Console.WriteLine(_advancedWindowMenu.GetScreenById(m.WParam.ToInt32()).ToString());
                        }
                        break;
                    case NativeMethods.WM_DRAWCLIPBOARD:
                        NativeMethods.SendMessage(_fpChainedWindowHandle, m.Msg, m.LParam, m.WParam);
                        _clipboardChangedEvent?.Invoke();
                        break;
                    case NativeMethods.WM_CHANGECBCHAIN:
                        // When a clipboard viewer window receives the WM_CHANGECBCHAIN message, 
                        // it should call the SendMessage function to pass the message to the 
                        // next window in the chain, unless the next window is the window 
                        // being removed. In this case, the clipboard viewer should save 
                        // the handle specified by the lParam parameter as the next window in the chain. 
                        //
                        // wParam is the Handle to the window being removed from 
                        // the clipboard viewer chain 
                        // lParam is the Handle to the next window in the chain 
                        // following the window being removed. 
                        if (m.WParam == _fpChainedWindowHandle) {
                            // If wParam is the next clipboard viewer then it
                            // is being removed so update pointer to the next
                            // window in the clipboard chain
                            _fpChainedWindowHandle = m.LParam;
                        } else {
                            //Send to the next window
                            NativeMethods.SendMessage(_fpChainedWindowHandle, m.Msg, m.LParam, m.WParam);
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("frmMain WndProc failed", ex);
            }

            base.WndProc(ref m);
        }

        private static void SimulateClick(Control control)
        {
            Point clientMousePosition = control.PointToClient(MousePosition);
            int temp_wLow = clientMousePosition.X;
            int temp_wHigh = clientMousePosition.Y;
            NativeMethods.SendMessage(control.Handle, NativeMethods.WM_LBUTTONDOWN, (IntPtr)NativeMethods.MK_LBUTTON,
                                      (IntPtr)NativeMethods.MAKELPARAM(ref temp_wLow, ref temp_wHigh));
            clientMousePosition.X = temp_wLow;
            clientMousePosition.Y = temp_wHigh;
        }

        internal static Control GetChildAtScreenPoint(Control parentControl, Point screenPoint)
        {
            Point clientPoint = parentControl.PointToClient(screenPoint);
            return parentControl.GetChildAtPoint(clientPoint);
        }

        private void ActivateConnection()
        {
            ConnectionWindow cw = pnlDock.ActiveDocument as ConnectionWindow;
            DockPane dp = cw?.ActiveControl as DockPane;

            if (dp?.ActiveContent is not ConnectionTab tab) return;
            InterfaceControl ifc = InterfaceControl.FindInterfaceControl(tab);
            if (ifc == null) return;

            ifc.Protocol.Focus();
            Form conFormWindow = ifc.FindForm();
            ((ConnectionTab)conFormWindow)?.RefreshInterfaceController();
        }

        private void PnlDock_ActiveDocumentChanged(object sender, EventArgs e)
        {
            ActivateConnection();
            sessionsMenu.UpdateMenuState();
        }

        internal void UpdateWindowTitle()
        {
            if (InvokeRequired)
            {
                Invoke(new MethodInvoker(UpdateWindowTitle));
                return;
            }

            StringBuilder titleBuilder = new(Application.ProductName);
            const string separator = " - ";

            if (Runtime.ConnectionsService.IsConnectionsFileLoaded)
            {
                if (Runtime.ConnectionsService.UsingDatabase)
                {
                    titleBuilder.Append(separator);
                    titleBuilder.Append(Language.SQLServer.TrimEnd(':'));
                }
                else
                {
                    if (!string.IsNullOrEmpty(Runtime.ConnectionsService.ConnectionFileName))
                    {
                        titleBuilder.Append(separator);
                        titleBuilder.Append(Properties.OptionsAppearancePage.Default.ShowCompleteConsPathInTitle ? Runtime.ConnectionsService.ConnectionFileName : Path.GetFileName(Runtime.ConnectionsService.ConnectionFileName));
                    }
                }
            }

            if (!string.IsNullOrEmpty(SelectedConnection?.Name))
            {
                titleBuilder.Append(separator);
                titleBuilder.Append(SelectedConnection.Name);

                if (Properties.Settings.Default.TrackActiveConnectionInConnectionTree)
                    AppWindows.TreeForm.JumpToNode(SelectedConnection);
            }

            Text = titleBuilder.ToString();
        }

        public void ShowHidePanelTabs(DockContent? closingDocument = null)
        {
            DocumentStyle newDocumentStyle;
            bool hasConnectionWindows = pnlDock.Contents.OfType<ConnectionWindow>().Any();

            if (Properties.OptionsTabsPanelsPage.Default.AlwaysShowPanelTabs || hasConnectionWindows)
            {
                newDocumentStyle = DocumentStyle.DockingWindow; // Show the panel tabs
            }
            else
            {
                int visibleDocumentCount = 0;
                foreach (IDockContent dockContent in pnlDock.Documents)
                {
                    DockContent document = (DockContent)dockContent;
                    if (closingDocument == null || document != closingDocument)
                    {
                        visibleDocumentCount++;
                    }
                }

                newDocumentStyle = visibleDocumentCount <= 1
                    ? DocumentStyle.DockingSdi
                    : DocumentStyle.DockingWindow;
            }

            // TODO: See if we can get this to work with DPS
#if false
            foreach (var dockContent in pnlDock.Documents)
			{
				var document = (DockContent)dockContent;
				if (document is ConnectionWindow)
				{
					var connectionWindow = (ConnectionWindow)document;
					if (Settings.Default.AlwaysShowConnectionTabs == false)
					{
						connectionWindow.TabController.HideTabsMode = TabControl.HideTabsModes.HidepnlDock.DockLeftPortion = Always;
					}
					else
					{
						connectionWindow.TabController.HideTabsMode = TabControl.HideTabsModes.ShowAlways;
					}
				}
			}
#endif

            if (pnlDock.DocumentStyle == newDocumentStyle) return;
            pnlDock.DocumentStyle = newDocumentStyle;
            pnlDock.Size = new Size(1, 1);
        }

        public void SetDefaultLayout()
        {
            pnlDock.Visible = false;

            AppWindows.TreeForm.Show(pnlDock, DockState.DockLeft);
            AppWindows.ConfigForm.Show(pnlDock, DockState.DockLeft);
            // Saved sessions are what a user looks for first, so that tab is the one in front.
            AppWindows.TreeForm.Activate();
            AppWindows.ErrorsForm.Show(pnlDock, DockState.DockBottomAutoHide);
            viewMenu._mMenViewErrorsAndInfos.Checked = true;

            ShowFileMenu();

            pnlDock.Visible = true;
            EnsureGeneralPanel();
        }

        public void ShowFileMenu()
        {
            msMain.Visible = true;
            viewMenu._mMenViewFileMenu.Checked = true;
        }

        public void HideFileMenu()
        {
            msMain.Visible = false;
            viewMenu._mMenViewFileMenu.Checked = false;
            MessageBox.Show(Language.FileMenuWillBeHiddenNow, string.Empty, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void EnsureGeneralPanel()
        {
            GetOrCreateGeneralPanel().Activate();
        }

        internal ConnectionWindow GetOrCreateGeneralPanel()
        {
            ConnectionWindow? generalPanel = Runtime.WindowList?
                .OfType<ConnectionWindow>()
                .FirstOrDefault(window => string.Equals(window.TabText, PanelAdder.DefaultPanelName, StringComparison.OrdinalIgnoreCase));

            if (generalPanel == null || generalPanel.IsDisposed)
            {
                generalPanel = new PanelAdder().AddPanel(PanelAdder.DefaultPanelName);
            }
            else if (generalPanel.DockState == DockState.Unknown || generalPanel.DockState == DockState.Hidden || !generalPanel.Visible)
            {
                generalPanel.Show(pnlDock, DockState.Document);
            }

            return generalPanel;
        }

        public void SetLayout()
        {
            pnlDock.Visible = false;

            if (Properties.Settings.Default.ViewMenuMessages == true)
            {
                AppWindows.ErrorsForm.Show(pnlDock, DockState.DockBottomAutoHide);
                viewMenu._mMenViewErrorsAndInfos.Checked = true;
            }
            else
                viewMenu._mMenViewErrorsAndInfos.Checked = false;


            if (Properties.Settings.Default.ViewMenuExternalTools == true)
            {
                viewMenu.TsExternalTools.Visible = true;
                viewMenu._mMenViewExtAppsToolbar.Checked = true;
            }
            else
            {
                viewMenu.TsExternalTools.Visible = false;
                viewMenu._mMenViewExtAppsToolbar.Checked = false;
            }

            if (Properties.Settings.Default.ViewMenuMultiSSH == true)
            {
                viewMenu.TsMultiSsh.Visible = true;
                viewMenu._mMenViewMultiSshToolbar.Checked = true;
            }
            else
            {
                viewMenu.TsMultiSsh.Visible = false;
                viewMenu._mMenViewMultiSshToolbar.Checked = false;
            }

            if (Properties.Settings.Default.ViewMenuQuickConnect == true)
            {
                viewMenu.TsQuickConnect.Visible = true;
                viewMenu._mMenViewQuickConnectToolbar.Checked = true;
            }
            else
            {
                viewMenu.TsQuickConnect.Visible = false;
                viewMenu._mMenViewQuickConnectToolbar.Checked = false;
            }

            if (Properties.Settings.Default.LockToolbars == true)
            {
                Properties.Settings.Default.LockToolbars = true;
                viewMenu._mMenViewLockToolbars.Checked = true;                
            }
            else
            {
                Properties.Settings.Default.LockToolbars = false;
                viewMenu._mMenViewLockToolbars.Checked = false;
            }

            pnlDock.Visible = true;
        }

        public void ShowHideMenu()
        {
            // The old "hide the menu" shortcut hides or shows both bars; the View menu remembers the result.
            bool show = !tsContainer.TopToolStripPanelVisible;
            ViewSettings.ShowMenuBar = show;
            ViewSettings.ShowButtonsBar = true;
            tsContainer.TopToolStripPanelVisible = show;
            if (_freetermToolbar != null) _freetermToolbar.Visible = true;
        }

        internal void ToggleMultiSshToolbar() => viewMenu._mMenViewMultiSshToolbar.PerformClick();

        /// <summary>Shows the file panel in the side pane and points it at the active session.</summary>
        internal void ShowFilePanel()
        {
            try
            {
                mRemoteNG.UI.Freeterm.SftpWindow panel = AppWindows.SftpForm;
                _sideRail.Reveal(panel);
                panel.Follow(SelectedConnection);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Showing the file panel failed.", ex);
            }
        }

        private string ViewSettingsPath => System.IO.Path.Combine(mRemoteNG.App.Info.SettingsFileInfo.SettingsPath ?? System.IO.Path.GetTempPath(), "freeterm_view.json");

        /// <summary>What the toolbar's View menu controls: which bars show, button size and the sidebar.</summary>
        internal mRemoteNG.Freeterm.FreetermViewSettings ViewSettings { get; private set; } = new();

        /// <summary>Makes the window match <see cref="ViewSettings"/>, and optionally remembers them.</summary>
        internal void ApplyViewSettings(bool save)
        {
            try
            {
                ViewSettings.Repair();
                tsContainer.TopToolStripPanelVisible = ViewSettings.ShowMenuBar;
                _freetermToolbar.Visible = ViewSettings.ShowButtonsBar;
                _freetermToolbar.ButtonMode = ViewSettings.ButtonMode;
                _sideRail.OnRight = ViewSettings.SidebarOnRight;
                _sideRail.SetSidebarVisible(ViewSettings.ShowSidebar);
                _hostBar.BarEnabled = ViewSettings.ShowStatusBar;
                if (save) ViewSettings.Save(ViewSettingsPath);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Applying the view settings failed.", ex);
            }
        }

        private readonly HashSet<ConnectionWindow> _hostBarHomes = new();

        /// <summary>
        /// Puts the status bar inside the connection panel in use, right under its terminals, so
        /// it starts at the terminal's left edge and sits above the notifications strip.
        /// </summary>
        private void PlaceHostBar()
        {
            if (_hostBar == null || _hostBar.IsDisposed) return;
            ConnectionWindow window = pnlDock.ActiveDocument as ConnectionWindow ?? pnlDock.Documents.OfType<ConnectionWindow>().FirstOrDefault();
            if (window == null || window.IsDisposed)
            {
                ReturnHostBar();
                return;
            }

            if (ReferenceEquals(_hostBar.Parent, window)) return;
            window.Controls.Add(_hostBar);
            // Sent to the back so it takes the bottom edge before the terminals fill the rest.
            _hostBar.SendToBack();
            // A panel that closes would take the bar with it: it goes back to the main window first.
            if (_hostBarHomes.Add(window))
                window.FormClosing += (_, _) => { if (ReferenceEquals(_hostBar.Parent, window)) ReturnHostBar(); };
        }

        private void ReturnHostBar()
        {
            if (_hostBar == null || _hostBar.IsDisposed || ReferenceEquals(_hostBar.Parent, tsContainer.ContentPanel)) return;
            tsContainer.ContentPanel.Controls.Add(_hostBar);
            _hostBar.SendToBack();
            _freetermToolbar.SendToBack();
        }

        /// <summary>Arranges the terminals of the active connection panel in one, two or four areas.</summary>
        internal void SplitTerminals(mRemoteNG.UI.Freeterm.SplitMode mode)
        {
            ConnectionWindow window = pnlDock.ActiveDocument as ConnectionWindow ?? pnlDock.Documents.OfType<ConnectionWindow>().FirstOrDefault();
            if (window != null) mRemoteNG.UI.Freeterm.TerminalSplit.Apply(window.connDock, mode);
        }

        /// <summary>Shows one of the side panels (sessions, tools, macros, files) in place of the one on screen.</summary>
        internal void ShowSidePanel(DockContent panel) => _sideRail.Reveal(panel);

        /// <summary>
        /// Shows a side panel without taking the keyboard from the terminal, and only when the
        /// side pane is open: a pane the user folded away stays folded.
        /// </summary>
        internal void RevealSidePanelQuietly(DockContent panel)
        {
            if (!_sideRail.IsOpen) return;
            IDockContent previous = pnlDock.ActiveContent;
            _sideRail.Reveal(panel, activate: false);
            try
            {
                if (previous != null && !ReferenceEquals(previous, panel)) previous.DockHandler.Activate();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Returning the focus after showing a side panel failed.", ex);
            }
        }

        /// <summary>Opens Freeterm's settings window; the old options stay reachable from it.</summary>
        internal void ShowFreetermSettings()
        {
            try
            {
                using mRemoteNG.UI.Freeterm.Toolbox.SettingsDialog dialog = new(this);
                dialog.ShowDialog(this);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Showing the Freeterm settings failed.", ex);
            }
        }

        /// <summary>The captions of the top bar's buttons, by id.</summary>
        internal string ToolbarCaption(string id) => _freetermToolbar.CaptionOf(id);

        /// <summary>Makes the window match the settings that are not part of the View menu.</summary>
        internal void ApplyFreetermSettings()
        {
            try
            {
                _freetermToolbar.ApplyButtons(mRemoteNG.Freeterm.FreetermSettings.Current.ToolbarButtons);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Applying the Freeterm settings failed.", ex);
            }
        }

        private static void StartXServerIfWanted()
        {
            try
            {
                if (!mRemoteNG.Freeterm.FreetermSettings.Current.StartXServerAtStartup) return;
                if (mRemoteNG.Freeterm.XServerLauncher.FindExecutable() == null || mRemoteNG.Freeterm.XServerLauncher.IsRunning) return;
                mRemoteNG.Freeterm.XServerLauncher.Start();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Starting the X server with Freeterm failed.", ex);
            }
        }

        /// <summary>Shows Freeterm's start tab in the general panel, creating it on first use.</summary>
        internal void ShowHome()
        {
            try
            {
                if (_homeWindow == null || _homeWindow.IsDisposed)
                {
                    _homeWindow = new mRemoteNG.UI.Freeterm.HomeWindow();
                    _homeWindow.NewSessionRequested += (_, _) => _freetermToolbar.NewSession();
                    _homeWindow.ShowSessionsRequested += (_, _) => _freetermToolbar.ShowSessions();
                    _homeWindow.SettingsRequested += (_, _) => ShowFreetermSettings();
                }

                ConnectionWindow generalPanel = GetOrCreateGeneralPanel();
                _homeWindow.Show(generalPanel.connDock, DockState.Document);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Showing the Freeterm home tab failed.", ex);
            }
        }

        #endregion

        #region Events

        public delegate void ClipboardchangeEventHandler();

        public static event ClipboardchangeEventHandler ClipboardChanged
        {
            add =>
                _clipboardChangedEvent =
                    (ClipboardchangeEventHandler)Delegate.Combine(_clipboardChangedEvent, value);
            remove =>
                _clipboardChangedEvent =
                    (ClipboardchangeEventHandler)Delegate.Remove(_clipboardChangedEvent, value);
        }

        #endregion

        private void ViewMenu_Opening(object sender, EventArgs e)
        {
            viewMenu.mMenView_DropDownOpening(sender, e);
        }

        private void TsModeUser_Click(object sender, EventArgs e)
        {
            Properties.OptionsRbac.Default.ActiveRole = "UserRole";
        }

        private void TsModeAdmin_Click(object sender, EventArgs e)
        {
            Properties.OptionsRbac.Default.ActiveRole = "AdminRole";
        }
    }
}