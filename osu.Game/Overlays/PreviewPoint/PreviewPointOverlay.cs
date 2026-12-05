// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps;

namespace osu.Game.Overlays.PreviewPoint
{
    /// <summary>
    /// Reprise: where the playing map's song preview starts, picked on its waveform (or typed, or nudged by beats and bars) and heard from
    /// there, kept on this computer only (see <see cref="LocalPreviewPoints"/>). Opened from a beatmap's menu in song select.
    /// </summary>
    [Cached]
    public partial class PreviewPointOverlay : WizardOverlay
    {
        public PreviewPointOverlay()
            : base(OverlayColourScheme.Purple)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddStep<ScreenPreviewPoint>();

            Header.Title = "preview point";
            Header.Description = "where song select starts playing it";
        }

        // Always for the song playing now, not the one it was last opened (and closed with Back) for.
        protected override bool StartAfreshEachTime => true;

        /// <summary>Opens it for the map that's playing (made afresh each time: see <see cref="StartAfreshEachTime"/>).</summary>
        public void ShowForPlaying()
        {
            if (State.Value == Visibility.Visible)
                Hide();

            Show();
        }

        // Its button saves the point picked as it closes.
        protected override void ShowNextStep()
        {
            (CurrentScreen as ScreenPreviewPoint)?.Save();
            base.ShowNextStep();
        }
    }
}
