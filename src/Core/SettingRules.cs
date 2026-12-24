using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PeglinModHub.Core
{
    public enum SettingKind
    {
        Switch,
        Number,
        Choice,
        Text,

        /// <summary>A shortcut, which is changed with the game's other controls instead.</summary>
        Key,

        /// <summary>A kind that can only be shown.</summary>
        Other
    }

    /// <summary>How a mod's settings are shown and changed, whatever type of value they hold.</summary>
    public static class SettingRules
    {
        private static readonly HashSet<Type> Numbers = new HashSet<Type>
        {
            typeof(int), typeof(float), typeof(double), typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(uint)
        };

        // Mods don't say which settings they also add to the Options menu.
        private static readonly HashSet<string> InOptions = new HashSet<string> { "PeglinFonts|Font", "PeglinFonts|FontWeight", "PeglinEnemyIntents|Enabled" };

        /// <summary>Whether a mod shows this setting in the game's Options menu itself.</summary>
        public static bool IsInOptions(string guid, string key) => InOptions.Contains(guid + "|" + key);

        /// <param name="choices">Whether the mod lists the values it can have.</param>
        public static SettingKind KindOf(Type type, bool choices, object value)
        {
            if (type.Name == "KeyboardShortcut" || type.Name == "KeyCode") return SettingKind.Key;
            if (type == typeof(bool)) return SettingKind.Switch;
            if (choices || (type.IsEnum && !type.IsDefined(typeof(FlagsAttribute), false))) return SettingKind.Choice;
            if (Numbers.Contains(type)) return SettingKind.Number;
            // The text box holds one line, so it would lose the others.
            return type == typeof(string) && !HasLines(value as string) ? SettingKind.Text : SettingKind.Other;
        }

        private static bool HasLines(string text) => text != null && text.IndexOfAny(new[] { '\n', '\r' }) >= 0;

        /// <summary>A value as it's typed, with a dot for decimals wherever the player lives.</summary>
        public static string Show(object value)
        {
            switch (value)
            {
                case float f: return f.ToString("R", CultureInfo.InvariantCulture);
                case double d: return d.ToString("R", CultureInfo.InvariantCulture);
                default: return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            }
        }

        public static double ToDouble(object number) => double.Parse(Show(number), NumberStyles.Float, CultureInfo.InvariantCulture);

        /// <summary>Reads a typed number; null if it isn't one the setting can hold.</summary>
        public static object Read(string text, Type type, double? min, double? max)
        {
            text = (text ?? "").Trim().Replace(" ", "");
            // A comma is a decimal point in much of the world, but can only group digits in a whole number.
            if (!IsWhole(type) && text.IndexOf('.') < 0 && text.IndexOf(',') == text.LastIndexOf(',')) text = text.Replace(',', '.');
            if (!double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double number)) return null;
            if (double.IsNaN(number) || double.IsInfinity(number) || (IsWhole(type) && number != Math.Floor(number))) return null;
            return Fit(number, type, min, max);
        }

        /// <summary>The next value up (1) or down (-1), on round numbers and inside the mod's limits.</summary>
        public static object Step(object value, int direction, object defaultValue, double? min, double? max)
        {
            Type type = value.GetType();
            double number = ToDouble(value), step = StepSize(type, ToDouble(defaultValue), min, max);
            double at = number / step;
            double next = direction > 0 ? Math.Floor(at + 1e-6) + 1 : Math.Ceiling(at - 1e-6) - 1;
            return Fit(Math.Round(next * step, 10), type, min, max);
        }

        public static double StepSize(Type type, double defaultValue, double? min, double? max)
        {
            double? range = max - min;
            // Some mods write "no limit" as an enormous one.
            if (range > 1e6 || range <= 0) range = null;
            double size = Math.Abs(defaultValue);
            if (IsWhole(type)) return Math.Max(1, Round(range.HasValue ? range.Value / 100 : size / 50));
            if (range.HasValue) return Round(range.Value / 40);
            if (size < 1e-6 || size > 1e6) return 0.1;
            double power = Power(size);
            return size / power < 2 ? power / 10 : power;
        }

        private static double Power(double number) => Math.Pow(10, Math.Floor(Math.Log10(number) + 1e-9));

        /// <summary>The nearest of 1, 2 and 5 times a power of ten.</summary>
        private static double Round(double number)
        {
            if (number <= 0) return 0;
            double power = Power(number), rest = number / power;
            return Math.Round(power * (rest < 1.5 ? 1 : rest < 3.2 ? 2 : rest < 7.1 ? 5 : 10), 10);
        }

        private static bool IsWhole(Type type) => type != typeof(float) && type != typeof(double);

        private static object Fit(double number, Type type, double? min, double? max)
        {
            double least = Convert.ToDouble(type.GetField("MinValue").GetValue(null)), most = Convert.ToDouble(type.GetField("MaxValue").GetValue(null));
            number = Math.Max(Math.Max(least, min ?? least), Math.Min(Math.Min(most, max ?? most), number));
            return Convert.ChangeType(number, type, CultureInfo.InvariantCulture);
        }

        /// <summary>The choice after (1) or before (-1) this one, going round at the ends.</summary>
        public static object Next(IReadOnlyList<object> choices, object value, int direction)
        {
            int at = choices.ToList().FindIndex(c => Equals(c, value));
            return choices[at < 0 ? 0 : (at + direction + choices.Count) % choices.Count];
        }
    }
}
