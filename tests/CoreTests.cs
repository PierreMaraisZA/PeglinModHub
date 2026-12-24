using System;
using System.Collections.Generic;
using System.Linq;
using PeglinModHub.Core;
using Xunit;

namespace PeglinModHub.Tests
{
    public class VersionTests
    {
        [Theory]
        [InlineData("1.10.0", "1.9.9", true)]
        [InlineData("1.0.0", "1.0.0", false)]
        [InlineData("1.0", "1.0.0.0", false)]
        [InlineData("1.0.0.1", "1.0.0", true)]
        [InlineData("1.1.0", "1.2.0", false)]
        [InlineData("v2.0.0-beta", "1.0.0", true)]
        [InlineData("", "1.0.0", false)]
        [InlineData("1.0.0", null, false)]
        [InlineData("1.x", "0.1", false)]
        [InlineData("1.2.3.4.5", "0.1", false)]
        [InlineData("99999999999.0.0", "0.1", false)]
        public void IsNewer(string a, string b, bool expected) => Assert.Equal(expected, VersionNumber.IsNewer(a, b));

        [Fact]
        public void BepInExPackNumbering()
        {
            Assert.Equal("5.4.2100", VersionNumber.BepInExPack(new Version(5, 4, 21, 0)).ToString());
            Assert.Equal("5.4.2305", VersionNumber.BepInExPack(new Version(5, 4, 23, 5)).ToString());
            Assert.Equal("5.4.0", VersionNumber.BepInExPack(new Version(5, 4)).ToString());
        }
    }

    public class DependencyTests
    {
        [Fact]
        public void ParsesOwnersWithDashes()
        {
            Dependency d = Dependency.Parse("sinai-dev-UnityExplorer-4.8.2");
            Assert.Equal(("sinai-dev", "UnityExplorer", "4.8.2"), (d.Owner, d.Name, d.Version));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Name-1.0.0")]
        [InlineData("-Name-1.0.0")]
        [InlineData("Owner--1.0.0")]
        [InlineData("Owner-Name-")]
        public void RejectsAnythingElse(string text) => Assert.Null(Dependency.Parse(text));
    }

    public class PackageIndexTests
    {
        private static string Json(string name = "Mod", string url = "https://thunderstore.io/package/download/A/Mod/1.10.0/", string versions = null) =>
            "[{\"owner\":\"A\",\"name\":\"" + name + "\",\"is_deprecated\":false,\"categories\":[\"Mods\"],\"versions\":" + (versions ??
            "[{\"version_number\":\"1.9.0\",\"downloads\":5,\"file_size\":10,\"download_url\":\"" + url + "\"}," +
            "{\"version_number\":\"1.10.0\",\"downloads\":7,\"file_size\":20,\"description\":\"Hi\",\"date_created\":\"2026-12-22T08:14:41.695830Z\",\"dependencies\":[\"B-C-1.0.0\",\"junk\"],\"download_url\":\"" + url + "\"}]") + "}]";

        [Fact]
        public void TakesTheHighestVersionWhateverTheOrder()
        {
            Package p = Assert.Single(PackageIndex.Parse(Json()).Packages);
            Assert.Equal("1.10.0", p.Version);
            Assert.Equal(12, p.Downloads);
            Assert.Equal(20, p.FileSize);
            Assert.Equal(new DateTime(2026, 12, 22), p.Updated.Date);
            Assert.Equal("B-C", Assert.Single(p.Dependencies).FullName);
        }

        [Fact]
        public void SkipsInactiveVersions()
        {
            string v = "[{\"version_number\":\"2.0.0\",\"is_active\":false,\"file_size\":1,\"download_url\":\"https://thunderstore.io/x\"}]";
            Assert.Empty(PackageIndex.Parse(Json(versions: v)).Packages);
            Assert.Empty(PackageIndex.Parse(Json(versions: "[]")).Packages);
            Assert.Empty(PackageIndex.Parse(Json(versions: "null")).Packages);
        }

        [Theory]
        [InlineData("1.0.0-../../x")]
        [InlineData("1.0.0+a")]
        [InlineData("v1.0.0")]
        public void SkipsVersionsThatArentJustNumbers(string version) =>
            Assert.Empty(PackageIndex.Parse(Json(versions: "[{\"version_number\":\"" + version + "\",\"file_size\":1,\"download_url\":\"https://thunderstore.io/x\"}]")).Packages);

        [Theory]
        [InlineData("..")]
        [InlineData("a/b")]
        [InlineData("a b")]
        [InlineData("")]
        public void SkipsNamesThatArentSafeFolders(string name) => Assert.Empty(PackageIndex.Parse(Json(name)).Packages);

        [Theory]
        [InlineData("https://thunderstore.io/package/download/A/B/1.0.0/", true)]
        [InlineData("https://gcdn.thunderstore.io/live/x.zip", true)]
        [InlineData("http://thunderstore.io/x", false)]
        [InlineData("https://thunderstore.io.evil.com/x", false)]
        [InlineData("https://evilthunderstore.io/x", false)]
        [InlineData("https://thunderstore.io@evil.com/x", false)]
        [InlineData("https://thunderstore.io:8080/x", false)]
        [InlineData("file:///c:/x", false)]
        [InlineData(null, false)]
        public void OnlyThunderstoreOverHttps(string url, bool ok)
        {
            Assert.Equal(ok, PackageIndex.IsThunderstoreUrl(url));
            if (url != null) Assert.Equal(ok ? 1 : 0, PackageIndex.Parse(Json(url: url)).Packages.Count);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("<html>")]
        [InlineData("{}")]
        [InlineData("[{\"owner\":")]
        public void NotAListIsAnError(string json) => Assert.Throws<FormatException>(() => PackageIndex.Parse(json));

        [Fact]
        public void OneBadEntryDoesntLoseTheRest()
        {
            string json = "[{\"owner\":{},\"name\":[],\"versions\":[{\"version_number\":\"1.0.0\"}]},5," + Json().Substring(1);
            Assert.Single(PackageIndex.Parse(json).Packages);
        }
    }

    internal static class Make
    {
        public static readonly DateTime Cutoff = new DateTime(2026, 3, 20);

        public static Package Package(string fullName, string version = "1.0.0", params string[] needs)
        {
            int dash = fullName.LastIndexOf('-');
            return new Package
            {
                Owner = fullName.Substring(0, dash), Name = fullName.Substring(dash + 1), Version = version, FileSize = 1,
                DownloadUrl = "https://thunderstore.io/x", Updated = Cutoff.AddDays(1), Dependencies = needs.Select(Dependency.Parse).ToList()
            };
        }

        public static InstalledMod Mod(string key, Package package = null, string version = "1.0.0", bool enabled = true, bool here = false) => new InstalledMod
        {
            Key = key, Package = package, ManifestVersion = version, InstalledHere = here,
            Folders = { "plugins/" + key },
            Files = { new ModFile { Path = "plugins/" + key + "/M.dll", Active = enabled, HasOld = !enabled } },
            Plugins = { new PluginMeta { Guid = key, Name = key, Version = version } }
        };
    }

    public class CatalogueTests
    {
        private static Catalogue Over(params Package[] packages) => new Catalogue(new PackageIndex(packages), Make.Cutoff, new VersionNumber(5, 4, 2100));

        [Fact]
        public void HidesWhatIsntAMod()
        {
            Package deprecated = Make.Package("A-Old"); deprecated.Deprecated = true;
            Package nsfw = Make.Package("A-Nsfw"); nsfw.Nsfw = true;
            Package pack = Make.Package("A-Stuff"); pack.Categories.Add("Modpacks");
            foreach (Package p in new[] { deprecated, nsfw, pack, Make.Package("A-Big_ModPack"), Make.Package("ebkr-r2modman"),
                Make.Package("Kesomannen-GaleModManager"), Make.Package("BepInEx-BepInExPack_Peglin"), Make.Package(Catalogue.OwnPackage) })
            {
                Assert.Equal(Fit.Hidden, Over(p).FitOf(p));
            }
        }

        [Fact]
        public void CutoffDayCounts()
        {
            Package p = Make.Package("A-B");
            p.Updated = Make.Cutoff;
            Assert.Equal(Fit.Compatible, Over(p).FitOf(p));
            p.Updated = Make.Cutoff.AddSeconds(-1);
            Assert.Equal(Fit.Older, Over(p).FitOf(p));
        }

        [Fact]
        public void NeedsARunnableDependencyTree()
        {
            Package newer = Make.Package("A-Newer", "1.0.0", "BepInEx-BepInExPack-5.4.2305");
            Package same = Make.Package("A-Same", "1.0.0", "BepInEx-BepInExPack_Peglin-5.4.2100");
            Package needsNewer = Make.Package("A-Needs", "1.0.0", "A-Newer-1.0.0");
            Package orphan = Make.Package("A-Orphan", "1.0.0", "Gone-Gone-1.0.0");
            Catalogue c = Over(newer, same, needsNewer, orphan);
            Assert.Equal(Fit.Hidden, c.FitOf(newer));
            Assert.Equal(Fit.Compatible, c.FitOf(same));
            Assert.Equal(Fit.Hidden, c.FitOf(needsNewer));
            Assert.Equal(Fit.Hidden, c.FitOf(orphan));
        }

        [Fact]
        public void CircularDependenciesEnd()
        {
            Package a = Make.Package("A-A", "1.0.0", "A-B-1.0.0"), b = Make.Package("A-B", "1.0.0", "A-A-1.0.0");
            Assert.Equal(Fit.Compatible, Over(a, b).FitOf(a));
        }

        [Fact]
        public void EachOrder()
        {
            Package zed = Make.Package("PierreMarais-PeglinZed"), popular = Make.Package("Other-Alpha"), latest = Make.Package("Other-Mid");
            popular.Downloads = 100;
            latest.Updated = Make.Cutoff.AddDays(9);
            Catalogue c = Over(latest, popular, zed);
            string[] In(SortOrder order) => c.Browse("", order).Select(p => p.DisplayName).ToArray();
            Assert.Equal(new[] { "Mid", "Alpha", "Zed" }, In(SortOrder.Latest));
            Assert.Equal(new[] { "Alpha", "Mid", "Zed" }, In(SortOrder.Popular));
            Assert.Equal(new[] { "Alpha", "Mid", "Zed" }, In(SortOrder.Name));
        }

        [Fact]
        public void LeavesOutHiddenOnes()
        {
            Package a = Make.Package("Other-Alpha"), b = Make.Package("Other-Beta");
            Assert.Equal(new[] { b }, Over(a, b).Browse("", SortOrder.Name, p => p == a));
            Assert.Empty(Over(a, b).Browse("alpha", SortOrder.Name, p => p == a));
        }

        [Fact]
        public void SearchesButNeverOffersOlderMods()
        {
            Package old = Make.Package("A-Relic_Old"), stats = Make.Package("mrphlip-Relic_Stats");
            old.Updated = Make.Cutoff.AddYears(-1);
            stats.Description = "Counts things";
            Catalogue c = Over(old, stats, Make.Package("PierreMarais-PeglinMaxSpeed"));
            int Found(string search) => c.Browse(search, SortOrder.Name).Count;
            Assert.Equal(1, Found("  RELIC   counts "));
            Assert.Equal(1, Found("relic stats"));
            Assert.Equal(1, Found("max speed"));
            Assert.Equal(1, Found("PeglinMaxSpeed"));
            Assert.Equal(1, Found("pierre marais"));
            Assert.Equal(0, Found("relic nothing"));
            Assert.Equal(2, Found(null));
        }

        [Fact]
        public void GeneralToolsAreHiddenButStillUsable()
        {
            Package tool = Make.Package("Hamunii-AutoHookGenPatcher"), mod = Make.Package("A-B", "1.0.0", "Hamunii-AutoHookGenPatcher-1.0.0");
            Catalogue c = Over(tool, mod, Make.Package("CrowdControl-CrowdControl_Peglin"), Make.Package("sinai-dev-UnityExplorer"));
            Assert.Equal(new[] { mod }, c.Browse("", SortOrder.Name));
            Assert.Equal(new[] { tool, mod }, ChangePlanner.PlanInstall(mod, new PackageIndex(new[] { tool, mod }), new InstalledMod[0]).Download);
        }
    }

    public class NamesTests
    {
        [Theory]
        [InlineData("PierreMarais", "PeglinRelicRerolls", "Relic Rerolls")]
        [InlineData("PierreMarais", "PeglinEggAutoDiscard", "Egg Auto Discard")]
        [InlineData("PierreMarais", "PeglinFonts", "Fonts")]
        [InlineData("PierreMarais", "PeglinilgeP", "PeglinilgeP")]
        [InlineData("PierreMarais", "Peglin", "Peglin")]
        [InlineData("PierreMarais", "PeglinTomlinF1", "Tomlin F1")]
        [InlineData("discohatesme", "PeglinRNGSeeding", "PeglinRNGSeeding")]
        [InlineData("mrphlip", "Relic_Stats", "Relic Stats")]
        public void OnlyTheAuthorsOwnModsLosePeglin(string owner, string name, string shown) => Assert.Equal(shown, Names.Mod(owner, name));

        [Theory]
        [InlineData("PeglinRNGSeeding", "RNG Seeding")]
        [InlineData("PeglinBig_Mod", "Big Mod")]
        [InlineData("", "")]
        public void SplitsWords(string name, string shown) => Assert.Equal(shown, Names.WithoutPrefix(name));

        [Fact]
        public void OwnersAreAtMostFiftyLetters()
        {
            Assert.Equal("Pierre Marais", Names.Owner("PierreMarais"));
            Assert.Equal(new string('a', 50), Names.Owner(new string('a', 50)));
            Assert.Equal(new string('a', 47) + "...", Names.Owner(new string('a', 51)));
        }

        [Fact]
        public void AnUnlistedModLosesPeglinOnceTheListIsKnown()
        {
            InstalledMod mod = Make.Mod("PeglinBossRush");
            Assert.Equal("PeglinBossRush", mod.DisplayName);
            InstalledMods.Match(new[] { mod }, new PackageIndex(new Package[0]));
            Assert.Equal("Boss Rush", mod.DisplayName);
        }
    }

    public class RestartScriptTests
    {
        [Theory]
        [InlineData("-a", "-a")]
        [InlineData("", "\"\"")]
        [InlineData("a b", "\"a b\"")]
        [InlineData("a\"b", "\"a\\\"b\"")]
        [InlineData("c:\\x y\\", "\"c:\\x y\\\\\"")]
        [InlineData("c:\\x\\", "c:\\x\\")]
        public void QuotesArguments(string argument, string quoted) => Assert.Equal(quoted, RestartScript.Quote(new[] { argument }));

        [Fact]
        public void SeveralAndNone()
        {
            Assert.Equal("-x \"y z\"", RestartScript.Quote(new[] { "-x", "y z" }));
            Assert.Equal("", RestartScript.Quote(new string[0]));
        }

        [Fact]
        public void FitsInsideOneQuotedArgument() => Assert.DoesNotContain("\"", RestartScript.Text);

        [Fact]
        public void TheGameIsntHandedOldOutputHandles() => Assert.Contains("$s.UseShellExecute = $true", RestartScript.Text);

        [Fact]
        public void KnowsTheLoadersMarks()
        {
            Assert.True(RestartScript.IsLoaderMark("DOORSTOP_INITIALIZED"));
            Assert.False(RestartScript.IsLoaderMark("SteamAppId"));
        }
    }

    public class PngSizeTests
    {
        [Fact]
        public void ReadsTheHeaderOnly()
        {
            byte[] png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 1, 0, 0, 0, 0, 5 };
            Assert.True(PngSize.TryRead(png, out int w, out int h));
            Assert.Equal((256, 5), (w, h));
            png[20] = 0x80;
            Assert.False(PngSize.TryRead(png, out _, out _));
            Assert.False(PngSize.TryRead(new byte[23], out _, out _));
            Assert.False(PngSize.TryRead(new byte[24], out _, out _));
            Assert.False(PngSize.TryRead(null, out _, out _));
        }
    }

    public class ChangelogTitlesTests
    {
        private static readonly Package P = new Package { Released = { ["1.1.0"] = new DateTime(2026, 11, 21), ["1.0.1"] = new DateTime(2026, 11, 4) } };

        [Theory]
        [InlineData("1.1.0", "1.0.1", "1.1.0 - 21 Nov 2026 - new")]
        [InlineData("[1.0.1]", "1.0.1", "[1.0.1] - 4 Nov 2026 - you have this one")]
        [InlineData("1.0.1 (November)", "1.1.0", "1.0.1 (November)")]
        [InlineData("1.0.0", "1.1.0", "1.0.0")]
        [InlineData("1.1.0", null, "1.1.0 - 21 Nov 2026")]
        [InlineData("Features", "1.1.0", "Features")]
        [InlineData("Works with Peglin 2.0.19", "1.0.0", "Works with Peglin 2.0.19")]
        [InlineData("Version 1.0.1", "1.0.0", "Version 1.0.1 - new")]
        [InlineData("1.1.0", "unknown", "1.1.0 - 21 Nov 2026")]
        public void SaysWhatsNew(string heading, string installed, string expected) => Assert.Equal(expected, ChangelogTitles.For(heading, P, installed));

        [Fact]
        public void WorksWithoutAPackage() => Assert.Equal("1.1.0 - new", ChangelogTitles.For("1.1.0", null, "1.0.0"));
    }

    public class SettingRulesTests
    {
        private enum Plain { One, Two }

        [Flags]
        private enum Several { None = 0, A = 1, B = 2 }

        private enum KeyCode { None }

        [Fact]
        public void EachTypeHasItsControl()
        {
            Assert.Equal(SettingKind.Switch, SettingRules.KindOf(typeof(bool), false, true));
            Assert.Equal(SettingKind.Number, SettingRules.KindOf(typeof(float), false, 1f));
            Assert.Equal(SettingKind.Choice, SettingRules.KindOf(typeof(int), true, 1));
            Assert.Equal(SettingKind.Choice, SettingRules.KindOf(typeof(Plain), false, Plain.One));
            Assert.Equal(SettingKind.Other, SettingRules.KindOf(typeof(Several), false, Several.A));
            Assert.Equal(SettingKind.Key, SettingRules.KindOf(typeof(KeyCode), true, KeyCode.None));
            Assert.Equal(SettingKind.Text, SettingRules.KindOf(typeof(string), false, null));
            Assert.Equal(SettingKind.Other, SettingRules.KindOf(typeof(string), false, "a\nb"));
            Assert.Equal(SettingKind.Other, SettingRules.KindOf(typeof(long), false, 1L));
        }

        [Theory]
        [InlineData("0,5", 0.5f)]
        [InlineData(" 1.25 ", 1.25f)]
        [InlineData("9", 2f)]
        [InlineData("-3", 0f)]
        [InlineData("1e999", null)]
        [InlineData("NaN", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        [InlineData("fast", null)]
        public void ReadsDecimals(string typed, object expected) => Assert.Equal(expected, SettingRules.Read(typed, typeof(float), 0, 2));

        [Theory]
        [InlineData("1,000", 1000)]
        [InlineData("1.5", null)]
        [InlineData("99999999999", int.MaxValue)]
        [InlineData("-7", -7)]
        public void ReadsWholeNumbers(string typed, object expected) => Assert.Equal(expected, SettingRules.Read(typed, typeof(int), null, null));

        [Fact]
        public void StaysInsideTheTypeAndTheLimits()
        {
            Assert.Equal((byte)0, SettingRules.Read("-1", typeof(byte), null, null));
            Assert.Equal(100, SettingRules.Step(100, 1, 20, 0, 100));
            Assert.Equal(0, SettingRules.Step(0, -1, 20, 0, 100));
            Assert.Equal(int.MaxValue, SettingRules.Step(int.MaxValue, 1, 0, null, null));
        }

        [Theory]
        [InlineData(1f, 1f, 0.5, 2.0, 0.05)]
        [InlineData(0f, 0f, -500.0, 500.0, 20)]
        [InlineData(0f, 0.5f, null, null, 0.1)]
        [InlineData(0f, 0.04f, null, null, 0.01)]
        [InlineData(0f, 1f, null, null, 0.1)]
        [InlineData(0f, 0f, null, null, 0.1)]
        [InlineData(0f, 3f, 0.0, 1e30, 1)]
        public void StepsSuitTheSetting(float value, float defaultValue, double? min, double? max, double step)
        {
            Assert.Equal(step, SettingRules.StepSize(typeof(float), defaultValue, min, max), 9);
            Assert.Equal((float)(value + step), Assert.IsType<float>(SettingRules.Step(value, 1, defaultValue, min, max)), 5);
        }

        [Fact]
        public void WholeStepsAreOneUnlessTheRangeIsBig()
        {
            Assert.Equal(1, SettingRules.StepSize(typeof(int), 21, 0, 100));
            Assert.Equal(10, SettingRules.StepSize(typeof(int), 55, 0, 1000));
            Assert.Equal(1, SettingRules.StepSize(typeof(int), 0, null, null));
        }

        [Fact]
        public void UpThenDownComesBackWithoutDrifting()
        {
            object value = 0.04f;
            for (int i = 0; i < 50; i++) value = SettingRules.Step(value, 1, 0.04f, null, null);
            Assert.Equal("0.54", SettingRules.Show(value));
            for (int i = 0; i < 50; i++) value = SettingRules.Step(value, -1, 0.04f, null, null);
            Assert.Equal(0.04f, value);
        }

        [Fact]
        public void AnOddValueStepsToARoundOne()
        {
            Assert.Equal(0.55f, SettingRules.Step(0.53f, 1, 1f, 0.5, 2));
            Assert.Equal(0.5f, SettingRules.Step(0.53f, -1, 1f, 0.5, 2));
        }

        [Fact]
        public void ChoicesGoRound()
        {
            object[] choices = { "a", "b", "c" };
            Assert.Equal("a", SettingRules.Next(choices, "c", 1));
            Assert.Equal("c", SettingRules.Next(choices, "a", -1));
            Assert.Equal("a", SettingRules.Next(choices, "gone", -1));
        }

        [Fact]
        public void ShowsNumbersTheSameEverywhere()
        {
            var before = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.Equal("0.5", SettingRules.Show(0.5f));
                Assert.Equal(0.5f, SettingRules.Read("0.5", typeof(float), null, null));
                Assert.Equal("", SettingRules.Show(null));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = before;
            }
        }

        [Theory]
        [InlineData("ShowBombChest", "Show Bomb Chest")]
        [InlineData("Toggle GUI Key", "Toggle GUI Key")]
        [InlineData("OffsetX", "Offset X")]
        [InlineData("UI_Scale", "UI Scale")]
        public void NamesAreReadable(string key, string expected) => Assert.Equal(expected, Names.SplitWords(key));

        [Fact]
        public void KnowsWhatIsInOptions()
        {
            Assert.True(SettingRules.IsInOptions("PeglinFonts", "FontWeight"));
            Assert.False(SettingRules.IsInOptions("PeglinFonts", "CycleFontKey") || SettingRules.IsInOptions("Other", "Font"));
        }
    }

    public class PaperMapTests
    {
        private static string Draw(string picture, int size, int start, int end) =>
            string.Concat(Enumerable.Range(0, size).Select(i => picture[PaperMap.Source(i, size, picture.Length, start, end)]));

        [Theory]
        [InlineData("<abc>", 5, "<abc>")]
        [InlineData("<abc>", 11, "<abccbaabc>")]
        [InlineData("<abc>", 3, "<a>")]
        [InlineData("<abc>", 2, "<>")]
        [InlineData("<abc>", 1, ">")]
        [InlineData("<>", 5, "<>>>>")]
        public void RepeatsTheMiddleAndKeepsTheEnds(string picture, int size, string expected)
        {
            if (picture == "<>") Assert.All(Enumerable.Range(0, size), i => Assert.InRange(PaperMap.Source(i, size, 2, 1, 1), 0, 1));
            else Assert.Equal(expected, Draw(picture, size, 1, 1));
        }

        [Fact]
        public void NeverLeavesThePicture()
        {
            foreach (int size in Enumerable.Range(1, 700)) Assert.All(Enumerable.Range(0, size), i => Assert.InRange(PaperMap.Source(i, size, 112, 12, 12), 0, 111));
        }
    }

    public class OddTextTests
    {
        [Theory]
        [InlineData(null, "")]
        [InlineData(" \n\t ", "")]
        [InlineData("a\r\n\tb\u0000 c ", "a b c")]
        public void OneLine(string text, string expected) => Assert.Equal(expected, Names.OneLine(text));

        [Fact]
        public void EndlessTextIsCut()
        {
            Assert.Equal(new string('a', 7) + "...", Names.OneLine(new string('a', 5000), 10));
            Assert.Equal(new string('a', 10), Names.OneLine(new string('a', 10), 10));
        }

        [Fact]
        public void LongListsAreCounted()
        {
            Assert.Equal("a, b", Names.List(new[] { "a", "b" }, 2));
            Assert.Equal("a, b and 2 more", Names.List(new[] { "a", "b", "c", "d" }, 2));
            Assert.Equal("", Names.List(new string[0]));
        }
    }

    public class MotionTests
    {
        private static void Run(Fold fold, float seconds)
        {
            for (float t = 0; t < seconds; t += 0.01f) fold.Step(0.01f);
        }

        [Fact]
        public void TakesThreeTenthsOfASecondHoweverSlowTheFrames()
        {
            var smooth = new Motion();
            for (int i = 0; i < 29; i++) smooth.Step(0.01f);
            Assert.False(smooth.Done);
            smooth.Step(0.011f);
            Assert.True(smooth.Done);
            Assert.Equal(1, smooth.Progress);

            var stalled = new Motion();
            stalled.Step(5);
            stalled.Step(-1);
            Assert.InRange(stalled.Progress, 0.01f, 0.5f);
        }

        [Fact]
        public void OpensFromNothingAndClosesAgain()
        {
            var fold = new Fold();
            fold.Resize(400, 800);
            Assert.Equal((0f, 400f, true), (fold.Shown, fold.Lift, fold.Moving));
            Run(fold, 0.1f);
            Assert.InRange(fold.Shown, 1, 399);
            Assert.Equal(400, fold.Shown + fold.Lift, 1);
            Run(fold, 0.3f);
            Assert.Equal((400f, 0f, false), (fold.Shown, fold.Lift, fold.Moving));
            fold.Close();
            Assert.Equal((400f, 0f), (fold.Shown, fold.Lift));
            Run(fold, 0.4f);
            Assert.Equal((0f, 400f, false), (fold.Shown, fold.Lift, fold.Moving));
        }

        [Fact]
        public void OnlyWhatFitsOnScreenIsAnimated()
        {
            var fold = new Fold();
            fold.Resize(9000, 800);
            Run(fold, 0.2f);
            Assert.InRange(fold.Shown, 1, 800);
            Run(fold, 0.2f);
            Assert.Equal(9000, fold.Shown);
            fold.Close();
            Assert.Equal(800, fold.Shown);
        }

        [Fact]
        public void ArrivingTextGrowsItFromWhereItIs()
        {
            var fold = new Fold();
            fold.Resize(200, 800);
            Run(fold, 0.4f);
            fold.Resize(200, 800);
            Assert.False(fold.Moving);
            fold.Resize(600, 800);
            Assert.Equal((200f, 0f, true), (fold.Shown, fold.Lift, fold.Moving));
            Run(fold, 0.4f);
            Assert.Equal(600, fold.Shown);
            fold.Resize(100, 800);
            Assert.Equal(100, fold.Shown);
        }

        [Fact]
        public void CanTurnBackPartWay()
        {
            var fold = new Fold();
            fold.Resize(400, 800);
            Run(fold, 0.1f);
            float shown = fold.Shown;
            fold.Close();
            Assert.Equal(shown, fold.Shown, 1);
            Run(fold, 0.05f);
            shown = fold.Shown;
            fold.Resize(500, 800);
            Assert.True(fold.Closing);
            fold.Reopen();
            Run(fold, 0.4f);
            Assert.Equal((500f, 0f), (fold.Shown, fold.Lift));
        }
    }

    public class ReleasedTests
    {
        [Fact]
        public void FindsAVersionsOwnDate()
        {
            var p = new Package { Released = { ["1.0.0"] = new DateTime(2026, 1, 1), ["1.1.0"] = new DateTime(2026, 2, 2), ["1.2.0"] = DateTime.MinValue } };
            Assert.Equal(new DateTime(2026, 1, 1), p.ReleasedOn("1.0.0.0"));
            Assert.Null(p.ReleasedOn("1.2.0"));
            Assert.Null(p.ReleasedOn("9.0.0"));
            Assert.Null(p.ReleasedOn(null));
            Assert.Null(p.ReleasedOn("dev"));
        }
    }

    public class InstalledListTests
    {
        [Fact]
        public void UpdatesThenInstalledThenIncompatible()
        {
            InstalledMod b = Make.Mod("b"), a = Make.Mod("A"), broken = Make.Mod("broken"), brokenWithUpdate = Make.Mod("fixable");
            a.Missing = new List<string>();
            broken.Missing = brokenWithUpdate.Missing = new List<string> { "Gone" };
            var sections = InstalledList.Split(new[] { broken, b, a, brokenWithUpdate }, "", m => m == brokenWithUpdate);
            Assert.Equal(new[] { Section.UpdatesReady, Section.Installed, Section.NoLongerCompatible }, sections.Select(s => s.Key));
            Assert.Equal(new[] { brokenWithUpdate }, sections[0].Value);
            Assert.Equal(new[] { a, b }, sections[1].Value);
            Assert.Equal(new[] { broken }, sections[2].Value);
        }

        [Fact]
        public void ModsThatArentOnThunderstoreAreLocal()
        {
            InstalledMod listed = Make.Mod("listed"), local = Make.Mod("local"), brokenLocal = Make.Mod("old");
            local.Unlisted = brokenLocal.Unlisted = true;
            brokenLocal.Missing = new List<string> { "Gone" };
            var sections = InstalledList.Split(new[] { brokenLocal, local, listed }, "", m => false);
            Assert.Equal(new[] { Section.Installed, Section.Local, Section.NoLongerCompatible }, sections.Select(s => s.Key));
            Assert.Equal(new[] { listed, local, brokenLocal }, sections.SelectMany(s => s.Value));
        }

        [Fact]
        public void EmptySectionsAreLeftOutAndSearchApplies()
        {
            Assert.Empty(InstalledList.Split(new InstalledMod[0], null, m => false));
            var found = InstalledList.Split(new[] { Make.Mod("One"), Make.Mod("Two") }, "tw", m => false);
            Assert.Equal("Two", Assert.Single(Assert.Single(found).Value).Key);
        }
    }

    public class FlameTests
    {
        [Fact]
        public void MovesSmoothlyBetweenDimAndBright()
        {
            float[] glow = Enumerable.Range(0, 60 * 60).Select(i => Flame.Glow(i / 60f)).ToArray();
            Assert.All(glow, g => Assert.InRange(g, 0f, 1f));
            Assert.True(glow.Min() < 0.15f && glow.Max() > 0.85f);
            Assert.All(glow.Zip(glow.Skip(1), (a, b) => Math.Abs(a - b)), step => Assert.True(step < 0.08f));
        }
    }

    public class RowTextTests
    {
        [Theory]
        [InlineData(144, 35, 9, 37, 50)] // spread evenly
        [InlineData(144, 35, 9, 30, 42)] // no further apart than reads well
        [InlineData(144, 60, 14, 45, 45)] // a big font keeps its own spacing
        [InlineData(0, 0, 0, 37, 37)]
        public void SpacesLinesEvenly(float height, float name, float below, float natural, float expected) =>
            Assert.Equal(expected, RowText.LinePitch(height, name, below, natural), 1);
    }

    public class PagingTests
    {
        [Theory]
        [InlineData(100, 300, 0, 800, true, null)] // all in view
        [InlineData(100, 300, 0, 800, false, null)]
        [InlineData(0, 2000, 0, 800, true, 560f)]
        [InlineData(0, 2000, 1000, 800, true, 1200f)] // stops at its end
        [InlineData(0, 2000, 1200, 800, true, null)]
        [InlineData(100, 2000, 1200, 800, false, 640f)]
        [InlineData(100, 2000, 300, 800, false, 100f)] // stops at its start
        [InlineData(100, 2000, 100, 800, false, null)]
        public void GoesThroughLongText(float top, float bottom, float scroll, float view, bool down, float? expected)
        {
            float? next = Paging.Next(top, bottom, scroll, view, down);
            Assert.Equal(expected.HasValue, next.HasValue);
            if (expected.HasValue) Assert.Equal(expected.Value, next.Value, 1);
        }

        [Fact]
        public void AlwaysGetsToTheEndBothWays()
        {
            float y = 0;
            int presses = 0;
            for (float? next; (next = Paging.Next(50, 5000, y, 780, true)) != null && presses < 100; presses++) y = next.Value;
            Assert.Equal(4220, y, 1);
            for (float? next; (next = Paging.Next(50, 5000, y, 780, false)) != null && presses < 100; presses++) y = next.Value;
            Assert.Equal(50, y, 1);
            Assert.True(presses < 30);
        }
    }

    public class BulkChangeTests
    {
        [Theory]
        [InlineData(true, false, true)]
        [InlineData(true, true, false)]
        [InlineData(false, false, true)]
        [InlineData(false, true, false)]
        public void AnUpdateDecidesWhetherAModRuns(bool enabled, bool bringsOff, bool runs) =>
            Assert.Equal(runs, BulkChange.WillRun(Make.Mod("M", enabled: enabled), new Change { Kind = ChangeKind.Update, BringsOff = bringsOff }));

        private static string Affected(ChangeKind kind, Dictionary<string, ChangeKind> pending = null)
        {
            InstalledMod self = Make.Mod("Self");
            self.IsSelf = true;
            return string.Join(",", BulkChange.Affected(kind, new[] { Make.Mod("On"), Make.Mod("Off", enabled: false), self },
                m => pending != null && pending.TryGetValue(m.Key, out ChangeKind k) ? new Change { Kind = k } : null, new InstalledMod[0]).Select(m => m.Key));
        }

        [Theory]
        [InlineData(ChangeKind.Enable, "Off")]
        [InlineData(ChangeKind.Disable, "On")]
        [InlineData(ChangeKind.Uninstall, "On,Off")]
        public void OnlyWhatItWouldChange(ChangeKind kind, string expected) => Assert.Equal(expected, Affected(kind));

        [Fact]
        public void WaitingChangesCount()
        {
            var swapped = new Dictionary<string, ChangeKind> { ["On"] = ChangeKind.Disable, ["Off"] = ChangeKind.Enable };
            Assert.Equal("On", Affected(ChangeKind.Enable, swapped));
            Assert.Equal("Off", Affected(ChangeKind.Disable, swapped));
            Assert.Equal("On,Off", Affected(ChangeKind.Uninstall, swapped));
        }

        [Theory]
        [InlineData(ChangeKind.Enable)]
        [InlineData(ChangeKind.Disable)]
        [InlineData(ChangeKind.Uninstall)]
        public void OnesBeingRemovedAreLeftAlone(ChangeKind kind) =>
            Assert.Equal("", Affected(kind, new Dictionary<string, ChangeKind> { ["On"] = ChangeKind.Uninstall, ["Off"] = ChangeKind.Uninstall }));
    }

    public class FilesAreCurrentTests
    {
        [Theory]
        [InlineData("1.2.0", "1.2.0", true)]
        [InlineData("1.3.0", "1.2.0", true)] // a version not released yet
        [InlineData("1.0.0", "1.2.0", false)] // only the DLL was replaced
        [InlineData(null, "1.2.0", false)]
        [InlineData("odd", "1.2.0", false)]
        [InlineData(null, null, true)] // not on Thunderstore, so they're all there is
        public void OldFilesAreNoticed(string manifest, string listed, bool expected) =>
            Assert.Equal(expected, new InstalledMod { Key = "A-B", ManifestVersion = manifest, Package = listed == null ? null : new Package { Owner = "A", Name = "B", Version = listed } }.FilesAreCurrent);
    }

    public class MarkdownTests
    {
        private static string Text(string markdown) => string.Join("|", Markdown.Parse(markdown).Select(b => b.Text));

        [Theory]
        [InlineData("**Bold** and *soft* and _soft_ and `code`", "Bold and soft and soft and code")]
        [InlineData("[a link](https://x.y) and <https://z.w>", "a link and https://z.w")]
        [InlineData("![picture](https://x.y/a.png)", "")]
        [InlineData("<img src=\"https://x.y/a.png\"> after", "after")]
        [InlineData("[![badge](https://a)](https://b)", "")]
        [InlineData("<b>hi</b> &amp; 5 < 6", "hi & 5 < 6")]
        [InlineData("PEGLIN_MOD_NAME and 2 * 3 * 4", "PEGLIN_MOD_NAME and 2 * 3 * 4")]
        [InlineData("one\ntwo\n\nthree", "one two|three")]
        [InlineData("<!-- hidden\nstill --> shown", "shown")]
        [InlineData("a\n\n---\n\nb", "a|b")]
        [InlineData("| A | B |\n|---|---|\n| 1 | 2 |", "A - B|1 - 2")]
        [InlineData("- one\n  more\n* two\n3. three", "- one more|- two|3. three")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void ToPlainText(string markdown, string expected) => Assert.Equal(expected, Text(markdown));

        [Fact]
        public void KeepsStructure()
        {
            List<Block> b = Markdown.Parse("# Title #\r\ntext\r\n## Sub\r\n- a\r\n  - b\r\n```\r\n# not a heading\r\n  x\r\n```\r\nend");
            Assert.Equal(new[] { BlockKind.Heading, BlockKind.Text, BlockKind.Heading, BlockKind.Bullet, BlockKind.Bullet, BlockKind.Code, BlockKind.Text }, b.Select(x => x.Kind));
            Assert.Equal(new[] { 1, 0, 2, 0, 1, 0, 0 }, b.Select(x => x.Level));
            Assert.Equal("Title", b[0].Text);
            Assert.Equal("# not a heading\n  x", b[5].Text);
        }

        [Fact]
        public void HugeOrHostileTextStaysManageable()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.Equal(Markdown.MaxBlocks, Markdown.Parse(string.Concat(Enumerable.Repeat("- x\n", 5000))).Count);
            foreach (string s in new[] { "[", "*", "_a", "<a ", "![", "- ", "**a" })
            {
                Assert.All(Markdown.Parse(string.Concat(Enumerable.Repeat(s, 60000))), b => Assert.True(b.Text.Length <= 2003));
            }
            Assert.True(watch.Elapsed.TotalSeconds < 15);
        }
    }

    public class OwnReleaseTests
    {
        private static string Json(string tag = "v1.2.0", string file = "PierreMarais-PeglinModHub-1.2.0.zip", string size = "123") =>
            $"{{\"tag_name\":\"{tag}\",\"published_at\":\"2026-12-25T10:00:00Z\",\"assets\":[{{\"name\":\"notes.txt\",\"size\":5}},{{\"name\":\"{file}\",\"size\":{size},\"download_count\":7,\"browser_download_url\":\"https://evil.com/x.zip\"}}]}}";

        [Fact]
        public void ReadsTheLatestRelease()
        {
            Package p = OwnRelease.Parse(Json());
            Assert.Equal(Catalogue.OwnPackage, p.FullName);
            Assert.Equal("1.2.0", p.Version);
            Assert.Equal(123, p.FileSize);
            Assert.Equal(7, p.Downloads);
            Assert.Equal(new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc), p.ReleasedOn("1.2.0"));
            // Never wherever the answer says.
            Assert.Equal("https://github.com/PierreMaraisZA/PeglinModHub/releases/download/v1.2.0/PierreMarais-PeglinModHub-1.2.0.zip", p.DownloadUrl);
            Assert.Equal("https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/v1.2.0/icon.png", p.IconUrl);
            Assert.NotNull(PictureFile.Address(p.IconUrl));
            Assert.True(OwnRelease.IsOwnPage(p.PageUrl));
        }

        [Fact]
        public void NothingUsableIsNull()
        {
            Assert.All(new[]
            {
                null, "", "[]", "{}", "{", "<html>", "{\"tag_name\":5}", "{\"tag_name\":\"v1.2.0\"}", "{\"tag_name\":\"v1.2.0\",\"assets\":7}",
                Json(tag: "1.2.0"), Json(tag: "v"), Json(tag: "v1.2.0-beta"), Json(tag: "v../../x"),
                Json(file: "PierreMarais-PeglinModHub-1.1.0.zip"), Json(size: "0"), Json(size: "-1"), Json(size: "\"x\""), Json(size: "99999999999999999999")
            }, json => Assert.Null(OwnRelease.Parse(json)));
        }

        [Fact]
        public void IsOfferedAsAnUpdateButNotInBrowse()
        {
            var index = new PackageIndex(new Package[0]);
            var self = new InstalledMod { Key = Catalogue.OwnPackage, IsSelf = true, ManifestVersion = "1.1.0" };
            InstalledMods.Match(new[] { self }, index);
            Assert.Null(self.Package);
            Assert.False(self.Unlisted);

            index.Add(OwnRelease.Parse(Json()));
            InstalledMods.Match(new[] { self }, index);
            Assert.True(VersionNumber.IsNewer(self.Package.Version, "1.1.0"));
            var catalogue = new Catalogue(index, DateTime.MinValue, default);
            Assert.True(catalogue.CanRun(self.Package));
            Assert.Empty(catalogue.Browse("", SortOrder.Name));
        }

        [Theory]
        [InlineData("https://release-assets.githubusercontent.com/a?b=c", true)]
        [InlineData("https://objects.githubusercontent.com/a", true)]
        [InlineData("https://github.com/PierreMaraisZA/PeglinModHub", false)]
        [InlineData("https://evilgithubusercontent.com/a", false)]
        [InlineData("https://x.githubusercontent.com.evil.com/a", false)]
        [InlineData("http://objects.githubusercontent.com/a", false)]
        [InlineData(null, false)]
        public void KnowsGitHubsFileServers(string url, bool ok) => Assert.Equal(ok, OwnRelease.IsDownload(url));
    }

    public class LinkTests
    {
        private const string Fonts = "https://thunderstore.io/c/peglin/p/PierreMarais/PeglinFonts/";

        /// <summary>The text with each link as {text>address}.</summary>
        private static string Show(string markdown) => string.Join("|", Markdown.Parse(markdown).Select(b =>
        {
            string text = b.Text;
            foreach (TextLink l in Enumerable.Reverse(b.Links)) text = text.Substring(0, l.Start) + "{" + text.Substring(l.Start, l.Length) + ">" + l.Address + "}" + text.Substring(l.Start + l.Length);
            return text;
        }));

        [Theory]
        [InlineData("- **[Fonts](" + Fonts + ")** - a *nice* mod", "- {Fonts>" + Fonts + "} - a nice mod")]
        [InlineData("*see* [**A**  `b`](" + Fonts + " \"title\") &amp; [Ko-fi](https://ko-fi.com/x).", "see {A b>" + Fonts + "} & {Ko-fi>https://ko-fi.com/x}.")]
        [InlineData("### [Coffee ☕](https://ko-fi.com/x)", "{Coffee ☕>https://ko-fi.com/x}")]
        [InlineData("<" + Fonts + ">", "{" + Fonts + ">" + Fonts + "}")]
        [InlineData("Go to " + Fonts + ".", "Go to {" + Fonts + ">" + Fonts + "}.")]
        [InlineData("[" + Fonts + "](" + Fonts + ")", "{" + Fonts + ">" + Fonts + "}")]
        [InlineData("[other](https://x.y) then [Fonts](" + Fonts + ")", "other then {Fonts>" + Fonts + "}")]
        [InlineData("[](" + Fonts + ") text", "text")]
        [InlineData("\uE000odd\uE001 [Fonts](" + Fonts + ")", "odd {Fonts>" + Fonts + "}")]
        [InlineData("```\n[Fonts](" + Fonts + ")\n```", "[Fonts](" + Fonts + ")")]
        public void FoundInReadmes(string markdown, string expected) => Assert.Equal(expected, Show(markdown));

        [Fact]
        public void OnesCutOffAreDropped()
        {
            Block block = Assert.Single(Markdown.Parse("[a](" + Fonts + ") " + new string('x', 1990) + " [late one](" + Fonts + ")"));
            Assert.Equal(0, Assert.Single(block.Links).Start);
        }

        [Theory]
        [InlineData(Fonts, true)]
        [InlineData("https://old.thunderstore.io/c/peglin/", true)]
        [InlineData("https://ko-fi.com/x", true)]
        [InlineData("https://www.ko-fi.com/x", true)]
        [InlineData("http://ko-fi.com/x", false)]
        [InlineData("https://github.com/PierreMaraisZA/PeglinModHub", true)]
        [InlineData("https://github.com/PierreMaraisZAevil/PeglinModHub", false)]
        [InlineData("https://github.com/someone/else", false)]
        [InlineData("https://github.com.evil.com/PierreMaraisZA/PeglinModHub", false)]
        [InlineData("https://ko-fi.com.evil.com/x", false)]
        [InlineData("https://evil@ko-fi.com/x", false)]
        [InlineData("https://notko-fi.com/x", false)]
        [InlineData("file:///C:/Windows/notepad.exe", false)]
        [InlineData("#section", false)]
        [InlineData(null, false)]
        public void OnlyThunderstoreKofiAndOwnGitHub(string url, bool allowed) => Assert.Equal(allowed, PageLink.Address(url) != null);

        [Theory]
        [InlineData(Fonts, "PierreMarais-PeglinFonts")]
        [InlineData("https://old.thunderstore.io/c/peglin/p/PierreMarais/PeglinFonts", "PierreMarais-PeglinFonts")]
        [InlineData("https://thunderstore.io/package/sinai-dev/UnityExplorer/4.9.0/?a=b#c", "sinai-dev-UnityExplorer")]
        [InlineData("https://thunderstore.io/c/peglin/p/PierreMarais/", null)]
        [InlineData("https://thunderstore.io/c/peglin/", null)]
        [InlineData("https://thunderstore.io/", null)]
        [InlineData("https://thunderstore.io/package/a%20b/c/", null)]
        [InlineData("https://ko-fi.com/package/A/B", null)]
        [InlineData("https://github.com/PierreMaraisZA/PeglinFonts", "PierreMarais-PeglinFonts")]
        [InlineData("https://github.com/PierreMaraisZA/PeglinFonts/releases/latest", "PierreMarais-PeglinFonts")]
        [InlineData("https://github.com/PierreMaraisZA/", null)]
        [InlineData("https://github.com/someone/PeglinFonts", null)]
        [InlineData(null, null)]
        public void KnowsAModsPage(string address, string expected) => Assert.Equal(expected, PageLink.Mod(address));
    }

    public class PictureTests
    {
        private const string Raw = "https://raw.githubusercontent.com/o/r/main/";

        private static string Show(string markdown) =>
            string.Join("|", Markdown.Parse(markdown).Select(b => b.Kind == BlockKind.Picture ? "[" + b.Address.Replace(Raw, "") + "]" : b.Text));

        [Theory]
        [InlineData("![a](" + Raw + "a.png)", "[a.png]")]
        [InlineData("![a](" + Raw + "a.png \"title\")", "[a.png]")]
        [InlineData("before ![a](" + Raw + "a.png) after", "before|[a.png]|after")]
        [InlineData("[![a](" + Raw + "a.png)](https://x.y)", "[a.png]")]
        [InlineData("- ![a](" + Raw + "a.png)", "[a.png]")]
        [InlineData("<p align=\"center\"><IMG width=\"4\" src='" + Raw + "a.gif' alt=\"b\"/></p>", "[a.gif]")]
        [InlineData("| ![a](" + Raw + "a.png) | ![b](" + Raw + "b.png) |", "[a.png]|[b.png]")]
        [InlineData("![badge](https://img.shields.io/a) text", "text")]
        [InlineData("```\n![a](" + Raw + "a.png)\n```", "![a](" + Raw + "a.png)")]
        public void FoundInReadmes(string markdown, string expected) => Assert.Equal(expected, Show(markdown));

        [Fact]
        public void NotTooMany() =>
            Assert.Equal(Markdown.MaxPictures, Markdown.Parse(string.Concat(Enumerable.Repeat("![a](" + Raw + "a.png)\n\n", 60))).Count(b => b.Kind == BlockKind.Picture));

        [Theory]
        [InlineData(Raw + "a.png", Raw + "a.png")]
        [InlineData("https://github.com/o/r/blob/main/a/b.png?raw=true", Raw + "a/b.png")]
        [InlineData("https://github.com/o/r/raw/main/b.png", Raw + "b.png")]
        [InlineData("https://gcdn.thunderstore.io/a.png", "https://gcdn.thunderstore.io/a.png")]
        [InlineData("https://github.com/o/r", null)]
        [InlineData("http://raw.githubusercontent.com/a.png", null)]
        [InlineData("https://raw.githubusercontent.com.evil.com/a.png", null)]
        [InlineData("https://raw.githubusercontent.com@evil.com/a.png", null)]
        [InlineData("https://raw.githubusercontent.com:99/a.png", null)]
        [InlineData("media/a.png", null)]
        [InlineData("file:///c:/a.png", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void OnlyFromThunderstoreAndGitHub(string url, string expected) => Assert.Equal(expected, PictureFile.Address(url));

        [Fact]
        public void KnowsWhatAFileIs()
        {
            byte[] jpg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xC2, 0, 11, 8, 0, 100, 1, 0, 3, 0, 0 };
            Assert.Equal(PictureKind.Still, PictureFile.Read(jpg, out int w, out int h));
            Assert.Equal((256, 100), (w, h));
            Assert.Equal(PictureKind.Unknown, PictureFile.Read(jpg.Take(12).ToArray(), out _, out _));
            Assert.Equal(PictureKind.Moving, PictureFile.Read(GifTests.File(2, 1, GifTests.Frame(0, 0, 2, 1, 0, -1, 0, 1)), out w, out h));
            Assert.Equal((2, 1), (w, h));
            Assert.Equal(PictureKind.Unknown, PictureFile.Read(System.Text.Encoding.ASCII.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'>"), out _, out _));
            Assert.Equal(PictureKind.Unknown, PictureFile.Read(null, out _, out _));
        }

        [Fact]
        public void FitsWithoutBlowingUpSmallOnes()
        {
            Assert.Equal(0.5f, PictureFile.Scale(2000, 100, 1000, 600, 2));
            Assert.Equal(0.5f, PictureFile.Scale(100, 1200, 1000, 600, 2));
            Assert.Equal(2, PictureFile.Scale(10, 10, 1000, 600, 2));
        }
    }

    public class GifTests
    {
        /// <summary>A GIF with four colours: 0 black, 1 red, 2 green, 3 blue.</summary>
        internal static byte[] File(int width, int height, params byte[][] frames) =>
            new byte[] { 71, 73, 70, 56, 57, 97, (byte)width, 0, (byte)height, 0, 0x81, 0, 0, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255 }
                .Concat(frames.SelectMany(f => f)).Concat(new byte[] { 0x3B }).ToArray();

        internal static byte[] Frame(int x, int y, int width, int height, int disposal, int clear, int interlaced, params int[] pixels)
        {
            // Three-bit codes, starting afresh before every pixel so that the codes never grow.
            var bits = new List<int>();
            foreach (int code in pixels.SelectMany(p => new[] { 4, p }).Concat(new[] { 5 })) for (int b = 0; b < 3; b++) bits.Add(code >> b & 1);
            byte[] packed = Enumerable.Range(0, (bits.Count + 7) / 8).Select(i => (byte)Enumerable.Range(0, 8).Sum(b => i * 8 + b < bits.Count ? bits[i * 8 + b] << b : 0)).ToArray();
            return new byte[] { 0x21, 0xF9, 4, (byte)(disposal << 2 | (clear >= 0 ? 1 : 0)), 5, 0, (byte)Math.Max(0, clear), 0, 0x2C, (byte)x, 0, (byte)y, 0, (byte)width, 0, (byte)height, 0, (byte)(interlaced << 6), 2, (byte)packed.Length }
                .Concat(packed).Concat(new byte[] { 0 }).ToArray();
        }

        /// <summary>The picture as letters, top row first; a dot is see-through.</summary>
        private static string Draw(Gif gif)
        {
            var rows = new List<string>();
            for (int y = gif.Height - 1; y >= 0; y--)
            {
                rows.Add(string.Concat(Enumerable.Range(0, gif.Width).Select(x =>
                {
                    int i = (y * gif.Width + x) * 4;
                    return gif.Pixels[i + 3] == 0 ? "." : gif.Pixels[i] == 255 ? "R" : gif.Pixels[i + 1] == 255 ? "G" : gif.Pixels[i + 2] == 255 ? "B" : "K";
                })));
            }
            return string.Join("/", rows);
        }

        [Fact]
        public void PlaysAndStartsAgain()
        {
            Gif gif = Gif.Open(File(2, 2, Frame(0, 0, 2, 2, 1, -1, 0, 1, 2, 3, 0), Frame(1, 1, 1, 1, 1, -1, 0, 1)));
            Assert.Equal(0.05f, gif.Next());
            Assert.Equal("RG/BK", Draw(gif));
            gif.Next();
            Assert.Equal("RG/BR", Draw(gif));
            gif.Next();
            Assert.Equal("RG/BK", Draw(gif));
        }

        [Theory]
        [InlineData(1, "RR/GR")]
        [InlineData(2, "RR/G.")]
        [InlineData(3, "RR/GR")]
        public void LeavesClearsOrPutsBackAFrame(int disposal, string expected)
        {
            Gif gif = Gif.Open(File(2, 2, Frame(0, 0, 2, 2, 1, -1, 0, 1, 1, 1, 1), Frame(1, 1, 1, 1, disposal, -1, 0, disposal == 1 ? 1 : 3), Frame(0, 1, 2, 1, 1, 0, 0, 2, 0)));
            for (int i = 0; i < 3; i++) gif.Next();
            Assert.Equal(expected, Draw(gif));
        }

        [Fact]
        public void RowsInAnyOrder()
        {
            Gif gif = Gif.Open(File(1, 5, Frame(0, 0, 1, 5, 1, -1, 1, 0, 1, 2, 3, 3)));
            gif.Next();
            Assert.Equal("K/B/G/B/R", Draw(gif));
        }

        [Fact]
        public void AFrameOverTheEdgeIsCut()
        {
            Gif gif = Gif.Open(File(2, 1, Frame(1, 0, 2, 1, 2, -1, 0, 1, 2)));
            gif.Next();
            Assert.Equal(".R", Draw(gif));
            gif.Next();
            Assert.Equal(".R", Draw(gif));
        }

        [Fact]
        public void DamageNeverThrows()
        {
            byte[] good = File(3, 3, Frame(0, 0, 3, 3, 3, -1, 0, 1, 2, 3, 0, 1, 2, 3, 0, 1), Frame(0, 0, 3, 3, 2, 1, 1, 1, 2, 3, 0, 1, 2, 3, 0, 1));
            for (int length = 0; length < good.Length; length++)
            {
                Gif gif = Gif.Open(good.Take(length).ToArray());
                for (int i = 0; gif != null && i < 3; i++) gif.Next();
            }
            var random = new Random(1);
            for (int n = 0; n < 5000; n++)
            {
                byte[] bad = (byte[])good.Clone();
                for (int i = 0; i < 3; i++) bad[10 + random.Next(bad.Length - 10)] = (byte)random.Next(256);
                Gif gif = Gif.Open(bad);
                for (int i = 0; gif != null && i < 4; i++) gif.Next();
            }
            Assert.Null(Gif.Open(null));
            Assert.Equal(0, Gif.Open(File(1, 1)).Next());
        }
    }

    public class UninstallStepsTests
    {
        private static string Find(string markdown) => UninstallSteps.Find(Markdown.Parse(markdown));

        [Fact]
        public void TakesTheWholeSectionAndNothingAfterIt() =>
            Assert.Equal("Finish your run.\nMore\n- Delete it", Find("# Mod\n## Uninstalling\nFinish your run.\n### More\n- Delete it\n## Credits\nMe"));

        [Fact]
        public void OrTheLinesThatMentionIt() =>
            Assert.Equal("- To uninstall, finish your run.", Find("## Install\n- Copy it.\n- To uninstall, finish your run.\n"));

        [Theory]
        [InlineData("")]
        [InlineData("# Mod\nRemoves the run limit.")]
        [InlineData("## Uninstall")]
        [InlineData("## Removing relics from the pool\nPick them in the menu.")]
        public void NullWhenThereIsNone(string markdown) => Assert.Null(Find(markdown));

        [Fact]
        public void LongStepsAreShortened() => Assert.Equal(503, Find("## Uninstall\n" + new string('a', 900)).Length);
    }

    public class ZipLayoutTests
    {
        private static Dictionary<string, string> Map(params string[] names) => ZipLayout.Map("A-Mod", names.Select(n => new ZipLayout.Entry(n, 1)));

        [Fact]
        public void RoutesEachFolder()
        {
            Dictionary<string, string> m = Map("manifest.json", "Mod.dll", "plugins/", "plugins/Sub/B.dll", "BepInEx/patchers/P.dll", "config/m.cfg", "assets/a.png", "BepInEx\\plugins\\C.dll");
            Assert.Equal("plugins/A-Mod/manifest.json", m["manifest.json"]);
            Assert.Equal("plugins/A-Mod/Mod.dll", m["Mod.dll"]);
            Assert.Equal("plugins/A-Mod/Sub/B.dll", m["plugins/Sub/B.dll"]);
            Assert.Equal("patchers/A-Mod/P.dll", m["BepInEx/patchers/P.dll"]);
            Assert.Equal("config/m.cfg", m["config/m.cfg"]);
            Assert.Equal("plugins/A-Mod/assets/a.png", m["assets/a.png"]);
            Assert.Equal("plugins/A-Mod/C.dll", m["BepInEx\\plugins\\C.dll"]);
            Assert.Equal(7, m.Count);
        }

        [Theory]
        [InlineData("../evil.dll")]
        [InlineData("plugins/../../evil.dll")]
        [InlineData("plugins\\..\\..\\evil.dll")]
        [InlineData("plugins/.. /evil.dll")]
        [InlineData("/evil.dll")]
        [InlineData("C:/evil.dll")]
        [InlineData("plugins//evil.dll")]
        [InlineData("plugins/a.dll:stream")]
        [InlineData("BepInEx/core/BepInEx.dll")]
        [InlineData("monomod/x.dll")]
        public void RefusesDangerousPaths(string name) => Assert.Throws<PackageException>(() => Map("Mod.dll", name));

        [Fact]
        public void RefusesPackagesWithNoModOrTheSameFileTwice()
        {
            Assert.Throws<PackageException>(() => Map());
            Assert.Throws<PackageException>(() => Map("manifest.json", "config/x.dll"));
            Assert.Throws<PackageException>(() => Map("Mod.dll", "plugins/mod.DLL"));
            Assert.Throws<PackageException>(() => Map("Mod.dll", "plugins/a.txt", "plugins/A.txt"));
        }

        [Theory]
        [InlineData("README.md", "plugins/README.md")]
        [InlineData("plugins/README.md", "README.md")]
        public void TheTopReadmeWinsOverAnotherInPlugins(string first, string second)
        {
            Dictionary<string, string> m = Map("Mod.dll", first, second);
            Assert.Equal("plugins/A-Mod/README.md", m["README.md"]);
            Assert.Equal(2, m.Count);
        }

        [Theory]
        [InlineData("PeglinModHub.dll")]
        [InlineData("patchers/x/peglinmodhub.patcher.dll")]
        public void OnlyPeglinModHubBringsItsOwnFiles(string name)
        {
            Assert.Throws<PackageException>(() => Map("Mod.dll", name));
            Assert.Single(ZipLayout.Map(PendingChanges.OwnKey, new[] { new ZipLayout.Entry(name, 1) }));
        }

        [Fact]
        public void RefusesHugePackages()
        {
            Assert.Throws<PackageException>(() => ZipLayout.Map("A-M", new[] { new ZipLayout.Entry("a.dll", ZipLayout.MaxBytes), new ZipLayout.Entry("b.dll", 1) }));
            Assert.Throws<PackageException>(() => ZipLayout.Map("A-M", new[] { new ZipLayout.Entry("a.dll", long.MaxValue), new ZipLayout.Entry("b.dll", long.MaxValue) }));
            Assert.Throws<PackageException>(() => ZipLayout.Map("A-M", Enumerable.Range(0, ZipLayout.MaxFiles + 1).Select(i => new ZipLayout.Entry(i + ".dll", 1))));
        }
    }

    public class MatchTests
    {
        private static readonly PackageIndex Index = new PackageIndex(new[]
        {
            Make.Package("P-PeglinFonts", "1.2.0"), Make.Package("P-Relic_Stats"), Make.Package("X-Twin"), Make.Package("Y-Twin"),
            Make.Package("H-AutoHookGenPatcher"), Make.Package("D-HideManager")
        });

        private static Package Match(InstalledMod mod)
        {
            InstalledMods.Match(new[] { mod }, Index);
            return mod.Package;
        }

        [Fact]
        public void OneFromThunderstoreNeverBecomesAnotherAuthors() =>
            Assert.Null(Match(new InstalledMod { Key = "Alice-Relic_Stats", ManifestName = "Relic_Stats", InstalledHere = true }));

        [Fact]
        public void ByFolderManifestPluginAndDll()
        {
            Assert.Equal("Y-Twin", Match(new InstalledMod { Key = "Y-Twin" }).FullName);
            Assert.Equal("P-Relic_Stats", Match(new InstalledMod { Key = "stuff", ManifestName = "Relic_Stats" }).FullName);
            Assert.Equal("P-Relic_Stats", Match(new InstalledMod { Key = "stuff", Plugins = { new PluginMeta { Name = "Relic Stats", Guid = "x" } } }).FullName);
            Assert.Equal("H-AutoHookGenPatcher", Match(new InstalledMod { Key = "k", Files = { new ModFile { Path = "patchers/BepInEx.MonoMod.AutoHookGenPatcher.dll" } } }).FullName);
            Assert.Equal("D-HideManager", Match(new InstalledMod { Key = "k", Files = { new ModFile { Path = "plugins/HideManagerPlugin.dll" } } }).FullName);
        }

        [Fact]
        public void AmbiguousOrUnknownStaysUnmatched()
        {
            Assert.Null(Match(new InstalledMod { Key = "k", ManifestName = "Twin" }));
            Assert.Null(Match(new InstalledMod { Key = "k", Plugins = { new PluginMeta { Name = "", Guid = null } } }));
            Assert.Null(Match(Make.Mod("PeglinilgeP")));
        }

        [Fact]
        public void UpdatesOnlyWhenNewer()
        {
            Assert.True(new InstalledMod { Package = Index.Find("P-PeglinFonts"), ManifestVersion = "1.1.0" }.HasUpdate);
            Assert.False(new InstalledMod { Package = Index.Find("P-PeglinFonts"), ManifestVersion = "1.3.0" }.HasUpdate);
            Assert.False(new InstalledMod { Key = "x" }.HasUpdate);
            // A DLL replaced by hand beside an old manifest, and a plugin whose own number was forgotten.
            Assert.Equal("1.2.0", new InstalledMod { ManifestVersion = "1.0.0", Plugins = { new PluginMeta { Version = "1.2.0" } } }.Version);
            Assert.Equal("1.2.0", new InstalledMod { ManifestVersion = "1.2.0", Plugins = { new PluginMeta { Version = "1.0.0" } } }.Version);
        }

        [Fact]
        public void TheCopyThatCountsIsTheOneThatsOnThenTheNewest()
        {
            Package p = Index.Find("P-PeglinFonts");
            InstalledMod oldOff = Make.Mod("a", p, "1.0.0", false), newOff = Make.Mod("b", p, "1.2.0", false), on = Make.Mod("c", p, "1.1.0");
            Assert.Same(on, InstalledMods.Current(p, new[] { oldOff, newOff, on }));
            Assert.Same(newOff, InstalledMods.Current(p, new[] { oldOff, newOff, Make.Mod("z") }));
            Assert.Null(InstalledMods.Current(p, new[] { Make.Mod("z") }));
        }

        [Fact]
        public void DependentsByPluginAndByPackage()
        {
            InstalledMod lib = Make.Mod("Lib", Make.Package("A-Lib"));
            InstalledMod byGuid = Make.Mod("G"); byGuid.Plugins[0].Requires.Add("Lib");
            InstalledMod byPackage = Make.Mod("P", Make.Package("A-P", "1.0.0", "A-Lib-1.0.0"));
            InstalledMod off = Make.Mod("Off", enabled: false); off.Plugins[0].Requires.Add("Lib");
            Assert.Equal(new[] { byGuid, byPackage }, InstalledMods.Dependents(lib, new[] { lib, byGuid, byPackage, off, Make.Mod("Z") }));
        }
    }

    public class NeedsTests
    {
        [Fact]
        public void SwitchedOffNeedsAreFoundAllTheWayDown()
        {
            InstalledMod top = Make.Mod("Top", enabled: false), mid = Make.Mod("Mid"), low = Make.Mod("Low", enabled: false), other = Make.Mod("Other", enabled: false);
            top.Plugins[0].Requires.Add("Mid");
            mid.Plugins[0].Requires.Add("Low");
            low.Plugins[0].Requires.Add("Top");
            Assert.Equal(new[] { low }, InstalledMods.DisabledNeeds(top, new[] { top, mid, low, other }));
            Assert.Empty(InstalledMods.DisabledNeeds(other, new[] { top, mid, low, other }));
        }
    }

    public class PlannerTests
    {
        private static readonly Package Lib = Make.Package("A-Lib", "2.0.0", "BepInEx-BepInExPack-5.4.2100");
        private static readonly Package Mid = Make.Package("A-Mid", "1.0.0", "A-Lib-1.5.0");
        private static readonly Package Top = Make.Package("A-Top", "1.0.0", "A-Mid-1.0.0", "A-Lib-1.0.0");
        private static readonly PackageIndex Index = new PackageIndex(new[] { Lib, Mid, Top });

        [Fact]
        public void DownloadsDependenciesFirstAndOnce() =>
            Assert.Equal(new[] { Lib, Mid, Top }, ChangePlanner.PlanInstall(Top, Index, new InstalledMod[0]).Download);

        [Fact]
        public void KeepsAGoodEnoughDependencyAndReplacesAnOldOne()
        {
            Assert.Equal(new[] { Mid }, ChangePlanner.PlanInstall(Mid, Index, new[] { Make.Mod("Lib", Lib, "1.5.0") }).Download);
            Assert.Equal(new[] { Lib, Mid }, ChangePlanner.PlanInstall(Mid, Index, new[] { Make.Mod("Lib", Lib, "1.4.0") }).Download);
        }

        [Fact]
        public void SwitchesOnADisabledDependency()
        {
            InstalledMod off = Make.Mod("Lib", Lib, "2.0.0", enabled: false);
            InstallPlan plan = ChangePlanner.PlanInstall(Mid, Index, new[] { off });
            Assert.Equal(new[] { Mid }, plan.Download);
            Assert.Equal(new[] { off }, plan.Uses);
        }

        [Fact]
        public void TheModAskedForIsAlwaysDownloaded() =>
            Assert.Equal(new[] { Lib }, ChangePlanner.PlanInstall(Lib, Index, new[] { Make.Mod("Lib", Lib, "2.0.0") }).Download);

        [Fact]
        public void MissingDependencyIsAnErrorAndCirclesEnd()
        {
            Assert.Throws<PackageException>(() => ChangePlanner.PlanInstall(Mid, new PackageIndex(new[] { Mid }), new InstalledMod[0]));
            Package a = Make.Package("A-A", "1.0.0", "A-B-1.0.0"), b = Make.Package("A-B", "1.0.0", "A-A-1.0.0");
            Assert.Equal(new[] { b, a }, ChangePlanner.PlanInstall(a, new PackageIndex(new[] { a, b }), new InstalledMod[0]).Download);
        }

        [Fact]
        public void HandPlacedModsAreMovedAsideNotDeleted()
        {
            Assert.All(ChangePlanner.Uninstall(Make.Mod("Mine"), "s").Moves, m => Assert.StartsWith(PendingChanges.ReplacedFolder + "/s/", m.To));
            Assert.All(ChangePlanner.Uninstall(Make.Mod("Ours", here: true), "s").Moves, m => Assert.StartsWith(PendingChanges.TrashFolder + "/s/", m.To));
            var loose = new InstalledMod { Key = "L.dll", Files = { new ModFile { Path = "plugins/L.dll", Active = true, HasOld = true } } };
            Assert.Equal(new[] { "plugins/L.dll", "plugins/L.dll.old" }, ChangePlanner.Uninstall(loose, "s").Moves.Select(m => m.From));
        }

        [Fact]
        public void TheModsScreenCantRemoveItself()
        {
            InstalledMod self = Make.Mod("PeglinModHub");
            self.IsSelf = true;
            Assert.Throws<InvalidOperationException>(() => ChangePlanner.Uninstall(self, "s"));
        }
    }
}
