// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Game.Online;
using osu.Game.Online.API.Requests.Responses;

namespace osu.Game.Screens.Ranking.Modern
{
    /// <summary>
    /// Reprise: what our results screen knows of a play beyond the score itself (reprise.pw's), for the pieces on its page. The skin makes
    /// those (<see cref="Skinning.GlobalSkinnableContainers.ModernResults"/>), so they find this rather than being handed it.
    /// </summary>
    public class ModernResultsDetails
    {
        /// <summary>The play's pp: the server's (Reprise's rules), else what the results screen worked out. Null until known.</summary>
        public IBindable<double?> Performance { get; init; } = new Bindable<double?>();

        /// <summary>Whether the play is the player's best on the beatmap, by the server's scores (null while not known; unused for a score looked at later).</summary>
        public IBindable<bool?>? PersonalBest { get; init; }

        /// <summary>The player's best on the beatmap before this play (the server's), once known.</summary>
        public IBindable<SoloScoreInfo?>? PreviousBest { get; init; }

        /// <summary>What the play did to the player's rank and pp, once the server says (only for a play just set).</summary>
        public IBindable<ScoreBasedUserStatisticsUpdate?>? StatisticsUpdate { get; init; }
    }
}
