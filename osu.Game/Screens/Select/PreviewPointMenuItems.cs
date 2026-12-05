// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterface;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Reprise: a map's song preview started where it's playing now, or at the map's own preview point again (on this computer only, see
    /// <see cref="LocalPreviewPoints"/>). Offered for the map whose song is playing.
    /// </summary>
    public static class PreviewPointMenuItems
    {
        public static IEnumerable<OsuMenuItem> Create(BeatmapInfo beatmap, WorkingBeatmap playing, LocalPreviewPoints? points)
        {
            var set = beatmap.BeatmapSet;

            if (points == null || set == null || playing.BeatmapSetInfo.ID != set.ID || !playing.TrackLoaded)
                yield break;

            // Where it is as the menu opens (what the player heard), not as it's clicked.
            int time = (int)playing.Track.CurrentTime;

            yield return new OsuMenuItem($@"Set preview point at {TimeSpan.FromMilliseconds(time):m\:ss}", MenuItemType.Standard, () =>
            {
                points.Set(set, time);
                playing.PrepareTrackForPreview(playing.Track.Looping);
            }) { Icon = FontAwesome.Solid.Flag };

            if (points.Has(set))
            {
                yield return new OsuMenuItem(@"Reset preview point", MenuItemType.Standard, () =>
                {
                    points.Reset(set);
                    playing.PrepareTrackForPreview(playing.Track.Looping);
                }) { Icon = FontAwesome.Solid.Undo };
            }
        }
    }
}
