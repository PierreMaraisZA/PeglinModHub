#if SCREENSHOTS
using System.Collections;
using System.IO;
using System.Linq;
using PeglinModHub.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>
    /// Takes the pictures for the mod's page. Only in builds made with -p:DefineConstants=SCREENSHOTS: opening the Mods screen
    /// then shows each part of it in turn. Nothing is installed or changed. Local mods are left out, as they may be unreleased.
    /// </summary>
    internal static class Screenshots
    {
        internal static readonly string Folder = Path.Combine(BepInEx.Paths.BepInExRootPath, "PeglinModHub", "screenshots");

        internal static IEnumerator Take(string name)
        {
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            picture.Apply();
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(Path.Combine(Folder, name + ".png"), picture.EncodeToPNG());
            Object.Destroy(picture);
            Plugin.Log.LogInfo($"Took {name}.png");
        }
    }

    internal sealed partial class ModsScreen
    {
        private static bool _toured;

        private IEnumerator Tour()
        {
            if (_toured || _mods.Index == null) yield break;
            _toured = true;
            _mods.Installed.RemoveAll(m => m.Package == null && !m.IsSelf);
            Refresh(true);
            yield return Pause(3);
            yield return Screenshots.Take("1-installed");

            InstalledMod mod = _mods.Installed.FirstOrDefault(m => m.Package?.FullName == "PierreMarais-PeglinBalatroScore" && m.Enabled)
                ?? _mods.Installed.FirstOrDefault(m => m.Package != null && ModSettings.Of(m)?.Items.Count > 3);
            if (mod != null)
            {
                Press(mod.Key + "|");
                yield return Pause(5);
                if (_tops.ContainsKey(mod.Key)) ScrollTo(ShownTop(mod.Key));
                yield return Screenshots.Take("2-about");
                Press(mod.Key + "|changelog");
                yield return Pause(3);
                yield return Screenshots.Take("3-changelog");
                Press(mod.Key + "|settings");
                yield return Pause(1);
                yield return Screenshots.Take("4-settings");
            }

            Press(TabId(true));
            yield return Pause(5);
            yield return Screenshots.Take("5-browse");
            // Asks first; the answer is then no.
            Selectable install = _lines.SelectMany(l => l).FirstOrDefault(s => s.name.EndsWith("|install"));
            if (install != null)
            {
                Press(install.name);
                yield return Pause(1);
                yield return Screenshots.Take("6-install");
                _modalChoice = 0;
                yield return Pause(1);
            }
            Press("bar|help");
            yield return Pause(1);
            yield return Screenshots.Take("7-help");
            _modalChoice = 0;
            yield return Pause(0.5f);
            Press(TabId(false));
            yield return Ask("Screenshots taken", "They're in BepInEx/PeglinModHub/screenshots. Close Peglin now.", null, "OK");
        }

        private static object Pause(float seconds) => new WaitForSecondsRealtime(seconds);

        private void Press(string id) => (_lines.SelectMany(l => l).FirstOrDefault(s => s.name == id) as Button)?.onClick.Invoke();
    }
}
#endif
