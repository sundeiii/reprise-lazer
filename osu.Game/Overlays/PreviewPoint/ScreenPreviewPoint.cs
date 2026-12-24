// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Audio;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.PreviewPoint
{
    /// <summary>
    /// The playing map's song as a waveform: click or drag on it to put the preview point there (on the nearest beat, unless snapping's off)
    /// and hear it from there; nudge it by beats or bars; or type its time.
    /// </summary>
    [LocalisableDescription(typeof(ScreenPreviewPoint), nameof(Title))]
    public partial class ScreenPreviewPoint : WizardScreen
    {
        public static LocalisableString Title => "Pick where its preview starts";

        public override LocalisableString? NextStepText => "Save";

        [Resolved]
        private IBindable<WorkingBeatmap> working { get; set; } = null!;

        [Resolved]
        private MusicController music { get; set; } = null!;

        [Resolved]
        private LocalPreviewPoints points { get; set; } = null!;

        [Resolved]
        private PreviewPointOverlay overlay { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        /// <summary>The point picked (ms of its song).</summary>
        private readonly BindableDouble chosen = new BindableDouble();

        private readonly BindableBool snap = new BindableBool(true);

        private WorkingBeatmap map = null!;
        private IBeatmap beatmap = null!;
        private double length;
        private int ownPoint;

        private OsuSpriteText timeText = null!;
        private OsuTextFlowContainer description = null!;
        private FormTextBox timeBox = null!;
        private Container chosenMarker = null!;
        private Box playhead = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            map = working.Value;
            beatmap = map.Beatmap;
            length = Math.Max(1, map.Track.Length);
            ownPoint = map.Metadata.PreviewTime;
            chosen.Value = points.Get(map.BeatmapSetInfo) ?? (ownPoint >= 0 ? ownPoint : 0.4 * length);

            Content.Children = new Drawable[]
            {
                new TruncatingSpriteText
                {
                    RelativeSizeAxes = Axes.X,
                    Font = OsuFont.Default.With(size: 22, weight: FontWeight.SemiBold),
                    Colour = OverlayColourProvider.Content1,
                    Text = $"{map.Metadata.Artist} - {map.Metadata.Title}",
                },
                description = new OsuTextFlowContainer(t => t.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Colour = OverlayColourProvider.Content2,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
                new Timeline(this)
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 110,
                    Masking = true,
                    CornerRadius = 10,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = OverlayColourProvider.Background4 },
                        new WaveformGraph
                        {
                            RelativeSizeAxes = Axes.Both,
                            Waveform = map.Waveform,
                            BaseColour = colours.Blue.Opacity(0.3f),
                            LowColour = colours.BlueLighter,
                            MidColour = colours.BlueDark,
                            HighColour = colours.BlueDarker,
                        },
                        // The map's own preview point, faint.
                        new Box
                        {
                            RelativePositionAxes = Axes.X,
                            RelativeSizeAxes = Axes.Y,
                            Width = 2,
                            Origin = Anchor.TopCentre,
                            X = ownPoint >= 0 ? (float)(ownPoint / length) : -1,
                            Colour = Color4.White,
                            Alpha = 0.35f,
                        },
                        playhead = new Box
                        {
                            RelativePositionAxes = Axes.X,
                            RelativeSizeAxes = Axes.Y,
                            Width = 2,
                            Origin = Anchor.TopCentre,
                            Colour = Color4.White,
                        },
                        chosenMarker = new Container
                        {
                            RelativePositionAxes = Axes.X,
                            RelativeSizeAxes = Axes.Y,
                            Width = 3,
                            Origin = Anchor.TopCentre,
                            Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colours.Pink },
                        },
                    }
                },
                timeText = new OsuSpriteText
                {
                    Font = OsuFont.Default.With(size: 28, weight: FontWeight.Bold),
                    Colour = colours.Pink,
                },
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Full,
                    Spacing = new Vector2(8),
                    Children = new Drawable[]
                    {
                        button("<< Bar", () => nudge(-1, true)),
                        button("< Beat", () => nudge(-1, false)),
                        button("Beat >", () => nudge(1, false)),
                        button("Bar >>", () => nudge(1, true)),
                        button("Listen from it", listen, 160),
                        button("Where it's playing", () => Pick(map.Track.CurrentTime, false), 180),
                        button("The map's own", () => Pick(ownPoint >= 0 ? ownPoint : 0.4 * length, false, exact: true), 160),
                    }
                },
                timeBox = new FormTextBox
                {
                    Caption = "Time",
                    HintText = "Type a time (1:23.456, 83.456 or 83456 ms) and press Enter.",
                    PlaceholderText = "1:23.456",
                },
                new FormCheckBox
                {
                    Caption = "Snap to beats",
                    HintText = "Clicking the waveform (or where it's playing) puts it on the nearest beat of the map.",
                    Current = snap,
                },
            };

            timeBox.OnCommit += (_, _) =>
            {
                if (parse(timeBox.Current.Value) is double typed)
                    Pick(typed, true, exact: true);
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            chosen.BindValueChanged(c =>
            {
                chosenMarker.X = (float)Math.Clamp(c.NewValue / length, 0, 1);
                timeText.Text = format(c.NewValue);
                updateDescription();
            }, true);

            // Another song started (the map changed): this one's no longer playing.
            working.BindValueChanged(w =>
            {
                if (w.NewValue != map)
                    overlay.Hide();
            });
        }

        protected override void Update()
        {
            base.Update();
            playhead.X = (float)Math.Clamp(map.Track.CurrentTime / length, 0, 1);
        }

        /// <summary>Puts the point at <paramref name="time"/> (on the nearest beat if snapping, unless it's <paramref name="exact"/>).</summary>
        public void Pick(double time, bool hear, bool exact = false)
        {
            time = Math.Clamp(time, 0, length);
            chosen.Value = exact || !snap.Value ? Math.Round(time) : nearestBeat(time);

            if (hear)
                listen();
        }

        /// <summary>Keeps the point picked (or none, when it's the map's own).</summary>
        public void Save()
        {
            int time = (int)Math.Round(chosen.Value);

            if (time == ownPoint)
                points.Reset(map.BeatmapSetInfo);
            else
                points.Set(map.BeatmapSetInfo, time);

            map.PrepareTrackForPreview(map.Track.Looping);
        }

        private void listen()
        {
            music.SeekTo(chosen.Value);
            if (!music.IsPlaying)
                music.Play();
        }

        private void nudge(int direction, bool bar)
        {
            double from = nearestBeat(chosen.Value);
            var timing = beatmap.ControlPointInfo.TimingPointAt(from);
            double step = timing.BeatLength * (bar ? timing.TimeSignature.Numerator : 1);

            chosen.Value = Math.Clamp(Math.Round(from + direction * step), 0, length);
            listen();
        }

        private double nearestBeat(double time)
        {
            var timing = beatmap.ControlPointInfo.TimingPointAt(time);
            if (!(timing.BeatLength > 0))
                return Math.Round(time);

            return Math.Round(timing.Time + Math.Round((time - timing.Time) / timing.BeatLength) * timing.BeatLength);
        }

        private void updateDescription()
        {
            int? saved = points.Get(map.BeatmapSetInfo);
            string own = ownPoint >= 0 ? format(ownPoint) : "none (40% in)";

            description.Text = $"The map's own preview point: {own}{(saved is int s ? $"  ·  yours now: {format(s)}" : string.Empty)}.\n"
                               + "Click or drag on the song to put it there and hear it. Only on this computer: the map and everything online stay as they are.";
        }

        private RoundedButton button(string text, Action action, float width = 110) => new RoundedButton
        {
            Width = width,
            Height = 40,
            Text = text,
            Action = action,
        };

        private static string format(double ms)
        {
            var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
            return $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds:000}";
        }

        // 1:23.456, 83.456 (seconds) or 83456 (milliseconds, a whole number over 1000).
        private static double? parse(string? text)
        {
            text = (text ?? string.Empty).Trim();
            string[] parts = text.Split(':');

            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
                                  && double.TryParse(parts[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double seconds))
                return (minutes * 60 + seconds) * 1000;

            if (parts.Length == 1 && double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value))
                return !text.Contains('.') && value >= 1000 ? value : value * 1000;

            return null;
        }

        /// <summary>The song's timeline: a click or drag on it picks the point there.</summary>
        private partial class Timeline : Container
        {
            private readonly ScreenPreviewPoint screen;

            public Timeline(ScreenPreviewPoint screen)
            {
                this.screen = screen;
            }

            private double timeAt(UIEvent e) => Math.Clamp(ToLocalSpace(e.ScreenSpaceMousePosition).X / DrawWidth, 0, 1) * screen.length;

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                screen.Pick(timeAt(e), false);
                return true;
            }

            protected override bool OnDragStart(DragStartEvent e) => true;

            protected override void OnDrag(DragEvent e) => screen.Pick(timeAt(e), false);

            // Heard from where it's let go.
            protected override void OnMouseUp(MouseUpEvent e) => screen.Pick(timeAt(e), true);
        }
    }
}
