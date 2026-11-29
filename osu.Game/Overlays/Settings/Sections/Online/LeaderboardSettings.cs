// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.Leaderboards;

namespace osu.Game.Overlays.Settings.Sections.Online
{
    /// <summary>
    /// Reprise: the account's leaderboard settings (the website's too): osu!'s own (bancho's) top scores on the leaderboards (also
    /// BanchoBot's !bancho), and the Bancho rankings. Read when online, saved there when changed.
    /// </summary>
    public partial class LeaderboardSettings : SettingsSubsection
    {
        protected override LocalisableString Header => "Leaderboards";

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private LeaderboardManager? leaderboardManager { get; set; }

        [Resolved]
        private LocalUserStatisticsProvider? statisticsProvider { get; set; }

        private readonly AccountSetting banchoScores = new AccountSetting(enabled => new BanchoScoresSettingRequest(enabled), r => ((APIRequest<BanchoScoresSettingRequest.Response>)r).Response!.Enabled);
        private readonly AccountSetting banchoRankings = new AccountSetting(enabled => new BanchoRankingsSettingRequest(enabled), r => ((APIRequest<BanchoRankingsSettingRequest.Response>)r).Response!.Enabled);
        private readonly AccountSetting banchoRankingsSolo = new AccountSetting(solo => new BanchoRankingsSettingRequest(solo: solo), r => ((APIRequest<BanchoRankingsSettingRequest.Response>)r).Response!.Solo);

        private readonly IBindable<APIState> apiState = new Bindable<APIState>();

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Bancho rankings",
                    HintText = "Every global rank shown as the place on osu!'s own ranking (osu.ppy.sh's), with Reprise's players put in by their pp: "
                               + "song select, profiles, the rankings (osu!'s whole ranking, with us in it) and your rank after a play. Only what you see changes. "
                               + "Off by default; saved to your account: the same as the website's (user menu, account settings).",
                    Current = banchoRankings.Current,
                })
                {
                    Keywords = new[] { "bancho", "osu!", "ppy", "rank", "ranking", "rankings", "global", "imagine" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Bancho rankings: only me",
                    HintText = "Leave the other Reprise players out: just you among osu!'s players (and anyone's rank as theirs alone among osu!'s). "
                               + "Saved to your account, as the website's.",
                    Current = banchoRankingsSolo.Current,
                })
                {
                    Keywords = new[] { "bancho", "osu!", "rankings", "only", "me", "solo", "filter", "players" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Show osu!'s own (bancho) scores",
                    HintText = "osu.ppy.sh's top scores mixed into the global leaderboards (and the normal plays on the Relax and Autopilot ones), "
                               + "with your place among them. Off by default; saved to your account: the same as the website's setting and BanchoBot's !bancho.",
                    Current = banchoScores.Current,
                })
                {
                    Keywords = new[] { "bancho", "osu!", "ppy", "leaderboard", "scores", "global" },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            apiState.BindTo(api.State);
            apiState.BindValueChanged(state =>
            {
                foreach (var setting in new[] { banchoScores, banchoRankings, banchoRankingsSolo })
                {
                    setting.Current.Disabled = state.NewValue != APIState.Online;

                    if (state.NewValue == APIState.Online)
                        setting.Fetch(api, this);
                }
            }, true);

            // The shown leaderboard again, with or without them.
            banchoScores.Saved = refreshLeaderboard;
            // Every rank again, from the other ranking.
            banchoRankings.Saved = () => statisticsProvider?.RefetchAll();
            banchoRankingsSolo.Saved = () => statisticsProvider?.RefetchAll();

            banchoScores.Watch(api, this);
            banchoRankings.Watch(api, this);
            banchoRankingsSolo.Watch(api, this);
        }

        private void refreshLeaderboard()
        {
            if (leaderboardManager?.CurrentCriteria is { } criteria)
                leaderboardManager.FetchWithCriteria(criteria, forceRefresh: true);
        }

        public override bool AcceptsFocus => false;

        /// <summary>
        /// An on/off setting kept on the player's account: read from it, saved to it when changed here.
        /// </summary>
        private class AccountSetting
        {
            public readonly Bindable<bool> Current = new Bindable<bool>(false);
            public Action? Saved;

            private readonly Func<bool?, APIRequest> createRequest;
            private readonly Func<APIRequest, bool> enabledOf;
            private bool settingFromServer;

            public AccountSetting(Func<bool?, APIRequest> createRequest, Func<APIRequest, bool> enabledOf)
            {
                this.createRequest = createRequest;
                this.enabledOf = enabledOf;
            }

            public void Fetch(IAPIProvider api, LeaderboardSettings owner)
            {
                var request = createRequest(null);
                request.Success += () => owner.Schedule(() =>
                {
                    settingFromServer = true;
                    bool wasDisabled = Current.Disabled;
                    Current.Disabled = false;
                    Current.Value = enabledOf(request);
                    Current.Disabled = wasDisabled;
                    settingFromServer = false;
                });
                api.Queue(request);
            }

            public void Watch(IAPIProvider api, LeaderboardSettings owner)
            {
                Current.BindValueChanged(enabled =>
                {
                    if (settingFromServer)
                        return;

                    var request = createRequest(enabled.NewValue);
                    request.Success += () => owner.Schedule(() => Saved?.Invoke());
                    api.Queue(request);
                });
            }
        }
    }
}
