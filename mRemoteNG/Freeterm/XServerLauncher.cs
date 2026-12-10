using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;

namespace mRemoteNG.Freeterm
{
    /// <summary>
    /// Starts and stops VcXsrv, the free X server, when it is installed. Freeterm does not ship
    /// it: it is a separate GPL program that the user installs once.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class XServerLauncher
    {
        public const string DownloadPage = "https://github.com/marchaesen/vcxsrv/releases";
        private const string ProcessName = "vcxsrv";

        /// <summary>The installed vcxsrv.exe, or null.</summary>
        public static string FindExecutable()
        {
            string[] folders =
            {
                Path.Combine(AppContext.BaseDirectory, "VcXsrv"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VcXsrv"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "VcXsrv"),
            };
            return folders.Select(folder => Path.Combine(folder, "vcxsrv.exe")).FirstOrDefault(File.Exists);
        }

        public static bool IsRunning
        {
            get
            {
                Process[] processes = Process.GetProcessesByName(ProcessName);
                foreach (Process process in processes) process.Dispose();
                return processes.Length > 0;
            }
        }

        /// <summary>Starts display :0 in multi-window mode with the clipboard shared. Only local programs may connect.</summary>
        public static void Start()
        {
            string executable = FindExecutable() ?? throw new FileNotFoundException("VcXsrv is not installed.");
            Process.Start(new ProcessStartInfo(executable, ":0 -multiwindow -clipboard -wgl")
            {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable) ?? string.Empty,
            })?.Dispose();
        }

        public static void Stop()
        {
            foreach (Process process in Process.GetProcessesByName(ProcessName))
            {
                using (process)
                {
                    try { process.Kill(); process.WaitForExit(3000); }
                    catch (Exception) { /* already gone, or not ours to stop */ }
                }
            }
        }
    }
}
