using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using PeglinModHub.Core;
using UnityEngine;

namespace PeglinModHub
{
    /// <summary>
    /// Closes Peglin and opens it again. Something outside the game has to wait for it to be gone, so Windows' own
    /// PowerShell does that; where there is none, Peglin only closes.
    /// </summary>
    internal static class Restarter
    {
        private static readonly string PowerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

        internal static readonly bool CanRestart = Application.platform == RuntimePlatform.WindowsPlayer && !IsWine() && File.Exists(PowerShell);

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);

        [DllImport("kernel32", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        /// <summary>On Linux and the Steam Deck, powershell.exe is there but does nothing.</summary>
        private static bool IsWine()
        {
            try
            {
                return GetProcAddress(GetModuleHandle("ntdll.dll"), "wine_get_version") != IntPtr.Zero;
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>False if it couldn't be arranged, in which case the game stays open.</summary>
        internal static bool Restart()
        {
            try
            {
                string game = BepInEx.Paths.ExecutablePath;
                var start = new ProcessStartInfo(PowerShell, "-NoProfile -NonInteractive -Command \"" + RestartScript.Text + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(game)
                };
                // BepInEx's loader marks a process it has started in; the new one must start without those marks.
                foreach (string name in start.EnvironmentVariables.Keys.Cast<string>().Where(RestartScript.IsLoaderMark).ToList()) start.EnvironmentVariables.Remove(name);
                start.EnvironmentVariables[RestartScript.ProcessId] = Process.GetCurrentProcess().Id.ToString();
                start.EnvironmentVariables[RestartScript.Game] = game;
                start.EnvironmentVariables[RestartScript.Arguments] = RestartScript.Quote(Environment.GetCommandLineArgs().Skip(1));
                using (Process.Start(start))
                {
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't arrange a restart: {e}");
                return false;
            }
            Application.Quit();
            return true;
        }
    }
}
