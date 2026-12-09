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
        public static string HomeHint => Spanish
            ? "Para conectar rápido, escribe usuario@servidor en la barra de conexión rápida y pulsa Intro."
            : "To connect quickly, type user@host in the quick connect bar and press Enter.";
    }
}
