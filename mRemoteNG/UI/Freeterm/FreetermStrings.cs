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
        public static string SettingsTip => Spanish ? "Abrir los ajustes" : "Open settings";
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

        // Tree menu and ping
        public static string EditSession => Spanish ? "Editar sesión…" : "Edit session…";
        public static string PingHost => Spanish ? "Hacer ping al servidor" : "Ping host";
        public static string PingTitle => Spanish ? "Ping a {0}" : "Ping {0}";
        public static string PingReply => Spanish ? "Respuesta de {0}: tiempo={1} ms" : "Reply from {0}: time={1} ms";
        public static string PingFailed => Spanish ? "Sin respuesta: {0}" : "No reply: {0}";
        public static string PingError => Spanish ? "Error: {0}" : "Error: {0}";
        public static string PingSummary => Spanish ? "{0} de {1} respuestas recibidas." : "{0} of {1} replies received.";
        public static string Close => Spanish ? "Cerrar" : "Close";

        public static string HomeHint => Spanish
            ? "Para conectar rápido, escribe usuario@servidor en la barra de conexión rápida y pulsa Intro."
            : "To connect quickly, type user@host in the quick connect bar and press Enter.";
    }
}
