// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Net.Http;
using Newtonsoft.Json;
using osu.Framework.IO.Network;

namespace osu.Game.Online.API.Requests
{
    /// <summary>
    /// Reprise: whether the player sees the Bancho rankings: osu!'s own performance ranking with Reprise's players put in by their pp,
    /// every global rank shown as the place in it (the account's setting, also the website's). Reads it, or sets it when
    /// <see cref="Enabled"/> is given; <see cref="Solo"/>: only the player among osu!'s players (the other Reprise players left out).
    /// </summary>
    public class BanchoRankingsSettingRequest : APIRequest<BanchoRankingsSettingRequest.Response>
    {
        public readonly bool? Enabled;
        public readonly bool? Solo;

        public BanchoRankingsSettingRequest(bool? enabled = null, bool? solo = null)
        {
            Enabled = enabled;
            Solo = solo;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();

            if (Enabled != null || Solo != null)
                req.Method = HttpMethod.Put;

            if (Enabled is bool enabled)
                req.AddParameter(@"enabled", enabled ? @"1" : @"0");

            if (Solo is bool solo)
                req.AddParameter(@"solo", solo ? @"1" : @"0");

            return req;
        }

        protected override string Target => @"me/tomyum-bancho-rankings";

        public class Response
        {
            [JsonProperty("enabled")]
            public bool Enabled { get; set; }

            [JsonProperty("solo")]
            public bool Solo { get; set; }
        }
    }
}
