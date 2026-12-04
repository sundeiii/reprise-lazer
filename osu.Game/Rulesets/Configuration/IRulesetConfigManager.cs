// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Configuration.Tracking;

namespace osu.Game.Rulesets.Configuration
{
    public interface IRulesetConfigManager : ITrackableConfigManager, IDisposable
    {
        /// <summary>Reprise: the ruleset's settings by name, for configs and the console.</summary>
        IEnumerable<KeyValuePair<string, IBindable>> GetConfigSettings() => Enumerable.Empty<KeyValuePair<string, IBindable>>();
    }
}
