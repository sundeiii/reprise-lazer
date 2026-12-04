// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Overlays.Settings.Sections.General
{
    /// <summary>
    /// Reprise: configs (CS's .cfg files): load one, keep the settings in use as one, share one as a code or take someone's.
    /// The console (shift+`) does all of this and more.
    /// </summary>
    public partial class ConfigSettings : SettingsSubsection
    {
        protected override LocalisableString Header => @"Configs";

        [Resolved]
        private ConfigConsole console { get; set; } = null!;

        [Resolved]
        private Clipboard? clipboard { get; set; }

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        private readonly Bindable<string> picked = new Bindable<string>();
        private readonly Bindable<string> name = new Bindable<string>(string.Empty);

        private SettingsButtonV2 loadButton = null!;
        private SettingsButtonV2 shareButton = null!;
        private SettingsButtonV2 deleteButton = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormDropdown<string>
                {
                    Caption = @"Config",
                    HintText = @"Configs are files of settings and keys in the cfg folder, as CS has them. Loading one changes only what's in it. autoexec runs on every start.",
                    ItemSource = console.Configs,
                    Current = picked,
                })
                {
                    Keywords = new[] { "config", "cfg", "profile", "preset", "autoexec", "share", "code" },
                },
                loadButton = new SettingsButtonV2
                {
                    Text = @"Load this config",
                    Action = () => run($@"exec ""{picked.Value}"""),
                },
                shareButton = new SettingsButtonV2
                {
                    Text = @"Copy its share code",
                    TooltipText = @"The config as one line of text, to paste to someone.",
                    Action = () =>
                    {
                        if (console.ReadConfig(picked.Value) is string text)
                        {
                            clipboard?.SetText(ConfigConsole.CreateShareCode(text));
                            notify($@"Copied {picked.Value}'s share code.");
                        }
                    },
                },
                new SettingsItemV2(new FormTextBox
                {
                    Caption = @"New config's name",
                    PlaceholderText = @"relax, tourney_stream...",
                    LengthLimit = 40,
                    Current = name,
                }),
                new SettingsButtonV2
                {
                    Text = @"Save my settings as a config",
                    TooltipText = @"The settings and keys changed from how they come (""writecfg <name> all"" in the console writes every one).",
                    Action = () =>
                    {
                        if (console.SaveConfig(string.IsNullOrWhiteSpace(name.Value) ? @"my_config" : name.Value, console.WriteConfig()) is string saved)
                        {
                            picked.Value = saved;
                            notify($@"Saved your settings as {saved}{ConfigConsole.EXTENSION}.");
                        }

                        name.Value = string.Empty;
                    },
                },
                new SettingsButtonV2
                {
                    Text = @"Paste a share code",
                    TooltipText = @"Someone's config from the code you copied: saved to the cfg folder (under the name above, if there is one) and loaded.",
                    Action = () =>
                    {
                        string? imported = console.ImportShareCode(clipboard?.GetText() ?? string.Empty, string.IsNullOrWhiteSpace(name.Value) ? null : name.Value);

                        if (imported == null)
                        {
                            notify(@"What's copied isn't a share code (they start RPR1-).");
                            return;
                        }

                        name.Value = string.Empty;
                        picked.Value = imported;
                        run($@"exec ""{imported}""");
                        notify($@"Loaded the shared config, saved as {imported}{ConfigConsole.EXTENSION}.");
                    },
                },
                new SettingsButtonV2
                {
                    Text = @"Open the cfg folder",
                    Action = console.OpenFolder,
                },
                deleteButton = new DangerousSettingsButtonV2
                {
                    Text = @"Delete this config",
                    Action = () => console.DeleteConfig(picked.Value),
                },
            };

            console.Configs.BindCollectionChanged((_, _) =>
            {
                if (picked.Value == null || !console.Configs.Contains(picked.Value))
                    picked.Value = console.Configs.Count > 0 ? console.Configs[0] : null!;

                updateButtons();
            }, true);

            picked.BindValueChanged(_ => updateButtons(), true);
        }

        private void updateButtons()
        {
            bool any = !string.IsNullOrEmpty(picked.Value) && console.Configs.Contains(picked.Value);
            loadButton.Enabled.Value = shareButton.Enabled.Value = deleteButton.Enabled.Value = any;
        }

        private void run(string command) => console.Execute(command, false);

        private void notify(string text) => notifications?.Post(new SimpleNotification { Text = text });
    }
}
