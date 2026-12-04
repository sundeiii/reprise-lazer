// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using osu.Framework.Bindables;

namespace osu.Game.Configuration
{
    /// <summary>
    /// Reprise: one setting as configs and the console have it (CS's cvar): a name, its value as text, read and set.
    /// Switches are 1 or 0, choices their names in snake_case, numbers as written (0.7, not 70%).
    /// </summary>
    public class ConsoleVariable
    {
        public readonly string Name;

        /// <summary>Where it's from: "game", a ruleset's short name, "input".</summary>
        public readonly string Group;

        public readonly IBindable Bindable;

        private readonly Type valueType;

        public ConsoleVariable(string name, string group, IBindable bindable)
        {
            Name = name;
            Group = group;
            Bindable = bindable;
            valueType = valueTypeOf(bindable.GetType());
        }

        public string Description => $@"{Bindable.Description}";

        public string Value => Format(get(@"Value"));

        public string Default => Format(get(@"Default"));

        public bool IsDefault => Bindable.IsDefault;

        public bool IsSwitch => underlying == typeof(bool);

        /// <summary>The choices there are, for a setting that's one of them (null otherwise).</summary>
        public string[]? Choices => underlying.IsEnum ? Enum.GetNames(underlying).Select(Snake).ToArray() : null;

        private Type underlying => Nullable.GetUnderlyingType(valueType) ?? valueType;

        /// <summary>Sets it from text.</summary>
        /// <returns>Why it couldn't be, or null.</returns>
        public string? Set(string text)
        {
            if (Bindable.Disabled)
                return $@"{Name} can't be changed right now.";

            object? value;

            try
            {
                value = parse(text.Trim());
            }
            catch (Exception e) when (e is FormatException or OverflowException or ArgumentException or InvalidCastException)
            {
                return Choices is string[] choices
                    ? $@"{Name}: ""{text}"" isn't one of {string.Join(", ", choices)}."
                    : $@"{Name}: ""{text}"" isn't {describeType()}.";
            }

            try
            {
                if (value == null && !(valueType.IsClass || Nullable.GetUnderlyingType(valueType) != null))
                    return $@"{Name} needs a value.";

                ((IParseable)Bindable).Parse(value, CultureInfo.InvariantCulture);
                return null;
            }
            catch (Exception e)
            {
                return $@"{Name}: {e.Message}";
            }
        }

        public void Reset()
        {
            if (!Bindable.Disabled)
                Bindable.GetType().GetMethod(@"SetDefault", Type.EmptyTypes)?.Invoke(Bindable, null);
        }

        private object? get(string property) => Bindable.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(Bindable);

        private object? parse(string text)
        {
            var type = underlying;

            if (text.Length == 0 && type != typeof(string))
                return Nullable.GetUnderlyingType(valueType) != null ? null : throw new FormatException();

            if (type == typeof(bool))
            {
                switch (text.ToLowerInvariant())
                {
                    case @"1": case @"true": case @"on": case @"yes": return true;
                    case @"0": case @"false": case @"off": case @"no": return false;
                    default: throw new FormatException();
                }
            }

            if (type.IsEnum)
            {
                string wanted = text.Replace(@"_", string.Empty).Replace(@" ", string.Empty);
                string? match = Enum.GetNames(type).FirstOrDefault(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase));

                if (match != null)
                    return Enum.Parse(type, match);

                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && Enum.IsDefined(type, number))
                    return Enum.ToObject(type, number);

                throw new FormatException();
            }

            if (type == typeof(string))
                return text;

            if (typeof(IConvertible).IsAssignableFrom(type))
                return Convert.ChangeType(text.TrimEnd('%'), type, CultureInfo.InvariantCulture);

            // Anything else as game.ini has it (the bindable reads it).
            return text;
        }

        private string describeType()
        {
            var type = underlying;

            if (type == typeof(bool)) return @"1 or 0";
            if (type == typeof(int) || type == typeof(long)) return @"a whole number";
            if (type == typeof(float) || type == typeof(double)) return @"a number";

            return @"a value it takes";
        }

        /// <summary>A value as configs write it.</summary>
        public static string Format(object? value)
        {
            switch (value)
            {
                case null:
                    return string.Empty;

                case bool b:
                    return b ? @"1" : @"0";

                case Enum e:
                    return Snake(e.ToString());

                case IFormattable f:
                    return f.ToString(null, CultureInfo.InvariantCulture);

                default:
                    return value.ToString() ?? string.Empty;
            }
        }

        /// <summary>"HUDVisibilityMode" as "hud_visibility_mode".</summary>
        public static string Snake(string name)
            => Regex.Replace(name, @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", @"_").ToLowerInvariant();

        private static Type valueTypeOf(Type bindableType)
        {
            for (var t = bindableType; t != null; t = t.BaseType)
            {
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Bindable<>))
                    return t.GetGenericArguments()[0];
            }

            return typeof(string);
        }
    }
}
