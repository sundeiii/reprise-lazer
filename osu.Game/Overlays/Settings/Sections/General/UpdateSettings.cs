// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Threading.Tasks;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Online.Multiplayer;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;
using osu.Game.Updater;

namespace osu.Game.Overlays.Settings.Sections.General
{
    public partial class UpdateSettings : SettingsSubsection
    {
        protected override LocalisableString Header => GeneralSettingsStrings.UpdateHeader;

        private SettingsButtonV2 checkForUpdatesButton = null!;
        private FormEnumDropdown<ReleaseStream> releaseStreamDropdown = null!;

        private readonly Bindable<SettingsNote.Data?> releaseStreamDropdownNote = new Bindable<SettingsNote.Data?>();

        private readonly Bindable<ReleaseStream> configReleaseStream = new Bindable<ReleaseStream>();

        [Resolved]
        private UpdateManager? updateManager { get; set; }

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        [Resolved]
        private OsuGame? game { get; set; }

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            config.BindWith(OsuSetting.ReleaseStream, configReleaseStream);

            bool isDesktop = RuntimeInfo.IsDesktop;

            // Reprise: a form checkbox as the section's others are (osu!stable's options panel draws those as its own).
            Add(new SettingsItemV2(new FormCheckBox
            {
                Caption = "Disable automatic updates",
                Current = config.GetBindable<bool>(OsuSetting.DisableAutomaticUpdates),
            })
            {
                Keywords = new[] { "update", "automatic", "disable", "reprise" },
            });

            // For simplicity, hide the concept of release streams from mobile users.
            if (isDesktop)
            {
                Add(new SettingsItemV2(releaseStreamDropdown = new FormEnumDropdown<ReleaseStream>
                {
                    Caption = GeneralSettingsStrings.ReleaseStream,
                    Current = { Value = configReleaseStream.Value },
                })
                {
                    Keywords = new[] { @"version" },
                    Note = { BindTarget = releaseStreamDropdownNote },
                    ShowRevertToDefaultButton = updateManager!.FixedReleaseStream == null
                });

                if (updateManager!.FixedReleaseStream != null)
                {
                    configReleaseStream.Value = updateManager.FixedReleaseStream.Value;

                    releaseStreamDropdown.Items = [updateManager.FixedReleaseStream.Value];
                    releaseStreamDropdownNote.Value = new SettingsNote.Data(GeneralSettingsStrings.ChangeReleaseStreamPackageManagerWarning, SettingsNote.Type.Informational);
                    releaseStreamDropdown.Current.Disabled = true;
                }
                else
                {
                    configReleaseStream.BindValueChanged(s =>
                    {
                        releaseStreamDropdownNote.Value = s.NewValue != ReleaseStream.Lazer
                            ? new SettingsNote.Data(GeneralSettingsStrings.ReleaseStreamNonStableUpgradeInformation, SettingsNote.Type.Informational)
                            : null;
                    }, true);
                }

                releaseStreamDropdown.Current.BindValueChanged(releaseStreamChanged);
            }

            Add(checkForUpdatesButton = new SettingsButtonV2
            {
                Text = GeneralSettingsStrings.CheckUpdate,
                Action = () => checkForUpdates().FireAndForget()
            });
        }

        private void releaseStreamChanged(ValueChangedEvent<ReleaseStream> stream)
        {
            switch (stream.NewValue)
            {
                case ReleaseStream.Lazer:
                    configReleaseStream.Value = stream.NewValue;
                    break;

                default:
                    dialogOverlay?.Push(
                        new ConfirmDialog(GeneralSettingsStrings.ChangeReleaseStreamConfirmation,
                            () => configReleaseStream.Value = stream.NewValue,
                            () => releaseStreamDropdown.Current.Value = stream.OldValue)
                        {
                            BodyText = GeneralSettingsStrings.ChangeReleaseStreamConfirmationInfo
                        });
                    break;
            }
        }

        // Reprise: the check under way, shared by clicks made while it runs (a new check would cancel it).
        private Task<bool>? runningCheck;

        // Reprise: as stable's, every click shows its own "checking" and its own answer (the button isn't turned off while one runs).
        private async Task checkForUpdates()
        {
            if (updateManager == null || game == null)
                return;

            var checkingNotification = new ProgressNotification
            {
                Text = GeneralSettingsStrings.CheckingForUpdates,
            };
            notifications?.Post(checkingNotification);

            try
            {
                var check = runningCheck ??= updateManager.CheckForUpdateAsync();
                bool foundUpdate;

                try
                {
                    foundUpdate = await check.ConfigureAwait(true);
                }
                finally
                {
                    if (runningCheck == check)
                        runningCheck = null;
                }

                if (!foundUpdate)
                {
                    notifications?.Post(new SimpleNotification
                    {
                        Text = GeneralSettingsStrings.RunningLatestRelease(game.Version),
                        Icon = FontAwesome.Solid.CheckCircle,
                    });
                }
            }
            catch
            {
            }
            finally
            {
                checkingNotification.CompleteSilently();
            }
        }
    }
}
