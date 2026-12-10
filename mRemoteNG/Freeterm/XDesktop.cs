using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace mRemoteNG.Freeterm
{
    /// <summary>
    /// An X11 desktop in a window: VcXsrv shows display :1 as one window and a window manager
    /// (jwm or twm) runs inside the user's default WSL distribution. Only programs that hold
    /// the session's random cookie may draw on the display.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class XDesktop
    {
        public const int Display = 1;

        /// <summary>The bytes of an Xauthority file with one cookie that is valid from any host for one display.</summary>
        public static byte[] BuildXauthority(int display, byte[] cookie)
        {
            using MemoryStream file = new();
            void Field(byte[] data)
            {
                file.WriteByte((byte)(data.Length >> 8));
                file.WriteByte((byte)data.Length);
                file.Write(data, 0, data.Length);
            }

            file.WriteByte(0xFF); file.WriteByte(0xFF); // family "wild": the entry matches whatever the host is called
            Field(Array.Empty<byte>());
            Field(Encoding.ASCII.GetBytes(display.ToString()));
            Field(Encoding.ASCII.GetBytes("MIT-MAGIC-COOKIE-1"));
            Field(cookie);
            return file.ToArray();
        }

        /// <summary>A Windows path as WSL sees it: C:\Users\x becomes /mnt/c/Users/x. Null when it is not on a lettered drive.</summary>
        public static string ToWslPath(string windowsPath)
        {
            if (string.IsNullOrEmpty(windowsPath) || windowsPath.Length < 3 || windowsPath[1] != ':' || !char.IsAsciiLetter(windowsPath[0])) return null;
            return "/mnt/" + char.ToLowerInvariant(windowsPath[0]) + windowsPath[2..].Replace('\\', '/');
        }

        private static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";

        /// <summary>
        /// The shell line run inside WSL. WSL reaches Windows either as localhost (mirrored
        /// networking) or through its default gateway, so both are tried.
        /// </summary>
        public static string BuildWslCommand(string windowManager, string xauthorityWslPath, int display)
        {
            if (windowManager is not ("jwm" or "twm")) throw new ArgumentException("Only jwm and twm are supported.", nameof(windowManager));
            return $"export XAUTHORITY={Quote(xauthorityWslPath)}; " +
                   "H=$(ip route show default 2>/dev/null | awk '{print $3; exit}'); " +
                   $"DISPLAY=127.0.0.1:{display} {windowManager} || DISPLAY=${{H:-127.0.0.1}}:{display} {windowManager}";
        }

        private static int RunWsl(string script, int timeoutMs)
        {
            ProcessStartInfo info = new("wsl.exe") { UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add("-e");
            info.ArgumentList.Add("sh");
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add(script);
            using Process process = Process.Start(info) ?? throw new InvalidOperationException("wsl.exe could not be started.");
            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(true); } catch (Exception) { /* already gone */ }
                return -1;
            }

            return process.ExitCode;
        }

        /// <summary>True when the window manager is installed in the default WSL distribution.</summary>
        public static bool IsInstalledInWsl(string windowManager)
        {
            if (windowManager is not ("jwm" or "twm")) return false;
            try { return RunWsl("command -v " + windowManager + " >/dev/null 2>&1", 20000) == 0; }
            catch (Exception) { return false; } // no WSL on this computer
        }

        /// <summary>Opens the desktop window and starts the window manager in it. The manager stops when the window is closed.</summary>
        public static void Start(string windowManager)
        {
            string server = XServerLauncher.FindExecutable() ?? throw new FileNotFoundException("VcXsrv is not installed.");
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Freeterm", "x11");
            Directory.CreateDirectory(folder);
            string authority = Path.Combine(folder, $"display{Display}.xauth");
            File.WriteAllBytes(authority, BuildXauthority(Display, RandomNumberGenerator.GetBytes(16)));
            string authorityInWsl = ToWslPath(authority) ?? throw new InvalidOperationException("The profile folder is not on a lettered drive, so WSL cannot read the X cookie.");

            ProcessStartInfo serverInfo = new(server) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(server) ?? string.Empty };
            foreach (string argument in new[] { $":{Display}", "-clipboard", "-wgl", "-listen", "tcp", "-auth", authority, "-screen", "0", "1280x800" })
                serverInfo.ArgumentList.Add(argument);
            Process serverProcess = Process.Start(serverInfo) ?? throw new InvalidOperationException("VcXsrv could not be started.");

            ProcessStartInfo managerInfo = new("wsl.exe") { UseShellExecute = false, CreateNoWindow = true };
            managerInfo.ArgumentList.Add("-e");
            managerInfo.ArgumentList.Add("sh");
            managerInfo.ArgumentList.Add("-c");
            // A moment for the server to open its port before the window manager knocks.
            managerInfo.ArgumentList.Add("sleep 2; " + BuildWslCommand(windowManager, authorityInWsl, Display));
            Process managerProcess;
            try
            {
                managerProcess = Process.Start(managerInfo) ?? throw new InvalidOperationException("wsl.exe could not be started.");
            }
            catch
            {
                try { serverProcess.Kill(); } catch (Exception) { /* already gone */ }
                serverProcess.Dispose();
                throw;
            }

            // Closing the desktop window ends the window manager with it.
            serverProcess.EnableRaisingEvents = true;
            serverProcess.Exited += (_, _) =>
            {
                try { if (!managerProcess.HasExited) managerProcess.Kill(true); } catch (Exception) { /* already gone */ }
                managerProcess.Dispose();
                serverProcess.Dispose();
                try { File.Delete(authority); } catch (IOException) { /* replaced by the next session anyway */ }
            };
        }
    }
}
