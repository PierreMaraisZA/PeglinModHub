using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace PeglinModHub.Core
{
    public enum ChangeKind
    {
        Install,
        Update,
        Uninstall,
        Enable,
        Disable
    }

    /// <summary>One file or folder to move. Both paths are relative to the BepInEx folder and use '/'.</summary>
    public sealed class Move
    {
        public string From;
        public string To;

        /// <summary>Leave the target alone if it's already there (settings the player may have changed).</summary>
        public bool KeepExisting;

        public Move(string from, string to, bool keepExisting = false)
        {
            From = from;
            To = to;
            KeepExisting = keepExisting;
        }
    }

    /// <summary>Everything one mod's change needs, applied completely or not at all.</summary>
    public sealed class Change
    {
        /// <summary>The mod it's for: one change per mod.</summary>
        public string Key;
        public ChangeKind Kind;
        public string Label;
        public List<Move> Moves = new List<Move>();

        /// <summary>How many of the moves are recorded as made, so a launch cut short can carry on.</summary>
        public int Done;

        /// <summary>The files it brings are switched off, as the mod was. Only known until the game closes.</summary>
        public bool BringsOff;

        /// <summary>It switches a mod on that was off, whether or not it does more than that.</summary>
        public bool SwitchesOn => Moves.Any(m => m.From.EndsWith(".dll.old", StringComparison.OrdinalIgnoreCase) && m.From.Length == m.To.Length + 4 && m.From.StartsWith(m.To, StringComparison.Ordinal));
    }

    public sealed class ChangeResult
    {
        public ChangeKind Kind;
        public string Label;

        /// <summary>Null when it worked.</summary>
        public string Error;

        /// <summary>The change added a startup patch, which BepInEx only sees on the launch after this one.</summary>
        public bool NeedsAnotherRestart;

        /// <summary>It failed and couldn't be undone completely, so some of the mod's files are in this mod's own folder.</summary>
        public bool NotPutBack;
    }

    /// <summary>
    /// The changes waiting for the next launch, and the code that applies them. BepInEx can't unload or replace a mod
    /// that's running, so the Mods screen writes these down and the patcher carries them out before any mod loads.
    /// </summary>
    public static class PendingChanges
    {
        /// <summary>This mod's own package, and the key of its own update.</summary>
        public const string OwnKey = "PierreMarais-PeglinModHub";

        public const string DataFolder = "PeglinModHub";
        public const string StagedFolder = DataFolder + "/staged";
        public const string TrashFolder = DataFolder + "/trash";
        public const string ReplacedFolder = DataFolder + "/replaced";
        public const string PendingFile = DataFolder + "/pending.txt";
        public const string ResultFile = DataFolder + "/result.txt";

        private const string Header = "PeglinModHub 1";
        private const string End = "end";

        // ---- text form ----

        public static string Write(IEnumerable<Change> changes)
        {
            var text = new StringBuilder(Header).Append('\n');
            foreach (Change c in changes)
            {
                Line(text, "change", c.Key, c.Kind.ToString(), c.Label, c.Done.ToString());
                foreach (Move m in c.Moves) Line(text, m.KeepExisting ? "keep" : "move", m.From, m.To);
            }
            return text.Append(End).Append('\n').ToString();
        }

        /// <summary>Throws <see cref="FormatException"/> for anything but a complete, safe file, so half a file is never acted on.</summary>
        public static List<Change> Read(string text)
        {
            string[] lines = (text ?? "").Replace("\r", "").Split('\n').Where(l => l.Length > 0).ToArray();
            if (lines.Length < 2 || lines[0] != Header || lines[lines.Length - 1] != End) throw new FormatException("The list of changes is incomplete.");
            var changes = new List<Change>();
            foreach (string[] f in lines.Skip(1).Take(lines.Length - 2).Select(l => l.Split('\t').Select(Unescape).ToArray()))
            {
                if (f[0] == "change" && f.Length == 5 && Enum.TryParse(f[2], out ChangeKind kind) && int.TryParse(f[4], out int done) && done >= 0)
                {
                    changes.Add(new Change { Key = f[1], Kind = kind, Label = f[3], Done = done });
                }
                else if ((f[0] == "move" || f[0] == "keep") && f.Length == 3 && changes.Count > 0 && IsAllowed(f[1]) && IsAllowed(f[2]))
                {
                    changes[changes.Count - 1].Moves.Add(new Move(f[1], f[2], f[0] == "keep"));
                }
                else
                {
                    throw new FormatException("The list of changes has a line that isn't valid.");
                }
            }
            return changes;
        }

        public static string WriteResults(IEnumerable<ChangeResult> results)
        {
            var text = new StringBuilder();
            foreach (ChangeResult r in results) Line(text, r.Kind.ToString(), r.Label, r.Error ?? "", r.NotPutBack ? "not put back" : r.NeedsAnotherRestart ? "restart" : "");
            return text.ToString();
        }

        /// <summary>Lines that can't be read are skipped: this is only used to tell the player what happened.</summary>
        public static List<ChangeResult> ReadResults(string text)
        {
            var results = new List<ChangeResult>();
            foreach (string line in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string[] f = line.Split('\t').Select(Unescape).ToArray();
                if (f.Length == 4 && Enum.TryParse(f[0], out ChangeKind kind))
                {
                    results.Add(new ChangeResult { Kind = kind, Label = f[1], Error = f[2].Length == 0 ? null : f[2], NeedsAnotherRestart = f[3] == "restart", NotPutBack = f[3] == "not put back" });
                }
            }
            return results;
        }

        private static void Line(StringBuilder text, params string[] fields) =>
            text.Append(string.Join("\t", fields.Select(Escape))).Append('\n');

        private static string Escape(string s) =>
            (s ?? "").Replace("%", "%25").Replace("\t", "%09").Replace("\n", "%0A").Replace("\r", "%0D");

        private static string Unescape(string s) =>
            s.Replace("%0D", "\r").Replace("%0A", "\n").Replace("%09", "\t").Replace("%25", "%");

        /// <summary>Only paths inside the folders this mod works with; never BepInEx's own files, and never outside.</summary>
        internal static bool IsAllowed(string path)
        {
            string[] parts = (path ?? "").Split('/');
            return parts.Length > 1
                && (parts[0] == "plugins" || parts[0] == "patchers" || parts[0] == "config" || parts[0] == DataFolder)
                && parts.All(p => p.TrimEnd('.', ' ').Length > 0 && p.IndexOfAny(new[] { ':', '\\' }) < 0);
        }

        // ---- files ----

        /// <summary>
        /// Writes through a temporary file, so a crash leaves the old file or the new one. If it fails the old one is put
        /// back, as a new one left behind would be picked up at the next launch.
        /// </summary>
        public static void Save(string root, string relative, string text)
        {
            string path = Full(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            string old = File.Exists(path) ? File.ReadAllText(path) : null;
            try
            {
                Retry(() => WriteToDisk(temp, text));
                Retry(() => File.Delete(path));
                Retry(() => File.Move(temp, path));
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                try
                {
                    if (old != null && !File.Exists(path)) WriteToDisk(path, old);
                    File.Delete(temp);
                }
                catch (Exception again) when (IsFileProblem(again))
                {
                    // The first problem is the one to report.
                }
                throw;
            }
        }

        /// <summary>Doesn't return until it's really on the disk, so losing power can't leave half of it.</summary>
        private static void WriteToDisk(string path, string text)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            using (FileStream file = File.Create(path))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
        }

        /// <summary>Forgets the saved changes, including a copy that Save didn't finish with, which would be picked up later.</summary>
        public static void Clear(string root)
        {
            string pending = Full(root, PendingFile);
            if (!Directory.Exists(Path.GetDirectoryName(pending))) return;
            Retry(() => File.Delete(pending + ".tmp"));
            Retry(() => File.Delete(pending));
        }

        /// <summary>
        /// Applies the saved changes, if any, and leaves the results for the Mods screen. Called at launch, before
        /// mods load. The file is rewritten after each move, so a crash part-way carries on at the next launch.
        /// </summary>
        public static List<ChangeResult> ApplySaved(string root)
        {
            var results = new List<ChangeResult>();
            string pending = Full(root, PendingFile);
            // Cut off in Save between deleting the old file and renaming the new one.
            if (!File.Exists(pending) && File.Exists(pending + ".tmp")) File.Move(pending + ".tmp", pending);
            if (!File.Exists(pending)) return results;

            List<Change> changes;
            try
            {
                changes = Read(File.ReadAllText(pending));
            }
            catch (FormatException e)
            {
                Clear(root);
                KeepTrash(root);
                // Without a name, as there's no telling which mods it was about.
                Save(root, ResultFile, WriteResults(new[] { new ChangeResult { Error = e.Message, NotPutBack = true } }));
                throw;
            }
            while (changes.Count > 0)
            {
                results.Add(Apply(root, changes[0], () => Save(root, PendingFile, Write(changes))));
                changes.RemoveAt(0);
                Save(root, PendingFile, Write(changes));
            }
            Save(root, ResultFile, WriteResults(results));
            Clear(root);
            TryDeleteFolder(Full(root, StagedFolder));
            if (results.Any(r => r.NotPutBack)) KeepTrash(root);
            else TryDeleteFolder(Full(root, TrashFolder));
            return results;
        }

        /// <summary>After a change that couldn't be undone, what was going to be erased may be a mod's only copy.</summary>
        private static void KeepTrash(string root)
        {
            string trash = Full(root, TrashFolder);
            if (!Directory.Exists(trash)) return;
            try
            {
                MovePath(trash, Full(root, ReplacedFolder + "/recovered-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                // It stays where it is.
            }
        }

        /// <summary>
        /// Clears changes that are still waiting once mods have loaded, which means the startup patcher didn't run, and
        /// returns them as failures so the player hears about it.
        /// </summary>
        public static List<ChangeResult> Abandon(string root)
        {
            List<Change> changes = Saved(root);
            Clear(root);
            return changes.Select(c => new ChangeResult { Kind = c.Kind, Label = c.Label, Error = "The startup patcher didn't run." }).ToList();
        }

        /// <summary>The changes still saved, or none if they can't be read.</summary>
        private static List<Change> Saved(string root)
        {
            string pending = Full(root, PendingFile);
            if (!File.Exists(pending)) pending += ".tmp";
            try
            {
                return File.Exists(pending) ? Read(File.ReadAllText(pending)) : new List<Change>();
            }
            catch (FormatException)
            {
                return new List<Change>();
            }
        }

        /// <summary>
        /// Finishes this mod's own update if the last launch was cut off after the old patcher was moved away and before
        /// the new one arrived, which leaves no patcher to do it. The update is always saved last, so nothing else is waiting.
        /// </summary>
        /// <returns>Whether there was one to finish.</returns>
        public static bool FinishOwnUpdate(string root)
        {
            List<Change> changes = Saved(root);
            if (changes.Count != 1 || changes[0].Key != OwnKey || changes[0].Done == 0) return false;
            ApplySaved(root);
            return true;
        }

        /// <summary>Makes one change's moves in order; if one fails, everything already moved is put back.</summary>
        /// <param name="record">Called whenever <see cref="Change.Done"/> changes, to save it.</param>
        public static ChangeResult Apply(string root, Change change, Action record = null)
        {
            var result = new ChangeResult { Kind = change.Kind, Label = change.Label };
            try
            {
                // The game may have been closed between making a move and recording it.
                if (change.Done < change.Moves.Count && IsDone(root, change.Moves[change.Done])) change.Done++;
                while (change.Done < change.Moves.Count)
                {
                    Make(root, change.Moves[change.Done]);
                    change.Done++;
                    record?.Invoke();
                }
                // This mod's own patcher has nothing to do until there are changes to make.
                result.NeedsAnotherRestart = change.Key != OwnKey && change.Kind != ChangeKind.Disable && change.Kind != ChangeKind.Uninstall
                    && change.Moves.Any(m => m.To.StartsWith("patchers/", StringComparison.Ordinal));
            }
            catch (Exception e)
            {
                result.Error = e.Message;
                Undo(root, change, result);
            }
            return result;
        }

        private static void Undo(string root, Change change, ChangeResult result)
        {
            for (int i = Math.Min(change.Done, change.Moves.Count) - 1; i >= 0; i--)
            {
                Move m = change.Moves[i];
                try
                {
                    if (IsDone(root, m)) MovePath(Full(root, m.To), Full(root, m.From));
                }
                catch (Exception e)
                {
                    result.Error += $" Putting {m.From} back also failed: {e.Message}";
                    result.NotPutBack = true;
                }
            }
        }

        private static bool IsDone(string root, Move m) => !Exists(Full(root, m.From)) && Exists(Full(root, m.To));

        private static void Make(string root, Move m)
        {
            string from = Full(root, m.From), to = Full(root, m.To);
            if (Exists(to))
            {
                if (m.KeepExisting) return;
                throw new IOException($"{m.To} already exists.");
            }
            if (!Exists(from)) throw new IOException($"{m.From} is missing.");
            MovePath(from, to);
        }

        private static void MovePath(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            Retry(() =>
            {
                if (Directory.Exists(from)) Directory.Move(from, to);
                else File.Move(from, to);
            });
        }

        /// <summary>Virus scanners and Windows' search hold on to new files for a moment, which fails moves and deletes.</summary>
        internal static void Retry(Action action)
        {
            for (int left = 10; ; left--)
            {
                try
                {
                    action();
                    return;
                }
                catch (Exception e) when (left > 0 && IsFileProblem(e))
                {
                    Thread.Sleep(50);
                }
            }
        }

        /// <summary>The kinds of failure that come from Windows or another program holding on to a file, not from a mistake here.</summary>
        internal static bool IsFileProblem(Exception e) => e is IOException || e is UnauthorizedAccessException;

        private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

        public static string Full(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>Clearing up is best effort: a file Windows still holds is removed at a later launch.</summary>
        public static void TryDeleteFolder(string path)
        {
            try
            {
                Retry(() =>
                {
                    if (Directory.Exists(path)) Directory.Delete(path, true);
                });
            }
            catch (Exception e) when (IsFileProblem(e))
            {
            }
        }
    }
}
