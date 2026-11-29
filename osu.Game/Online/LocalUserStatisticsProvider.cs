// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Users;

namespace osu.Game.Online
{
    /// <summary>
    /// A component that keeps track of the latest statistics for the local user.
    /// </summary>
    public partial class LocalUserStatisticsProvider : Component
    {
        /// <summary>
        /// Invoked whenever a change occured to the statistics of any ruleset,
        /// either due to change in local user (log out and log in) or as a result of score submission.
        /// </summary>
        /// <remarks>
        /// This does not guarantee the presence of the old statistics,
        /// specifically in the case of initial population or change in local user.
        /// </remarks>
        public event Action<UserStatisticsUpdate>? StatisticsUpdated;

        [Resolved]
        private RulesetStore rulesets { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        private readonly IBindable<APIUser> localUser = new Bindable<APIUser>();

        private readonly Dictionary<string, UserStatistics> statisticsCache = new Dictionary<string, UserStatistics>();

        // Reprise: "Rank on osu!" (OsuSetting.BanchoRank): the server's statistics (with our own rank) for each ruleset, and where their pp
        // would place on osu!'s own ranking; the shown statistics (statisticsCache) carry that place instead while it's on.
        private readonly Dictionary<string, (RulesetInfo Ruleset, UserStatistics Statistics)> ownStatistics = new Dictionary<string, (RulesetInfo, UserStatistics)>();
        private readonly Dictionary<string, BanchoRank> banchoRanks = new Dictionary<string, BanchoRank>();
        private readonly Bindable<bool> banchoRank = new Bindable<bool>();

        [Resolved(canBeNull: true)]
        private OsuConfigManager? config { get; set; }

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        /// <summary>
        /// Returns the <see cref="UserStatistics"/> currently available for the given ruleset.
        /// This may return null if the requested statistics has not been fetched before yet.
        /// </summary>
        /// <param name="ruleset">The ruleset to return the corresponding <see cref="UserStatistics"/> for.</param>
        public UserStatistics? GetStatisticsFor(RulesetInfo ruleset) => statisticsCache.GetValueOrDefault(ruleset.ShortName);

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (config != null)
            {
                config.BindWith(OsuSetting.BanchoRank, banchoRank);
                // Every ruleset's statistics shown again, with the other rank.
                banchoRank.BindValueChanged(_ =>
                {
                    foreach (var (ruleset, statistics) in ownStatistics.Values.ToArray())
                        UpdateStatistics(statistics, ruleset);
                });
            }

            localUser.BindTo(api.LocalUser);
            localUser.BindValueChanged(_ =>
            {
                // queuing up requests directly on user change is unsafe, as the API status may have not been updated yet.
                // schedule a frame to allow the API to be in its correct state sending requests.
                Schedule(initialiseStatistics);
            }, true);
        }

        private void initialiseStatistics()
        {
            statisticsCache.Clear();
            ownStatistics.Clear();
            banchoRanks.Clear();

            if (api.LocalUser.Value == null || api.LocalUser.Value.Id <= 1)
                return;

            foreach (var ruleset in rulesets.AvailableRulesets.Where(r => r.IsLegacyRuleset()))
            {
                RefetchStatistics(ruleset);

                switch (ruleset.ShortName)
                {
                    case RulesetInfo.OSU_MODE_SHORTNAME:
                        RefetchStatistics(ruleset.CreateSpecialRuleset(RulesetInfo.OSU_RELAX_MODE_SHORTNAME, RulesetInfo.OSU_RELAX_ONLINE_ID));
                        RefetchStatistics(ruleset.CreateSpecialRuleset(RulesetInfo.OSU_AUTOPILOT_MODE_SHORTNAME, RulesetInfo.OSU_AUTOPILOT_ONLINE_ID));
                        break;

                    case RulesetInfo.TAIKO_MODE_SHORTNAME:
                        RefetchStatistics(ruleset.CreateSpecialRuleset(RulesetInfo.TAIKO_RELAX_MODE_SHORTNAME, RulesetInfo.TAIKO_RELAX_ONLINE_ID));
                        break;

                    case RulesetInfo.CATCH_MODE_SHORTNAME:
                        RefetchStatistics(ruleset.CreateSpecialRuleset(RulesetInfo.CATCH_RELAX_MODE_SHORTNAME, RulesetInfo.CATCH_RELAX_ONLINE_ID));
                        break;
                }
            }
        }

        public void RefetchStatistics(RulesetInfo ruleset, Action<UserStatisticsUpdate>? callback = null)
        {
            if (!ruleset.IsLegacyRuleset())
                throw new InvalidOperationException($@"Retrieving statistics is not supported for ruleset {ruleset.ShortName}");

            var request = new GetUserRequest(api.LocalUser.Value.Id, ruleset);

            request.Success += u =>
            {
                if (!u.HasStatistics)
                {
                    statisticsCache.Remove(ruleset.ShortName);
                    return;
                }

                UpdateStatistics(u.Statistics, ruleset, callback);
            };
            api.Queue(request);
        }

        public void RefetchStatistics(ScoreInfo score, Action<UserStatisticsUpdate>? callback = null)
        {
            var specialRuleset = score.Ruleset.CreateSpecialRulesetByScore(score);
            RefetchStatistics(specialRuleset ?? score.Ruleset, callback);
        }

        protected void UpdateStatistics(UserStatistics newStatistics, RulesetInfo ruleset, Action<UserStatisticsUpdate>? callback = null)
        {
            ownStatistics[ruleset.ShortName] = (ruleset, newStatistics);

            if (!banchoRank.Value || newStatistics.PP is not > 0)
            {
                publish(newStatistics, ruleset, callback);
                return;
            }

            // Reprise: shown with the place its pp would take on osu!'s ranking (our own rank if osu! can't be asked).
            var request = new GetBanchoRankRequest(ruleset.ShortName, newStatistics.PP.Value);
            request.Success += place => Schedule(() =>
            {
                if (place.Rank is not { } rank)
                {
                    publish(newStatistics, ruleset, callback);
                    return;
                }

                var previous = banchoRanks.GetValueOrDefault(ruleset.ShortName);
                banchoRanks[ruleset.ShortName] = place;
                publish(newStatistics.WithGlobalRank(rank), ruleset, callback);

                if (previous?.Rank is { } previousRank && rank < previousRank)
                    notifyRankUp(previousRank, previous.Above, place);
            });
            request.Failure += _ => Schedule(() => publish(newStatistics, ruleset, callback));
            api.Queue(request);
        }

        // Climbing osu!'s (imagined) ranking: by how much, and past whom.
        private void notifyRankUp(int previousRank, BanchoRankNeighbour? previouslyAbove, BanchoRank now)
        {
            if (notifications == null || now.Rank is not { } rank)
                return;

            string passed = previouslyAbove != null && previouslyAbove.Rank >= rank
                ? $@", past {previouslyAbove.Username} ({previouslyAbove.PP:N0}pp)"
                : string.Empty;
            string roughly = now.Estimated ? @" (roughly)" : string.Empty;

            notifications.Post(new SimpleNotification
            {
                Text = $@"On osu!'s ranking you'd now be #{rank:N0}{roughly}: up {previousRank - rank:N0}{passed}!",
                Icon = FontAwesome.Solid.ArrowUp,
            });
        }

        private void publish(UserStatistics newStatistics, RulesetInfo ruleset, Action<UserStatisticsUpdate>? callback)
        {
            var oldStatistics = statisticsCache.GetValueOrDefault(ruleset.ShortName);
            statisticsCache[ruleset.ShortName] = newStatistics;

            var update = new UserStatisticsUpdate(ruleset, oldStatistics, newStatistics);
            callback?.Invoke(update);
            StatisticsUpdated?.Invoke(update);
        }
    }

    public record UserStatisticsUpdate(RulesetInfo Ruleset, UserStatistics? OldStatistics, UserStatistics NewStatistics);
}
