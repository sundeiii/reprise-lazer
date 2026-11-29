// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using Newtonsoft.Json;
using osu.Framework.IO.Network;

namespace osu.Game.Online.API.Requests
{
    /// <summary>
    /// Reprise: where an amount of pp would place on osu!'s own global ranking (osu.ppy.sh's), for "Rank on osu!".
    /// </summary>
    public class GetBanchoRankRequest : APIRequest<BanchoRank>
    {
        public readonly string Ruleset;
        public readonly decimal PP;

        public GetBanchoRankRequest(string ruleset, decimal pp)
        {
            Ruleset = ruleset;
            PP = pp;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            req.AddParameter(@"mode", Ruleset);
            req.AddParameter(@"pp", PP.ToString(CultureInfo.InvariantCulture));
            return req;
        }

        protected override string Target => @"me/tomyum-bancho-rank";
    }

    public class BanchoRank
    {
        /// <summary>The place on osu!'s global ranking (null when osu! couldn't be reached).</summary>
        [JsonProperty("rank")]
        public int? Rank { get; set; }

        /// <summary>Below osu!'s top 10,000, where its ranking can't be read: an estimate.</summary>
        [JsonProperty("estimated")]
        public bool Estimated { get; set; }

        /// <summary>The osu! player just above (in the top 10,000).</summary>
        [JsonProperty("above")]
        public BanchoRankNeighbour? Above { get; set; }
    }

    public class BanchoRankNeighbour
    {
        [JsonProperty("username")]
        public string Username { get; set; } = string.Empty;

        [JsonProperty("pp")]
        public decimal PP { get; set; }

        [JsonProperty("rank")]
        public int Rank { get; set; }
    }
}
