// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Generic;
using Newtonsoft.Json;
using osu.Game.Users;

namespace osu.Game.Online.API.Requests
{
    public class GetTopUsersResponse : ResponseWithCursor
    {
        [JsonProperty("ranking")]
        public List<UserStatistics> Users;

        /// <summary>Reprise: how many there are (the rankings' pages).</summary>
        [JsonProperty("total")]
        public int Total;

        /// <summary>Reprise: the page given (the Bancho rankings can open on the player's own page).</summary>
        [JsonProperty("tomyum_page")]
        public int? Page;
    }
}
