// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.IO.Network;
using osu.Game.Rulesets;
using osu.Game.Users;

namespace osu.Game.Online.API.Requests
{
    public class GetUserRankingsRequest : GetRankingsRequest<GetTopUsersResponse>
    {
        public readonly UserRankingsType Type;

        private readonly CountryCode countryCode;

        /// <summary>
        /// Reprise: osu!'s own performance ranking (osu.ppy.sh's) with the player where their pp would place them, on their page.
        /// </summary>
        public readonly bool Bancho;

        public GetUserRankingsRequest(RulesetInfo ruleset, UserRankingsType type = UserRankingsType.Performance, int page = 1, CountryCode countryCode = CountryCode.Unknown,
                                      bool bancho = false)
            : base(ruleset, page)
        {
            Type = type;
            this.countryCode = countryCode;
            Bancho = bancho;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();

            if (countryCode != CountryCode.Unknown)
                req.AddParameter("country", countryCode.ToString());

            if (Bancho)
            {
                req.AddParameter("bancho", "1");
                req.AddParameter("around_me", "1");
            }

            return req;
        }

        protected override string TargetPostfix() => Type.ToString().ToLowerInvariant();
    }

    public enum UserRankingsType
    {
        Performance,
        Score
    }
}
