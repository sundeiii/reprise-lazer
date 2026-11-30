// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using Newtonsoft.Json;

namespace osu.Game.Online.API.Requests
{
    /// <summary>
    /// Reprise: who's in the game for osu!stable's online users list: how many (stable and lazer players), and the stable players (which the
    /// game's own presence doesn't have) with what stable's list shows of each.
    /// </summary>
    public class GetGamePlayersRequest : APIRequest<GetGamePlayersRequest.Response>
    {
        protected override string Target => @"tomyum/game-players";

        public class Response
        {
            /// <summary>How many are in the game on either client (null when the game server couldn't be asked).</summary>
            [JsonProperty("connected")]
            public int? Connected { get; set; }

            [JsonProperty("stable")]
            public List<StablePlayer> Stable { get; set; } = new List<StablePlayer>();
        }

        public class StablePlayer
        {
            [JsonProperty("userId")]
            public int UserId { get; set; }

            [JsonProperty("username")]
            public string Username { get; set; } = string.Empty;

            /// <summary>What they're doing (stable's bStatus).</summary>
            [JsonProperty("action")]
            public int Action { get; set; }

            /// <summary>The map's name while they're doing something with one.</summary>
            [JsonProperty("actionInfo")]
            public string ActionInfo { get; set; } = string.Empty;

            [JsonProperty("beatmapId")]
            public int BeatmapId { get; set; }

            [JsonProperty("mode")]
            public int Mode { get; set; }

            [JsonProperty("mods")]
            public int Mods { get; set; }

            /// <summary>Their clock's offset from UTC in hours, as their game sent it at login.</summary>
            [JsonProperty("utcOffset")]
            public int UtcOffset { get; set; }

            [JsonProperty("latitude")]
            public float Latitude { get; set; }

            [JsonProperty("longitude")]
            public float Longitude { get; set; }
        }
    }
}
