using System;
using System.Collections;
using System.Globalization;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeglinModHub
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        // BepInEx names the config file after the GUID, so this gives BepInEx/config/PeglinModHub.cfg.
        public const string Guid = "PeglinModHub";
        public const string Name = "PeglinModHub";
        public const string Version = "1.0.0";

        /// <summary>The Peglin version this mod was built and tested against (Unity's Application.version).</summary>
        public const string SupportedGameVersion = "2.0.20";

        /// <summary>The release of Peglin 2.0.3, the oldest version whose mods Browse shows.</summary>
        private const string DefaultCompatibleSince = "2026-03-19";

        internal static ManualLogSource Log;
        internal static ModService Mods;
        internal static MonoBehaviour Host;

        /// <summary>Whether to look for updates when the main menu opens.</summary>
        internal static ConfigEntry<bool> CheckForUpdates;

        private static ConfigEntry<string> _compatibleSince;

        private void Awake()
        {
            Log = Logger;
            _compatibleSince = Config.Bind("General", "CompatibleSince", DefaultCompatibleSince,
                "Mods last updated before this date (year-month-day) count as older mods, which Browse leaves out. The default is when Peglin 2.0.3 came out.");

            CheckForUpdates = Config.Bind("General", "CheckForUpdates", true,
                "Look for updates to your mods on Thunderstore when the main menu opens, to show \"Updates available\" beside Mods. When off, they're only looked for when you open the Mods screen.");

            if (Application.version != SupportedGameVersion)
            {
                Log.LogWarning($"{Name} {Version} was built for Peglin v{SupportedGameVersion}, but this is Peglin v{Application.version}. " +
                    "If the Mods button is missing or misbehaves, the mod may need an update for this game version.");
            }

            Mods = new ModService(Paths.BepInExRootPath, Paths.GameRootPath, Paths.ManagedPath, CompatibleSince());
            try
            {
                new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
            }
            catch (Exception e)
            {
                // Only Esc is affected, so the screen is still worth having.
                Log.LogError($"Esc may open Options as well as closing the Mods screen: {e}");
            }

            // Our own object rather than BepInEx's manager object, which some setups hide or destroy on scene loads.
            var host = new GameObject(Name) { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            Host = host.AddComponent<ModHost>();
            Log.LogInfo($"{Name} {Version} loaded. Open Mods from the main menu.");
        }

        private static DateTime CompatibleSince()
        {
            const DateTimeStyles utc = DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal;
            if (DateTime.TryParseExact(_compatibleSince.Value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, utc, out DateTime date)) return date;
            Log.LogWarning($"CompatibleSince \"{_compatibleSince.Value}\" isn't a date like {DefaultCompatibleSince}; using that instead.");
            return DateTime.ParseExact(DefaultCompatibleSince, "yyyy-MM-dd", CultureInfo.InvariantCulture, utc);
        }
    }

    /// <summary>Adds the Mods button each time the main menu opens.</summary>
    internal sealed class ModHost : MonoBehaviour
    {
        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single && scene.name == "MainMenu") StartCoroutine(AddButton());
        }

        private static IEnumerator AddButton()
        {
            // Once the menu has set itself up, and before PeglinBossRush links the menu's buttons for controllers (at 0.5s).
            yield return new WaitForSecondsRealtime(0.25f);
            try
            {
                MenuButton.Add();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't add the Mods button to the main menu: {e}");
            }
            if (Plugin.CheckForUpdates.Value) yield return Plugin.Mods.LookForUpdates();
#if SCREENSHOTS
            yield return new WaitForSecondsRealtime(1.5f);
            if (!ModsScreen.BlocksGameMenus) yield return Screenshots.Take("0-menu");
#endif
        }
    }

    /// <summary>While the Mods screen is open, Esc closes it instead of opening the game's Options.</summary>
    [HarmonyPatch(typeof(PauseMenu), "Update")]
    internal static class PauseMenuPatch
    {
        private static bool Prefix() => !ModsScreen.BlocksGameMenus;
    }
}
