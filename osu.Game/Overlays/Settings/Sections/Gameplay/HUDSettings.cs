// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;

namespace osu.Game.Overlays.Settings.Sections.Gameplay
{
    public partial class HUDSettings : SettingsSubsection
    {
        protected override LocalisableString Header => GameplaySettingsStrings.HUDHeader;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormEnumDropdown<HUDVisibilityMode>
                {
                    Caption = GameplaySettingsStrings.HUDVisibilityMode,
                    Current = config.GetBindable<HUDVisibilityMode>(OsuSetting.HUDVisibilityMode)
                }),
                // Reprise: the BTMC pp counter's look, on every skin.
                new SettingsItemV2(new FormEnumDropdown<osu.Game.Screens.Play.HUD.Counters.BtmcPerformancePointsCounter.BtmcSkin>
                {
                    Caption = "BTMC pp counter skin",
                    HintText = "The BTMC pp counter's look on every skin: its Default box, or FREEDOM DiVE REiMAGINED.",
                    Current = config.GetBindable<osu.Game.Screens.Play.HUD.Counters.BtmcPerformancePointsCounter.BtmcSkin>(OsuSetting.BtmcCounterSkin),
                })
                {
                    Keywords = new[] { "btmc", "pp", "counter", "freedom", "dive", "tosu", "overlay" },
                },
                // Reprise: one size for the UR bar on every skin, instead of resizing it in each.
                new SettingsItemV2(new FormSliderBar<float>
                {
                    Caption = "Hit error meter size",
                    HintText = "The UR bar's size on every skin, on top of the skin's own.",
                    Current = config.GetBindable<float>(OsuSetting.HitErrorMeterScale),
                    KeyboardStep = 0.05f,
                    DisplayAsPercentage = true,
                })
                {
                    Keywords = new[] { "ur", "unstable rate", "bar", "hit error", "scale", "size" },
                },
                // Reprise: stable's choice of song progress, for legacy skins.
                new SettingsItemV2(new FormEnumDropdown<osu.Game.Skinning.LegacyProgressDisplay>
                {
                    Caption = "Song progress (stable skins)",
                    HintText = "As osu!stable shows it: the pie beside the accuracy, or a bar at the top right, the bottom right or along the bottom.",
                    Current = config.GetBindable<osu.Game.Skinning.LegacyProgressDisplay>(OsuSetting.StableProgressDisplay),
                })
                {
                    Keywords = new[] { "progress", "pie", "bar", "song", "stable", "legacy" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = GameplaySettingsStrings.ShowReplaySettingsOverlay,
                    Current = config.GetBindable<bool>(OsuSetting.ReplaySettingsOverlay),
                })
                {
                    Keywords = new[] { "hide" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = GameplaySettingsStrings.AlwaysShowKeyOverlay,
                    Current = config.GetBindable<bool>(OsuSetting.KeyOverlay),
                })
                {
                    Keywords = new[] { "counter" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = GameplaySettingsStrings.AlwaysShowGameplayLeaderboard,
                    Current = config.GetBindable<bool>(OsuSetting.GameplayLeaderboard),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = GameplaySettingsStrings.AlwaysRequireHoldForMenu,
                    Current = config.GetBindable<bool>(OsuSetting.AlwaysRequireHoldingForPause),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = GameplaySettingsStrings.AlwaysShowHoldForMenuButton,
                    Current = config.GetBindable<bool>(OsuSetting.AlwaysShowHoldForMenuButton),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = GameplaySettingsStrings.ShowHealthDisplayWhenCantFail,
                    Current = config.GetBindable<bool>(OsuSetting.ShowHealthDisplayWhenCantFail),
                })
                {
                    Keywords = new[] { "hp", "bar" },
                    ApplyClassicDefault = c => ((IHasCurrentValue<bool>)c).Current.Value = false,
                },
            };
        }
    }
}
