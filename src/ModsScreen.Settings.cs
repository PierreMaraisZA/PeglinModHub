using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PeglinModHub.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>The opened row's Settings page.</summary>
    internal sealed partial class ModsScreen
    {
        private const float ControlWidth = 420f, ResetWidth = 130f, SettingGap = 12f;

        /// <summary>Whether a setting is being typed. Redrawing would lose what's typed so far.</summary>
        private static bool TypingSetting => Typing() is SettingField;

        private static TMP_InputField Typing()
        {
            GameObject selected = Selected;
            return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused ? field : null;
        }

        private float AddSettings(RectTransform box, string key, ModSettings settings, InstalledMod mod, float left, float width, float y)
        {
            if (!settings.Running)
            {
                return Paragraph(box, mod.Enabled ? "This mod isn't running, so its settings can't be changed here." : "Turn this mod on and restart Peglin to change its settings.",
                    Ui.TextSize, Ui.Brown, left, width, y, key + "|note");
            }
            if (settings.Items.Count > 0)
            {
                List<ModSetting> changed = settings.Items.Where(s => s.Kind != SettingKind.Other && !s.IsDefault).ToList();
                const float buttonWidth = 200;
                float bottom = Paragraph(box, "Changes are saved straight away. Some mods only notice them after a restart.", Ui.TextSize, Ui.Faded, left, width - buttonWidth - 24, y + 8);
                if (changed.Count > 0)
                {
                    AddLine(_ui.Button(Ui.Place(Ui.Rect(key + "|resetall", box), Vector2.one, -left, -y, buttonWidth, ButtonHeight), "Reset all", Ui.Look.Brown, () => StartCoroutine(ResetAll(key, mod, changed))));
                }
                y = Mathf.Max(bottom, y + ButtonHeight) + 12;
            }
            if (settings.KeysFile != null) y = KeysNote(box, key, settings, left, width, y) + 12;
            if (settings.SomeInOptions) y = Paragraph(box, $"{(settings.Items.Count > 0 ? "More of this" : "This")} mod's settings are in Peglin's Options.", Ui.TextSize, Ui.Faded, left, width, y) + 12;

            List<IGrouping<string, ModSetting>> sections = settings.Items.GroupBy(s => s.Section).ToList();
            int place = 0;
            foreach (IGrouping<string, ModSetting> section in sections)
            {
                if (sections.Count > 1) y = Paragraph(box, section.Key, Ui.NameSize, Ui.Ink, left, width, y + 12) + 12;
                foreach (ModSetting setting in section)
                {
                    float at = y;
                    string id = key + "|setting" + ++place;
                    Safely(id, () => y = AddSetting(box, id, setting, left, width, at));
                }
            }
            return y;
        }

        /// <summary>Says where a mod's shortcut keys are changed, as that isn't here.</summary>
        private float KeysNote(RectTransform box, string key, ModSettings settings, float left, float width, float y)
        {
            const string keybinds = ModSettings.KeybindsGuid;
            if (settings.KeysInControls) return Paragraph(box, "Change this mod's keys in Options > Controls.", Ui.TextSize, Ui.Faded, left, width, y);
            Package package = _mods.Index?.Find(Names.FeaturedOwner + "-" + keybinds);
            bool have = _mods.Installed.Any(m => m.Plugins.Any(p => p.Guid == keybinds));
            string address = package != null && !have ? PageLink.Address(package.PageUrl) : null;
            if (address == null) return Paragraph(box, $"Its keys can be changed in BepInEx/config/{settings.KeysFile} while Peglin is closed.", Ui.TextSize, Ui.Faded, left, width, y);
            var links = new List<TextLink> { new TextLink { Start = 0, Length = keybinds.Length, Address = address } };
            return Paragraph(box, keybinds + " lets you change this mod's keys in the game.", Ui.TextSize, Ui.Faded, left, width, y, key + "|keys", links);
        }

        private float AddSetting(RectTransform box, string id, ModSetting setting, float left, float width, float y)
        {
            // Named like a mod's row, so selecting a control brings all of it into view.
            RectTransform row = Ui.Place(Ui.Rect(id + "|", box), new Vector2(0, 1), left, -y, width, ButtonHeight);
            float textWidth = width - ControlWidth - ResetWidth - SettingGap - 36;
            float bottom = Paragraph(row, setting.Title, Ui.TextSize, Ui.Ink, 0, textWidth, 8);
            if (setting.About.Length > 0) bottom = Paragraph(row, Names.OneLine(setting.About, 600), Ui.TextSize, Ui.Faded, 0, textWidth, bottom);
            float height = Mathf.Max(ButtonHeight, bottom);
            row.sizeDelta = new Vector2(width, height);

            float right = ResetWidth + SettingGap;
            RectTransform Control(string name, float fromRight, float controlWidth) => Ui.Place(Ui.Rect(id + "|" + name, row), Vector2.one, -fromRight, 0, controlWidth, ButtonHeight);
            var line = new List<Selectable>();
            string main = "control";
            switch (setting.Kind)
            {
                case SettingKind.Switch:
                    bool on = (bool)setting.Value;
                    line.Add(_ui.Button(Control(main, right, 114), on ? "On" : "Off", on ? Ui.Look.Green : Ui.Look.Brown, () => ChangeSetting(setting, !on, true)));
                    break;
                case SettingKind.Number:
                    SettingField number = NumberField(Control(main, right + ButtonHeight + SettingGap, 190), setting);
                    line.Add(StepTo(Control("less", right + ButtonHeight + 190 + 2 * SettingGap, ButtonHeight), "-", setting, -1, number));
                    line.Add(number);
                    line.Add(StepTo(Control("more", right, ButtonHeight), "+", setting, 1, number));
                    break;
                case SettingKind.Choice:
                    float middle = ControlWidth - 2 * (ButtonHeight + SettingGap);
                    TMP_Text choice = _ui.Fitted(Control("choice", right + ButtonHeight + SettingGap, middle), Names.OneLine(SettingRules.Show(setting.Value), 60), Ui.TextSize, Ui.Ink, TextAlignmentOptions.Capline);
                    choice.raycastTarget = false;
                    main = "next";
                    line.Add(_ui.Button(Control("previous", right + ButtonHeight + middle + 2 * SettingGap, ButtonHeight), "<", Ui.Look.Brown, () => ChangeSetting(setting, SettingRules.Next(setting.Choices, setting.Value, -1), true)));
                    line.Add(_ui.Button(Control(main, right, ButtonHeight), ">", Ui.Look.Brown, () => ChangeSetting(setting, SettingRules.Next(setting.Choices, setting.Value, 1), true)));
                    break;
                case SettingKind.Text:
                    SettingField text = _ui.SettingField(Control(main, right, ControlWidth), (string)setting.Value ?? "");
                    text.Typed = typed => Typed(setting, typed);
                    line.Add(text);
                    break;
                default:
                    _ui.Fitted(Control(main, right, ControlWidth), Names.OneLine(setting.Entry.GetSerializedValue(), 60), Ui.TextSize, Ui.Faded, TextAlignmentOptions.CaplineRight);
                    break;
            }
            if (line.Count > 0 && !setting.IsDefault)
            {
                line.Add(_ui.Button(Control("reset", 0, ResetWidth), "Reset", Ui.Look.Brown, () =>
                {
                    ChangeSetting(setting, setting.Entry.DefaultValue, true);
                    // This button is gone now.
                    if (!_modalBusy) SelectId(id + "|" + main);
                }));
            }
            if (line.Count > 0) AddLine(line.ToArray());
            return y + height + 24;
        }

        private SettingField NumberField(RectTransform rect, ModSetting setting)
        {
            SettingField field = _ui.SettingField(rect, SettingRules.Show(setting.Value));
            field.textComponent.alignment = TextAlignmentOptions.Capline;
            field.Typed = typed =>
            {
                object value = SettingRules.Read(typed, setting.Entry.SettingType, setting.Min, setting.Max);
                // Anything else goes back to what it was.
                if (value != null) Typed(setting, value);
                else _redraw = true;
            };
            return field;
        }

        private Button StepTo(RectTransform rect, string text, ModSetting setting, int direction, SettingField field)
        {
            var step = rect.gameObject.AddComponent<StepButton>();
            step.Player = _player;
            step.Done = () => _redraw = true;
            step.Step = () =>
            {
                object before = setting.Value;
                bool saved = ChangeSetting(setting, SettingRules.Step(before, direction, setting.Entry.DefaultValue, setting.Min, setting.Max), false);
                field.SetTextWithoutNotify(SettingRules.Show(setting.Value));
                return saved && !Equals(before, setting.Value);
            };
            return _ui.Button(rect, text, Ui.Look.Brown, step.Click);
        }

        /// <summary>Typing often ends by clicking a button, so the redraw waits until that click is over.</summary>
        private void Typed(ModSetting setting, object value)
        {
            if (!Equals(value, setting.Value)) ChangeSetting(setting, value, false);
            _redraw = true;
        }

        private bool ChangeSetting(ModSetting setting, object value, bool redraw)
        {
            bool saved = ModSettings.Set(setting, value);
            if (!saved && !_modalBusy) StartCoroutine(SettingFailed());
            if (redraw) Refresh(anchor: _open);
            return saved;
        }

        private IEnumerator SettingFailed() => Ask("That didn't work", "The setting couldn't be saved, so it may go back when Peglin restarts. BepInEx/LogOutput.log has the details.", null, "OK");

        private IEnumerator ResetAll(string key, InstalledMod mod, List<ModSetting> changed)
        {
            yield return Ask($"Reset {mod.DisplayName}'s settings?", $"{(changed.Count == 1 ? "This goes" : "These go")} back to what the mod started with: {Names.List(changed.Select(s => s.Title).ToList(), 12)}.", null, true, "Keep them", "Reset all");
            if (_modalChoice != 1) yield break;
            // One failure is enough to say so, but the rest are still worth resetting.
            if (changed.Count(s => !ModSettings.Set(s, s.Entry.DefaultValue)) > 0) StartCoroutine(SettingFailed());
            Refresh(anchor: _open);
            _beforeModal = key + "|settings";
        }
    }
}
