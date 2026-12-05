// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.PreviewPoint;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Reprise: where a map's song preview starts, picked (see <see cref="PreviewPointOverlay"/>), or the map's own preview point again (on this
    /// computer only, see <see cref="LocalPreviewPoints"/>). Offered for the map whose song is playing.
    /// </summary>
    public static class PreviewPointMenuItems
    {
        public static IEnumerable<OsuMenuItem> Create(BeatmapInfo beatmap, WorkingBeatmap playing, LocalPreviewPoints? points, PreviewPointOverlay? overlay)
        {
            var set = beatmap.BeatmapSet;

            if (points == null || overlay == null || set == null || playing.BeatmapSetInfo.ID != set.ID || !playing.TrackLoaded)
                yield break;

            yield return new OsuMenuItem(@"Preview point...", MenuItemType.Standard, overlay.ShowForPlaying) { Icon = FontAwesome.Solid.Flag };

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
