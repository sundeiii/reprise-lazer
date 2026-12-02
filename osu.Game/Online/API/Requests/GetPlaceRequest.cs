// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using Newtonsoft.Json;
using osu.Framework.IO.Network;

namespace osu.Game.Online.API.Requests
{
    /// <summary>
    /// Reprise: where a play would place on the map's own leaderboard (one under every player with a better best), for a play that isn't the
    /// player's best (the server keeps no place for one) further down than the leaderboard fetched.
    /// </summary>
    public class GetPlaceRequest : APIRequest<Place>
    {
        private readonly int beatmapId;
        private readonly string ruleset;
        private readonly long score;
        private readonly long? legacyScore;

        public GetPlaceRequest(int beatmapId, string ruleset, long score, long? legacyScore)
        {
            this.beatmapId = beatmapId;
            this.ruleset = ruleset;
            this.score = score;
            this.legacyScore = legacyScore;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();

            req.AddParameter(@"mode", ruleset);
            req.AddParameter(@"score", score.ToString(CultureInfo.InvariantCulture));
            if (legacyScore > 0)
                req.AddParameter(@"legacy_score", legacyScore.Value.ToString(CultureInfo.InvariantCulture));

            return req;
        }

        protected override string Target => $@"beatmaps/{beatmapId}/tomyum-place";
    }

    public class Place
    {
        /// <summary>The place the play would take (null for a Relax or Autopilot board, or when it couldn't be told).</summary>
        [JsonProperty("place")]
        public int? Value { get; set; }
    }
}
