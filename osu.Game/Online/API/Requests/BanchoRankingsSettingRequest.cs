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
    /// <see cref="Enabled"/> is given.
    /// </summary>
    public class BanchoRankingsSettingRequest : APIRequest<BanchoRankingsSettingRequest.Response>
    {
        public readonly bool? Enabled;

        public BanchoRankingsSettingRequest(bool? enabled = null)
        {
            Enabled = enabled;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();

            if (Enabled is bool enabled)
            {
                req.Method = HttpMethod.Put;
                req.AddParameter(@"enabled", enabled ? @"1" : @"0");
            }

            return req;
        }

        protected override string Target => @"me/tomyum-bancho-rankings";

        public class Response
        {
            [JsonProperty("enabled")]
            public bool Enabled { get; set; }
        }
    }
}
