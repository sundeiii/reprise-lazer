// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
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

        public bool IsDisplaying => bubbles.Count > 0;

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

            LocalisableString text = notification.Text;

            // Stable's: the same message again while it's still up isn't shown twice.
            if (bubbles.Any(b => !b.Closed && b.Text == text.ToString()))
                return;

            var bubble = new Bubble(texture, text.ToString(), colourOf(notification), durationOf(text.ToString()), DrawHeight)
            {
                Anchor = Anchor.BottomRight,
                Origin = Anchor.BottomRight,
                Activated = () =>
                {
                    notification.Read = true;

                    if (notification.Activated?.Invoke() != false)
                        notification.Close(false);
                },
            };

            bubbles.Add(bubble);

            // Laid out once its text's measured: the others pushed up by its height, with a bounce.
            bubble.Measured += () =>
            {
                bubble.Y = -bottom_margin;

                foreach (var other in bubbles.Where(b => b != bubble))
                {
                    other.ClearTransforms(targetMember: nameof(Y));
                    other.Y = other.TargetY;
                    other.TargetY = other.Y - bubble.Height;
                    other.MoveToY(other.TargetY, 800, Easing.OutElasticQuarter);
                }

                bubble.TargetY = bubble.Y;
            };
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

            // Room round the text inside its border.
            private const float side_padding = 16;
            private const float top_padding = 11;
            private const float bottom_padding = 10;

            public readonly string Text;
            public Action? Activated;
            public bool Closed { get; private set; }
            public float TargetY;

            /// <summary>Once its text's been laid out and it's taken its height.</summary>
            public event Action? Measured;

            private bool measured;

            private readonly Color4 colour;
            private readonly double duration;
            private readonly Sprite top, middle, bottom;
            private readonly OsuTextFlowContainer content;
            private bool hovered;

            public Bubble(Texture texture, string text, Color4 colour, double duration, float screenHeight)
            {
                Text = text;
                this.colour = colour;
                this.duration = duration;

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

                // Its text, bold (smaller on taller screens, as stable's), with room round it inside the border.
                float inner = width - 2 * side_padding;
                float size = 9 - (screenHeight - 1024) / 256;

                InternalChildren = new Drawable[]
                {
                    top = new Sprite { Texture = topTexture, Width = width, Height = top_height, Colour = colour },
                    middle = new Sprite { Texture = middleTexture, Width = width, Y = top_height, Colour = colour },
                    bottom = new Sprite { Texture = bottomTexture, Width = width, Height = bottom_height, Colour = colour },
                    content = new OsuTextFlowContainer(t => t.Font = StableFont.Get(size, true, screenHeight))
                    {
                        X = side_padding,
                        Y = top_padding,
                        Width = inner,
                        AutoSizeAxes = Axes.Y,
                        Text = text,
                    },
                };
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (measured || content.DrawHeight <= 0)
                    return;

                measured = true;

                // The middle stretched to fit the text (none when it fits between the top and bottom).
                // (The texture's top and bottom hold the border and its shadow: 43 high, about 29 of it inside the border.)
                float middleHeight = Math.Max(0, top_padding + content.DrawHeight + bottom_padding - (top_height + bottom_height - 8));
                middle.Height = middleHeight;
                middle.Alpha = middleHeight > 0 ? 1 : 0;
                bottom.Y = top_height + middleHeight;
                Height = top_height + middleHeight + bottom_height;

                scheduleFadeOut(duration, 200);
                Measured?.Invoke();
            }

            // In (over fadeIn), then out over its last half second, 200 + after from now (stable's).
            private void scheduleFadeOut(double after, double fadeIn = 0)
            {
                ClearTransforms(targetMember: nameof(Alpha));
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
