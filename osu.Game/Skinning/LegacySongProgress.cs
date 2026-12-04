// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Game.Configuration;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osuTK;

namespace osu.Game.Skinning
{
    public partial class LegacySongProgress : SongProgress
    {
        /// <summary>
        /// Action which is invoked when a seek is requested, with the proposed millisecond value for the seek operation.
        /// </summary>
        public Action<double>? OnSeek { get; set; }

        private CircularProgress circularProgress = null!;
        private bool handleClick;
        private ScheduledDelegate? scheduledSeek;

        [Resolved]
        private Player? player { get; set; }

        [Resolved]
        private OsuConfigManager? config { get; set; }

        // Reprise: stable's choice of progress display (the pie, or one of its bars).
        private readonly Bindable<LegacyProgressDisplay> display = new Bindable<LegacyProgressDisplay>();

        private Drawable pieProgress = null!;
        private Drawable pieRing = null!;
        private Drawable pieDot = null!;

        private Container bar = null!;
        private Box barFill = null!;

        private bool showsPie => display.Value == LegacyProgressDisplay.Pie;

        internal Drawable Bar => bar;
        internal float BarFill => barFill.Width;

        public LegacySongProgress()
        {
            // User shouldn't be able to adjust width/height of this as `CircularProgress` doesn't
            // handle stretched cases well.
            AutoSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChildren = new[]
            {
                pieProgress = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Size = new Vector2(0.92f),
                    Child = circularProgress = new CircularProgress
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                },
                pieRing = new CircularContainer
                {
                    Size = new Vector2(33),
                    Masking = true,
                    BorderColour = Colour4.White,
                    BorderThickness = 2,
                    // Kept in the size while a bar's shown instead (the component's box, in the skin editor).
                    AlwaysPresent = true,
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        AlwaysPresent = true,
                        Alpha = 0,
                    }
                },
                pieDot = new Circle
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Colour = Colour4.White,
                    Size = new Vector2(4),
                },
                // Stable's bars: a faint white track, filled pale yellow at half alpha (placed on the screen in Update, not by the component).
                bar = new Container
                {
                    BypassAutoSizeAxes = Axes.Both,
                    Alpha = 0,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Colour4(255, 255, 255, 20),
                        },
                        barFill = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Width = 0,
                            Colour = new Colour4(255, 255, 128, 128),
                        },
                    }
                },
            };

            if (config != null)
                config.BindWith(OsuSetting.StableProgressDisplay, display);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            display.BindValueChanged(_ =>
            {
                pieProgress.Alpha = pieRing.Alpha = pieDot.Alpha = showsPie ? 1 : 0;
                bar.Alpha = showsPie ? 0 : 1;
            }, true);
        }

        protected override void Update()
        {
            base.Update();

            if (!showsPie)
                placeBar();
        }

        /// <summary>
        /// Where stable draws its bar, in its 640x480 units (3 high): 170 wide under the score, its right end 8 from the right
        /// (top right); 118 wide at 460, to the right edge (bottom right); the whole width at the bottom (bottom).
        /// </summary>
        private void placeBar()
        {
            if (Parent == null || Parent.DrawHeight <= 0)
                return;

            float width = Parent.DrawWidth;
            float unit = Parent.DrawHeight / 480;

            Vector2 position;
            float length;

            switch (display.Value)
            {
                default:
                    position = new Vector2(width - 178 * unit, scoreBottom(unit) - 2 * unit);
                    length = 170 * unit;
                    break;

                case LegacyProgressDisplay.BottomRight:
                    position = new Vector2(width - 118 * unit, 460 * unit);
                    length = 118 * unit;
                    break;

                case LegacyProgressDisplay.Bottom:
                    position = new Vector2(0, 477 * unit);
                    length = width;
                    break;
            }

            // From the screen's (the HUD's) space into this one's, whatever it's been moved or scaled to.
            Vector2 topLeft = ToLocalSpace(Parent.ToScreenSpace(position));
            Vector2 bottomRight = ToLocalSpace(Parent.ToScreenSpace(position + new Vector2(length, 3 * unit)));

            bar.Position = topLeft;
            bar.Size = bottomRight - topLeft;
        }

        /// <summary>The bottom of the score (stable's sits at the top right), in the HUD's space.</summary>
        private float scoreBottom(float unit)
        {
            var score = (Parent as IContainerEnumerable<Drawable>)?.Children.OfType<LegacyScoreCounter>().FirstOrDefault(s => s.IsPresent);

            return score != null ? Parent!.ToLocalSpace(score.ScreenSpaceDrawQuad.BottomLeft).Y : 30 * unit;
        }

        protected override void UpdateProgress(double progress, bool isIntro)
        {
            // Stable's bars stay empty through the intro.
            barFill.Width = isIntro ? 0 : (float)Math.Clamp(progress, 0, 1);

            if (isIntro)
            {
                circularProgress.Scale = new Vector2(-1, 1);
                circularProgress.Anchor = Anchor.TopRight;
                circularProgress.Colour = new Colour4(199, 255, 47, 153);
                circularProgress.Progress = 1 - progress;
            }
            else
            {
                circularProgress.Scale = new Vector2(1);
                circularProgress.Anchor = Anchor.TopLeft;
                circularProgress.Colour = new Colour4(255, 255, 255, 153);
                circularProgress.Progress = progress;
            }
        }

        // Seeking by the pie only: stable's bars don't take the mouse.
        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => showsPie && base.ReceivePositionalInputAt(screenSpacePos);

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            handleClick = true;
            return base.OnMouseDown(e);
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (handleClick)
                handleMouseInput(e);

            return true;
        }

        protected override bool OnDragStart(DragStartEvent e)
        {
            handleClick = false;
            handleMouseInput(e);
            return true;
        }

        protected override void OnDrag(DragEvent e)
        {
            base.OnDrag(e);
            handleMouseInput(e);
        }

        private void handleMouseInput(UIEvent e)
        {
            float xPos = ToLocalSpace(e.ScreenSpaceMousePosition).X - DrawWidth / 2;
            float yPos = ToLocalSpace(e.ScreenSpaceMousePosition).Y - DrawHeight / 2;

            float rad = MathF.Atan2(yPos, xPos) + MathF.PI / 2;
            if (rad < 0) rad += 2 * MathF.PI;
            float relativeAngle = rad / (2 * MathF.PI);

            scheduledSeek?.Cancel();
            scheduledSeek = Schedule(() =>
            {
                double seekTarget = LastHitTime * relativeAngle;
                player?.Seek(seekTarget);
                OnSeek?.Invoke(seekTarget);
            });
        }
    }
}
