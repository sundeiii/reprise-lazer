// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Skinning;
using osuTK;
using Realms;
using WebCommonStrings = osu.Game.Resources.Localisation.Web.CommonStrings;

namespace osu.Game.Overlays.Settings.Sections
{
    public partial class SkinSection : SettingsSection
    {
        private SkinDropdown skinDropdown;

        public override LocalisableString Header => SkinSettingsStrings.SkinSectionHeader;

        public override Drawable CreateIcon() => new SpriteIcon
        {
            Icon = OsuIcon.SkinB
        };

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { "skins" });

        private readonly List<Live<SkinInfo>> dropdownItems = new List<Live<SkinInfo>>();

        [Resolved]
        private SkinManager skins { get; set; }

        [Resolved]
        private RealmAccess realm { get; set; }

        private IDisposable realmSubscription;

        [BackgroundDependencyLoader(permitNulls: true)]
        private void load([CanBeNull] SkinEditorOverlay skinEditor, OsuConfigManager config)
        {
            Children = new Drawable[]
            {
                new SettingsFilterableGroup
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(ITEM_SPACING_V2),
                    Children = new Drawable[]
                    {
                        new SettingsItemV2(skinDropdown = new SkinDropdown
                        {
                            AlwaysShowSearchBar = true,
                            AllowNonContiguousMatching = true,
                            Caption = SkinSettingsStrings.CurrentSkin,
                            Current = skins.CurrentSkinInfo,
                        }),
                        // This is all super-temporary until we move skin settings to their own panel / overlay.
                        new SettingsButtonRow(
                            new RenameSkinButton { Padding = new MarginPadding { Right = 2.5f }, RelativeSizeAxes = Axes.X, Width = 1 / 3f },
                            new ExportSkinButton { Padding = new MarginPadding { Horizontal = 2.5f }, RelativeSizeAxes = Axes.X, Width = 1 / 3f },
                            new DeleteSkinButton { Padding = new MarginPadding { Left = 2.5f }, RelativeSizeAxes = Axes.X, Width = 1 / 3f }),
                    }
                },
                new SettingsButtonV2
                {
                    Text = LocalisableString.Interpolate($@"{SkinSettingsStrings.SkinLayoutEditor}..."),
                    Action = () => skinEditor?.ToggleVisibility(),
                },
                // Reprise: skins from osu!'s own lazer, picked from a list.
                new ImportLazerSkinsButton(),
                new SkinMixerButton(),
                new SkinModifierButton(),
                // Reprise: osu!stable's layouts a part at a time (with a legacy skin).
                stablePart(config, OsuSetting.StableMainMenu, "osu!stable main menu", "With a legacy skin, the main menu looks like osu!stable's."),
                stablePart(config, OsuSetting.StableSongSelect, "osu!stable song select", "With a legacy skin, song select looks like osu!stable's."),
                stablePart(config, OsuSetting.StableResults, "osu!stable results screen", "With a legacy skin, the results screen looks like osu!stable's."),
                stablePart(config, OsuSetting.StableSettings, "osu!stable settings", "With a legacy skin, the settings look like osu!stable's options panel."),
                stablePart(config, OsuSetting.StablePauseMenu, "osu!stable pause and fail menus", "With a legacy skin, the pause and fail menus look like osu!stable's."),
                stablePart(config, OsuSetting.StableFailAnimation, "osu!stable fail animation",
                    "With a legacy skin, failing is osu!stable's: the song winds down as the notes fall and spin, with no red flash or shrinking."),
                stablePart(config, OsuSetting.StableVolumeControl, "osu!stable volume control",
                    "With a legacy skin, the volume control is osu!stable's: its three circles (effects, master, music)."),
                stablePart(config, OsuSetting.StableMapStart, "osu!stable map start",
                    "With a legacy skin, maps start as in osu!stable: no loading screen (the song fades out while it loads, a spinner if it takes a while), "
                    + "osu!stable's epilepsy warning and its retry count."),
                stablePart(config, OsuSetting.StableChat, "osu!stable chat",
                    "With a legacy skin, the chat (F8) is osu!stable's: along the bottom with its channel tabs. Ctrl+F8 shows the players online above it."),
                new SettingsItemV2(new FormEnumDropdown<osu.Game.Overlays.Chat.ChatLayout>
                {
                    Caption = "Chat layout",
                    HintText = "Lazer's chat as it is today, or as it looked in 2018–2022 (tabs along the top, the channel list above it) or 2017–2018. "
                               + "With a legacy skin and osu!stable chat on, osu!stable's comes first.",
                    Current = config.GetBindable<osu.Game.Overlays.Chat.ChatLayout>(OsuSetting.ChatLayout),
                }),
                stablePart(config, OsuSetting.StableNotifications, "osu!stable notifications",
                    "With a legacy skin, notifications show as osu!stable's bubbles in the bottom right (they're kept in the notifications list too)."),
                new SettingsItemV2(new FormEnumDropdown<osu.Game.Overlays.Volume.StableVolumeStyle>
                {
                    Caption = "osu!stable volume control style",
                    HintText = "Today's osu!stable (its circles in the bottom right, with glowing rings) or 2015's (its purple circles in a row at the bottom).",
                    Current = config.GetBindable<osu.Game.Overlays.Volume.StableVolumeStyle>(OsuSetting.StableVolumeStyle),
                }),
                stablePart(config, OsuSetting.StableGameplayLeaderboard, "osu!stable in-game leaderboard", "With a legacy skin, the leaderboard during gameplay looks like osu!stable's."),
                stablePart(config, OsuSetting.StableGameplayMods, "osu!stable in-game mod icons", "With a legacy skin, the mods during gameplay show as osu!stable's icons."),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "osu!stable intro: countdown and skip",
                    HintText = "osu!stable's \"ready, 3, 2, 1, go\" on maps with a countdown (not in osu!taiko, as stable), and in osu! and osu!catch "
                               + "the intro skip landing where osu!stable's does (before the countdown, else 4 beats before the first object, 8 on fast maps) "
                               + "and only offered when osu!stable offers it.",
                    Current = config.GetBindable<bool>(OsuSetting.StableIntroSkip),
                }),
                stablePart(config, OsuSetting.StableFonts, "osu!stable fonts",
                    "With a legacy skin, song select's leaderboard and the results screen are written in osu!stable's font (Aller), as it writes them."),
                stablePart(config, OsuSetting.StableSkipButton, "osu!stable skip button",
                    "With a legacy skin, the skip button is the skin's own in the bottom right, shown the whole time it can be used, as osu!stable's."),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Use the new results screen",
                    HintText = "The redesigned results screen (osu!'s design team's exploration). osu!stable's layout comes first when that's on with a legacy skin.",
                    Current = config.GetBindable<bool>(OsuSetting.NewResultsScreen),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Use the skin's cursor in menus",
                    HintText = "The skin's cursor and its trail everywhere, not only in gameplay, as in osu!stable.",
                    Current = config.GetBindable<bool>(OsuSetting.SkinCursorInMenus),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Section pass and fail in breaks",
                    HintText = "In long breaks, the skin's section pass or section fail image and sound, as in osu!stable: a pass with at least half health. Skins without them use the classic ones.",
                    Current = config.GetBindable<bool>(OsuSetting.SectionPassFail),
                }),
                new SettingsItemV2(new FormEnumDropdown<StableLayoutVersion>
                {
                    Caption = "osu!stable layout version",
                    HintText = "2015: song select always has stable's own top and bottom, its boxes and its font. Later: skins draw song select's top and bottom. Automatic: Later for skins with their own song select top or bottom.",
                    Current = config.GetBindable<StableLayoutVersion>(OsuSetting.StableLayoutVersion),
                }),
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            realmSubscription = realm.RegisterForNotifications(_ => realm.Realm.All<SkinInfo>()
                                                                         .Where(s => !s.DeletePending)
                                                                         .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase), skinsChanged);

            skinDropdown.Current.BindValueChanged(skin =>
            {
                if (skin.NewValue.ID == SkinInfo.RANDOM_SKIN)
                {
                    // before selecting random, set the skin back to the previous selection.
                    // this is done because at this point it will be random_skin_info, and would
                    // cause SelectRandomSkin to be unable to skip the previous selection.
                    skins.CurrentSkinInfo.Value = skin.OldValue;
                    skins.SelectRandomSkin();
                }
            });
        }

        private static SettingsItemV2 stablePart(OsuConfigManager config, OsuSetting setting, string caption, string hint) =>
            new SettingsItemV2(new FormCheckBox
            {
                Caption = caption,
                HintText = hint,
                Current = config.GetBindable<bool>(setting),
            })
            {
                Keywords = new[] { "stable", "classic", "layout", "legacy" }
            };

        private void skinsChanged(IRealmCollection<SkinInfo> sender, ChangeSet changes)
        {
            // This can only mean that realm is recycling, else we would see the protected skins.
            // Because we are using `Live<>` in this class, we don't need to worry about this scenario too much.
            if (!sender.Any())
                return;
            // For simplicity repopulate the full list.
            dropdownItems.Clear();
            dropdownItems.AddRange(skins.GetAllUsableSkins());

            Schedule(() => skinDropdown.Items = dropdownItems);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            realmSubscription?.Dispose();
        }

        private partial class SkinDropdown : FormDropdown<Live<SkinInfo>>
        {
            protected override LocalisableString GenerateItemText(Live<SkinInfo> item) => item.ToString();
        }

        public partial class RenameSkinButton : SettingsButtonV2, IHasPopover
        {
            [Resolved]
            private SkinManager skins { get; set; }

            private Bindable<Skin> currentSkin;

            [BackgroundDependencyLoader]
            private void load()
            {
                Text = LocalisableString.Interpolate($@"{CommonStrings.Rename}...");
                Action = this.ShowPopover;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                currentSkin = skins.CurrentSkin.GetBoundCopy();
                currentSkin.BindValueChanged(_ => updateState());
                currentSkin.BindDisabledChanged(_ => updateState(), true);
            }

            private void updateState() => Enabled.Value = !currentSkin.Disabled && currentSkin.Value.SkinInfo.PerformRead(s => !s.Protected);

            public Popover GetPopover()
            {
                return new RenameSkinPopover();
            }
        }

        public partial class ExportSkinButton : SettingsButtonV2
        {
            [Resolved]
            private SkinManager skins { get; set; }

            private Bindable<Skin> currentSkin;

            [BackgroundDependencyLoader]
            private void load()
            {
                Text = CommonStrings.Export;
                Action = export;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                currentSkin = skins.CurrentSkin.GetBoundCopy();
                currentSkin.BindValueChanged(_ => updateState());
                currentSkin.BindDisabledChanged(_ => updateState(), true);
            }

            private void updateState() => Enabled.Value = !currentSkin.Disabled && currentSkin.Value.SkinInfo.PerformRead(s => !s.Protected);

            private void export()
            {
                try
                {
                    skins.ExportCurrentSkin();
                }
                catch (Exception e)
                {
                    Logger.Log($"Could not export current skin: {e.Message}", level: LogLevel.Error);
                }
            }
        }

        public partial class DeleteSkinButton : DangerousSettingsButtonV2
        {
            [Resolved]
            private SkinManager skins { get; set; }

            [Resolved(CanBeNull = true)]
            private IDialogOverlay dialogOverlay { get; set; }

            private Bindable<Skin> currentSkin;

            [BackgroundDependencyLoader]
            private void load()
            {
                Text = WebCommonStrings.ButtonsDelete;
                Action = delete;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                currentSkin = skins.CurrentSkin.GetBoundCopy();
                currentSkin.BindValueChanged(_ => updateState());
                currentSkin.BindDisabledChanged(_ => updateState(), true);
            }

            private void updateState() => Enabled.Value = !currentSkin.Disabled && currentSkin.Value.SkinInfo.PerformRead(s => !s.Protected);

            private void delete()
            {
                dialogOverlay?.Push(new SkinDeleteDialog(currentSkin.Value));
            }
        }

        public partial class SkinDeleteDialog : DeletionDialog
        {
            private readonly Skin skin;

            public SkinDeleteDialog(Skin skin)
            {
                this.skin = skin;
                BodyText = skin.SkinInfo.Value.Name;
            }

            [BackgroundDependencyLoader]
            private void load(SkinManager manager)
            {
                DangerousAction = () =>
                {
                    manager.Delete(skin.SkinInfo.Value);
                    manager.CurrentSkinInfo.SetDefault();
                };
            }
        }

        public partial class RenameSkinPopover : OsuPopover
        {
            [Resolved]
            private SkinManager skins { get; set; }

            private readonly FocusedTextBox textBox;

            public RenameSkinPopover()
            {
                AutoSizeAxes = Axes.Both;
                Origin = Anchor.TopCentre;

                RoundedButton renameButton;

                Child = new FillFlowContainer
                {
                    Direction = FillDirection.Vertical,
                    AutoSizeAxes = Axes.Y,
                    Width = 250,
                    Spacing = new Vector2(10f),
                    Children = new Drawable[]
                    {
                        textBox = new FocusedTextBox
                        {
                            PlaceholderText = SkinSettingsStrings.SkinName,
                            FontSize = OsuFont.DEFAULT_FONT_SIZE,
                            RelativeSizeAxes = Axes.X,
                            SelectAllOnFocus = true,
                        },
                        renameButton = new RoundedButton
                        {
                            Height = 40,
                            RelativeSizeAxes = Axes.X,
                            MatchingFilter = true,
                            Text = WebCommonStrings.ButtonsSave,
                        }
                    }
                };

                renameButton.Action += rename;
                textBox.OnCommit += (_, _) => rename();
            }

            protected override void PopIn()
            {
                textBox.Text = skins.CurrentSkinInfo.Value.Value.Name;
                textBox.TakeFocus();

                base.PopIn();
            }

            private void rename()
            {
                skins.Rename(skins.CurrentSkinInfo.Value, textBox.Text);
                PopOut();
            }
        }
    }
}
