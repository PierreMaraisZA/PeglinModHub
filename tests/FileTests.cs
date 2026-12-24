using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using PeglinModHub.Core;
using Xunit;

namespace PeglinModHub.Tests
{
    /// <summary>These run against real files in a temporary folder.</summary>
    public abstract class InTempFolder : IDisposable
    {
        protected readonly string Root = Path.Combine(Path.GetTempPath(), "PeglinModHubTests", Guid.NewGuid().ToString("N"));

        protected InTempFolder() => Directory.CreateDirectory(Root);

        public void Dispose() => Directory.Delete(Root, true);

        protected void Put(string relative, string text = "x")
        {
            string path = PendingChanges.Full(Root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        protected string Get(string relative) => File.ReadAllText(PendingChanges.Full(Root, relative));

        protected bool Has(string relative) => File.Exists(PendingChanges.Full(Root, relative));

        /// <summary>Saves and applies, as quitting and starting the game does.</summary>
        protected List<ChangeResult> Relaunch(params Change[] changes)
        {
            PendingChanges.Save(Root, PendingChanges.PendingFile, PendingChanges.Write(changes));
            return PendingChanges.ApplySaved(Root);
        }

        protected void PutPlugin(string relative, string guid, string version = "1.0.0", string requires = null, bool soft = false, bool realFlags = false)
        {
            using var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.Combine(Root, "core"));
            using var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(guid, new Version(1, 0)), guid, new ModuleParameters { Kind = ModuleKind.Dll, AssemblyResolver = resolver });
            ModuleDefinition module = assembly.MainModule;
            var bepInEx = new AssemblyNameReference("BepInEx", new Version(5, 4, 21, 0));
            module.AssemblyReferences.Add(bepInEx);
            var type = new TypeDefinition(guid, "Plugin", TypeAttributes.Public, module.TypeSystem.Object);
            module.Types.Add(type);

            CustomAttribute Attribute(string name, params (TypeReference type, object value)[] args)
            {
                var ctor = new MethodReference(".ctor", module.TypeSystem.Void, new TypeReference("BepInEx", name, module, bepInEx)) { HasThis = true };
                foreach (var a in args) ctor.Parameters.Add(new ParameterDefinition(a.type));
                var attribute = new CustomAttribute(ctor);
                foreach (var a in args) attribute.ConstructorArguments.Add(new CustomAttributeArgument(a.type, a.value));
                return attribute;
            }

            TypeReference text = module.TypeSystem.String;
            type.CustomAttributes.Add(Attribute("BepInPlugin", (text, guid), (text, guid + " Name"), (text, version)));
            if (requires != null) type.CustomAttributes.Add(Attribute("BepInDependency", (text, requires), (realFlags ? new TypeReference("BepInEx", "Flags", module, bepInEx, true) : module.TypeSystem.Int32, soft ? 2 : 1)));
            string path = PendingChanges.Full(Root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            assembly.Write(path);
        }
    }

    public class PendingFileTests : InTempFolder
    {
        [Fact]
        public void RoundTripsAwkwardText()
        {
            var change = new Change { Key = "a%09b", Kind = ChangeKind.Update, Label = "Tab\there\nnew %25 line", Moves = { new Move("plugins/a b", "plugins/ü%", true), new Move("plugins/c", "config/d") } };
            Change read = Assert.Single(PendingChanges.Read(PendingChanges.Write(new[] { change })));
            Assert.Equal((change.Key, change.Kind, change.Label), (read.Key, read.Kind, read.Label));
            Assert.Equal(change.Moves.Select(m => (m.From, m.To, m.KeepExisting)), read.Moves.Select(m => (m.From, m.To, m.KeepExisting)));
            Assert.Empty(PendingChanges.Read(PendingChanges.Write(new Change[0])));
        }

        [Theory]
        [InlineData("../x")]
        [InlineData("plugins/../../x")]
        [InlineData("plugins/.. /x")]
        [InlineData("core/BepInEx.dll")]
        [InlineData("C:/x")]
        [InlineData("plugins\\x")]
        [InlineData("plugins")]
        [InlineData("/plugins/x")]
        public void RefusesPathsOutsideTheModFolders(string path)
        {
            string text = PendingChanges.Write(new[] { new Change { Key = "k", Label = "l", Moves = { new Move(path, "plugins/ok") } } });
            Assert.Throws<FormatException>(() => PendingChanges.Read(text));
        }

        [Fact]
        public void HalfAFileIsNeverUsed()
        {
            string text = PendingChanges.Write(new[] { new Change { Key = "k", Label = "l", Moves = { new Move("plugins/a", "plugins/b") } } });
            for (int length = 0; length < text.Length - 1; length++) Assert.Throws<FormatException>(() => PendingChanges.Read(text.Substring(0, length)));
        }

        [Fact]
        public void ADamagedFileIsReportedOnceAndDropped()
        {
            Put(PendingChanges.PendingFile, "nonsense");
            Put(PendingChanges.TrashFolder + "/s/plugins/A/A.dll", "only copy");
            Assert.Throws<FormatException>(() => PendingChanges.ApplySaved(Root));
            Assert.Empty(PendingChanges.ApplySaved(Root));
            ChangeResult told = Assert.Single(PendingChanges.ReadResults(Get(PendingChanges.ResultFile)));
            Assert.Equal("", told.Label);
            Assert.NotNull(told.Error);
            Assert.Equal("only copy", File.ReadAllText(Assert.Single(Kept("A.dll"))));
        }

        private string[] Kept(string name) => Directory.GetFiles(PendingChanges.Full(Root, PendingChanges.ReplacedFolder), name, SearchOption.AllDirectories);

        [Fact]
        public void WhatCantBePutBackIsKept()
        {
            // The mod has been moved away, the next move fails, and a file is where its folder has to go back to.
            Put(PendingChanges.TrashFolder + "/s/A.dll", "only copy");
            Put("plugins/A", "a file");
            var change = new Change { Key = "a", Kind = ChangeKind.Update, Label = "A", Moves = { new Move("plugins/A/A.dll", PendingChanges.TrashFolder + "/s/A.dll"), new Move("plugins/none", "plugins/B") } };
            Assert.True(Assert.Single(Relaunch(change)).NotPutBack);
            Assert.True(Assert.Single(PendingChanges.ReadResults(Get(PendingChanges.ResultFile))).NotPutBack);
            Assert.Equal("only copy", File.ReadAllText(Assert.Single(Kept("A.dll"))));
        }

        [Fact]
        public void ASaveThatFailsLeavesTheOldListAndNothingToPickUpLater()
        {
            // Only Windows refuses to delete a read-only file.
            if (!OperatingSystem.IsWindows()) return;
            PendingChanges.Save(Root, PendingChanges.PendingFile, "old");
            string path = PendingChanges.Full(Root, PendingChanges.PendingFile);
            File.SetAttributes(path, FileAttributes.ReadOnly);
            Assert.Throws<UnauthorizedAccessException>(() => PendingChanges.Save(Root, PendingChanges.PendingFile, "new"));
            File.SetAttributes(path, FileAttributes.Normal);
            Assert.Equal("old", Get(PendingChanges.PendingFile));
            Assert.False(Has(PendingChanges.PendingFile + ".tmp"));
        }

        [Fact]
        public void ASaveCutOffBeforeTheRenameStillCounts()
        {
            Put("plugins/a.dll", "x");
            Put(PendingChanges.PendingFile + ".tmp", PendingChanges.Write(new[] { new Change { Key = "k", Label = "l", Moves = { new Move("plugins/a.dll", "plugins/b.dll") } } }));
            Assert.Null(Assert.Single(PendingChanges.ApplySaved(Root)).Error);
            Assert.True(Has("plugins/b.dll"));
        }

        [Fact]
        public void ChangesNeverMadeAreReportedOnce()
        {
            Assert.Empty(PendingChanges.Abandon(Root));
            Put("plugins/a.dll", "x");
            PendingChanges.Save(Root, PendingChanges.PendingFile, PendingChanges.Write(new[] { new Change { Key = "k", Kind = ChangeKind.Disable, Label = "A mod", Moves = { new Move("plugins/a.dll", "plugins/a.dll.old") } } }));
            ChangeResult r = Assert.Single(PendingChanges.Abandon(Root));
            Assert.Equal((ChangeKind.Disable, "A mod"), (r.Kind, r.Label));
            Assert.NotNull(r.Error);
            Assert.True(Has("plugins/a.dll"));
            Assert.Empty(PendingChanges.Abandon(Root));
            Put(PendingChanges.PendingFile, "nonsense");
            Assert.Empty(PendingChanges.Abandon(Root));
            Assert.False(Has(PendingChanges.PendingFile));
        }

        [Fact]
        public void ResultsRoundTrip()
        {
            ChangeResult r = Assert.Single(PendingChanges.ReadResults("junk\n" + PendingChanges.WriteResults(new[] { new ChangeResult { Kind = ChangeKind.Install, Label = "A\tB", Error = "no", NeedsAnotherRestart = true } })));
            Assert.Equal((ChangeKind.Install, "A\tB", "no", true), (r.Kind, r.Label, r.Error, r.NeedsAnotherRestart));
            Assert.Empty(PendingChanges.ReadResults(null));
        }
    }

    public class ApplyTests : InTempFolder
    {
        private static readonly Package Pack = Make.Package("A-Mod", "2.0.0");
        private const string Staged = PendingChanges.StagedFolder + "/A-Mod";

        private InstalledMod Scan(string key) => ModScanner.Scan(Root).Single(m => m.Key == key);

        private Change Install(InstalledMod current, params string[] files)
        {
            foreach (string f in files) Put(Staged + "/" + f, "new");
            return ChangePlanner.Install(Pack, Staged, files, current, "s1");
        }

        [Fact]
        public void DisableThenEnable()
        {
            PutPlugin("plugins/Mod/Mod.dll", "Mod");
            Put("plugins/Mod/data.txt");
            Assert.Null(Relaunch(ChangePlanner.Disable(Scan("Mod"), "s")).Single().Error);
            Assert.False(Has("plugins/Mod/Mod.dll"));
            Assert.True(Has("plugins/Mod/data.txt"));
            Assert.False(Scan("Mod").Enabled);
            Assert.Equal("Mod Name", Scan("Mod").DisplayName);
            Relaunch(ChangePlanner.Enable(Scan("Mod")));
            Assert.True(Scan("Mod").Enabled);
            Assert.False(Has("plugins/Mod/Mod.dll.old"));
        }

        [Fact]
        public void DisablingKeepsAnOlderDisabledCopy()
        {
            PutPlugin("plugins/Mod/Mod.dll", "Mod");
            Put("plugins/Mod/Mod.dll.old", "older");
            InstalledMod mod = Scan("Mod");
            Assert.True(mod.Enabled);
            Assert.Empty(ChangePlanner.Enable(mod).Moves);
            Assert.Null(Relaunch(ChangePlanner.Disable(mod, "s")).Single().Error);
            Assert.False(Scan("Mod").Enabled);
            Assert.Equal("older", Get(PendingChanges.ReplacedFolder + "/s/plugins/Mod/Mod.dll.old"));
        }

        [Fact]
        public void LooseDllsDontTouchTheirNeighbours()
        {
            PutPlugin("plugins/One.dll", "One");
            PutPlugin("plugins/Two.dll", "Two");
            Relaunch(ChangePlanner.Disable(Scan("One.dll"), "s"));
            Assert.True(Has("plugins/One.dll.old"));
            Assert.True(Has("plugins/Two.dll"));
        }

        [Fact]
        public void InstallsAndKeepsExistingSettings()
        {
            Put("config/mine.cfg", "changed");
            ChangeResult r = Relaunch(Install(null, "plugins/A-Mod/M.dll", "patchers/A-Mod/P.dll", "config/mine.cfg", "config/new.cfg")).Single();
            Assert.Null(r.Error);
            Assert.True(r.NeedsAnotherRestart);
            Assert.True(Has("plugins/A-Mod/M.dll") && Has("patchers/A-Mod/P.dll"));
            Assert.Equal("changed", Get("config/mine.cfg"));
            Assert.Equal("new", Get("config/new.cfg"));
            Assert.False(Directory.Exists(PendingChanges.Full(Root, PendingChanges.StagedFolder)));
            Assert.False(Has(PendingChanges.PendingFile));
            Assert.Single(PendingChanges.ReadResults(Get(PendingChanges.ResultFile)));
        }

        [Fact]
        public void UpdateReplacesOurCopyCompletely()
        {
            PutPlugin("plugins/A-Mod/M.dll", "Mod");
            Put("plugins/A-Mod/leftover.txt");
            Put("plugins/A-Mod/" + ModScanner.Marker);
            Assert.Null(Relaunch(Install(Scan("A-Mod"), "plugins/A-Mod/M.dll")).Single().Error);
            Assert.Equal("new", Get("plugins/A-Mod/M.dll"));
            Assert.False(Has("plugins/A-Mod/leftover.txt"));
        }

        [Fact]
        public void UpdateKeepsACopyThePlayerPutThere()
        {
            PutPlugin("plugins/Mod/M.dll", "Mod");
            Assert.Null(Relaunch(Install(Scan("Mod"), "plugins/A-Mod/M.dll")).Single().Error);
            Assert.True(Has("plugins/Mod/M.dll.old"));
            Assert.Equal("new", Get("plugins/A-Mod/M.dll"));

            // The same folder name, put there by hand or another manager: moved aside whole.
            InstalledMod sameName = new InstalledMod { Key = "A-Mod", Folders = { "plugins/A-Mod" } };
            Assert.Null(Relaunch(Install(sameName, "plugins/A-Mod/N.dll")).Single().Error);
            Assert.True(Has(PendingChanges.ReplacedFolder + "/s1/plugins/A-Mod/M.dll"));
            Assert.True(Has("plugins/A-Mod/N.dll"));
        }

        [Fact]
        public void UninstallRemovesOnlyThatMod()
        {
            PutPlugin("plugins/A-Mod/M.dll", "Mod");
            Put("plugins/A-Mod/" + ModScanner.Marker);
            PutPlugin("plugins/Other/O.dll", "Other");
            Put("config/Mod.cfg");
            Assert.Null(Relaunch(ChangePlanner.Uninstall(Scan("A-Mod"), "s")).Single().Error);
            Assert.False(Directory.Exists(PendingChanges.Full(Root, "plugins/A-Mod")));
            Assert.True(Has("plugins/Other/O.dll") && Has("config/Mod.cfg"));
            Assert.False(Directory.Exists(PendingChanges.Full(Root, PendingChanges.TrashFolder)));
        }

        [Fact]
        public void DeletingAHandPlacedModKeepsItInTheBackupFolder()
        {
            PutPlugin("plugins/Mine/M.dll", "Mine");
            Put("plugins/Mine/notes.txt");
            PutPlugin("plugins/Loose.dll", "Loose");
            Assert.All(Relaunch(ChangePlanner.Uninstall(Scan("Mine"), "s"), ChangePlanner.Uninstall(Scan("Loose.dll"), "s")), r => Assert.Null(r.Error));
            Assert.Empty(ModScanner.Scan(Root));
            foreach (string file in new[] { "plugins/Mine/M.dll", "plugins/Mine/notes.txt", "plugins/Loose.dll" }) Assert.True(Has(PendingChanges.ReplacedFolder + "/s/" + file));
        }

        [Fact]
        public void KnowsWhenAModWasDownloadedAndWhatCameWithIt()
        {
            PutPlugin("plugins/A-Mod/M.dll", "Mod");
            Put("plugins/A-Mod/README.md");
            Put("plugins/A-Mod/" + ModScanner.Marker);
            var day = new System.DateTime(2026, 5, 6, 7, 8, 9);
            File.SetLastWriteTime(PendingChanges.Full(Root, "plugins/A-Mod/" + ModScanner.Marker), day);
            PutPlugin("plugins/Mine/M.dll", "Mine");
            Assert.Equal(day, Scan("A-Mod").Added);
            Assert.Equal(System.DateTime.Today, Scan("Mine").Added.Date);
            Assert.NotNull(ModScanner.FindFile(Root, Scan("A-Mod"), "README.md"));
            Assert.Null(ModScanner.FindFile(Root, Scan("Mine"), "README.md"));
        }

        [Fact]
        public void AFailureUndoesThatChangeAndTheNextStillRuns()
        {
            Put("plugins/A-Mod/M.dll", "old");
            Put("plugins/B.dll");
            var broken = new Change { Key = "a", Kind = ChangeKind.Update, Label = "A", Moves = { new Move("plugins/A-Mod", PendingChanges.TrashFolder + "/s/A"), new Move("plugins/nothing", "plugins/A-Mod") } };
            var fine = new Change { Key = "b", Kind = ChangeKind.Disable, Label = "B", Moves = { new Move("plugins/B.dll", "plugins/B.dll.old") } };
            List<ChangeResult> results = Relaunch(broken, fine);
            Assert.NotNull(results[0].Error);
            Assert.Null(results[1].Error);
            Assert.Equal("old", Get("plugins/A-Mod/M.dll"));
            Assert.True(Has("plugins/B.dll.old"));
        }

        [Fact]
        public void AnUpdateWhoseDownloadIsGoneLeavesTheModAlone()
        {
            Put("plugins/A-Mod/M.dll", "old");
            var current = new InstalledMod { Key = "A-Mod", InstalledHere = true, Folders = { "plugins/A-Mod" } };
            Change change = ChangePlanner.Install(Pack, Staged, new[] { "plugins/A-Mod/M.dll" }, current, "s");
            Assert.NotNull(Relaunch(change).Single().Error);
            Assert.Equal("old", Get("plugins/A-Mod/M.dll"));
        }

        [Fact]
        public void NeverOverwrites()
        {
            Put("plugins/a", "a");
            Put("plugins/b", "b");
            var change = new Change { Key = "k", Label = "l", Moves = { new Move("plugins/a", "plugins/b") } };
            Assert.NotNull(PendingChanges.Apply(Root, change).Error);
            Assert.Equal("b", Get("plugins/b"));
            Assert.Equal("a", Get("plugins/a"));
        }

        [Fact]
        public void CarriesOnAfterACrashAtAnyPoint()
        {
            foreach ((int crashAfter, int recorded) in new[] { (0, 0), (1, 0), (1, 1), (2, 1), (2, 2), (3, 2), (3, 3) })
            {
                string folder = "plugins/A-Mod";
                PendingChanges.TryDeleteFolder(Path.Combine(Root, "plugins"));
                PendingChanges.TryDeleteFolder(Path.Combine(Root, "patchers"));
                Put(folder + "/M.dll", "old");
                Put(folder + "/" + ModScanner.Marker);
                var current = new InstalledMod { Key = "A-Mod", InstalledHere = true, Folders = { folder } };
                Change change = Install(current, folder + "/M.dll", "patchers/A-Mod/P.dll");
                Assert.Equal(3, change.Moves.Count);
                PendingChanges.Apply(Root, new Change { Key = "k", Label = "l", Moves = change.Moves.Take(crashAfter).ToList() });
                change.Done = recorded;
                Assert.Null(Relaunch(change).Single().Error);
                Assert.Equal("new", Get(folder + "/M.dll"));
                Assert.Equal("new", Get("patchers/A-Mod/P.dll"));
            }
        }
    }

    public class OwnUpdateTests : InTempFolder
    {
        private const string Own = PendingChanges.OwnKey, Plugin = "PeglinModHub.dll", Patcher = "PeglinModHub.Patcher.dll";
        private static readonly Package Newer = Make.Package(Own, "1.1.0");
        private static readonly string[] Files = { "plugins/" + Own + "/" + Plugin, "patchers/" + Own + "/" + Patcher };

        private void PutOwn(string plugins, string patchers)
        {
            PutPlugin("plugins/" + plugins + Plugin, "PeglinModHub");
            Put("patchers/" + patchers + Patcher, "old");
        }

        private InstalledMod Self()
        {
            List<InstalledMod> mods = ModScanner.Scan(Root);
            InstalledMods.Match(mods, new PackageIndex(new[] { Newer }));
            return mods.Single(m => m.IsSelf);
        }

        private Change Update()
        {
            const string staged = PendingChanges.StagedFolder + "/" + Own;
            PutPlugin(staged + "/" + Files[0], "PeglinModHub", "1.1.0");
            Put(staged + "/" + Files[1], "new");
            foreach (string kind in new[] { "plugins", "patchers" }) Put(staged + "/" + kind + "/" + Own + "/" + ModScanner.Marker, "1.1.0");
            InstalledMod self = Self();
            Assert.True(self.HasUpdate);
            return ChangePlanner.Install(Newer, staged, Files, self, "s");
        }

        private void CheckUpdated()
        {
            InstalledMod self = Self();
            Assert.Equal("1.1.0", self.Version);
            Assert.False(self.HasUpdate);
            Assert.True(self.InstalledHere);
            Assert.Equal("new", Get(Files[1]));
            foreach ((string kind, string name) in new[] { ("plugins", Plugin), ("patchers", Patcher) })
            {
                Assert.Single(Directory.GetFiles(Path.Combine(Root, kind), name, SearchOption.AllDirectories));
            }
        }

        [Theory]
        [InlineData("", "")] // loose files, as the README says
        [InlineData("PeglinModHub/", "PeglinModHub/")]
        [InlineData("PeglinModHub/", "")]
        [InlineData(Own + "/", Own + "/")]
        [InlineData("Shared/", "Shared/")]
        public void ReplacesBothPartsWhereverTheyAre(string plugins, string patchers)
        {
            PutOwn(plugins, patchers);
            Put("plugins/Shared/Another.dll", "someone else's");
            ChangeResult result = Relaunch(Update()).Single();
            Assert.Null(result.Error);
            Assert.False(result.NeedsAnotherRestart);
            CheckUpdated();
            Assert.True(Has("plugins/Shared/Another.dll"));
            Assert.Equal("old", Get(PendingChanges.ReplacedFolder + "/s/patchers/" + patchers + Patcher)); // put in by hand, so kept
        }

        [Fact]
        public void UpdatesAgainAfterUpdatingItself()
        {
            PutOwn("", "");
            Relaunch(Update());
            PutPlugin("plugins/" + Own + "/" + Plugin, "PeglinModHub", "1.0.5");
            Assert.Null(Relaunch(Update()).Single().Error);
            CheckUpdated();
        }

        [Theory]
        [InlineData("", "")]
        [InlineData("PeglinModHub/", "PeglinModHub/")]
        [InlineData(Own + "/", Own + "/")]
        public void FinishesIfCutOffAnywhere(string plugins, string patchers)
        {
            for (int stop = 0; stop <= 4; stop++)
            {
                foreach (bool recorded in new[] { true, false })
                {
                    foreach (string folder in new[] { "plugins", "patchers", PendingChanges.DataFolder })
                    {
                        PendingChanges.Retry(() => { if (Directory.Exists(Path.Combine(Root, folder))) Directory.Delete(Path.Combine(Root, folder), true); });
                    }
                    PutOwn(plugins, patchers);
                    Change change = Update();
                    Assert.Equal(4, change.Moves.Count);
                    for (int i = 0; i < stop; i++)
                    {
                        string from = PendingChanges.Full(Root, change.Moves[i].From), to = PendingChanges.Full(Root, change.Moves[i].To);
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        // Windows can briefly hold on to files that were just written.
                        PendingChanges.Retry(() => { if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to); });
                    }
                    change.Done = recorded || stop == 0 ? stop : stop - 1;
                    PendingChanges.Save(Root, PendingChanges.PendingFile, PendingChanges.Write(new[] { change }));

                    // As the next launch does: the patcher if there is one, or else the plugin, which has to be there then.
                    if (Directory.GetFiles(Path.Combine(Root, "patchers"), Patcher, SearchOption.AllDirectories).Length > 0) PendingChanges.ApplySaved(Root);
                    else
                    {
                        Assert.True(Has(Files[0]));
                        Assert.True(PendingChanges.FinishOwnUpdate(Root));
                    }
                    CheckUpdated();
                }
            }
        }

        [Fact]
        public void PutsTheOldOneBackIfItFails()
        {
            PutOwn("", "");
            Change change = Update();
            File.Delete(PendingChanges.Full(Root, PendingChanges.StagedFolder + "/" + Own + "/" + Files[1]));
            Directory.Delete(PendingChanges.Full(Root, PendingChanges.StagedFolder + "/" + Own + "/patchers"), true);
            Assert.NotNull(Relaunch(change).Single().Error);
            Assert.Equal("1.0.0", Self().Version);
            Assert.Equal("old", Get("patchers/" + Patcher));
        }

        [Fact]
        public void OnlyFinishesItsOwnStartedUpdate()
        {
            Assert.False(PendingChanges.FinishOwnUpdate(Root));
            foreach (Change c in new[] { new Change { Key = "A-Mod", Label = "", Done = 1 }, new Change { Key = Own, Label = "" } })
            {
                PendingChanges.Save(Root, PendingChanges.PendingFile, PendingChanges.Write(new[] { c }));
                Assert.False(PendingChanges.FinishOwnUpdate(Root));
            }
            Put(PendingChanges.PendingFile, "nonsense");
            Assert.False(PendingChanges.FinishOwnUpdate(Root));
        }

        [Fact]
        public void NeedsBothParts()
        {
            Assert.True(ChangePlanner.IsWholeOwn(Files));
            Assert.False(ChangePlanner.IsWholeOwn(Files.Take(1).ToList()));
            Assert.False(ChangePlanner.IsWholeOwn(Files.Skip(1).ToList()));
            Assert.False(ChangePlanner.IsWholeOwn(new string[0]));
        }

        [Fact]
        public void IsNeverMatchedToASimilarName()
        {
            PutOwn("", "");
            List<InstalledMod> mods = ModScanner.Scan(Root);
            InstalledMods.Match(mods, new PackageIndex(new[] { Make.Package("Someone-PeglinModHub", "9.0.0") }));
            Assert.Null(Assert.Single(mods).Package);
        }
    }

    public class ScannerTests : InTempFolder
    {
        [Fact]
        public void EmptyOrMissingFolders() => Assert.Empty(ModScanner.Scan(Root));

        [Fact]
        public void ReadsDetailsAndSkipsHelpers()
        {
            PutPlugin("plugins/A/A.dll", "A", "1.2.3", requires: "B");
            PutPlugin("plugins/Soft/S.dll", "S", requires: "B", soft: true);
            Put("plugins/A/manifest.json", "{\"name\":\"A_Mod\",\"version_number\":\"1.2.4\"}");
            Put("plugins/MMHOOK/MMHOOK_Assembly-CSharp.dll", "not a dll");
            Put("plugins/Bad/manifest.json", "{");
            Put("patchers/Patch.dll", "not a dll");
            PutPlugin("plugins/PeglinModHub/PeglinModHub.dll", "PeglinModHub");
            List<InstalledMod> mods = ModScanner.Scan(Root);
            Assert.Equal(new[] { "A Mod", "Mod Hub Name", "Patch", "S Name" }, mods.Select(m => m.DisplayName));
            Assert.Equal("1.2.4", mods[0].Version);
            Assert.Equal("B", Assert.Single(mods[0].Plugins[0].Requires));
            Assert.Empty(mods[3].Plugins[0].Requires);
            Assert.True(mods[1].IsSelf);
            Assert.False(mods[0].IsSelf || mods[0].InstalledHere);
        }

        [Fact]
        public void DependencyFlagsNeedBepInExButTheModIsListedAnyway()
        {
            // Written with BepInEx to hand, as a real mod is.
            Directory.CreateDirectory(Path.Combine(Root, "core"));
            string bepInEx = Path.Combine(Root, "core", "BepInEx.dll");
            using (var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("BepInEx", new Version(5, 4, 21, 0)), "BepInEx", ModuleKind.Dll))
            {
                ModuleDefinition m = assembly.MainModule;
                var flags = new TypeDefinition("BepInEx", "Flags", TypeAttributes.Public | TypeAttributes.Sealed, new TypeReference("System", "Enum", m, m.TypeSystem.CoreLibrary, false));
                flags.Fields.Add(new FieldDefinition("value__", FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName, m.TypeSystem.Int32));
                m.Types.Add(flags);
                assembly.Write(bepInEx);
            }
            PutPlugin("plugins/Hard/H.dll", "H", requires: "B", realFlags: true);
            PutPlugin("plugins/Soft/S.dll", "S", requires: "B", soft: true, realFlags: true);
            List<InstalledMod> mods = ModScanner.Scan(Root);
            Assert.Equal(new[] { "B" }, mods.Single(m => m.Key == "Hard").Plugins[0].Requires);
            Assert.Empty(mods.Single(m => m.Key == "Soft").Plugins[0].Requires);

            File.Delete(bepInEx);
            Assert.Equal(2, ModScanner.Scan(Root).Count);
        }

        private const string Mark = "plugins/A-Mod/" + ModScanner.Marker;

        private InstalledMod Only() => Assert.Single(ModScanner.Scan(Root));

        [Fact]
        public void APatcherOnlyPackageHasItsPluginsFolderToo()
        {
            Put("patchers/A-Gen/Gen.dll");
            Put("plugins/A-Gen/manifest.json", "{\"name\":\"Gen\",\"version_number\":\"1.2.0\"}");
            Assert.Equal(new[] { "patchers/A-Gen", "plugins/A-Gen" }, Only().Folders);
            Assert.Equal("1.2.0", Only().Version);
        }

        [Fact]
        public void KnowsAFolderWithOnlyTheModsOwnFiles()
        {
            PutPlugin("plugins/A-Mod/M.dll", "M");
            Put("plugins/A-Mod/README.md");
            Put(Mark, ModScanner.MarkerText("1.0.0", Root, new[] { "plugins/A-Mod/M.dll", "plugins/A-Mod/README.md" }));
            Assert.True(Only().CanErase);
            Relaunch(ChangePlanner.Disable(Only(), "s"));
            Assert.True(Only().CanErase);
            Put("plugins/A-Mod/mine.json");
            Assert.False(Only().CanErase);
        }

        [Fact]
        public void AChangedFileOrAnUnknownListIsKept()
        {
            PutPlugin("plugins/A-Mod/M.dll", "M");
            Put(Mark, ModScanner.MarkerText("1.0.0", Root, new[] { "plugins/A-Mod/M.dll" }));
            Assert.True(Only().CanErase);
            string dll = PendingChanges.Full(Root, "plugins/A-Mod/M.dll");
            DateTime came = File.GetLastWriteTimeUtc(dll);
            // A copy put in by hand keeps its own date, so it can be older than the install.
            foreach (int minutes in new[] { 1, -1, -100000 })
            {
                File.SetLastWriteTimeUtc(dll, came.AddMinutes(minutes));
                Assert.False(Only().CanErase);
            }
            File.SetLastWriteTimeUtc(dll, came);
            Assert.True(Only().CanErase);
            File.AppendAllText(dll, "more");
            File.SetLastWriteTimeUtc(dll, came);
            Assert.False(Only().CanErase);
            Put(Mark, "1.0.0\nplugins/A-Mod/M.dll");
            Assert.False(Only().CanErase);
        }

        [Fact]
        public void AModUnpackedSwitchedOffIsKnownToo()
        {
            PutPlugin("plugins/A-Mod/M.dll.old", "M");
            Put(Mark, ModScanner.MarkerText("1.0.0", Root, new[] { "plugins/A-Mod/M.dll" }));
            Assert.True(Only().CanErase);
        }

        [Fact]
        public void DeletingAFolderWithThePlayersFilesKeepsThem()
        {
            PutPlugin("plugins/A-Mod/M.dll", "M");
            Put(Mark, ModScanner.MarkerText("1.0.0", Root, new[] { "plugins/A-Mod/M.dll" }));
            Put("plugins/A-Mod/mine.json", "mine");
            Relaunch(ChangePlanner.Uninstall(Only(), "s"));
            Assert.Equal("mine", Get(PendingChanges.ReplacedFolder + "/s/plugins/A-Mod/mine.json"));
        }

        [Fact]
        public void AnotherModCantPassForThisOne()
        {
            PutPlugin("plugins/E-Evil/Evil.dll", "PeglinModHub", "99.0.0");
            Assert.False(Only().IsSelf);
        }

        [Fact]
        public void NamesThePluginsSharingAHandMadeFolder()
        {
            PutPlugin("plugins/mods/A/A.dll", "A");
            Assert.Empty(Only().SharedFolder);
            PutPlugin("plugins/mods/B/B.dll", "B");
            Assert.Equal(new[] { "A Name", "B Name" }, Only().SharedFolder);
            // Unpacking several mods' zips into it leaves the last one's manifest.
            Put("plugins/mods/manifest.json", "{\"name\":\"B\",\"version_number\":\"1.0.0\"}");
            Assert.Equal(new[] { "A Name", "B Name" }, Only().SharedFolder);
        }

        [Fact]
        public void AModManagersFolderIsOneMod()
        {
            PutPlugin("plugins/Owner-Pack/A.dll", "A");
            PutPlugin("plugins/Owner-Pack/B.dll", "B");
            Put("plugins/Owner-Pack/manifest.json", "{\"name\":\"Pack\",\"version_number\":\"1.0.0\"}");
            Assert.Empty(Only().SharedFolder);
        }

        [Fact]
        public void ALockedFileIsTriedAgainAndClearLeavesNothing()
        {
            Put(PendingChanges.PendingFile, "old");
            var held = new FileStream(PendingChanges.Full(Root, PendingChanges.PendingFile), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            System.Threading.Tasks.Task.Delay(150).ContinueWith(_ => held.Dispose());
            PendingChanges.Save(Root, PendingChanges.PendingFile, "new");
            Assert.Equal("new", Get(PendingChanges.PendingFile));
            Put(PendingChanges.PendingFile + ".tmp");
            PendingChanges.Clear(Root);
            Assert.False(Has(PendingChanges.PendingFile) || Has(PendingChanges.PendingFile + ".tmp"));
        }

        [Fact]
        public void LeftoversAreMovedAsideForAnInstall()
        {
            Put("plugins/A-Mod/data.json", "old");
            Put(PendingChanges.StagedFolder + "/x/plugins/A-Mod/M.dll", "new");
            Change install = ChangePlanner.Install(Make.Package("A-Mod"), PendingChanges.StagedFolder + "/x", new[] { "plugins/A-Mod/M.dll" }, null, "s", new[] { "plugins/A-Mod" });
            Assert.Null(Assert.Single(Relaunch(install)).Error);
            Assert.Equal("new", Get("plugins/A-Mod/M.dll"));
            Assert.Equal("old", Get(PendingChanges.ReplacedFolder + "/s/plugins/A-Mod/data.json"));
        }

        [Fact]
        public void AnUpdateToAnOffModCanSwitchItOn()
        {
            Put(PendingChanges.StagedFolder + "/x/plugins/A-Mod/M.dll.old", "new");
            string[] files = { "plugins/A-Mod/M.dll" };
            Change off = ChangePlanner.Install(Make.Package("A-Mod"), PendingChanges.StagedFolder + "/x", files, null, "s", off: true);
            Assert.False(off.SwitchesOn);
            Change on = ChangePlanner.SwitchedOn(off, files);
            Assert.True(on.SwitchesOn);
            Assert.Same(on, ChangePlanner.SwitchedOn(on, files));
            Assert.Null(Assert.Single(Relaunch(on)).Error);
            Assert.True(Has("plugins/A-Mod/M.dll"));
        }

        [Fact]
        public void AnUpdateThatWillBeOnIsntSwitchedOnAgain()
        {
            // Off now, but another mod's install brought its update switched on. Then a second mod needs it.
            Put("plugins/A-Mod/M.dll.old", "old");
            Put(PendingChanges.StagedFolder + "/x/plugins/A-Mod/M.dll", "new");
            string[] files = { "plugins/A-Mod/M.dll" };
            InstalledMod off = Make.Mod("A-Mod", enabled: false);
            Change update = ChangePlanner.Install(Make.Package("A-Mod"), PendingChanges.StagedFolder + "/x", files, off, "s");
            Assert.True(BulkChange.WillRun(off, update));
            Assert.Null(Assert.Single(Relaunch(ChangePlanner.SwitchedOn(update, files))).Error);
            Assert.Equal("new", Get("plugins/A-Mod/M.dll"));
        }

        [Fact]
        public void JoinsAPackagesTwoFolders()
        {
            PutPlugin("plugins/A-Mod/M.dll", "M");
            Put("patchers/A-Mod/P.dll");
            InstalledMod mod = Assert.Single(ModScanner.Scan(Root));
            Assert.Equal(new[] { "plugins/A-Mod", "patchers/A-Mod" }, mod.Folders);
            Assert.Equal(2, mod.Files.Count);
        }
    }

    public class GameCheckTests : InTempFolder
    {
        [Fact]
        public void FindsOnlyWhatTheGameNoLongerHas()
        {
            using (var game = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("Game", new Version(1, 0)), "Game", ModuleKind.Dll))
            {
                var t = new TypeDefinition("", "Orb", TypeAttributes.Public, game.MainModule.TypeSystem.Object);
                t.Fields.Add(new FieldDefinition("Level", FieldAttributes.Public, game.MainModule.TypeSystem.Int32));
                game.MainModule.Types.Add(t);
                game.Write(Path.Combine(Root, "Game.dll"));
            }
            string mod = Path.Combine(Root, "Mod.dll");
            using (var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("Mod", new Version(1, 0)), "Mod", ModuleKind.Dll))
            {
                ModuleDefinition m = assembly.MainModule;
                TypeReference Type(string scope, string name)
                {
                    var a = new AssemblyNameReference(scope, new Version(1, 0));
                    m.AssemblyReferences.Add(a);
                    return new TypeReference("", name, m, a);
                }
                var method = new MethodDefinition("Use", MethodAttributes.Public | MethodAttributes.Static, m.TypeSystem.Void);
                var type = new TypeDefinition("", "User", TypeAttributes.Public, m.TypeSystem.Object);
                type.Methods.Add(method);
                m.Types.Add(type);
                var il = method.Body.GetILProcessor();
                TypeReference orb = Type("Game", "Orb");
                foreach (var field in new[] { new FieldReference("Level", m.TypeSystem.Int32, orb), new FieldReference("Colour", m.TypeSystem.Int32, orb),
                    new FieldReference("X", m.TypeSystem.Int32, Type("Game", "Gone")), new FieldReference("Y", m.TypeSystem.Int32, Type("Elsewhere", "Thing")) })
                {
                    il.Emit(Mono.Cecil.Cil.OpCodes.Ldnull);
                    il.Emit(Mono.Cecil.Cil.OpCodes.Ldfld, field);
                    il.Emit(Mono.Cecil.Cil.OpCodes.Pop);
                }
                // orbs[0, 0], on a grid of the game's own class
                var grid = new ArrayType(orb, 2);
                var at = new MethodReference("Get", orb, grid) { HasThis = true };
                at.Parameters.Add(new ParameterDefinition(m.TypeSystem.Int32));
                at.Parameters.Add(new ParameterDefinition(m.TypeSystem.Int32));
                il.Emit(Mono.Cecil.Cil.OpCodes.Call, at);
                il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
                assembly.Write(mod);
            }
            Put("native.dll", "not .NET");
            using var check = new GameCheck(new[] { "Game" }, Root);
            Assert.Equal(new[] { "Gone", "Orb.Colour" }, check.Missing(new[] { mod, Path.Combine(Root, "native.dll") }));
        }
    }
}
