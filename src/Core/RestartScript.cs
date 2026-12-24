using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PeglinModHub.Core
{
    /// <summary>What waits for Peglin to close and opens it again. Its details arrive as environment variables, so no path can be mistaken for a command.</summary>
    public static class RestartScript
    {
        public const string ProcessId = "MODHUB_PID";
        public const string Game = "MODHUB_GAME";
        public const string Arguments = "MODHUB_ARGS";

        /// <summary>If the game hasn't closed within a minute, it's left alone rather than opened twice.</summary>
        /// <remarks>
        /// Windows can go on listing a process for a moment after it has closed. That's given a few seconds to clear, but doesn't
        /// stop the game being opened again. The last pause lets go of the files it was using.
        ///
        /// The game has to be opened by Windows' shell. Opened directly, it can be handed the old game's output handle, which
        /// is no longer valid, and then BepInEx's console stays blank.
        /// </remarks>
        public const string Text =
            "$p = [int]$env:" + ProcessId + "; $g = $env:" + Game + "; $a = $env:" + Arguments + "; "
            + "Remove-Item env:MODHUB_*; "
            + "$closed = $true; try { $closed = [Diagnostics.Process]::GetProcessById($p).WaitForExit(60000) } catch { }; "
            + "if (-not $closed) { exit }; "
            + "for ($i = 0; $i -lt 20 -and (Get-Process -Id $p -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 250 }; "
            + "Start-Sleep -Milliseconds 500; "
            + "$s = New-Object System.Diagnostics.ProcessStartInfo $g, ([string]$a); "
            + "$s.UseShellExecute = $true; $s.WorkingDirectory = [IO.Path]::GetDirectoryName($g); "
            + "[void][Diagnostics.Process]::Start($s)";

        public static bool IsLoaderMark(string variable) => variable.StartsWith("DOORSTOP_", StringComparison.OrdinalIgnoreCase);

        /// <summary>Joins arguments the way Windows programs split them again.</summary>
        public static string Quote(IEnumerable<string> arguments) => string.Join(" ", arguments.Select(Quote));

        private static string Quote(string argument)
        {
            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return argument;
            var text = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in argument)
            {
                if (c == '\\')
                {
                    slashes++;
                    continue;
                }
                text.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            return text.Append('\\', slashes * 2).Append('"').ToString();
        }
    }
}
