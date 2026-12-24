using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using PeglinModHub.Core;

namespace PeglinModHub
{
    /// <summary>One of a mod's BepInEx settings.</summary>
    internal sealed class ModSetting
    {
        internal ConfigEntryBase Entry;
        internal SettingKind Kind;
        internal double? Min, Max;
        internal List<object> Choices;

        internal string Title => Names.SplitWords(Names.OneLine(Entry.Definition.Key, 80));
        internal string Section => Names.OneLine(Entry.Definition.Section, 80);
        internal string About => (Entry.Description?.Description ?? "").Trim();
        internal object Value => Entry.BoxedValue;
        internal bool IsDefault => Equals(Entry.BoxedValue, Entry.DefaultValue);
    }

    /// <summary>What can be changed on a mod's Settings page.</summary>
    internal sealed class ModSettings
    {
        internal const string KeybindsGuid = "PeglinKeybinds";
        private const string BackupFolder = PendingChanges.DataFolder + "/settings";

        /// <summary>Settings files already copied since Peglin started.</summary>
        private static readonly HashSet<string> BackedUp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal readonly List<ModSetting> Items = new List<ModSetting>();

        /// <summary>The settings file with the mod's shortcut keys, or null if it has none.</summary>
        internal string KeysFile { get; private set; }

        /// <summary>Whether PeglinKeybinds is on and lists this mod's keys.</summary>
        internal bool KeysInControls { get; private set; }

        internal bool SomeInOptions { get; private set; }

        /// <summary>Whether the mod is running; its settings can't be read otherwise.</summary>
        internal bool Running { get; private set; }

        internal bool Any => Items.Count > 0 || KeysFile != null || SomeInOptions;

        /// <summary>Null if the mod has no settings, or isn't running and has never saved any.</summary>
        internal static ModSettings Of(InstalledMod mod)
        {
            if (mod == null) return null;
            var settings = new ModSettings();
            foreach (string guid in mod.Plugins.Select(p => p.Guid).Where(g => !string.IsNullOrEmpty(g)).Distinct())
            {
                try
                {
                    if (Chainloader.PluginInfos.TryGetValue(guid, out PluginInfo info) && !ReferenceEquals(info.Instance, null)) settings.Add(guid, info.Instance.Config);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Couldn't read {guid}'s settings: {e.Message}");
                }
            }
            if (settings.Running) return settings.Any ? settings : null;
            return mod.Plugins.Any(p => HasFile(p.Guid)) ? settings : null;
        }

        private static bool HasFile(string guid) =>
            !string.IsNullOrEmpty(guid) && guid.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && File.Exists(Path.Combine(Paths.ConfigPath, guid + ".cfg"));

        private void Add(string guid, ConfigFile file)
        {
            Running = true;
            if (file == null) return;
            foreach (ConfigEntryBase entry in ((IDictionary<ConfigDefinition, ConfigEntryBase>)file).Values.ToList())
            {
                if (IsHidden(entry)) continue;
                var setting = new ModSetting { Entry = entry };
                ReadLimits(setting);
                setting.Kind = SettingRules.KindOf(entry.SettingType, setting.Choices != null, entry.BoxedValue);
                if (setting.Kind == SettingKind.Key)
                {
                    KeysFile = Path.GetFileName(file.ConfigFilePath);
                    // It leaves its own key out of its list.
                    KeysInControls = guid != KeybindsGuid && Chainloader.PluginInfos.ContainsKey(KeybindsGuid);
                    continue;
                }
                if (SettingRules.IsInOptions(guid, entry.Definition.Key))
                {
                    SomeInOptions = true;
                    continue;
                }
                if (setting.Kind == SettingKind.Choice && setting.Choices == null) setting.Choices = Enum.GetValues(entry.SettingType).Cast<object>().Distinct().ToList();
                Items.Add(setting);
            }
        }

        /// <summary>Mods mark settings that aren't for players with a class of their own that has this name, as BepInEx's ConfigurationManager asks.</summary>
        private static bool IsHidden(ConfigEntryBase entry) => (entry.Description?.Tags ?? new object[0]).Any(tag =>
            tag != null && tag.GetType().Name == "ConfigurationManagerAttributes" && tag.GetType().GetField("Browsable")?.GetValue(tag) is false);

        private static void ReadLimits(ModSetting setting)
        {
            AcceptableValueBase limits = setting.Entry.Description?.AcceptableValues;
            for (Type type = limits?.GetType(); type != null; type = type.BaseType)
            {
                if (!type.IsGenericType) continue;
                if (type.GetGenericTypeDefinition() == typeof(AcceptableValueList<>))
                {
                    List<object> choices = ((IEnumerable)type.GetProperty("AcceptableValues").GetValue(limits)).Cast<object>().ToList();
                    if (choices.Count > 0) setting.Choices = choices;
                }
                else if (type.GetGenericTypeDefinition() == typeof(AcceptableValueRange<>) && SettingRules.KindOf(setting.Entry.SettingType, false, null) == SettingKind.Number)
                {
                    setting.Min = SettingRules.ToDouble(type.GetProperty("MinValue").GetValue(limits));
                    setting.Max = SettingRules.ToDouble(type.GetProperty("MaxValue").GetValue(limits));
                }
            }
        }

        /// <summary>Changes a setting and saves it; false if that failed.</summary>
        internal static bool Set(ModSetting setting, object value)
        {
            ConfigFile file = setting.Entry.ConfigFile;
            BackUp(file.ConfigFilePath);
            try
            {
                setting.Entry.BoxedValue = value;
                if (!file.SaveOnConfigSet) file.Save();
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't change {setting.Entry.Definition}: {e}");
                return false;
            }
        }

        /// <summary>Copies a settings file as it was before its first change since Peglin started.</summary>
        private static void BackUp(string path)
        {
            if (!BackedUp.Add(path) || !File.Exists(path)) return;
            try
            {
                string folder = PendingChanges.Full(Paths.BepInExRootPath, BackupFolder);
                Directory.CreateDirectory(folder);
                File.Copy(path, Path.Combine(folder, Path.GetFileName(path)), true);
            }
            catch (Exception e) when (PendingChanges.IsFileProblem(e))
            {
                Plugin.Log.LogWarning($"Couldn't back up {path}: {e.Message}");
            }
        }
    }
}
