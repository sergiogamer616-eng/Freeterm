using System.Globalization;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// Short labels for Freeterm's own interface. Spanish and English for now; any other
    /// interface language falls back to English.
    /// </summary>
    internal static class FreetermStrings
    {
        private static bool Spanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        public static string Session => Spanish ? "Sesión" : "Session";
        public static string Sessions => Spanish ? "Sesiones" : "Sessions";
        public static string Tools => Spanish ? "Herramientas" : "Tools";
        public static string MultiExec => "MultiExec";
        public static string Settings => Spanish ? "Ajustes" : "Settings";
        public static string Help => Spanish ? "Ayuda" : "Help";
        public static string Exit => Spanish ? "Salir" : "Exit";

        public static string SessionTip => Spanish ? "Crear una sesión nueva" : "Create a new session";
        public static string SessionsTip => Spanish ? "Mostrar las sesiones guardadas" : "Show saved sessions";
        public static string ToolsTip => Spanish ? "Herramientas de red y utilidades" : "Network tools and utilities";
        public static string MultiExecTip => Spanish ? "Enviar un comando a varias sesiones a la vez" : "Send a command to several sessions at once";
        public static string SettingsTip => Spanish ? "Abrir la configuración" : "Open the configuration";
        public static string HelpTip => Spanish ? "Acerca de Freeterm" : "About Freeterm";
        public static string ExitTip => Spanish ? "Cerrar Freeterm" : "Close Freeterm";

        public static string Home => Spanish ? "Inicio" : "Home";
        public static string HomeTagline => Spanish ? "Terminal y gestor de conexiones remotas" : "Terminal and remote connections manager";
        public static string HomeNewSession => Spanish ? "Nueva sesión" : "New session";
        public static string HomeShowSessions => Spanish ? "Ver sesiones" : "Show sessions";
        public static string HomeSettings => Spanish ? "Ajustes" : "Settings";
        // Session dialog
        public static string SessionDialogNew => Spanish ? "Nueva sesión" : "New session";
        public static string SessionDialogEdit => Spanish ? "Editar sesión" : "Edit session";
        public static string Host => Spanish ? "Servidor" : "Remote host";
        public static string Distribution => Spanish ? "Distribución" : "Distribution";
        public static string Username => Spanish ? "Usuario" : "Username";
        public static string Password => Spanish ? "Contraseña" : "Password";
        public static string Port => Spanish ? "Puerto" : "Port";
        public static string TabSsh => Spanish ? "SSH avanzado" : "Advanced SSH";
        public static string TabNetwork => Spanish ? "Red" : "Network";
        public static string TabBookmark => Spanish ? "Marcador" : "Bookmark";
        public static string X11Forwarding => Spanish ? "Reenvío X11" : "X11 forwarding";
        public static string Compression => Spanish ? "Compresión" : "Compression";
        public static string ExecuteCommand => Spanish ? "Ejecutar comando al conectar" : "Execute command on connect";
        public static string PrivateKey => Spanish ? "Clave privada" : "Private key";
        public static string Browse => Spanish ? "Examinar…" : "Browse…";
        public static string PrivateKeyHint => Spanish
            ? "Admite claves .pem, OpenSSH y .ppk (RSA, ECDSA y Ed25519). Las que no son .ppk se convierten solas al conectar; el archivo original no se toca."
            : "Accepts .pem, OpenSSH and .ppk keys (RSA, ECDSA and Ed25519). Those that are not .ppk are converted on connect; the original file is not changed.";
        public static string ExtraSshOptions => Spanish ? "Otras opciones SSH" : "Other SSH options";
        public static string JumpHost => Spanish ? "Pasarela SSH (host de salto)" : "SSH gateway (jump host)";
        public static string JumpHostHint => Spanish
            ? "Elige otra sesión SSH guardada; la conexión pasará a través de ella."
            : "Pick another saved SSH session; the connection will go through it.";
        public static string None => Spanish ? "(ninguna)" : "(none)";
        public static string SessionName => Spanish ? "Nombre de la sesión" : "Session name";
        public static string Icon => Spanish ? "Icono" : "Icon";
        public static string Panel => Spanish ? "Abrir en el panel" : "Open in panel";
        public static string Comments => Spanish ? "Comentarios" : "Comments";
        public static string Ok => Spanish ? "Aceptar" : "OK";
        public static string Cancel => Spanish ? "Cancelar" : "Cancel";
        public static string HostRequired => Spanish ? "Escribe el servidor al que conectar." : "Enter the host to connect to.";
        public static string KeyFiles => Spanish ? "Todos los archivos (*.*)|*.*|Claves PEM (*.pem)|*.pem|Claves de PuTTY (*.ppk)|*.ppk" : "All files (*.*)|*.*|PEM keys (*.pem)|*.pem|PuTTY keys (*.ppk)|*.ppk";

        public static string TabTerminal => Spanish ? "Terminal" : "Terminal";
        public static string Font => Spanish ? "Fuente" : "Font";
        public static string TextColor => Spanish ? "Color del texto" : "Text colour";
        public static string BackgroundColor => Spanish ? "Color de fondo" : "Background colour";
        public static string Preview => Spanish ? "Vista previa" : "Preview";
        public static string TerminalType => Spanish ? "Tipo de terminal" : "Terminal type";
        public static string BackspaceCtrlH => Spanish ? "Retroceso envía ^H" : "Backspace sends ^H";
        public static string LogToFile => Spanish ? "Registrar la salida en un archivo" : "Log terminal output to a file";
        public static string LogFiles => Spanish ? "Registros (*.log)|*.log|Todos los archivos (*.*)|*.*" : "Logs (*.log)|*.log|All files (*.*)|*.*";
        public static string ForeignPuttySession => Spanish
            ? "Esta sesión usa la sesión guardada de PuTTY \"{0}\". Sus ajustes de terminal y proxy se cambian allí."
            : "This session uses the PuTTY saved session \"{0}\". Its terminal and proxy settings are changed there.";
        public static string Proxy => Spanish ? "Proxy" : "Proxy";
        public static string ProxyNone => Spanish ? "Sin proxy" : "No proxy";
        public static string ProxyHost => Spanish ? "Servidor proxy" : "Proxy host";
        public static string ProxyPort => Spanish ? "Puerto del proxy" : "Proxy port";
        public static string ProxyUser => Spanish ? "Usuario del proxy" : "Proxy login";
        public static string TabColor => Spanish ? "Color de la pestaña" : "Tab colour";
        public static string Choose => Spanish ? "Elegir…" : "Choose…";
        public static string Clear => Spanish ? "Quitar" : "Clear";
        public static string ConnectAs => Spanish ? "Conectar como…" : "Connect as…";
        public static string ConnectAsTitle => Spanish ? "Conectar a {0} como…" : "Connect to {0} as…";
        public static string Connect => Spanish ? "Conectar" : "Connect";
        public static string SaveAsDefaults => Spanish ? "Guardar estos ajustes como predeterminados" : "Save these settings as default presets";
        public static string CopySettings => Spanish ? "Copiar ajustes de la sesión" : "Copy session settings";
        public static string PasteSettings => Spanish ? "Pegar ajustes de la sesión" : "Paste session settings";

        public static string TerminalClosedEarly => Spanish
            ? "El terminal se cerró antes de completar la conexión con {0}. Suele deberse a que el servidor no es alcanzable (red, VPN o proxy), a un nombre que no resuelve o a que se canceló un aviso de PuTTY."
            : "The terminal closed before the connection to {0} was established. The usual causes are an unreachable host (network, VPN or proxy), a name that does not resolve, or a PuTTY prompt that was cancelled.";

        // File panel
        public static string Files => Spanish ? "Archivos" : "Files";
        public static string FilesTip => Spanish ? "Mostrar el panel de archivos (SFTP)" : "Show the file panel (SFTP)";
        public static string SftpTitle => "Sftp";
        public static string SftpNoSession => Spanish ? "Abre una sesión SSH para ver sus archivos." : "Open an SSH session to see its files.";
        public static string SftpNotSsh => Spanish ? "La pestaña activa no es una sesión SSH." : "The active tab is not an SSH session.";
        public static string SftpNeedsCredentials => Spanish ? "Esta sesión no tiene guardados usuario y contraseña o clave. Pulsa Conectar para indicarlos." : "This session has no saved user and password or key. Press Connect to enter them.";
        public static string SftpJumpHost => Spanish ? "Esta sesión pasa por una pasarela SSH ({0}); el panel de archivos aún no admite pasarelas." : "This session goes through an SSH gateway ({0}); the file panel does not support gateways yet.";
        public static string SftpConnecting => Spanish ? "Conectando con {0}…" : "Connecting to {0}…";
        public static string SftpLoading => Spanish ? "Cargando {0}…" : "Loading {0}…";
        public static string SftpItems => Spanish ? "{0} elementos" : "{0} items";
        public static string SftpFailed => Spanish ? "No se pudo completar: {0}" : "Could not complete: {0}";
        public static string SftpHostKeyChanged => Spanish
            ? "La clave del servidor {0} ha cambiado desde la última vez y se ha rechazado la conexión. Si el cambio es legítimo, pulsa «Olvidar servidor» y vuelve a conectar."
            : "The host key of {0} changed since last time and the connection was refused. If the change is legitimate, press \"Forget server\" and connect again.";
        public static string SftpForgetHost => Spanish ? "Olvidar servidor" : "Forget server";
        public static string SftpUp => Spanish ? "Subir un nivel" : "Up one level";
        public static string SftpHome => Spanish ? "Carpeta personal" : "Home folder";
        public static string SftpRefresh => Spanish ? "Actualizar" : "Refresh";
        public static string SftpDownload => Spanish ? "Descargar" : "Download";
        public static string SftpUpload => Spanish ? "Subir archivos…" : "Upload files…";
        public static string SftpNewFolder => Spanish ? "Nueva carpeta" : "New folder";
        public static string SftpDelete => Spanish ? "Eliminar" : "Delete";
        public static string SftpRename => Spanish ? "Renombrar" : "Rename";
        public static string SftpCopyPath => Spanish ? "Copiar ruta" : "Copy path";
        public static string SftpName => Spanish ? "Nombre" : "Name";
        public static string SftpSize => Spanish ? "Tamaño" : "Size";
        public static string SftpModified => Spanish ? "Modificado" : "Modified";
        public static string SftpPermissions => Spanish ? "Permisos" : "Permissions";
        public static string SftpChooseFolder => Spanish ? "Elige la carpeta donde guardar" : "Choose the folder to save to";
        public static string SftpDownloading => Spanish ? "Descargando {0} ({1} %)" : "Downloading {0} ({1}%)";
        public static string SftpUploading => Spanish ? "Subiendo {0} ({1} %)" : "Uploading {0} ({1}%)";
        public static string SftpDone => Spanish ? "Hecho." : "Done.";
        public static string SftpCancelled => Spanish ? "Cancelado." : "Cancelled.";
        public static string SftpConfirmDeleteOne => Spanish ? "¿Eliminar «{0}» del servidor? No se puede deshacer." : "Delete \"{0}\" from the server? This cannot be undone.";
        public static string SftpConfirmDeleteMany => Spanish ? "¿Eliminar {0} elementos del servidor? Las carpetas se eliminan con todo su contenido. No se puede deshacer." : "Delete {0} items from the server? Folders are deleted with everything inside. This cannot be undone.";
        public static string SftpFolderWarning => Spanish ? " Es una carpeta: se eliminará con todo su contenido." : " It is a folder: everything inside will be deleted.";
        public static string SftpNewFolderPrompt => Spanish ? "Nombre de la nueva carpeta" : "Name of the new folder";
        public static string SftpRenamePrompt => Spanish ? "Nuevo nombre" : "New name";
        public static string SftpDropHint => Spanish ? "Arrastra archivos aquí para subirlos." : "Drop files here to upload them.";

        // Tree menu and ping
        public static string EditSession => Spanish ? "Editar sesión…" : "Edit session…";
        public static string PingHost => Spanish ? "Hacer ping al servidor" : "Ping host";
        public static string PingTitle => Spanish ? "Ping a {0}" : "Ping {0}";
        public static string PingReply => Spanish ? "Respuesta de {0}: tiempo={1} ms" : "Reply from {0}: time={1} ms";
        public static string PingFailed => Spanish ? "Sin respuesta: {0}" : "No reply: {0}";
        public static string PingError => Spanish ? "Error: {0}" : "Error: {0}";
        public static string PingSummary => Spanish ? "{0} de {1} respuestas recibidas." : "{0} of {1} replies received.";
        public static string Close => Spanish ? "Cerrar" : "Close";

        // Tools, macros and the additions to the file panel
        public static string RailProperties => Spanish ? "Propiedades" : "Properties";
        public static string RailTab => Spanish ? "Pestaña {0}" : "{0} tab";
        public static string ToolsPanel => Spanish ? "Panel de herramientas" : "Tools panel";
        public static string ToolSectionSystem => Spanish ? "Sistema" : "System";
        public static string ToolSectionOffice => Spanish ? "Oficina" : "Office";
        public static string ToolSectionNetwork => Spanish ? "Red" : "Network";
        public static string ToolHardware => Spanish ? "Dispositivos de hardware" : "Hardware devices";
        public static string ToolProcesses => Spanish ? "Procesos en ejecución" : "Running processes";
        public static string ToolCmdAdmin => Spanish ? "Símbolo del sistema (administrador)" : "Command Prompt (admin)";
        public static string ToolPowerShellAdmin => Spanish ? "Windows PowerShell (administrador)" : "Windows PowerShell (admin)";
        public static string ToolTextEditor => Spanish ? "Editor de texto" : "Text editor";
        public static string ToolDiff => Spanish ? "Comparar archivos y carpetas" : "Compare files and folders";
        public static string ToolAscii => Spanish ? "Tabla ASCII" : "ASCII table";
        public static string ToolTunnels => Spanish ? "Túneles SSH (reenvío de puertos)" : "SSH tunnels (port forwarding)";
        public static string ToolKeyGen => Spanish ? "Generador de claves SSH" : "SSH key generator";
        public static string ToolOpenPorts => Spanish ? "Puertos de red abiertos" : "Open network ports";
        public static string ToolWakeOnLan => Spanish ? "Wake on LAN" : "Wake on LAN";
        public static string ToolNetworkScanner => Spanish ? "Escáner de red" : "Network scanner";
        public static string ToolPortScanner => Spanish ? "Escáner de puertos" : "Ports scanner";
        public static string ToolCopy => Spanish ? "Copiar" : "Copy";
        public static string ToolStart => Spanish ? "Iniciar" : "Start";
        public static string ToolStop => Spanish ? "Detener" : "Stop";
        public static string ToolFilter => Spanish ? "Filtrar:" : "Filter:";
        public static string ToolWorking => Spanish ? "Trabajando…" : "Working…";
        public static string ToolRange => Spanish ? "Rango:" : "Range:";
        public static string ToolColClass => Spanish ? "Clase" : "Class";
        public static string ToolColDevice => Spanish ? "Dispositivo" : "Device";
        public static string ToolColManufacturer => Spanish ? "Fabricante" : "Manufacturer";
        public static string ToolColStatus => Spanish ? "Estado" : "Status";
        public static string ToolColProcess => Spanish ? "Proceso" : "Process";
        public static string ToolColMemory => Spanish ? "Memoria (MB)" : "Memory (MB)";
        public static string ToolColStarted => Spanish ? "Iniciado" : "Started";
        public static string ToolColWindow => Spanish ? "Ventana" : "Window";
        public static string ToolColProtocol => Spanish ? "Protocolo" : "Protocol";
        public static string ToolColAddress => Spanish ? "Dirección" : "Address";
        public static string ToolColChar => Spanish ? "Carácter" : "Character";
        public static string ToolColDescription => Spanish ? "Descripción" : "Description";
        public static string ToolColHostName => Spanish ? "Nombre" : "Name";
        public static string ToolColTime => Spanish ? "Tiempo (ms)" : "Time (ms)";
        public static string ToolAsciiControl => Spanish ? "Carácter de control" : "Control character";
        public static string ToolAsciiSpace => Spanish ? "Espacio" : "Space";
        public static string ToolEndProcess => Spanish ? "Finalizar proceso" : "End process";
        public static string ToolEndProcessConfirm => Spanish ? "¿Finalizar el proceso «{0}» (PID {1})? Se perderá lo que no haya guardado." : "End the process \"{0}\" (PID {1})? Anything it has not saved will be lost.";
        public static string EditorFile => Spanish ? "Archivo" : "File";
        public static string EditorEdit => Spanish ? "Edición" : "Edit";
        public static string EditorNew => Spanish ? "Nuevo" : "New";
        public static string EditorOpen => Spanish ? "Abrir…" : "Open…";
        public static string EditorSave => Spanish ? "Guardar" : "Save";
        public static string EditorSaveAs => Spanish ? "Guardar como…" : "Save as…";
        public static string EditorFind => Spanish ? "Buscar" : "Find";
        public static string EditorFindNext => Spanish ? "Buscar siguiente" : "Find next";
        public static string EditorSelectAll => Spanish ? "Seleccionar todo" : "Select all";
        public static string EditorWordWrap => Spanish ? "Ajuste de línea" : "Word wrap";
        public static string EditorUntitled => Spanish ? "Sin título" : "Untitled";
        public static string EditorSaved => Spanish ? "Guardado." : "Saved.";
        public static string EditorSaving => Spanish ? "Guardando en el servidor…" : "Saving to the server…";
        public static string EditorSavedRemote => Spanish ? "Guardado en el servidor." : "Saved to the server.";
        public static string EditorDiscard => Spanish ? "Hay cambios sin guardar. ¿Descartarlos?" : "There are unsaved changes. Discard them?";
        public static string EditorNotFound => Spanish ? "No se encontró «{0}»." : "\"{0}\" was not found.";
        public static string EditorPosition => Spanish ? "Lín {0}, Col {1}" : "Ln {0}, Col {1}";
        public static string DiffCompare => Spanish ? "Comparar" : "Compare";
        public static string DiffOnlyChanges => Spanish ? "Solo diferencias" : "Only differences";
        public static string DiffHint => Spanish ? "Escribe o arrastra dos archivos, o dos carpetas, y pulsa Comparar." : "Type or drop two files, or two folders, and press Compare.";
        public static string DiffNeedsTwo => Spanish ? "Indica dos archivos existentes, o dos carpetas existentes." : "Enter two existing files, or two existing folders.";
        public static string DiffResult => Spanish ? "Resultado" : "Result";
        public static string DiffText => Spanish ? "Texto" : "Text";
        public static string DiffSame => Spanish ? "Igual" : "Same";
        public static string DiffDifferent => Spanish ? "Distinto" : "Different";
        public static string DiffOnlyLeft => Spanish ? "Solo en la primera" : "Only in the first";
        public static string DiffOnlyRight => Spanish ? "Solo en la segunda" : "Only in the second";
        public static string DiffIdentical => Spanish ? "No hay diferencias." : "No differences.";
        public static string DiffChanges => Spanish ? "{0} diferencias." : "{0} differences.";
        public static string KeyGenType => Spanish ? "Tipo de clave" : "Key type";
        public static string KeyGenComment => Spanish ? "Comentario" : "Comment";
        public static string KeyGenGenerate => Spanish ? "Generar" : "Generate";
        public static string KeyGenSavePrivate => Spanish ? "Guardar privada…" : "Save private…";
        public static string KeyGenSavePpk => Spanish ? "Guardar .ppk…" : "Save .ppk…";
        public static string KeyGenSavePublic => Spanish ? "Guardar pública…" : "Save public…";
        public static string KeyGenCopyPublic => Spanish ? "Copiar pública" : "Copy public";
        public static string KeyGenPublicLabel => Spanish ? "Clave pública, para pegar en authorized_keys del servidor:" : "Public key, to paste into the server's authorized_keys:";
        public static string KeyGenHint => Spanish ? "La clave privada se guarda sin contraseña: protégela como cualquier otro archivo sensible." : "The private key is saved without a passphrase: protect it like any other sensitive file.";
        public static string WolMac => Spanish ? "Dirección MAC" : "MAC address";
        public static string WolSend => Spanish ? "Enviar" : "Send";
        public static string WolSent => Spanish ? "Paquete enviado." : "Packet sent.";
        public static string TunnelNew => Spanish ? "Nuevo túnel" : "New tunnel";
        public static string TunnelEdit => Spanish ? "Editar" : "Edit";
        public static string TunnelSave => Spanish ? "Guardar" : "Save";
        public static string TunnelType => Spanish ? "Tipo" : "Type";
        public static string TunnelRoute => Spanish ? "Recorrido" : "Route";
        public static string TunnelVia => Spanish ? "Servidor SSH" : "SSH server";
        public static string TunnelState => Spanish ? "Estado" : "State";
        public static string TunnelLocal => Spanish ? "Local" : "Local";
        public static string TunnelRemote => Spanish ? "Remoto" : "Remote";
        public static string TunnelDynamic => Spanish ? "SOCKS" : "SOCKS";
        public static string TunnelLocalLong => Spanish ? "Local: un puerto de este PC lleva al destino" : "Local: a port on this PC leads to the destination";
        public static string TunnelRemoteLong => Spanish ? "Remoto: un puerto del servidor lleva al destino" : "Remote: a port on the server leads to the destination";
        public static string TunnelDynamicLong => Spanish ? "Dinámico: proxy SOCKS en este PC" : "Dynamic: SOCKS proxy on this PC";
        public static string TunnelListenPort => Spanish ? "Puerto de escucha" : "Listening port";
        public static string TunnelDestinationHost => Spanish ? "Servidor de destino" : "Destination host";
        public static string TunnelDestinationPort => Spanish ? "Puerto de destino" : "Destination port";
        public static string TunnelCopyFrom => Spanish ? "Copiar datos de" : "Copy details from";
        public static string TunnelPickSession => Spanish ? "(elegir una sesión guardada)" : "(pick a saved session)";
        public static string TunnelSshServer => Spanish ? "Servidor SSH" : "SSH server";
        public static string TunnelSshPort => Spanish ? "Puerto SSH" : "SSH port";
        public static string TunnelProxy => Spanish ? "Proxy" : "Proxy";
        public static string TunnelProxyHost => Spanish ? "Servidor del proxy" : "Proxy host";
        public static string TunnelProxyPort => Spanish ? "Puerto del proxy" : "Proxy port";
        public static string TunnelRunning => Spanish ? "En marcha" : "Running";
        public static string TunnelStopped => Spanish ? "Detenido" : "Stopped";
        public static string TunnelStarting => Spanish ? "Conectando…" : "Connecting…";
        public static string TunnelConfirmDelete => Spanish ? "¿Eliminar el túnel «{0}»?" : "Delete the tunnel \"{0}\"?";
        public static string TunnelIncomplete => Spanish ? "Faltan datos: nombre, puerto de escucha, destino (salvo en dinámico), servidor SSH y usuario." : "Something is missing: name, listening port, destination (except for dynamic), SSH server and user.";
        public static string Macros => Spanish ? "Macros" : "Macros";
        public static string MacrosTip => Spanish ? "Grabar y reproducir macros en el terminal" : "Record and play macros in the terminal";
        public static string MacroRecord => Spanish ? "Grabar macro nueva" : "Record new macro";
        public static string MacroStopRecording => Spanish ? "Detener grabación" : "Stop recording";
        public static string MacroStopPlaying => Spanish ? "Detener macro" : "Stop macro";
        public static string MacroRun => Spanish ? "Ejecutar" : "Run";
        public static string MacroEdit => Spanish ? "Editar macro" : "Edit macro";
        public static string MacroNew => Spanish ? "Macro nueva…" : "New macro…";
        public static string MacroHint => Spanish ? "Doble clic en una macro para ejecutarla en el terminal activo." : "Double-click a macro to run it in the active terminal.";
        public static string MacroNoTerminal => Spanish ? "La pestaña activa no es un terminal SSH o Telnet abierto." : "The active tab is not an open SSH or Telnet terminal.";
        public static string MacroRecording => Spanish ? "Grabando lo que escribas en el terminal: {0} teclas." : "Recording what you type in the terminal: {0} keys.";
        public static string MacroNothingRecorded => Spanish ? "No se grabó ninguna tecla." : "No keys were recorded.";
        public static string MacroDiscarded => Spanish ? "Grabación descartada." : "Recording discarded.";
        public static string MacroSaveTitle => Spanish ? "Guardar macro" : "Save macro";
        public static string MacroNamePrompt => Spanish ? "Nombre de la macro" : "Macro name";
        public static string MacroSaved => Spanish ? "Macro «{0}» guardada." : "Macro \"{0}\" saved.";
        public static string MacroPlaying => Spanish ? "Ejecutando «{0}»…" : "Running \"{0}\"…";
        public static string MacroConfirmDelete => Spanish ? "¿Eliminar la macro «{0}»?" : "Delete the macro \"{0}\"?";
        public static string MacroNameTaken => Spanish ? "Ya hay una macro con ese nombre." : "There is already a macro with that name.";
        public static string MacroNeedsName => Spanish ? "La macro necesita un nombre." : "The macro needs a name.";
        public static string MacroSyntax => Spanish ? "El texto se escribe tal cual. Teclas entre llaves: {ENTER} {TAB} {ESC} {BACKSPACE} {DELETE} {UP} {DOWN} {LEFT} {RIGHT} {HOME} {END} {PGUP} {PGDN} {F1}…{F12} {CTRL+C} {WAIT 500} (milisegundos). Una llave literal se escribe doble. Los saltos de línea no se envían." : "Text is typed as it is. Keys go in braces: {ENTER} {TAB} {ESC} {BACKSPACE} {DELETE} {UP} {DOWN} {LEFT} {RIGHT} {HOME} {END} {PGUP} {PGDN} {F1}…{F12} {CTRL+C} {WAIT 500} (milliseconds). A literal brace is doubled. Line breaks are not sent.";
        public static string SftpPath => Spanish ? "Carpeta remota" : "Remote folder";
        public static string SftpNewFile => Spanish ? "Nuevo archivo" : "New file";
        public static string SftpNewFilePrompt => Spanish ? "Nombre del nuevo archivo" : "Name of the new file";
        public static string SftpEdit => Spanish ? "Abrir en el editor" : "Open in the editor";
        public static string SftpCannotEdit => Spanish ? "No se pudo abrir en el editor: {0} Usa Descargar para traerlo tal cual." : "Could not open in the editor: {0} Use Download to fetch it as it is.";
        public static string SftpChangePermissions => Spanish ? "Cambiar permisos…" : "Change permissions…";
        public static string SftpPermissionsPrompt => Spanish ? "Permisos de «{0}» en octal (por ejemplo 644 o 755)" : "Permissions of \"{0}\" in octal (for example 644 or 755)";
        public static string SftpMonitor => Spanish ? "Monitorización remota" : "Remote monitoring";

        // Toolbar menus, embedded servers and X server
        public static string Servers => Spanish ? "Servidores" : "Servers";
        public static string ServersTip => Spanish ? "Servidores TFTP, FTP y HTTP para compartir una carpeta" : "TFTP, FTP and HTTP servers to share a folder";
        public static string View => Spanish ? "Vista" : "View";
        public static string ViewTip => Spanish ? "Barras, tamaño de los botones y barra lateral" : "Bars, button size and sidebar";
        public static string Split => Spanish ? "Dividir" : "Split";
        public static string SplitTip => Spanish ? "Ver varios terminales a la vez" : "Show several terminals at once";
        public static string Tunneling => Spanish ? "Túneles" : "Tunneling";
        public static string TunnelingTip => Spanish ? "Gestor de túneles SSH" : "SSH tunnels manager";
        public static string XServer => Spanish ? "Servidor X" : "X server";
        public static string XServerTip => Spanish ? "Iniciar o detener el servidor X (VcXsrv)" : "Start or stop the X server (VcXsrv)";
        public static string XServerMissing => Spanish ? "Freeterm usa VcXsrv como servidor X, un programa libre aparte que no está instalado en este equipo. Instálalo una vez y este botón lo iniciará y detendrá.\n\n¿Abrir su página de descargas?" : "Freeterm uses VcXsrv as its X server, a separate free program that is not installed on this computer. Install it once and this button will start and stop it.\n\nOpen its download page?";
        public static string XServerStarted => Spanish ? "Servidor X iniciado en la pantalla :0. Activa «Reenvío X11» en la sesión SSH para usarlo." : "X server started on display :0. Turn on \"X11 forwarding\" in the SSH session to use it.";
        public static string XServerStopped => Spanish ? "Servidor X detenido." : "X server stopped.";
        public static string SessionsPanel => Spanish ? "Mostrar el panel de sesiones" : "Show the sessions panel";
        public static string ViewBars => Spanish ? "Menú y barra de botones" : "Menu and buttons toolbars";
        public static string ViewMenuOnly => Spanish ? "Mostrar solo el menú" : "Show menu bar";
        public static string ViewButtonsOnly => Spanish ? "Mostrar solo la barra de botones" : "Show buttons bar";
        public static string ViewBoth => Spanish ? "Mostrar menú y barra de botones" : "Show menu and buttons bars";
        public static string ViewButtons => Spanish ? "Barra de botones" : "Buttons toolbar";
        public static string ViewSmall => Spanish ? "Botones pequeños" : "Small buttons";
        public static string ViewStandard => Spanish ? "Botones normales" : "Standard buttons";
        public static string ViewCaptions => Spanish ? "Botones normales con texto" : "Standard buttons with captions";
        public static string ViewSidebar => Spanish ? "Barra lateral" : "Sidebar";
        public static string ViewSidebarShow => Spanish ? "Mostrar la barra lateral" : "Show sidebar";
        public static string ViewSidebarLeft => Spanish ? "Barra lateral a la izquierda" : "Put sidebar on the left";
        public static string ViewSidebarRight => Spanish ? "Barra lateral a la derecha" : "Put sidebar on the right";
        public static string ViewRestoreButtons => Spanish ? "Freeterm: mostrar la barra de botones" : "Freeterm: show the buttons bar";
        public static string SplitSingle => Spanish ? "Un terminal" : "Single terminal mode";
        public static string SplitSideBySide => Spanish ? "2 terminales (división vertical)" : "2 terminals mode (vertical split)";
        public static string SplitStacked => Spanish ? "2 terminales (división horizontal)" : "2 terminals mode (horizontal split)";
        public static string SplitFour => Spanish ? "4 terminales" : "4 terminals mode";
        public static string ServerName => Spanish ? "Servidor {0}" : "{0} server";
        public static string ServerFolder => Spanish ? "carpeta" : "folder";
        public static string ServerRunning => Spanish ? "En marcha en el puerto {0}" : "Running on port {0}";
        public static string ServerPortBusy => Spanish ? "No se pudo abrir el puerto {0}: {1} Puede estar en uso o necesitar permisos de administrador." : "Port {0} could not be opened: {1} It may be in use or need administrator rights.";
        public static string ServerFtpUser => Spanish ? "Usuario FTP" : "FTP user";
        public static string ServerFtpHint => Spanish ? "Sin usuario: acceso anónimo de solo lectura." : "No user: anonymous, read-only access.";
        public static string ServerAddresses => Spanish ? "Direcciones de este equipo: {0}. Cada servidor comparte solo su carpeta, sin cifrar, con quien llegue a ese puerto." : "Addresses of this computer: {0}. Each server shares only its folder, unencrypted, with whoever can reach that port.";

        public static string ToolNetworkServices => Spanish ? "Servicios de red (servidores)" : "Network services";
        public static string ToolPacketCapture => Spanish ? "Captura de paquetes de red" : "Network packets capture";
        public static string CaptureOpenFolder => Spanish ? "Abrir carpeta" : "Open folder";
        public static string CaptureHint => Spanish ? "Captura con Packet Monitor de Windows. Iniciar y detener piden permiso de administrador." : "Captures with Windows Packet Monitor. Starting and stopping ask for administrator rights.";
        public static string CaptureRunning => Spanish ? "Capturando. Pulsa Detener para guardar la captura." : "Capturing. Press Stop to save the capture.";
        public static string CaptureRefused => Spanish ? "No se concedió el permiso de administrador." : "Administrator rights were not granted.";
        public static string CaptureSaved => Spanish ? "Captura guardada para Wireshark en {0}" : "Capture saved for Wireshark in {0}";
        public static string CaptureEmpty => Spanish ? "La captura no produjo ningún archivo. Puede que pktmon no esté disponible en esta versión de Windows." : "The capture produced no file. pktmon may not be available on this version of Windows.";

        public static string ToolPackages => Spanish ? "Gestor de paquetes (winget)" : "Packages manager (winget)";
        public static string ToolXDesktop => Spanish ? "Escritorio X11 con {0}" : "X11 window with {0}";
        public static string XDesktopNeedsWsl => Spanish ? "Hace falta {0} en tu distribución WSL predeterminada. Abre una sesión WSL y ejecuta:\n\nsudo apt install {0}" : "{0} is needed in your default WSL distribution. Open a WSL session and run:\n\nsudo apt install {0}";
        public static string PackagesSearch => Spanish ? "Buscar (vacío: instalados):" : "Search (empty: installed):";
        public static string PackagesVersion => Spanish ? "Versión" : "Version";
        public static string PackagesSource => Spanish ? "Origen" : "Source";
        public static string PackagesInstall => Spanish ? "Instalar" : "Install";
        public static string PackagesUpgrade => Spanish ? "Actualizar" : "Upgrade";
        public static string PackagesUninstall => Spanish ? "Desinstalar" : "Uninstall";
        public static string PackagesNoWinget => Spanish ? "winget no está disponible en este equipo. Viene con «Instalador de aplicación», en Microsoft Store." : "winget is not available on this computer. It comes with \"App Installer\", in the Microsoft Store.";
        public static string PackagesBadId => Spanish ? "Este paquete no tiene un identificador completo; búscalo por su nombre para poder instalarlo." : "This package has no complete id; search for it by name to install it.";

        public static string ViewStatusBar => Spanish ? "Barra de estado del servidor" : "Remote host status bar";
        public static string StatusBarClose => Spanish ? "Ocultar la barra de estado (vuelve desde Vista)" : "Hide the status bar (bring it back from View)";
        public static string StatusDays => Spanish ? "{0} días" : "{0} days";
        public static string StatusHost => Spanish ? "Servidor" : "Host";
        public static string StatusCpu => Spanish ? "Uso del procesador" : "Processor use";
        public static string StatusMemory => Spanish ? "Memoria usada / total" : "Memory used / total";
        public static string StatusUpload => Spanish ? "Tráfico de subida" : "Upload traffic";
        public static string StatusDownload => Spanish ? "Tráfico de bajada" : "Download traffic";
        public static string StatusUptime => Spanish ? "Tiempo encendido" : "Uptime";
        public static string StatusUser => Spanish ? "Usuario (sesiones abiertas en el servidor)" : "User (sessions open on the server)";
        public static string StatusDisk => Spanish ? "Ocupación del disco" : "Disk use";

        // Password manager
        public static string PasswordManager => Spanish ? "Gestión de contraseñas" : "Passwords management";
        public static string PasswordsShow => Spanish ? "Mostrar contraseñas" : "Show passwords";
        public static string PasswordsHide => Spanish ? "Ocultar contraseñas" : "Hide passwords";
        public static string PasswordsDelete => Spanish ? "Borrar la seleccionada" : "Delete selected";
        public static string PasswordsDeleteAll => Spanish ? "Borrar todas" : "Delete all";
        public static string PasswordsExport => Spanish ? "Exportar a archivo…" : "Export to file…";
        public static string PasswordsDeleteConfirm => Spanish ? "Se va a borrar la contraseña guardada de {0} sesión(es). Las sesiones no se borran. ¿Continuar?" : "The saved password of {0} session(s) will be deleted. The sessions themselves are kept. Continue?";
        public static string PasswordsDeleteAllConfirm => Spanish ? "Se van a borrar las {0} contraseñas guardadas. Las sesiones no se borran. ¿Continuar?" : "All {0} saved passwords will be deleted. The sessions themselves are kept. Continue?";
        public static string PasswordsNoMasterWarning => Spanish
            ? "Atención: hay contraseñas guardadas y no hay contraseña maestra. Mientras no definas una, están cifradas con una clave fija que cualquiera puede conocer: no están protegidas."
            : "Warning: there are saved passwords and no master password. Until you set one they are encrypted with a fixed key anyone can know: they are not protected.";
        public static string PasswordsNeedMaster => Spanish
            ? "Para mostrar o exportar contraseñas hay que escribir antes la contraseña maestra, y todavía no hay ninguna definida.\n\n¿Quieres definirla ahora?"
            : "Showing or exporting passwords requires typing the master password first, and none has been set yet.\n\nDo you want to set it now?";
        public static string PasswordsExportWarning => Spanish
            ? "El archivo exportado contendrá todas las contraseñas SIN CIFRAR: cualquiera que lo abra podrá leerlas.\n\n¿Exportar de todos modos?"
            : "The exported file will hold every password UNENCRYPTED: anyone who opens it can read them.\n\nExport anyway?";
        public static string PasswordPolicy => Spanish ? "Al escribir una contraseña en una sesión:" : "When a password is typed in a session:";
        public static string PolicyAsk => Spanish ? "Preguntar si se guarda" : "Ask whether to save it";
        public static string PolicyAlways => Spanish ? "Guardarla siempre" : "Always save it";
        public static string PolicyNever => Spanish ? "No guardarla nunca" : "Never save it";
        public static string PolicyAskQuestion => Spanish ? "¿Guardar la contraseña de esta sesión para iniciar sesión automáticamente?" : "Save this session's password to log in automatically?";
        public static string PolicyNeverHint => Spanish ? "No se guardan contraseñas (Gestión de contraseñas)" : "Passwords are not saved (Passwords management)";
        public static string MasterIsSet => Spanish ? "Contraseña maestra: definida." : "Master password: set.";
        public static string MasterNotSet => Spanish ? "Contraseña maestra: sin definir." : "Master password: not set.";
        public static string MasterSet => Spanish ? "Definir contraseña maestra…" : "Set master password…";
        public static string MasterChange => Spanish ? "Cambiar contraseña maestra…" : "Change master password…";
        public static string MasterRemove => Spanish ? "Quitar contraseña maestra" : "Remove master password";
        public static string MasterRemoveConfirm => Spanish
            ? "Sin contraseña maestra las contraseñas guardadas vuelven a cifrarse con una clave fija y dejan de estar protegidas. ¿Quitarla?"
            : "Without a master password the saved passwords go back to being encrypted with a fixed key and are no longer protected. Remove it?";
        public static string MasterVerifyTitle => Spanish ? "Contraseña maestra" : "Master password";
        public static string MasterSetTitle => Spanish ? "Definir contraseña maestra" : "Set master password";
        public static string MasterCurrent => Spanish ? "Contraseña maestra" : "Master password";
        public static string MasterNew => Spanish ? "Nueva contraseña maestra" : "New master password";
        public static string MasterConfirm => Spanish ? "Repetir la nueva" : "Repeat the new one";
        public static string MasterWrong => Spanish ? "La contraseña maestra no es correcta." : "The master password is not correct.";
        public static string MasterEmpty => Spanish ? "Escribe una contraseña maestra." : "Type a master password.";
        public static string MasterMismatch => Spanish ? "Las dos contraseñas no coinciden." : "The two passwords do not match.";
        public static string MasterForgetWarning => Spanish
            ? "Freeterm la pedirá cada vez que arranque. Si la olvidas no hay forma de recuperar las sesiones guardadas."
            : "Freeterm will ask for it every time it starts. If you forget it there is no way to recover the saved sessions.";

        // Settings window
        public static string SettingsTitle => Spanish ? "Configuración de Freeterm" : "Freeterm configuration";
        public static string SettingsOpenHome => Spanish ? "Abrir la pestaña Inicio al arrancar" : "Open the Home tab at startup";
        public static string SettingsTerminalNote => Spanish
            ? "Valores por defecto del terminal. Se aplican a las sesiones que no tienen ajustes de terminal propios; las que los tienen se cambian en su diálogo de sesión."
            : "Terminal defaults. They apply to sessions without terminal settings of their own; those that have them are changed in their session dialog.";
        public static string SettingsLogToFolder => Spanish ? "Guardar la salida del terminal en esta carpeta (un archivo por servidor y día)" : "Save terminal output to this folder (one file per host and day)";
        public static string SettingsLogFolder => Spanish ? "Carpeta del registro del terminal" : "Terminal log folder";
        public static string SettingsLogFolderMissing => Spanish ? "Elige una carpeta que exista para el registro del terminal." : "Pick an existing folder for the terminal log.";
        public static string SettingsStartXServer => Spanish ? "Arrancar el servidor X (VcXsrv) al iniciar Freeterm" : "Start the X server (VcXsrv) when Freeterm starts";
        public static string SettingsXServerMissing => Spanish ? "VcXsrv no está instalado en este equipo; el botón Servidor X explica cómo conseguirlo." : "VcXsrv is not installed on this computer; the X server button explains how to get it.";
        public static string SettingsKeepAlive => Spanish ? "Keepalive de SSH, en segundos (0 = desactivado)" : "SSH keepalive, in seconds (0 = off)";
        public static string SettingsKeepAliveNote => Spanish
            ? "Evita que el servidor o un cortafuegos cierren una conexión inactiva. Vale para los terminales, el panel de archivos y los túneles; las conexiones ya abiertas no cambian."
            : "Stops the server or a firewall from closing an idle connection. It applies to terminals, the file panel and tunnels; connections already open do not change.";
        public static string SettingsSftpPanel => Spanish ? "Conectar el panel de archivos (SFTP) a la sesión SSH activa" : "Connect the file panel (SFTP) to the active SSH session";
        public static string SettingsSftpSwitch => Spanish ? "Pasar al panel de archivos automáticamente al conectar" : "Switch to the file panel automatically on connect";
        public static string SettingsMonitoring => Spanish ? "Monitorización: barra de estado del servidor bajo el terminal" : "Monitoring: remote host status bar under the terminal";
        public static string SettingsTheme => Spanish ? "Tema" : "Theme";
        public static string SettingsThemeNote => Spanish ? "El tema nuevo se aplica al reiniciar Freeterm." : "A new theme is applied when Freeterm restarts.";
        public static string SettingsThemeRestart => Spanish ? "Reinicia Freeterm para aplicar el tema elegido." : "Restart Freeterm to apply the chosen theme.";
        public static string SettingsMenuBar => Spanish ? "Mostrar el menú" : "Show the menu bar";
        public static string SettingsButtonsBar => Spanish ? "Mostrar la barra de botones" : "Show the buttons bar";
        public static string SettingsButtonSize => Spanish ? "Tamaño de los botones" : "Button size";
        public static string SettingsToolbarButtons => Spanish ? "Botones de la barra" : "Toolbar buttons";
        public static string SettingsToolbarNote => Spanish
            ? "Marca los botones que quieres en la barra superior y ordénalos. Ajustes siempre se muestra; Servidor X y Salir se quedan en el extremo derecho."
            : "Tick the buttons you want on the top bar and put them in order. Settings is always shown; X server and Exit stay at the far right.";
        public static string SettingsMoveUp => Spanish ? "Subir" : "Move up";
        public static string SettingsMoveDown => Spanish ? "Bajar" : "Move down";
        public static string SettingsToolbarReset => Spanish ? "Restaurar" : "Restore defaults";
        public static string SettingsClassic => Spanish ? "Opciones avanzadas (clásicas)…" : "Advanced (classic) options…";
        public static string SettingsClassicNote => Spanish
            ? "Las opciones heredadas de mRemoteNG (arranque y salida, pestañas, conexiones, credenciales, seguridad, copias de seguridad…) siguen en su ventana de siempre."
            : "The options inherited from mRemoteNG (startup and exit, tabs, connections, credentials, security, backups…) are still in their usual window.";

        // Freeterm's own terminal
        public static string UseOwnTerminal => Spanish ? "Usar el terminal propio de Freeterm (zoom y colores)" : "Use Freeterm's own terminal (zoom and colours)";
        public static string TerminalStopped => Spanish
            ? "Sesión detenida. Pulsa R para reconectar o Intro para cerrar la pestaña."
            : "Session stopped. Press R to reconnect or Enter to close the tab.";
        public static string StoppedReconnect => Spanish ? "Reconectar (R)" : "Reconnect (R)";
        public static string StoppedClose => Spanish ? "Cerrar pestaña (Intro)" : "Close tab (Enter)";
        public static string SettingsHighlight => Spanish
            ? "Terminal propio: resaltar palabras de la salida (error, warning, info, OK, True/False, direcciones IP y MAC)"
            : "Own terminal: highlight words of the output (error, warning, info, OK, True/False, IP and MAC addresses)";
        public static string TerminalConnecting => Spanish ? "Conectando con {0}:{1}…" : "Connecting to {0}:{1}…";
        public static string TerminalFailed => Spanish ? "No se pudo conectar: {0}" : "Could not connect: {0}";
        public static string TerminalLost => Spanish ? "Conexión perdida: {0}" : "Connection lost: {0}";
        public static string TerminalNoJumpHost => Spanish
            ? "El terminal propio todavía no admite la pasarela SSH (host de salto). Desmarca «terminal propio» en esta sesión para usar PuTTY."
            : "Freeterm's own terminal does not support the SSH gateway (jump host) yet. Untick \"own terminal\" in this session to use PuTTY.";

        public static string HomeHint => Spanish
            ? "Para conectar rápido, escribe usuario@servidor en la barra de conexión rápida y pulsa Intro."
            : "To connect quickly, type user@host in the quick connect bar and press Enter.";
    }
}
