// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Handlers.Mouse;
using osu.Framework.Platform;
using osu.Game.Database;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets;

namespace osu.Game.Configuration
{
    /// <summary>
    /// Reprise: the game's settings as CS has them: cvars set by name ("dim_level 1"), keys bound by name ("bind osu left_button z x"),
    /// .cfg files of such lines in the "cfg" folder run with "exec", autoexec.cfg run on every start,
    /// and share codes: a config as one line of text to paste to someone.
    /// </summary>
    public class ConfigConsole
    {
        public const string EXTENSION = @".cfg";
        public const string AUTOEXEC = @"autoexec";
        public const string SHARE_PREFIX = @"RPR1-";

        private const int max_log = 500;
        private const int max_exec_depth = 8;

        /// <summary>The configs in the "cfg" folder, by name.</summary>
        public IBindableList<string> Configs => configs;

        /// <summary>What's been printed (the newest last).</summary>
        public IReadOnlyList<ConsoleLine> Log => log;

        public event Action<ConsoleLine>? Printed;

        public event Action? Cleared;

        private readonly BindableList<string> configs = new BindableList<string>();
        private readonly List<ConsoleLine> log = new List<ConsoleLine>();

        private readonly Storage cfgStorage;
        private readonly OsuConfigManager config;
        private readonly RulesetStore? rulesets;
        private readonly IRulesetConfigCache? rulesetConfigs;
        private readonly RealmAccess? realm;
        private readonly GameHost? host;
        private readonly FrameworkConfigManager? frameworkConfig;

        /// <summary>Where "share" puts its code.</summary>
        public Clipboard? Clipboard { get; set; }

        private readonly Dictionary<string, Command> commands = new Dictionary<string, Command>();

        /// <summary>Short names for the settings people set most.</summary>
        private static readonly Dictionary<string, string> aliases = new Dictionary<string, string>
        {
            [@"dim"] = @"dim_level",
            [@"blur"] = @"blur_level",
            [@"sensitivity"] = @"mouse_sensitivity",
            [@"raw_input"] = @"mouse_raw_input",
            [@"progress_display"] = @"stable_progress_display",
            [@"ur_bar_size"] = @"hit_error_meter_scale",
            [@"cursor_size"] = @"gameplay_cursor_size",
            [@"skin"] = @"skin",
            [@"offset"] = @"audio_offset",
            [@"fps_limit"] = @"frame_limiter",
        };

        private Dictionary<string, ConsoleVariable>? variables;
        private List<KeyScope>? scopes;
        private int execDepth;

        public ConfigConsole(Storage storage, OsuConfigManager config, RulesetStore? rulesets = null, IRulesetConfigCache? rulesetConfigs = null,
                             RealmAccess? realm = null, GameHost? host = null, FrameworkConfigManager? frameworkConfig = null)
        {
            cfgStorage = storage.GetStorageForDirectory(@"cfg");
            this.config = config;
            this.rulesets = rulesets;
            this.rulesetConfigs = rulesetConfigs;
            this.realm = realm;
            this.host = host;
            this.frameworkConfig = frameworkConfig;

            addCommands();
            RefreshConfigs();
        }

        #region Variables

        /// <summary>Every setting there is, by name.</summary>
        public IReadOnlyDictionary<string, ConsoleVariable> Variables => variables ??= createVariables();

        private Dictionary<string, ConsoleVariable> createVariables()
        {
            var all = new Dictionary<string, ConsoleVariable>();

            void add(string name, string group, IBindable bindable) => all.TryAdd(name, new ConsoleVariable(name, group, bindable));

            foreach (var (setting, bindable) in config.GetConfigSettings())
                add(ConsoleVariable.Snake(setting.ToString()), @"game", bindable);

            if (rulesets != null && rulesetConfigs != null)
            {
                foreach (var info in rulesets.AvailableRulesets)
                {
                    var ruleset = info.CreateInstance();

                    if (rulesetConfigs.GetConfigFor(ruleset) is not { } rulesetConfig)
                        continue;

                    foreach (var (key, bindable) in rulesetConfig.GetConfigSettings())
                        add($@"{info.ShortName}_{ConsoleVariable.Snake(key)}", info.ShortName, bindable);
                }
            }

            if (host?.AvailableInputHandlers.OfType<MouseHandler>().FirstOrDefault() is MouseHandler mouse)
            {
                add(@"mouse_sensitivity", @"input", mouse.Sensitivity);
                add(@"mouse_raw_input", @"input", mouse.UseRelativeMode);
            }

            if (frameworkConfig != null)
            {
                add(@"frame_limiter", @"framework", frameworkConfig.GetBindable<FrameSync>(FrameworkSetting.FrameSync));
                add(@"show_unicode", @"framework", frameworkConfig.GetBindable<bool>(FrameworkSetting.ShowUnicode));
            }

            return all;
        }

        public ConsoleVariable? FindVariable(string name)
        {
            name = name.ToLowerInvariant();

            if (Variables.TryGetValue(name, out var variable))
                return variable;

            return aliases.TryGetValue(name, out string? real) && Variables.TryGetValue(real, out variable) ? variable : null;
        }

        #endregion

        #region Running

        /// <summary>Runs text as the console does: lines, or commands split by ";", "//" starting a comment.</summary>
        public void Execute(string text, bool echo = true)
        {
            foreach (string rawLine in text.Split('\n'))
            {
                string line = stripComment(rawLine).Trim();

                if (line.Length == 0)
                    continue;

                foreach (string part in splitCommands(line))
                {
                    string command = part.Trim();

                    if (command.Length == 0)
                        continue;

                    if (echo)
                        Print($@"] {command}", ConsoleLineType.Input);

                    run(tokenise(command));
                }
            }
        }

        private void run(List<string> tokens)
        {
            if (tokens.Count == 0)
                return;

            string name = tokens[0].ToLowerInvariant();
            string[] args = tokens.Skip(1).ToArray();

            if (commands.TryGetValue(name, out var command))
            {
                try
                {
                    command.Run(args);
                }
                catch (Exception e)
                {
                    Error($@"{name}: {e.Message}");
                }

                return;
            }

            var variable = FindVariable(name);

            if (variable == null)
            {
                Error($@"Unknown command or setting ""{tokens[0]}"". Try ""find {tokens[0]}"" or ""help"".");
                return;
            }

            if (args.Length == 0)
            {
                describe(variable);
                return;
            }

            if (variable.Set(string.Join(' ', args)) is string error)
                Error(error);
        }

        private void describe(ConsoleVariable variable)
        {
            string value = $@"""{variable.Name}"" = ""{variable.Value}""";

            if (!variable.IsDefault)
                value += $@" (default ""{variable.Default}"")";

            Print(value);

            if (variable.Choices is string[] choices)
                Print($@"  one of: {string.Join(", ", choices)}", ConsoleLineType.Hint);

            if (!string.IsNullOrEmpty(variable.Description))
                Print($@"  {variable.Description}", ConsoleLineType.Hint);
        }

        /// <summary>Runs a config from the "cfg" folder.</summary>
        /// <returns>Whether there was one by that name.</returns>
        public bool Exec(string name, bool quietIfMissing = false)
        {
            name = configName(name);

            string? text = ReadConfig(name);

            if (text == null)
            {
                if (!quietIfMissing)
                    Error($@"There's no config ""{name}{EXTENSION}"" (they're in the cfg folder: ""configs"" lists them).");
                return false;
            }

            if (execDepth >= max_exec_depth)
            {
                Error($@"exec {name}: configs exec each other too deep (one execs itself?).");
                return true;
            }

            Print($@"Executing {name}{EXTENSION}", ConsoleLineType.Success);

            execDepth++;

            try
            {
                Execute(text, false);
            }
            finally
            {
                execDepth--;
            }

            return true;
        }

        #endregion

        #region Configs

        public void RefreshConfigs()
        {
            var names = cfgStorage.GetFiles(string.Empty, $@"*{EXTENSION}")
                                  .Select(Path.GetFileNameWithoutExtension)
                                  .OfType<string>()
                                  .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                                  .ToList();

            if (!names.SequenceEqual(configs))
            {
                configs.Clear();
                configs.AddRange(names);
            }
        }

        public string? ReadConfig(string name)
        {
            using (var stream = cfgStorage.GetStream(configName(name) + EXTENSION))
            {
                if (stream == null)
                    return null;

                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
        }

        /// <summary>Writes a config to the "cfg" folder.</summary>
        /// <returns>Its name (safe for a file name), or null if it had none.</returns>
        public string? SaveConfig(string name, string text)
        {
            name = configName(name);

            if (name.Length == 0)
                return null;

            using (var stream = cfgStorage.CreateFileSafely(name + EXTENSION))
            using (var writer = new StreamWriter(stream))
                writer.Write(text);

            RefreshConfigs();
            return name;
        }

        public bool DeleteConfig(string name)
        {
            name = configName(name);

            if (!cfgStorage.Exists(name + EXTENSION))
                return false;

            cfgStorage.Delete(name + EXTENSION);
            RefreshConfigs();
            return true;
        }

        /// <summary>Renames a config.</summary>
        /// <returns>Why it couldn't be, or null.</returns>
        public string? RenameConfig(string name, string newName)
        {
            name = configName(name);
            newName = configName(newName);

            if (!cfgStorage.Exists(name + EXTENSION))
                return $@"There's no config ""{name}"".";

            if (newName.Length == 0)
                return @"That name can't be a file's name.";

            if (newName == name)
                return null;

            // (Only its case changed: the same file on Windows.)
            if (!newName.Equals(name, StringComparison.OrdinalIgnoreCase) && cfgStorage.Exists(newName + EXTENSION))
                return $@"There's a config ""{newName}"" already.";

            string text = ReadConfig(name) ?? string.Empty;
            cfgStorage.Delete(name + EXTENSION);
            SaveConfig(newName, text);
            return null;
        }

        public void OpenFolder() => cfgStorage.PresentExternally();

        /// <summary>
        /// The settings in use as a config: those not as they come (or all of them), then the key bindings likewise.
        /// </summary>
        public string WriteConfig(bool all = false, string? title = null)
        {
            var text = new StringBuilder();

            text.AppendLine($@"// {title ?? @"Reprise Lazer config"}, written {DateTimeOffset.Now.ToString(@"yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
            text.AppendLine(all ? @"// every setting and key binding" : @"// the settings and key bindings changed from how they come");

            foreach (var group in Variables.Values.Where(v => all || !v.IsDefault).GroupBy(v => v.Group))
            {
                text.AppendLine();
                text.AppendLine($@"// {group.Key}");

                foreach (var variable in group.OrderBy(v => v.Name))
                    text.AppendLine($@"{variable.Name} {quote(variable.Value)}");
            }

            foreach (var scope in keyScopes)
            {
                var current = currentBindings(scope);
                bool wroteHeader = false;

                foreach (var (action, defaults) in scope.Defaults)
                {
                    current.TryGetValue(action, out var keys);
                    keys ??= new List<string>();

                    if (!all && keys.OrderBy(k => k).SequenceEqual(defaults.OrderBy(k => k)))
                        continue;

                    if (!wroteHeader)
                    {
                        text.AppendLine();
                        text.AppendLine($@"// {scope.Name} keys");
                        wroteHeader = true;
                    }

                    text.AppendLine(keys.Count == 0
                        ? $@"unbind {scope.Name} {scope.ActionName(action)}"
                        : $@"bind {scope.Name} {scope.ActionName(action)} {string.Join(' ', keys)}");
                }
            }

            return text.ToString();
        }

        #endregion

        #region Share codes

        private const string share_name_line = @"// name: ";

        /// <summary>A config as one line of text (compressed): "RPR1-...", with its name (taken as it's pasted).</summary>
        public static string CreateShareCode(string configText, string? name = null)
        {
            using (var output = new MemoryStream())
            {
                using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize))
                {
                    // Comments are for reading the file: a code needn't carry them (but for its name).
                    string lines = configLines(configText);

                    if (!string.IsNullOrWhiteSpace(name))
                        lines = share_name_line + configName(name) + '\n' + lines;

                    byte[] bytes = Encoding.UTF8.GetBytes(lines);
                    deflate.Write(bytes, 0, bytes.Length);
                }

                return SHARE_PREFIX + Convert.ToBase64String(output.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }
        }

        /// <summary>A share code's config, or null if it isn't one.</summary>
        public static string? ReadShareCode(string code)
        {
            code = new string(code.Trim().Where(c => !char.IsWhiteSpace(c)).ToArray());

            if (!code.StartsWith(SHARE_PREFIX, StringComparison.OrdinalIgnoreCase))
                return null;

            string base64 = code[SHARE_PREFIX.Length..].Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');

            try
            {
                using (var input = new MemoryStream(Convert.FromBase64String(base64)))
                using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
                using (var reader = new StreamReader(inflate, Encoding.UTF8))
                {
                    var text = new StringBuilder();
                    char[] buffer = new char[4096];
                    int read;

                    // A code's at most a big config: not something that unpacks to gigabytes.
                    while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        text.Append(buffer, 0, read);

                        if (text.Length > 256 * 1024)
                            return null;
                    }

                    return text.ToString();
                }
            }
            catch (Exception e) when (e is FormatException or InvalidDataException)
            {
                return null;
            }
        }

        /// <summary>The name a share code's config was shared under, if it has one.</summary>
        public static string? ShareCodeName(string configText)
        {
            string first = configText.Split('\n')[0].Trim();
            return first.StartsWith(share_name_line, StringComparison.Ordinal) && configName(first[share_name_line.Length..]) is { Length: > 0 } name ? name : null;
        }

        /// <summary>Whether text is a share code (rather than a name).</summary>
        public static bool IsShareCode(string? text) => text != null && text.Trim().StartsWith(SHARE_PREFIX, StringComparison.OrdinalIgnoreCase);

        // A config's commands, as a code carries them: no comments or blank lines.
        private static string configLines(string configText)
            => string.Join('\n', configText.Split('\n').Select(l => stripComment(l).Trim()).Where(l => l.Length > 0));

        /// <summary>Saves a share code's config to the "cfg" folder: under the name given, else the one it was shared under.</summary>
        /// <returns>Its name, or null if the code isn't one.</returns>
        public string? ImportShareCode(string code, string? name = null)
        {
            string? text = ReadShareCode(code);

            if (text == null)
                return null;

            if (string.IsNullOrWhiteSpace(name) || IsShareCode(name) || configName(name).Length == 0)
                name = ShareCodeName(text) ?? @"shared";

            name = configName(name);

            // The same config pasted again: the one already saved.
            if (ReadConfig(name) is string existing && configLines(existing) == configLines(text))
                return name;

            name = uniqueConfigName(name);
            return SaveConfig(name, $@"// {name}, imported from a share code{Environment.NewLine}{configLines(text)}{Environment.NewLine}");
        }

        #endregion

        #region Key bindings

        private class KeyScope
        {
            public string Name = string.Empty;
            public string? RulesetName;
            public int? Variant;
            public Type ActionType = typeof(GlobalAction);

            /// <summary>Each action's keys as it comes (in order).</summary>
            public List<(int Action, List<string> Keys)> Defaults = new List<(int, List<string>)>();

            public string ActionName(int action) => ConsoleVariable.Snake(Enum.GetName(ActionType, action) ?? action.ToString(CultureInfo.InvariantCulture));

            public int? FindAction(string name)
            {
                string wanted = name.Replace(@"_", string.Empty);
                string? match = Enum.GetNames(ActionType).FirstOrDefault(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase));
                return match == null ? null : (int)Enum.Parse(ActionType, match);
            }

            public int DefaultCount(int action) => Defaults.FirstOrDefault(d => d.Action == action).Keys?.Count ?? 0;
        }

        private List<KeyScope> keyScopes => scopes ??= createScopes();

        private List<KeyScope> createScopes()
        {
            var list = new List<KeyScope>();

            if (realm == null)
                return list;

            list.Add(scopeFrom(@"global", null, null, new GlobalActionContainer(null).DefaultKeyBindings));

            if (rulesets != null)
            {
                foreach (var info in rulesets.AvailableRulesets)
                {
                    var ruleset = info.CreateInstance();
                    var variants = ruleset.GameplayVariants.ToList();

                    foreach (int variant in variants)
                    {
                        string variantName = new string(ruleset.GetVariantName(variant).ToString().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
                        string name = variants.Count > 1 && variantName.Length > 0 ? info.ShortName + variantName : info.ShortName;

                        list.Add(scopeFrom(name, info.ShortName, variant, ruleset.GetDefaultKeyBindings(variant)));
                    }
                }
            }

            return list;
        }

        private static KeyScope scopeFrom(string name, string? rulesetName, int? variant, IEnumerable<IKeyBinding> defaults)
        {
            var bindings = defaults.ToList();
            var scope = new KeyScope
            {
                Name = name,
                RulesetName = rulesetName,
                Variant = variant,
                ActionType = bindings.FirstOrDefault()?.Action.GetType() ?? typeof(GlobalAction),
            };

            foreach (var group in bindings.GroupBy(b => (int)b.Action))
                scope.Defaults.Add((group.Key, group.Select(b => formatKeys(b.KeyCombination)).Where(k => k.Length > 0).ToList()));

            return scope;
        }

        private KeyScope? findScope(string name) => keyScopes.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

        private Dictionary<int, List<string>> currentBindings(KeyScope scope)
        {
            if (realm == null)
                return new Dictionary<int, List<string>>();

            string? rulesetName = scope.RulesetName;
            int? variant = scope.Variant;

            return realm.Run(r => r.All<RealmKeyBinding>()
                                   .Where(b => b.RulesetName == rulesetName && b.Variant == variant)
                                   .AsEnumerable()
                                   .GroupBy(b => b.ActionInt)
                                   .ToDictionary(g => g.Key, g => g.Select(b => formatKeys(b.KeyCombination)).Where(k => k.Length > 0).ToList()));
        }

        /// <summary>An action's keys made exactly these (none, to unbind it).</summary>
        private void setBindings(KeyScope scope, int action, IReadOnlyList<KeyCombination> keys)
        {
            // Never fewer rows than it comes with: the game puts back the defaults of those missing on its next start.
            int rows = Math.Max(keys.Count, scope.DefaultCount(action));

            string? rulesetName = scope.RulesetName;
            int? variant = scope.Variant;

            realm!.Write(r =>
            {
                var existing = r.All<RealmKeyBinding>().Where(b => b.RulesetName == rulesetName && b.Variant == variant && b.ActionInt == action).ToList();

                foreach (var binding in existing)
                    r.Remove(binding);

                for (int i = 0; i < rows; i++)
                {
                    var combination = i < keys.Count ? keys[i] : new KeyCombination(InputKey.None);
                    r.Add(new RealmKeyBinding(Enum.ToObject(scope.ActionType, action), combination, scope.RulesetName, scope.Variant));
                }
            });
        }

        private static string formatKeys(KeyCombination combination)
            => string.Join('+', combination.Keys.Where(k => k != InputKey.None).Select(formatKey));

        /// <summary>A key as configs write it: CS's names where it has one (mouse1, ctrl), the game's otherwise.</summary>
        private static string formatKey(InputKey key)
        {
            switch (key)
            {
                case InputKey.MouseLeft: return @"mouse1";
                case InputKey.MouseRight: return @"mouse2";
                case InputKey.MouseMiddle: return @"mouse3";
                case InputKey.ExtraMouseButton1: return @"mouse4";
                case InputKey.ExtraMouseButton2: return @"mouse5";
                case InputKey.Control: return @"ctrl";
                case InputKey.Tilde: return @"grave";
                case InputKey.MouseWheelUp: return @"mwheelup";
                case InputKey.MouseWheelDown: return @"mwheeldown";
            }

            string name = key.ToString().ToLowerInvariant();
            return name.StartsWith(@"number", StringComparison.Ordinal) && name.Length == 7 ? name[6..] : name;
        }

        private static readonly Dictionary<string, InputKey> key_aliases = new Dictionary<string, InputKey>
        {
            [@"mouse1"] = InputKey.MouseLeft,
            [@"mouse2"] = InputKey.MouseRight,
            [@"mouse3"] = InputKey.MouseMiddle,
            [@"mouse4"] = InputKey.ExtraMouseButton1,
            [@"mouse5"] = InputKey.ExtraMouseButton2,
            [@"ctrl"] = InputKey.Control,
            [@"alt"] = InputKey.Alt,
            [@"esc"] = InputKey.Escape,
            [@"`"] = InputKey.Tilde,
            [@"grave"] = InputKey.Tilde,
            [@"del"] = InputKey.Delete,
            [@"return"] = InputKey.Enter,
            [@"mwheelup"] = InputKey.MouseWheelUp,
            [@"mwheeldown"] = InputKey.MouseWheelDown,
        };

        private static KeyCombination? parseKeys(string text)
        {
            var keys = new List<InputKey>();

            foreach (string part in text.Split('+', StringSplitOptions.RemoveEmptyEntries))
            {
                string name = part.Trim().ToLowerInvariant();

                if (key_aliases.TryGetValue(name, out var aliased))
                    keys.Add(aliased);
                else if (name.Length == 1 && char.IsDigit(name[0]) && Enum.TryParse($@"Number{name}", true, out InputKey number))
                    keys.Add(number);
                else if (Enum.TryParse(name, true, out InputKey key) && !int.TryParse(name, out _))
                    keys.Add(key);
                else
                    return null;
            }

            if (keys.Count == 0)
                return null;

            return new KeyCombination(keys.ToArray());
        }

        #endregion

        #region Commands

        private class Command
        {
            public string Usage = string.Empty;
            public string Help = string.Empty;
            public Action<string[]> Run = _ => { };
        }

        private void command(string name, string usage, string help, Action<string[]> run)
            => commands[name] = new Command { Usage = usage, Help = help, Run = run };

        public IEnumerable<string> CommandNames => commands.Keys;

        private void addCommands()
        {
            command(@"help", @"help [command]", @"What there is, or what one command does.", args =>
            {
                if (args.Length > 0 && commands.TryGetValue(args[0].ToLowerInvariant(), out var c))
                {
                    Print(c.Usage);
                    Print($@"  {c.Help}", ConsoleLineType.Hint);
                    return;
                }

                Print(@"Type a setting's name to see it, its name and a value to set it (""dim_level 1"", ""dim 1"").");
                Print(@"Settings: ""find <text>"" or ""cvarlist"". Keys: ""bind"", ""unbind"", ""binds"".", ConsoleLineType.Hint);

                foreach (var c2 in commands.Values.OrderBy(c2 => c2.Usage))
                    Print($@"  {c2.Usage}  —  {c2.Help}", ConsoleLineType.Hint);
            });

            command(@"find", @"find <text>", @"Settings and commands with this in their name or description.", args =>
            {
                string text = string.Join(' ', args).ToLowerInvariant();

                if (text.Length == 0)
                {
                    Error(@"find what?");
                    return;
                }

                var found = Variables.Values.Where(v => v.Name.Contains(text, StringComparison.Ordinal) || v.Description.Contains(text, StringComparison.OrdinalIgnoreCase))
                                     .OrderBy(v => v.Name).ToList();

                foreach (var v in found)
                    Print($@"{v.Name} = {v.Value}{(string.IsNullOrEmpty(v.Description) ? string.Empty : $@"  —  {v.Description}")}");

                foreach (var c in commands.Where(c => c.Key.Contains(text, StringComparison.Ordinal)))
                    Print($@"{c.Value.Usage}  —  {c.Value.Help}", ConsoleLineType.Hint);

                if (found.Count == 0 && !commands.Keys.Any(k => k.Contains(text, StringComparison.Ordinal)))
                    Print($@"Nothing has ""{text}"" in it.", ConsoleLineType.Hint);
            });

            command(@"cvarlist", @"cvarlist [group]", @"Every setting (game, input, framework, or a mode: osu, taiko, fruits, mania).", args =>
            {
                foreach (var v in Variables.Values.Where(v => args.Length == 0 || v.Group == args[0].ToLowerInvariant()).OrderBy(v => v.Group).ThenBy(v => v.Name))
                    Print($@"{v.Name} = {v.Value}");

                Print($@"{Variables.Count} settings.", ConsoleLineType.Hint);
            });

            command(@"reset", @"reset <setting>", @"A setting back to how it comes.", args =>
            {
                foreach (string name in args)
                {
                    if (FindVariable(name) is ConsoleVariable v)
                    {
                        v.Reset();
                        Print($@"{v.Name} = {v.Value}");
                    }
                    else
                        Error($@"Unknown setting ""{name}"".");
                }
            });

            command(@"toggle", @"toggle <setting> [value value ...]", @"A switch flipped, or a setting stepped through the values given.", args =>
            {
                if (args.Length == 0 || FindVariable(args[0]) is not ConsoleVariable v)
                {
                    Error(args.Length == 0 ? @"toggle what?" : $@"Unknown setting ""{args[0]}"".");
                    return;
                }

                string next;

                if (args.Length > 1)
                {
                    int at = Array.FindIndex(args, 1, a => string.Equals(a, v.Value, StringComparison.OrdinalIgnoreCase));
                    next = args[at < 0 || at == args.Length - 1 ? 1 : at + 1];
                }
                else if (v.IsSwitch)
                    next = v.Value == @"1" ? @"0" : @"1";
                else
                {
                    Error($@"{v.Name} isn't a switch: give the values to step through.");
                    return;
                }

                if (v.Set(next) is string error)
                    Error(error);
                else
                    Print($@"{v.Name} = {v.Value}");
            });

            command(@"bind", @"bind <group> <action> [key key ...]", @"An action's keys, made exactly these (""bind osu left_button z mouse1""). Keys for a mode: osu, taiko, fruits, mania4k ...; global for the game's.", args =>
            {
                if (args.Length == 0)
                {
                    Print($@"Key groups: {string.Join(", ", keyScopes.Select(s => s.Name))}. ""binds <group>"" lists their actions.", ConsoleLineType.Hint);
                    return;
                }

                if (!resolveAction(args, out var scope, out int action))
                    return;

                if (args.Length == 2)
                {
                    currentBindings(scope).TryGetValue(action, out var keys);
                    Print($@"{scope.Name} {scope.ActionName(action)} = {(keys?.Count > 0 ? string.Join(' ', keys) : @"(none)")}");
                    return;
                }

                var combinations = new List<KeyCombination>();

                foreach (string text in args.Skip(2))
                {
                    if (string.Equals(text, @"none", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (parseKeys(text) is not KeyCombination combination)
                    {
                        Error($@"bind: ""{text}"" isn't a key (z, space, mouse1, ctrl+t, f2 ...).");
                        return;
                    }

                    combinations.Add(combination);
                }

                setBindings(scope, action, combinations);
            });

            command(@"unbind", @"unbind <group> <action>", @"An action left without keys.", args =>
            {
                if (resolveAction(args, out var scope, out int action))
                    setBindings(scope, action, Array.Empty<KeyCombination>());
            });

            command(@"binds", @"binds <group>", @"A key group's actions and their keys (global, osu, taiko, fruits, mania4k ...).", args =>
            {
                var scope = findScope(args.Length > 0 ? args[0] : @"global");

                if (scope == null)
                {
                    Error($@"Key groups: {string.Join(", ", keyScopes.Select(s => s.Name))}.");
                    return;
                }

                var current = currentBindings(scope);

                foreach (var (action, _) in scope.Defaults)
                {
                    current.TryGetValue(action, out var keys);
                    Print($@"{scope.ActionName(action)} = {(keys?.Count > 0 ? string.Join(' ', keys) : @"(none)")}");
                }
            });

            command(@"exec", @"exec <config>", @"Runs a config from the cfg folder (configs lists them).", args =>
            {
                if (args.Length == 0)
                    Error(@"exec what?");
                else
                    Exec(args[0]);
            });

            command(@"writecfg", @"writecfg <name> [all]", @"The settings and keys changed from how they come (or all) written to a config.", args =>
            {
                if (args.Length == 0)
                {
                    Error(@"writecfg what?");
                    return;
                }

                bool everything = args.Length > 1 && args[1].Equals(@"all", StringComparison.OrdinalIgnoreCase);

                if (SaveConfig(args[0], WriteConfig(everything)) is string saved)
                    Print($@"Wrote {saved}{EXTENSION}.", ConsoleLineType.Success);
            });

            command(@"configs", @"configs", @"The configs in the cfg folder.", _ =>
            {
                RefreshConfigs();

                if (configs.Count == 0)
                    Print(@"No configs yet: writecfg <name> writes one.", ConsoleLineType.Hint);

                foreach (string name in configs)
                    Print(name == AUTOEXEC ? $@"{name}  (runs on every start)" : name);
            });

            command(@"cfg_folder", @"cfg_folder", @"Opens the cfg folder.", _ => OpenFolder());

            command(@"share", @"share [config | all]", @"A share code to the clipboard: of a config, or of the settings changed from how they come (or all).", args =>
            {
                string? text = args.Length == 0 || args[0].Equals(@"all", StringComparison.OrdinalIgnoreCase)
                    ? WriteConfig(args.Length > 0)
                    : ReadConfig(args[0]);

                if (text == null)
                {
                    Error($@"There's no config ""{args[0]}"".");
                    return;
                }

                string code = CreateShareCode(text, args.Length == 0 || args[0].Equals(@"all", StringComparison.OrdinalIgnoreCase) ? null : args[0]);
                Clipboard?.SetText(code);
                Print(code);
                Print($@"Copied ({code.Length} characters). Someone runs ""import <code>"" to get it.", ConsoleLineType.Success);
            });

            command(@"import", @"import <code> [name]", @"Saves a share code's config to the cfg folder (exec it then to load it).", args =>
            {
                if (args.Length == 0)
                {
                    Error(@"import what? (a code: RPR1-...)");
                    return;
                }

                if (ImportShareCode(args[0], args.Length > 1 ? args[1] : null) is string name)
                    Print($@"Saved as {name}{EXTENSION}: ""exec {name}"" to load it.", ConsoleLineType.Success);
                else
                    Error(@"That isn't a share code (they start RPR1-).");
            });

            command(@"rename", @"rename <config> <new name>", @"Renames a config.", args =>
            {
                if (args.Length < 2)
                {
                    Error(@"rename what to what? (rename <config> <new name>)");
                    return;
                }

                if (RenameConfig(args[0], args[1]) is string error)
                    Error(error);
                else
                    Print($@"Renamed {configName(args[0])} to {configName(args[1])}.", ConsoleLineType.Success);
            });

            command(@"echo", @"echo <text>", @"Prints the text.", args => Print(string.Join(' ', args)));

            command(@"clear", @"clear", @"Empties the console.", _ =>
            {
                log.Clear();
                Cleared?.Invoke();
            });
        }

        private bool resolveAction(string[] args, out KeyScope scope, out int action)
        {
            scope = null!;
            action = 0;

            if (args.Length < 2)
            {
                Error(@"Which keys and action? (""bind osu left_button z"")");
                return false;
            }

            if (findScope(args[0]) is not KeyScope found)
            {
                Error($@"""{args[0]}"" isn't a key group: {string.Join(", ", keyScopes.Select(s => s.Name))}.");
                return false;
            }

            if (found.FindAction(args[1]) is not int foundAction || found.Defaults.All(d => d.Action != foundAction))
            {
                Error($@"{found.Name} has no ""{args[1]}"": ""binds {found.Name}"" lists its actions.");
                return false;
            }

            scope = found;
            action = foundAction;
            return true;
        }

        /// <summary>What could come next after this text (for Tab).</summary>
        public IEnumerable<string> Complete(string text)
        {
            var tokens = tokenise(text);
            bool newWord = text.EndsWith(' ');
            int index = newWord ? tokens.Count : Math.Max(0, tokens.Count - 1);
            string partial = newWord || tokens.Count == 0 ? string.Empty : tokens[^1].ToLowerInvariant();

            IEnumerable<string> options;

            if (index == 0)
                options = commands.Keys.Concat(Variables.Keys).Concat(aliases.Keys);
            else
            {
                string first = tokens[0].ToLowerInvariant();

                switch (first)
                {
                    case @"exec":
                    case @"share" or @"rename" when index == 1:
                        options = configs;
                        break;

                    case @"bind" or @"unbind" or @"binds" when index == 1:
                        options = keyScopes.Select(s => s.Name);
                        break;

                    case @"bind" or @"unbind" when index == 2:
                        var scope = findScope(tokens[1]);
                        options = scope?.Defaults.Select(d => scope.ActionName(d.Action)) ?? Enumerable.Empty<string>();
                        break;

                    case @"reset" or @"toggle" when index == 1:
                    case @"help" when index == 1:
                        options = first == @"help" ? commands.Keys : Variables.Keys;
                        break;

                    case @"cvarlist":
                        options = Variables.Values.Select(v => v.Group).Distinct();
                        break;

                    default:
                        options = index == 1 && FindVariable(first) is ConsoleVariable v ? v.Choices ?? (v.IsSwitch ? new[] { @"0", @"1" } : Enumerable.Empty<string>()) : Enumerable.Empty<string>();
                        break;
                }
            }

            return options.Where(o => o.StartsWith(partial, StringComparison.OrdinalIgnoreCase)).Distinct().OrderBy(o => o.Length).ThenBy(o => o);
        }

        #endregion

        #region Printing and parsing

        public void Print(string text, ConsoleLineType type = ConsoleLineType.Normal)
        {
            var line = new ConsoleLine(text, type);

            log.Add(line);

            if (log.Count > max_log)
                log.RemoveRange(0, log.Count - max_log);

            Printed?.Invoke(line);
        }

        public void Error(string text) => Print(text, ConsoleLineType.Error);

        private static string quote(string value) => value.Length == 0 || value.Any(char.IsWhiteSpace) || value.Contains(';') ? $@"""{value.Replace("\"", "'")}""" : value;

        private static string stripComment(string line)
        {
            bool quoted = false;

            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"')
                    quoted = !quoted;
                else if (!quoted && line[i] == '/' && i + 1 < line.Length && line[i + 1] == '/')
                    return line[..i];
            }

            return line;
        }

        private static IEnumerable<string> splitCommands(string line)
        {
            bool quoted = false;
            int start = 0;

            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"')
                    quoted = !quoted;
                else if (!quoted && line[i] == ';')
                {
                    yield return line[start..i];
                    start = i + 1;
                }
            }

            yield return line[start..];
        }

        private static List<string> tokenise(string command)
        {
            var tokens = new List<string>();
            var current = new StringBuilder();
            bool quoted = false, any = false;

            foreach (char c in command)
            {
                if (c == '"')
                {
                    quoted = !quoted;
                    any = true;
                }
                else if (char.IsWhiteSpace(c) && !quoted)
                {
                    if (any)
                        tokens.Add(current.ToString());

                    current.Clear();
                    any = false;
                }
                else
                {
                    current.Append(c);
                    any = true;
                }
            }

            if (any)
                tokens.Add(current.ToString());

            return tokens;
        }

        private static string configName(string name)
        {
            name = name.Trim();

            if (name.EndsWith(EXTENSION, StringComparison.OrdinalIgnoreCase))
                name = name[..^EXTENSION.Length];

            var invalid = Path.GetInvalidFileNameChars();
            name = new string(name.Where(c => !invalid.Contains(c)).ToArray()).Trim();

            // A name, not a paragraph (or a pasted share code).
            if (name.Length > 48)
                name = name[..48].Trim();

            return name.TrimEnd('.');
        }

        private string uniqueConfigName(string name)
        {
            RefreshConfigs();

            if (!configs.Contains(name, StringComparer.OrdinalIgnoreCase))
                return name;

            for (int i = 2;; i++)
            {
                string numbered = $@"{name}_{i}";

                if (!configs.Contains(numbered, StringComparer.OrdinalIgnoreCase))
                    return numbered;
            }
        }

        #endregion
    }

    public enum ConsoleLineType
    {
        Normal,
        Input,
        Hint,
        Success,
        Error,
    }

    public record ConsoleLine(string Text, ConsoleLineType Type);
}
