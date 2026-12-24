// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using osu.Framework;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Configuration.Tracking;
using osu.Framework.Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.Beatmaps.Drawables.Cards;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Overlays.Dashboard.Friends;
using osu.Game.Overlays.Mods.Input;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Screens.OnlinePlay.Lounge.Components;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;
using osu.Game.Skinning;
using osu.Game.Users;

namespace osu.Game.Configuration
{
    public class OsuConfigManager : IniConfigManager<OsuSetting>, IGameplaySettings
    {
        /// <summary>
        /// The server this client plays on (its website and API).
        /// </summary>
        public const string REPRISE_HOST = @"osu.reprise.pw";

        public OsuConfigManager(Storage storage)
            : base(storage)
        {
            migrateCustomApiUrl();
            migrateIntroToCircles();
            migrateStableSettingsSplit();
        }

        /// <summary>
        /// The client plays on reprise.pw now (before: Rinari on rinarii.de, then rinarii.xyz). The default only applies to configs
        /// which have nothing saved, so a saved URL on an old domain would otherwise keep pointing at the old server.
        /// </summary>
        private void migrateCustomApiUrl()
        {
            var customApiUrl = GetBindable<string>(OsuSetting.CustomApiUrl);

            if (string.IsNullOrEmpty(customApiUrl.Value))
                return;

            customApiUrl.Value = Regex.Replace(customApiUrl.Value, @"(?<![\w.-])(?:lazer-api\.)?rinarii\.(?:de|xyz)\b(?![.-])", REPRISE_HOST, RegexOptions.IgnoreCase);
        }

        /// <summary>
        /// Reprise: players on an earlier build are moved to the Circles intro once (the default now); picking another one after that sticks.
        /// </summary>
        private void migrateIntroToCircles()
        {
            var migrated = GetBindable<bool>(OsuSetting.IntroCirclesDefaultApplied);

            if (migrated.Value)
                return;

            SetValue(OsuSetting.IntroSequence, IntroSequence.Circles);
            migrated.Value = true;
        }

        /// <summary>
        /// Reprise: the one osu!stable layouts setting became one per part, and the stable sounds one a few groups (once, on updating):
        /// each starts as the old one was.
        /// </summary>
        private void migrateStableSettingsSplit()
        {
            var migrated = GetBindable<bool>(OsuSetting.StableSettingsSplit);

            if (migrated.Value)
                return;

            bool layouts = Get<bool>(OsuSetting.StableLayouts);

            foreach (var part in new[]
                     {
                         OsuSetting.StableMainMenu, OsuSetting.StableSongSelect, OsuSetting.StableResults, OsuSetting.StablePauseMenu,
                         OsuSetting.StableGameplayLeaderboard, OsuSetting.StableGameplayMods,
                     })
                SetValue(part, layouts);

            SetValue(OsuSetting.StableChatSounds, Get<bool>(OsuSetting.StableSounds));
            migrated.Value = true;
        }

        protected override void InitialiseDefaults()
        {
            // UI/selection defaults
            SetDefault(OsuSetting.Ruleset, string.Empty);
            SetDefault(OsuSetting.Skin, SkinInfo.ARGON_SKIN.ToString());

            SetDefault(OsuSetting.BeatmapDetailTab, BeatmapDetailTab.Local);
            SetDefault(OsuSetting.BeatmapLeaderboardSortMode, LeaderboardSortMode.Score);
            SetDefault(OsuSetting.BeatmapDetailModsFilter, false);

            SetDefault(OsuSetting.ShowConvertedBeatmaps, true);
            SetDefault(OsuSetting.DisplayStarsMinimum, 0.0, 0, 10, 0.1);
            SetDefault(OsuSetting.DisplayStarsMaximum, 10.1, 0, 10.1, 0.1);

            SetDefault(OsuSetting.SongSelectGroupMode, GroupMode.None);
            SetDefault(OsuSetting.SongSelectSortingMode, SortMode.Title);
            SetDefault(OsuSetting.SongSelectCollectionFilter, string.Empty);

            SetDefault(OsuSetting.RandomSelectAlgorithm, RandomSelectAlgorithm.RandomPermutation);
            SetDefault(OsuSetting.ModSelectHotkeyStyle, ModSelectHotkeyStyle.Sequential);
            SetDefault(OsuSetting.ModSelectTextSearchStartsActive, true);

            SetDefault(OsuSetting.ChatDisplayHeight, ChatOverlay.DEFAULT_HEIGHT, 0.2f, 1f, 0.01f);

            SetDefault(OsuSetting.BeatmapListingCardSize, BeatmapCardSize.Normal);
            SetDefault(OsuSetting.BeatmapListingView, Overlays.BeatmapListing.BeatmapListingView.Normal);
            SetDefault(OsuSetting.BeatmapListingFeaturedArtistFilter, true);

            SetDefault(OsuSetting.ProfileCoverExpanded, true);

            SetDefault(OsuSetting.ToolbarClockDisplayMode, ToolbarClockDisplayMode.Full);

            SetDefault(OsuSetting.SongSelectBackgroundBlur, false);
            SetDefault(OsuSetting.SongSelectStoryboard, true);


            SetDefault(OsuSetting.CustomUIHueEnabled, false);
            SetDefault(OsuSetting.CustomUIHue, 320f, 0f, 359f, 1f);
            SetDefault(OsuSetting.CustomUIHueApplyToMenu, true);
            SetDefault(OsuSetting.CustomUIHueApplyToOverlays, true);
            SetDefault(OsuSetting.CustomUIHueApplyToSettingsPanel, true);
            SetDefault(OsuSetting.CustomUIAccentEnabled, false);
            SetDefault(OsuSetting.CustomUIAccentHue, 250f, 0f, 359f, 1f);
            SetDefault(OsuSetting.CustomUIAccentUnlocked, true);
            SetDefault(OsuSetting.UITheme, UIThemeOption.Torii);
            SetDefault(OsuSetting.ToriiAutoHideToolbar, false);
            SetDefault(OsuSetting.ToriiToolbarHintShown, false);
            SetDefault(OsuSetting.ToriiToolbarToggleCount, 0);

            SetDefault(OsuSetting.ToriiSkipBreaksEnabled, true);
            SetDefault(OsuSetting.ToriiSkipBreaksSingleConfirmation, false);
            SetDefault(OsuSetting.ToriiSkipBreaksBriefingSeen, false);
            SetDefault(OsuSetting.ResultScreenStyle, ResultScreenStyle.Default);
            // Online settings
            SetDefault(OsuSetting.Username, string.Empty);
            SetDefault(OsuSetting.Token, string.Empty);

            SetDefault(OsuSetting.AutomaticallyDownloadMissingBeatmaps, true);

            SetDefault(OsuSetting.SavePassword, true).ValueChanged += enabled =>
            {
                if (enabled.NewValue)
                    SetValue(OsuSetting.SaveUsername, true);
                else
                    GetBindable<string>(OsuSetting.Token).SetDefault();
            };

            SetDefault(OsuSetting.SaveUsername, true).ValueChanged += enabled =>
            {
                if (!enabled.NewValue)
                {
                    GetBindable<string>(OsuSetting.Username).SetDefault();
                    SetValue(OsuSetting.SavePassword, false);
                }
            };

            SetDefault(OsuSetting.CustomApiUrl, REPRISE_HOST);

            SetDefault(OsuSetting.ExternalLinkWarning, true);
            SetDefault(OsuSetting.PreferNoVideo, false);
            SetDefault(OsuSetting.BeatmapSetCoverExpanded, false);
            SetDefault(OsuSetting.SongSwapLoop, true);
            SetDefault(OsuSetting.SongSwapKeepPitch, true);
            SetDefault(OsuSetting.SongSwapInstrumental, false);
            SetDefault(OsuSetting.SongSwapBeats, false);

            SetDefault(OsuSetting.ShowOnlineExplicitContent, false);

            SetDefault(OsuSetting.NotifyOnUsernameMentioned, true);
            SetDefault(OsuSetting.NotifyOnPrivateMessage, true);
            SetDefault(OsuSetting.NotifyOnFriendPresenceChange, true);

            // Audio
            SetDefault(OsuSetting.VolumeInactive, 0.25, 0, 1, 0.01);

            SetDefault(OsuSetting.HitsoundVolume, 0.6, 0, 1, 0.01);

            SetDefault(OsuSetting.MenuVoice, true);
            SetDefault(OsuSetting.MenuMusic, true);
            SetDefault(OsuSetting.MenuTips, true);

            SetDefault(OsuSetting.AudioOffset, 0, -500.0, 500.0, 1);

            SetDefault(OsuSetting.AutomaticallyAdjustBeatmapOffset, false);

            // Input
            SetDefault(OsuSetting.MenuCursorSize, 1.0f, 0.5f, 2f, 0.01f);
            SetDefault(OsuSetting.GameplayCursorSize, 1.0f, 0.1f, 2f, 0.01f);
            SetDefault(OsuSetting.GameplayCursorDuringTouch, false);
            SetDefault(OsuSetting.AutoCursorSize, false);

            SetDefault(OsuSetting.MouseDisableButtons, false);
            SetDefault(OsuSetting.MouseDisableWheel, false);
            SetDefault(OsuSetting.ConfineMouseMode, OsuConfineMouseMode.DuringGameplay);

            SetDefault(OsuSetting.TouchDisableGameplayTaps, false);

            // Graphics
            SetDefault(OsuSetting.ShowFpsDisplay, false);

            SetDefault(OsuSetting.ShowStoryboard, true);
            SetDefault(OsuSetting.BeatmapSkins, true);
            SetDefault(OsuSetting.StableLayouts, false);
            SetDefault(OsuSetting.NewResultsScreen, false);
            SetDefault(OsuSetting.SongSelectV1, false);
            SetDefault(OsuSetting.Sounds2023, false);
            SetDefault(OsuSetting.StableSounds, true);
            SetDefault(OsuSetting.StableChatSounds, true);
            SetDefault(OsuSetting.StableSongSelectSounds, true);
            SetDefault(OsuSetting.StableMainMenu, false);
            SetDefault(OsuSetting.StableSongSelect, false);
            SetDefault(OsuSetting.StableResults, false);
            SetDefault(OsuSetting.StablePauseMenu, false);
            SetDefault(OsuSetting.StableFailAnimation, false);
            SetDefault(OsuSetting.StableScoreV1RelaxRedone, false);
            SetDefault(OsuSetting.StableScoreV1StuckRedone, false);
            SetDefault(OsuSetting.HitErrorMeterScale, 1f, 0.5f, 3f, 0.05f);
            SetDefault(OsuSetting.StableProgressDisplay, LegacyProgressDisplay.Pie);
            SetDefault(OsuSetting.StableGameplayLeaderboard, false);
            SetDefault(OsuSetting.StableGameplayMods, false);
            SetDefault(OsuSetting.StableIntroSkip, false);
            SetDefault(OsuSetting.StableSkipButton, false);
            SetDefault(OsuSetting.StableFonts, false);
            SetDefault(OsuSetting.StableSettings, false);
            SetDefault(OsuSetting.StableVolumeControl, false);
            SetDefault(OsuSetting.StableVolumeStyle, Overlays.Volume.StableVolumeStyle.Current);
            SetDefault(OsuSetting.StableNotifications, false);
            SetDefault(OsuSetting.StableMapStart, false);
            SetDefault(OsuSetting.StableChat, false);
            SetDefault(OsuSetting.ChatLayout, Overlays.Chat.ChatLayout.Current);
            SetDefault(OsuSetting.StableChatTicker, false);
            SetDefault(OsuSetting.StableChatAutoHide, true);
            SetDefault(OsuSetting.StableChatTabOrder, string.Empty);
            SetDefault(OsuSetting.RelaxTapping, string.Empty);
            SetDefault(OsuSetting.BtmcCounterSkin, osu.Game.Screens.Play.HUD.Counters.BtmcPerformancePointsCounter.BtmcSkin.Default);
            SetDefault(OsuSetting.RelaxCopyTiming, false);
            SetDefault(OsuSetting.StableSettingsSplit, false);
            SetDefault(OsuSetting.StableOnlineUsersKeyMoved, false);
            SetDefault(OsuSetting.Disclaimer2023, true);
            SetDefault(OsuSetting.Interface2023, false);
            SetDefault(OsuSetting.ModeVariant, string.Empty);
            SetDefault(OsuSetting.SkinCursorInMenus, false);
            SetDefault(OsuSetting.SectionPassFail, false);
            SetDefault(OsuSetting.StablePermanentSongInfo, false);
            SetDefault(OsuSetting.StableMenuTip, 0, 0, 29);
            SetDefault(OsuSetting.StableLayoutVersion, StableLayoutVersion.Automatic);
            SetDefault(OsuSetting.BeatmapColours, true);
            SetDefault(OsuSetting.BeatmapHitsounds, true);

            SetDefault(OsuSetting.CursorRotation, true);

#pragma warning disable CS0612 // Type or member is obsolete (setting default value to avoid risk of any future crashes)
            SetDefault(OsuSetting.MenuParallax, true);
#pragma warning restore CS0612 // Type or member is obsolete
            SetDefault(OsuSetting.MenuParallaxScale, 1.0f, 0.0f, 2.0f, 0.1f);

            // See https://stackoverflow.com/a/63307411 for default sourcing.
            SetDefault(OsuSetting.Prefer24HourTime, !CultureInfoHelper.SystemCulture.DateTimeFormat.ShortTimePattern.Contains(@"tt"));

            // Gameplay
            SetDefault(OsuSetting.PositionalHitsoundsLevel, 0.2f, 0, 1, 0.01f);
            SetDefault(OsuSetting.DimLevel, 0.7, 0, 1, 0.01);
            SetDefault(OsuSetting.BlurLevel, 0, 0, 1, 0.01);
            SetDefault(OsuSetting.LightenDuringBreaks, true);

            SetDefault(OsuSetting.HitLighting, true);
            SetDefault(OsuSetting.StarFountains, true);

            SetDefault(OsuSetting.HUDVisibilityMode, HUDVisibilityMode.Always);
            SetDefault(OsuSetting.ShowHealthDisplayWhenCantFail, true);
            SetDefault(OsuSetting.FadePlayfieldWhenHealthLow, true);
            SetDefault(OsuSetting.KeyOverlay, false);
            SetDefault(OsuSetting.ReplaySettingsOverlay, true);
            SetDefault(OsuSetting.ReplayPlaybackControlsExpanded, true);
            SetDefault(OsuSetting.GameplayLeaderboard, true);
            SetDefault(OsuSetting.AlwaysPlayFirstComboBreak, true);

            SetDefault(OsuSetting.FloatingComments, false);

            SetDefault(OsuSetting.ScoreDisplayMode, ScoringMode.Standardised);

            SetDefault(OsuSetting.IncreaseFirstObjectVisibility, true);
            SetDefault(OsuSetting.GameplayDisableWinKey, true);

            // Update
            SetDefault(OsuSetting.ReleaseStream, ReleaseStream.Lazer);

            SetDefault(OsuSetting.Version, string.Empty);

            SetDefault(OsuSetting.ShowFirstRunSetup, true);
            SetDefault(OsuSetting.ShowMobileDisclaimer, RuntimeInfo.IsMobile);

            SetDefault(OsuSetting.ScreenshotFormat, ScreenshotFormat.Jpg);
            SetDefault(OsuSetting.ScreenshotCaptureMenuCursor, false);

            SetDefault(OsuSetting.Scaling, ScalingMode.Off);
            SetDefault(OsuSetting.SafeAreaConsiderations, true);
            SetDefault(OsuSetting.ScalingBackgroundDim, 0.9f, 0.5f, 1f, 0.01f);

            SetDefault(OsuSetting.ScalingSizeX, 0.8f, 0.2f, 1f, 0.01f);
            SetDefault(OsuSetting.ScalingSizeY, 0.8f, 0.2f, 1f, 0.01f);

            SetDefault(OsuSetting.ScalingPositionX, 0.5f, 0f, 1f, 0.01f);
            SetDefault(OsuSetting.ScalingPositionY, 0.5f, 0f, 1f, 0.01f);

            if (RuntimeInfo.IsMobile)
                SetDefault(OsuSetting.UIScale, 1f, 0.8f, 1.1f, 0.01f);
            else
                SetDefault(OsuSetting.UIScale, 1f, 0.8f, 1.6f, 0.01f);

            SetDefault(OsuSetting.UIHoldActivationDelay, 200.0, 0.0, 500.0, 50.0);

            SetDefault(OsuSetting.IntroSequence, IntroSequence.Circles);
            SetDefault(OsuSetting.IntroCirclesDefaultApplied, false);

            SetDefault(OsuSetting.MenuBackgroundSource, BackgroundSource.Skin);
            SetDefault(OsuSetting.SeasonalBackgroundMode, SeasonalBackgroundMode.Sometimes);

            SetDefault(OsuSetting.FestiveTheming, true);

            SetDefault(OsuSetting.DiscordRichPresence, DiscordRichPresenceMode.Full);

            SetDefault(OsuSetting.EditorDim, 0.25f, 0f, 1f, 0.25f);
            SetDefault(OsuSetting.EditorWaveformOpacity, 0.25f, 0f, 1f, 0.25f);
            SetDefault(OsuSetting.EditorShowHitMarkers, true);
            SetDefault(OsuSetting.EditorAutoSeekOnPlacement, true);
            SetDefault(OsuSetting.EditorLimitedDistanceSnap, false);
            SetDefault(OsuSetting.EditorShowSpeedChanges, false);
            SetDefault(OsuSetting.EditorScaleOrigin, EditorOrigin.GridCentre);
            SetDefault(OsuSetting.EditorRotationOrigin, EditorOrigin.GridCentre);
            SetDefault(OsuSetting.EditorAdjustExistingObjectsOnTimingChanges, true);

            SetDefault(OsuSetting.HideCountryFlags, false);

            SetDefault(OsuSetting.MultiplayerRoomFilter, RoomPermissionsFilter.All);
            SetDefault(OsuSetting.MultiplayerShowInProgressFilter, true);
            SetDefault(OsuSetting.MultiplayerShowFullFilter, false);

            SetDefault(OsuSetting.LastProcessedMetadataId, -1);

            SetDefault(OsuSetting.ComboColourNormalisationAmount, 0.2f, 0f, 1f, 0.01f);
            SetDefault(OsuSetting.UserOnlineStatus, UserStatus.Online);

            SetDefault(OsuSetting.EditorTimelineShowTimingChanges, true);
            SetDefault(OsuSetting.EditorTimelineShowBreaks, true);
            SetDefault(OsuSetting.EditorTimelineShowTicks, true);

            SetDefault(OsuSetting.EditorContractSidebars, false);

            SetDefault(OsuSetting.AlwaysShowHoldForMenuButton, false);
            SetDefault(OsuSetting.AlwaysRequireHoldingForPause, false);
            SetDefault(OsuSetting.EditorShowStoryboard, true);

            SetDefault(OsuSetting.EditorSubmissionNotifyOnDiscussionReplies, true);
            SetDefault(OsuSetting.EditorSubmissionLoadInBrowserAfterSubmission, true);


            // GU specific settings
            SetDefault(OsuSetting.DisableAutomaticUpdates, false);

            SetDefault(OsuSetting.WasSupporter, false);

            // intentionally uses `DateTime?` and not `DateTimeOffset?` because the latter fails due to `DateTimeOffset` not implementing `IConvertible`
            SetDefault(OsuSetting.LastOnlineTagsPopulation, (DateTime?)null);

            SetDefault(OsuSetting.DashboardSortMode, UserSortCriteria.LastVisit);
            SetDefault(OsuSetting.DashboardDisplayStyle, OverlayPanelDisplayStyle.Card);

            SetDefault(OsuSetting.PMFriendsOnly, false);

            SetDefault(OsuSetting.UseResultsV2, false);
        }

        /// <summary>
        /// Reprise: settings configs don't have: the account, the install, the game's own bookkeeping.
        /// </summary>
        private static readonly HashSet<OsuSetting> not_in_configs = new HashSet<OsuSetting>
        {
            OsuSetting.Token, OsuSetting.Username, OsuSetting.SavePassword, OsuSetting.SaveUsername, OsuSetting.UserOnlineStatus,
            OsuSetting.ReleaseStream, OsuSetting.Version, OsuSetting.DisableAutomaticUpdates, OsuSetting.CustomApiUrl,
            OsuSetting.ShowFirstRunSetup, OsuSetting.ShowMobileDisclaimer, OsuSetting.Disclaimer2023, OsuSetting.WasSupporter,
            OsuSetting.LastProcessedMetadataId, OsuSetting.LastOnlineTagsPopulation, OsuSetting.IntroCirclesDefaultApplied,
            OsuSetting.StableLayoutVersion, OsuSetting.StableOnlineUsersKeyMoved, OsuSetting.CustomUIAccentUnlocked,
            OsuSetting.ToriiToolbarHintShown, OsuSetting.ToriiToolbarToggleCount, OsuSetting.ToriiSkipBreaksBriefingSeen,
            OsuSetting.Ruleset,
        };

        /// <summary>Reprise: whether configs (.cfg files, the console) have this setting.</summary>
        public static bool IsInConfigs(OsuSetting setting) => !not_in_configs.Contains(setting);

        /// <summary>Reprise: the settings configs have, for the console.</summary>
        public IEnumerable<KeyValuePair<OsuSetting, IBindable>> GetConfigSettings() => ConfigStore.Where(p => IsInConfigs(p.Key)).ToList();

        protected override bool CheckLookupContainsPrivateInformation(OsuSetting lookup)
        {
            switch (lookup)
            {
                case OsuSetting.Token:
                    return true;
            }

            return false;
        }

        public override TrackedSettings CreateTrackedSettings()
        {
            return new TrackedSettings
            {
                new TrackedSetting<bool>(OsuSetting.ShowFpsDisplay, state => new SettingDescription(
                    rawValue: state,
                    name: GlobalActionKeyBindingStrings.ToggleFPSCounter,
                    value: state ? CommonStrings.Enabled.ToLower() : CommonStrings.Disabled.ToLower(),
                    shortcut: LookupKeyBindings(GlobalAction.ToggleFPSDisplay))
                ),
                new TrackedSetting<bool>(OsuSetting.MouseDisableButtons, disabledState => new SettingDescription(
                    rawValue: !disabledState,
                    name: GlobalActionKeyBindingStrings.ToggleGameplayMouseButtons,
                    value: disabledState ? CommonStrings.Disabled.ToLower() : CommonStrings.Enabled.ToLower(),
                    shortcut: LookupKeyBindings(GlobalAction.ToggleGameplayMouseButtons))
                ),
                // Reprise: the scoring mode, as its key switches it.
                new TrackedSetting<ScoringMode>(OsuSetting.ScoreDisplayMode, mode => new SettingDescription(
                    rawValue: mode,
                    name: GameplaySettingsStrings.ScoreDisplayMode,
                    value: mode.GetLocalisableDescription(),
                    shortcut: LookupKeyBindings(GlobalAction.ToggleScoringMode))
                ),
                new TrackedSetting<bool>(OsuSetting.GameplayLeaderboard, state => new SettingDescription(
                    rawValue: state,
                    name: GlobalActionKeyBindingStrings.ToggleInGameLeaderboard,
                    value: state ? CommonStrings.Enabled.ToLower() : CommonStrings.Disabled.ToLower(),
                    shortcut: LookupKeyBindings(GlobalAction.ToggleInGameLeaderboard))
                ),
                new TrackedSetting<HUDVisibilityMode>(OsuSetting.HUDVisibilityMode, visibilityMode => new SettingDescription(
                    rawValue: visibilityMode,
                    name: GameplaySettingsStrings.HUDVisibilityMode,
                    value: visibilityMode.GetLocalisableDescription(),
                    shortcut: new TranslatableString(@"_", @"{0}: {1} {2}: {3}",
                        GlobalActionKeyBindingStrings.ToggleInGameInterface,
                        LookupKeyBindings(GlobalAction.ToggleInGameInterface),
                        GlobalActionKeyBindingStrings.HoldForHUD,
                        LookupKeyBindings(GlobalAction.HoldForHUD)))
                ),
                new TrackedSetting<ScalingMode>(OsuSetting.Scaling, scalingMode => new SettingDescription(
                        rawValue: scalingMode,
                        name: GraphicsSettingsStrings.ScreenScaling,
                        value: scalingMode.GetLocalisableDescription()
                    )
                ),
                new TrackedSetting<string>(OsuSetting.Skin, skin =>
                {
                    string skinName = string.Empty;

                    if (Guid.TryParse(skin, out var id))
                        skinName = LookupSkinName(id);

                    return new SettingDescription(
                        rawValue: skinName,
                        name: SkinSettingsStrings.SkinSectionHeader,
                        value: skinName,
                        shortcut: new TranslatableString(@"_", @"{0}: {1}",
                            GlobalActionKeyBindingStrings.RandomSkin,
                            LookupKeyBindings(GlobalAction.RandomSkin))
                    );


                }),
                new TrackedSetting<float>(OsuSetting.UIScale, scale => new SettingDescription(
                        rawValue: scale,
                        name: GraphicsSettingsStrings.UIScaling,
                        value: $"{scale:N2}x"
                        // TODO: implement lookup for framework platform key bindings
                    )
                ),
            };
        }

        public Func<Guid, string> LookupSkinName { private get; set; } = _ => @"unknown";
        public Func<GlobalAction, LocalisableString> LookupKeyBindings { private get; set; } = _ => @"unknown";

        IBindable<float> IGameplaySettings.ComboColourNormalisationAmount => GetOriginalBindable<float>(OsuSetting.ComboColourNormalisationAmount);
        IBindable<float> IGameplaySettings.PositionalHitsoundsLevel => GetOriginalBindable<float>(OsuSetting.PositionalHitsoundsLevel);
    }

    // IMPORTANT: These are used in user configuration files.
    // The naming of these keys should not be changed once they are deployed in a release, unless migration logic is also added.
    public enum OsuSetting
    {
        Ruleset,
        Token,
        MenuCursorSize,
        GameplayCursorSize,
        AutoCursorSize,
        GameplayCursorDuringTouch,
        DimLevel,
        BlurLevel,
        EditorDim,
        LightenDuringBreaks,
        ShowStoryboard,
        KeyOverlay,
        GameplayLeaderboard,
        PositionalHitsoundsLevel,
        AlwaysPlayFirstComboBreak,
        FloatingComments,
        HUDVisibilityMode,

        ShowHealthDisplayWhenCantFail,
        FadePlayfieldWhenHealthLow,

        /// <summary>
        /// Disables mouse buttons clicks during gameplay.
        /// </summary>
        MouseDisableButtons,
        MouseDisableWheel,
        ConfineMouseMode,

        /// <summary>
        /// Globally applied audio offset.
        /// This is added to the audio track's current time. Higher values will cause gameplay to occur earlier, relative to the audio track.
        /// </summary>
        AudioOffset,
        ToriiAutoHideToolbar,
        ToriiToolbarHintShown,
        ToriiToolbarToggleCount,
        ToriiSkipBreaksEnabled,
        ToriiSkipBreaksSingleConfirmation,
        ToriiSkipBreaksBriefingSeen,
        UITheme,
        ResultScreenStyle,
        CustomUIHueEnabled,
        CustomUIHue,
        CustomUIHueApplyToMenu,
        CustomUIHueApplyToOverlays,
        CustomUIHueApplyToSettingsPanel,
        CustomUIAccentEnabled,
        CustomUIAccentHue,
        CustomUIAccentUnlocked,
        VolumeInactive,
        MenuMusic,
        MenuVoice,
        MenuTips,
        CursorRotation,

        [Obsolete]
        MenuParallax, // todo: can be removed 20270101

        MenuParallaxScale,
        Prefer24HourTime,
        BeatmapDetailTab,
        BeatmapLeaderboardSortMode,
        BeatmapDetailModsFilter,
        Username,
        ReleaseStream,
        SavePassword,
        SaveUsername,
        DisplayStarsMinimum,
        DisplayStarsMaximum,
        SongSelectGroupMode,
        SongSelectSortingMode,
        SongSelectCollectionFilter,
        RandomSelectAlgorithm,
        ModSelectHotkeyStyle,
        ShowFpsDisplay,
        ChatDisplayHeight,
        BeatmapListingCardSize,

        /// <summary>
        /// The beatmap listing's view, as on the website (<see cref="Overlays.BeatmapListing.BeatmapListingView"/>).
        /// </summary>
        BeatmapListingView,
        ToolbarClockDisplayMode,
        SongSelectBackgroundBlur,
        SongSelectStoryboard,
        Version,
        ShowFirstRunSetup,
        ShowConvertedBeatmaps,
        Skin,
        ScreenshotFormat,
        ScreenshotCaptureMenuCursor,
        BeatmapSkins,
        BeatmapColours,
        BeatmapHitsounds,
        IncreaseFirstObjectVisibility,
        ScoreDisplayMode,
        ExternalLinkWarning,
        PreferNoVideo,
        Scaling,
        ScalingPositionX,
        ScalingPositionY,
        ScalingSizeX,
        ScalingSizeY,
        ScalingBackgroundDim,
        UIScale,
        IntroSequence,
        NotifyOnUsernameMentioned,
        NotifyOnPrivateMessage,
        NotifyOnFriendPresenceChange,
        UIHoldActivationDelay,
        HitLighting,
        StarFountains,
        MenuBackgroundSource,
        GameplayDisableWinKey,
        SeasonalBackgroundMode,
        EditorWaveformOpacity,
        EditorShowHitMarkers,
        EditorAutoSeekOnPlacement,
        DiscordRichPresence,

        ShowOnlineExplicitContent,
        LastProcessedMetadataId,
        SafeAreaConsiderations,
        ComboColourNormalisationAmount,
        ProfileCoverExpanded,
        EditorLimitedDistanceSnap,
        ReplaySettingsOverlay,
        ReplayPlaybackControlsExpanded,
        AutomaticallyDownloadMissingBeatmaps,
        EditorShowSpeedChanges,
        TouchDisableGameplayTaps,
        ModSelectTextSearchStartsActive,
        /// <summary>
        /// The status for the current user to broadcast to other players.
        /// </summary>
        UserOnlineStatus,

        MultiplayerRoomFilter,
        HideCountryFlags,
        EditorTimelineShowTimingChanges,
        EditorTimelineShowTicks,
        AlwaysShowHoldForMenuButton,
        EditorContractSidebars,
        EditorScaleOrigin,
        EditorRotationOrigin,
        EditorTimelineShowBreaks,
        EditorAdjustExistingObjectsOnTimingChanges,
        AlwaysRequireHoldingForPause,
        MultiplayerShowInProgressFilter,
        MultiplayerShowFullFilter,
        BeatmapListingFeaturedArtistFilter,
        ShowMobileDisclaimer,
        EditorShowStoryboard,
        EditorSubmissionNotifyOnDiscussionReplies,
        EditorSubmissionLoadInBrowserAfterSubmission,

        /// <summary>
        /// Cached state of whether local user is a supporter.
        /// Used to allow early checks (ie for startup samples) to be in the correct state, even if the API authentication process has not completed.
        /// </summary>
        WasSupporter,

        LastOnlineTagsPopulation,

        AutomaticallyAdjustBeatmapOffset,

        /// <summary>
        /// Custom API endpoint URL.
        /// </summary>
        CustomApiUrl,

        DashboardSortMode,
        DashboardDisplayStyle,

        /// <summary>
        /// Disables automatic updates for the GU version.
        /// </summary>
        DisableAutomaticUpdates,

        /// <summary>
        /// With a legacy skin, the results screen (and song select) use osu!stable's layouts.
        /// </summary>
        StableLayouts,
        NewResultsScreen,

        /// <summary>
        /// Reprise: song select as lazer had it before its redesign (the carousel on the right, the beatmap's wedge and its
        /// details or leaderboard on the left), instead of the new one.
        /// </summary>
        SongSelectV1,

        /// <summary>Reprise: the menu and interface sounds as lazer had them in 2023 (Audio.Sounds2023Store); applies after a restart.</summary>
        Sounds2023,

        /// <summary>Reprise: osu!stable's typing, chat highlight and multiplayer join/leave sounds (Audio.StableSoundsStore); applies after a restart.</summary>
        StableSounds,

        /// <summary>Reprise: lazer's 2023 startup screen ("this is osu!lazer, the next major update coming to osu!") before the intro.</summary>
        Disclaimer2023,

        /// <summary>Reprise: Relax ("RX") or Autopilot ("AP") when it was last on, else empty (Configuration.ModeVariantMemory).</summary>
        ModeVariant,

        /// <summary>Reprise: the main menu, toolbar, tips and signed-in panel as lazer had them in 2023 (Graphics.Interface2023); after a restart.</summary>
        Interface2023,

        /// <summary>
        /// The skin's cursor (and its trail) in menus too, as osu!stable shows it everywhere.
        /// </summary>
        SkinCursorInMenus,

        /// <summary>
        /// osu!stable's "section pass" / "section fail" (the skin's images and sounds) in long breaks.
        /// </summary>
        SectionPassFail,

        /// <summary>
        /// osu!stable's "PermanentSongInfo": its main menu's song title stays up (toggled with its music bar's info button).
        /// </summary>
        StablePermanentSongInfo,

        /// <summary>
        /// osu!stable's "MenuTip": which of its 30 main menu tips is next (they're shown in turn).
        /// </summary>
        StableMenuTip,

        /// <summary>
        /// Which osu!stable the stable layouts look like (<see cref="Skinning.StableLayoutVersion"/>).
        /// </summary>
        StableLayoutVersion,

        /// <summary>
        /// Blocks private messages, multiplayer room invites, and duel requests from people not on the user's friends list.
        /// </summary>
        PMFriendsOnly,
        HitsoundVolume,

        /// <summary>
        /// Whether to use the new results screen game-wide.
        /// </summary>
        UseResultsV2,

        /// <summary>
        /// Whether festivities such as christmas are applied to the game.
        /// </summary>
        FestiveTheming,

        /// <summary>
        /// Reprise: whether this config has been moved to the Circles intro (once, on updating).
        /// </summary>
        IntroCirclesDefaultApplied,

        /// <summary>
        /// Reprise: whether a beatmap set's page opens with its cover expanded (as it was last left).
        /// </summary>
        BeatmapSetCoverExpanded,

        /// <summary>Reprise: song swap loops songs shorter than the map (a bar-aligned part of them) instead of leaving them out.</summary>
        SongSwapLoop,

        /// <summary>Reprise: song swap keeps a stretched song's pitch (else it's sped up or slowed down like a record).</summary>
        SongSwapKeepPitch,
        SongSwapInstrumental,
        SongSwapBeats,

        /// <summary>Reprise: osu!stable's chat highlight, private message and multiplayer room sounds (<see cref="StableSounds"/> is typing).</summary>
        StableChatSounds,

        /// <summary>Reprise: osu!stable's song select sounds (a set opening, a difficulty picked, a map started) and retry.</summary>
        StableSongSelectSounds,

        /// <summary>Reprise: osu!stable's main menu, with a legacy skin.</summary>
        StableMainMenu,

        /// <summary>Reprise: osu!stable's song select, with a legacy skin.</summary>
        StableSongSelect,

        /// <summary>Reprise: osu!stable's results screen, with a legacy skin.</summary>
        StableResults,

        /// <summary>Reprise: osu!stable's pause and fail menus, with a legacy skin.</summary>
        StablePauseMenu,

        /// <summary>Reprise: osu!stable's fail (the song winding down, the notes falling and turning), with a legacy skin.</summary>
        StableFailAnimation,
        StableScoreV1RelaxRedone,
        StableScoreV1StuckRedone,

        /// <summary>Reprise: the player's own size for hit error meters (the UR bar), on top of every skin's.</summary>
        HitErrorMeterScale,

        /// <summary>Reprise: osu!stable's song progress (its pie, or one of its bars), with a legacy skin.</summary>
        StableProgressDisplay,


        /// <summary>Reprise: osu!stable's in-game leaderboard, with a legacy skin.</summary>
        StableGameplayLeaderboard,

        /// <summary>Reprise: osu!stable's in-game mod icons, with a legacy skin.</summary>
        StableGameplayMods,

        /// <summary>Reprise: osu!stable's countdown, and the intro skip offered and landing as stable's (osu! and catch).</summary>
        StableIntroSkip,

        /// <summary>Reprise: osu!stable's skip button (the skin's play-skip in the bottom right, always shown) with a legacy skin.</summary>
        StableSkipButton,

        /// <summary>Reprise: osu!stable's font (Aller) on song select's leaderboard and the results screen in their osu!stable layouts.</summary>
        StableFonts,

        /// <summary>Reprise: osu!stable's options panel (its sidebar and look) for the settings, with a legacy skin.</summary>
        StableSettings,

        /// <summary>Reprise: osu!stable's volume control (its three circles at the bottom), with a legacy skin.</summary>
        StableVolumeControl,

        /// <summary>Reprise: which osu!stable's volume control (<see cref="Overlays.Volume.StableVolumeStyle"/>).</summary>
        StableVolumeStyle,

        /// <summary>Reprise: osu!stable's notifications (its bubbles in the bottom right), with a legacy skin.</summary>
        StableNotifications,

        /// <summary>Reprise: starting a map as osu!stable does (no loading screen), with a legacy skin.</summary>
        StableMapStart,
        StableChat,

        /// <summary>Reprise: which of lazer's chats is shown (today's, or one of its older ones).</summary>
        ChatLayout,
        StableChatTicker,
        StableChatAutoHide,

        /// <summary>Reprise: the order of osu!stable chat's channel tabs, as the player dragged them (channel names, one a line).</summary>
        StableChatTabOrder,

        /// <summary>Reprise: the player Relax taps like in osu! (a RelaxTappingProfile's name; empty for Relax's own perfect tapping).</summary>
        RelaxTapping,

        /// <summary>Reprise: the BTMC pp counter's look (its Default box or FREEDOM DiVE REiMAGINED), for every skin.</summary>
        BtmcCounterSkin,

        /// <summary>Reprise: Relax hits with that player's timing too (their accuracy and UR), not only their keys and holds.</summary>
        RelaxCopyTiming,

        /// <summary>Reprise: whether <see cref="StableLayouts"/> and <see cref="StableSounds"/> have been split into the settings above (once, on updating).</summary>
        StableSettingsSplit,

        /// <summary>Reprise: whether stable's online users have been moved from Ctrl+F9 (the framework's audio mixer too) to Ctrl+F8 (once).</summary>
        StableOnlineUsersKeyMoved,
    }

    public enum ResultScreenStyle
    {
        Default,
        Clean,
    }
}
