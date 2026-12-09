// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Overlays.Notifications
{
    /// <summary>
    /// Reprise: osu!stable's notifications (osu!'s stable source, NotificationManager and Notification): bubbles in the bottom right (its
    /// "notification" texture in three parts, the middle stretched to the text, tinted the notification's colour), the newest at the bottom
    /// pushing the others up; each fading out after a while (no bar counting it down: released stable has none), kept a minute while hovered (white),
    /// and closed by a click (which does what it's for). In a layout 768 high (stable's 480 units times 1.6).
    /// </summary>
    public partial class LegacyNotificationTray : CompositeDrawable
    {
        private const float layout_height = 768;
        private const float u = 1.6f;

        /// <summary>Stable's: 28 of its units from the bottom.</summary>
        private const float bottom_margin = 28 * u;

        private readonly Container<Bubble> bubbles;

        private Texture? texture;

        private const double progress_delay = 1000;

        // Progress notifications waiting to see whether they're still going (shown from the wait, they're in here still, so not waited for again).
        private readonly HashSet<ProgressNotification> waitedFor = new HashSet<ProgressNotification>();

        // Also while waiting on a task: the overlay only updates (and runs the wait) while something of its own is shown, so a task's bubble
        // never came when nothing else was up.
        public bool IsDisplaying => bubbles.Count > 0 || waitedFor.Count > 0;

        public LegacyNotificationTray()
        {
            RelativeSizeAxes = Axes.Both;

            InternalChild = bubbles = new Container<Bubble>
            {
                Anchor = Anchor.BottomRight,
                Origin = Anchor.BottomRight,
                Height = layout_height,
            };
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures)
        {
            texture = textures.Get(@"Stable/notification@2x");
        }

        /// <summary>Shows a notification's bubble (it stays in the notifications list either way).</summary>
        public void Show(Notification notification)
        {
            if (texture == null)
                return;

            // A task's progress (an import's "Beatmap import is initialising..."): only once it's taken a while. Its bubble follows the task
            // (its text as it goes, up until it ends, then gone for the result's bubble), so it's never left at the start beside the result.
            // One done by then (a single beatmap, at once) has only its result's bubble.
            if (notification is ProgressNotification progress && waitedFor.Add(progress))
            {
                Scheduler.AddDelayed(() =>
                {
                    if (progress.State is ProgressNotificationState.Queued or ProgressNotificationState.Active && !progress.WasClosed)
                        Show(progress);
                    waitedFor.Remove(progress);
                }, progress_delay);
                return;
            }

            LocalisableString text = notification.BubbleText;

            // Stable's: the same message again while it's still up isn't shown twice.
            if (bubbles.Any(b => !b.Closed && b.Text == text.ToString()))
                return;

            var bubble = new Bubble(texture, text.ToString(), notification.BubbleColour ?? colourOf(notification), notification.BubbleDuration ?? durationOf(text.ToString()), DrawHeight,
                notification as ProgressNotification)
            {
                Anchor = Anchor.BottomRight,
                Origin = Anchor.BottomRight,
                Activated = () =>
                {
                    // A task still going isn't stopped by clicking its bubble away (closing its notification would cancel it).
                    if (notification is ProgressNotification { State: ProgressNotificationState.Queued or ProgressNotificationState.Active })
                        return;

                    notification.Read = true;

                    if (notification.Activated?.Invoke() != false)
                        notification.Close(false);
                },
            };

            bubbles.Add(bubble);
        }

        // The bubbles shown so far, newest first, and the height each had when the ones above it were last moved.
        private readonly List<(Bubble Bubble, float Height)> stack = new List<(Bubble, float)>();

        /// <summary>
        /// Stable's stacking: a new bubble (once its text's laid out) at the bottom, the others pushed up by its height with a bounce; one
        /// whose text wraps onto another line later pushes the ones above it up by the difference. (Bubbles fading out stay where they are.)
        /// </summary>
        private void stackBubbles()
        {
            stack.RemoveAll(e => e.Bubble.Parent == null);

            // Ones measured since: at the bottom, in the order they came, each pushing all above it up.
            foreach (var bubble in bubbles.Where(b => b.IsMeasured && stack.All(e => e.Bubble != b)))
            {
                bubble.TargetY = -bottom_margin;
                bubble.Y = bubble.TargetY;
                push(stack, bubble.Height);
                stack.Insert(0, (bubble, bubble.Height));
            }

            // One that's grown (or shrunk) since: the ones above it moved by the difference.
            for (int i = 0; i < stack.Count; i++)
            {
                var (bubble, height) = stack[i];

                if (Math.Abs(bubble.Height - height) < 0.5f)
                    continue;

                push(stack.Skip(i + 1), bubble.Height - height);
                stack[i] = (bubble, bubble.Height);
            }

            static void push(IEnumerable<(Bubble Bubble, float Height)> above, float by)
            {
                foreach (var (other, _) in above)
                {
                    other.TargetY -= by;
                    other.ClearTransforms(targetMember: nameof(Y));
                    other.MoveToY(other.TargetY, 800, Easing.OutElasticQuarter);
                }
            }
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            stackBubbles();
        }

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            bubbles.Scale = new Vector2(unit);
            bubbles.Width = DrawWidth / unit;
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => bubbles.Any(b => b.IsPresent && b.ReceivePositionalInputAt(screenSpacePos));

        // Stable's colours: errors dark red, finished tasks green, the rest its usual blue.
        private static Color4 colourOf(Notification notification)
        {
            switch (notification)
            {
                case SimpleErrorNotification:
                    return new Color4(139, 0, 0, 255);

                case ProgressCompletionNotification:
                    return new Color4(50, 205, 50, 255);

                case ProgressNotification:
                    return new Color4(255, 165, 0, 255);

                default:
                    return new Color4(37, 120, 204, 255);
            }
        }

        // Stable's: a tenth of a second a letter (for its plain messages), at least 3 seconds and at most 10.
        private static double durationOf(string text) => Math.Clamp(text.Length * 100, 3000, 10000);

        private partial class Bubble : CompositeDrawable
        {
            private const float width = 244;
            private const float top_height = 13;
            private const float bottom_height = 30;

            public string Text { get; private set; }
            public Action? Activated;
            public bool Closed { get; private set; }
            public float TargetY;

            /// <summary>Whether its text's been laid out (it's shown from then).</summary>
            public bool IsMeasured { get; private set; }

            private readonly Color4 colour;
            private readonly double duration;
            private readonly Sprite top, middle, bottom;
            private readonly OsuTextFlowContainer content;
            private bool hovered;

            /// <summary>A task it follows: its text as it goes, shown until it ends.</summary>
            private readonly ProgressNotification? progress;

            public Bubble(Texture texture, string text, Color4 colour, double duration, float screenHeight, ProgressNotification? progress = null)
            {
                Text = text;
                this.colour = colour;
                this.duration = duration;
                this.progress = progress;

                Width = width;
                Alpha = 0;
                // Updated while still unseen, to measure its text.
                AlwaysPresent = true;

                float h = texture.Height;
                float w = texture.Width;
                // Its texture's rows (at 1x, 56 high): the top 13, the middle 13 (stretched), the bottom 30.
                var topTexture = texture.Crop(new RectangleF(0, 0, w, h * 13 / 56));
                var middleTexture = texture.Crop(new RectangleF(0, h * 13 / 56, w, h * 13 / 56));
                var bottomTexture = texture.Crop(new RectangleF(0, h * 26 / 56, w, h * 30 / 56));

                // Stable's text: 90% of the bubble's width, its inset as far down as in from the sides, bold, smaller on taller screens.
                float inner = width * 0.9f;
                float inset = (width - inner) / 2;
                float size = 9 - (screenHeight - 1024) / 256;

                InternalChildren = new Drawable[]
                {
                    top = new Sprite { Texture = topTexture, Width = width, Height = top_height, Colour = colour },
                    middle = new Sprite { Texture = middleTexture, Width = width, Y = top_height, Colour = colour },
                    bottom = new Sprite { Texture = bottomTexture, Width = width, Height = bottom_height, Colour = colour },
                    content = new OsuTextFlowContainer(t => t.Font = StableFont.Get(size, true, screenHeight))
                    {
                        X = width - (3 * u + inset + inner),
                        Y = inset,
                        Width = inner,
                        AutoSizeAxes = Axes.Y,
                        Text = text,
                    },
                };
            }

            protected override void Update()
            {
                base.Update();

                if (progress == null || Closed)
                    return;

                if (progress.State is ProgressNotificationState.Queued or ProgressNotificationState.Active && !progress.WasClosed)
                {
                    string now = progress.BubbleText.ToString();

                    if (now != Text)
                        content.Text = Text = now;
                }
                else
                {
                    // Ended: gone at once, its result's bubble (if it has one) taking over.
                    Closed = true;
                    ClearTransforms(targetMember: nameof(Alpha));
                    this.FadeOut(200).Expire();
                }
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (content.DrawHeight <= 0)
                    return;

                // The middle stretched to fit the text (none when it fits between the top and bottom), kept so as its text settles.
                // Stable's: the text's height less what the top and bottom hold (26.875 of its units, less the inset above and below).
                float middleHeight = Math.Max(0, content.DrawHeight - (26.875f * u - (width - width * 0.9f)));
                middle.Height = middleHeight;
                middle.Alpha = middleHeight > 0 ? 1 : 0;
                bottom.Y = top_height + middleHeight;
                Height = top_height + middleHeight + bottom_height;

                if (IsMeasured)
                    return;

                IsMeasured = true;
                scheduleFadeOut(duration, 200);
            }

            // In (over fadeIn), then out over its last half second, 200 + after from now (stable's).
            private void scheduleFadeOut(double after, double fadeIn = 0)
            {
                ClearTransforms(targetMember: nameof(Alpha));

                // A task's stays up until it ends.
                if (progress != null)
                {
                    this.FadeIn(fadeIn);
                    return;
                }

                this.FadeIn(fadeIn).Then().Delay(Math.Max(0, 200 + after - 500 - fadeIn)).FadeOut(500, Easing.In).Expire();
            }

            protected override bool OnHover(HoverEvent e)
            {
                if (Closed)
                    return false;

                hovered = true;
                foreach (var part in new Drawable[] { top, middle, bottom })
                    part.FadeColour(Color4.White, 60);

                // Kept a minute longer while it's looked at.
                scheduleFadeOut(duration + 60000);
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (Closed || !hovered)
                    return;

                hovered = false;
                foreach (var part in new Drawable[] { top, middle, bottom })
                    part.FadeColour(colour, 60);

                scheduleFadeOut(duration);
            }

            protected override bool OnMouseDown(MouseDownEvent e) => !Closed;

            protected override bool OnClick(ClickEvent e)
            {
                if (Closed)
                    return false;

                Closed = true;
                ClearTransforms(targetMember: nameof(Alpha));
                this.FadeOut(100).Expire();

                if (e.Button == MouseButton.Left)
                    Activated?.Invoke();

                return true;
            }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => !Closed && base.ReceivePositionalInputAt(screenSpacePos);
        }
    }
}
