// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Utils;
using osu.Game.Graphics.Sprites;

namespace osu.Game.Screens.Play.HUD.Counters
{
    /// <summary>
    /// Reprise: a whole number whose digits roll to their new values, as HubSpot's odometer.js (tosu overlays) does: each digit runs through the
    /// values between (228 → 231 rolls its last digit 8, 9, 0, 1 and its tens 2 to 3), up for a rise and down for a fall, in 300ms; thousands are
    /// set apart with commas. Each digit shows in a box a line (1em) tall, its glyph set in it as CSS sets a line (the font's own line height
    /// centred on it).
    /// </summary>
    /// <remarks>
    /// A new value while the digits are still rolling carries on from where each one is. Before, each change started again from the last
    /// value, so the digits snapped to it first: pp changes on every judgement, so on a stream it snapped every few dozen milliseconds.
    /// </remarks>
    public partial class OdometerText : FillFlowContainer
    {
        public const double DURATION = 300;

        private readonly FontUsage font;
        private readonly float lineHeight;

        // The digits, units first (column i is the number's 10^i place).
        private readonly List<DigitColumn> columns = new List<DigitColumn>();

        private long value;
        private bool shown;
        private int shownColumns = -1;

        /// <param name="font">The font.</param>
        /// <param name="lineHeight">The font's line height, in ems (as baked).</param>
        public OdometerText(FontUsage font, float lineHeight)
        {
            this.font = font;
            this.lineHeight = lineHeight;

            AutoSizeAxes = Axes.Both;
            Direction = FillDirection.Horizontal;
        }

        /// <summary>The time a count takes, as lazer's Triangles pp counter.</summary>
        public const double COUNT_DURATION = 500;

        /// <summary>
        /// Counts through the values between instead of rolling each digit, as lazer's Triangles pp counter does (500ms, easing out, from
        /// the number shown when a new value comes): pp changes on every judgement, and counting keeps going smoothly through them.
        /// </summary>
        public bool Counts { get; init; }

        private double displayedCount;

        /// <summary>The number shown while counting.</summary>
        public double DisplayedCount
        {
            get => displayedCount;
            set
            {
                displayedCount = value;
                showCount((long)Math.Round(value));
            }
        }

        private void showCount(long number)
        {
            int needed = digitCount(number);

            while (columns.Count < needed)
                columns.Add(new DigitColumn(this));

            if (columns.Count > needed)
                columns.RemoveRange(needed, columns.Count - needed);

            for (int i = 0; i < columns.Count; i++)
                columns[i].Set(number / pow10(i));

            layout();
        }

        /// <summary>Rolls to a value (at once, the first time or if <paramref name="instant"/>).</summary>
        public void RollTo(long newValue, bool instant = false)
        {
            if (shown && newValue == value && !instant)
                return;

            bool jump = !shown || instant;

            shown = true;
            value = newValue;

            if (Counts)
            {
                if (jump)
                {
                    ClearTransforms(targetMember: nameof(DisplayedCount));
                    DisplayedCount = newValue;
                }
                else
                    this.TransformTo(nameof(DisplayedCount), (double)newValue, COUNT_DURATION, Easing.OutQuad);

                return;
            }

            int needed = digitCount(newValue);

            while (columns.Count < needed)
                columns.Add(new DigitColumn(this));

            double now = Time.Current;

            for (int i = 0; i < columns.Count; i++)
            {
                // The number of tens (hundreds...) in the value: this digit's place on its ribbon.
                long end = newValue / pow10(i);

                if (jump)
                    columns[i].Set(end);
                else
                    columns[i].RollTo(end, now);
            }

            if (jump)
                trimLeading();

            layout();
        }

        protected override void Update()
        {
            base.Update();

            if (!shown || Counts)
                return;

            foreach (var c in columns)
                c.Update(Time.Current);

            // A leading digit no longer needed (the number fell under a power of ten: 1,030 to 984) goes as soon as it's rolled to its 0,
            // not once every digit's stopped: pp changes on every judgement, so the others hardly stop, and "0,984" stayed up.
            bool trimmed = false;

            while (columns.Count > digitCount(value) && !columns[^1].Rolling)
            {
                columns.RemoveAt(columns.Count - 1);
                trimmed = true;
            }

            if (trimmed)
                layout();
        }

        private bool trimLeading()
        {
            int needed = digitCount(value);

            if (columns.Count <= needed)
                return false;

            columns.RemoveRange(needed, columns.Count - needed);
            return true;
        }

        // The columns, the highest first, with a comma before every third digit from the right.
        private void layout()
        {
            if (shownColumns == columns.Count)
                return;

            shownColumns = columns.Count;
            Clear(false);

            for (int i = columns.Count - 1; i >= 0; i--)
            {
                Add(columns[i].Drawable);

                if (i > 0 && i % 3 == 0)
                    Add(mark(","));
            }
        }

        private static long pow10(int power)
        {
            long result = 1;
            for (int i = 0; i < power; i++)
                result *= 10;
            return result;
        }

        private static int digitCount(long number) => Math.Max(1, Math.Abs(number).ToString().Length);

        private float boxHeight => font.Size;

        // A glyph in a box a line tall, as CSS sets it: the font's own line centred on it.
        private OsuSpriteText glyph(string text) => new OsuSpriteText
        {
            Text = text,
            Font = font,
            Y = (boxHeight - lineHeight * font.Size) / 2,
        };

        private Drawable mark(string text) => new Container
        {
            AutoSizeAxes = Axes.X,
            Height = boxHeight,
            Child = glyph(text),
        };

        /// <summary>
        /// One digit's box: as wide as the digit it ends on, its digit at its place on the ribbon (part of the way to the next one, while
        /// rolling) and the next one under it.
        /// </summary>
        private class DigitColumn
        {
            public readonly Container Drawable;

            private readonly OdometerText owner;
            private readonly OsuSpriteText sizing;
            private readonly OsuSpriteText current;
            private readonly OsuSpriteText next;
            private readonly Container ribbon;

            // Where the ribbon is (in values: 22.4 is the 2 rolled four tenths of the way to the 3), and where it's going.
            private double position;
            private double start;
            private long end;
            private double startTime;
            private bool rolling;

            private long shownWhole = long.MinValue;

            public bool Rolling => rolling;

            public DigitColumn(OdometerText owner)
            {
                this.owner = owner;

                Drawable = new Container
                {
                    AutoSizeAxes = Axes.X,
                    Height = owner.boxHeight,
                    Masking = true,
                    Children = new Drawable[]
                    {
                        // Sized by the digit it ends on.
                        new Container
                        {
                            AutoSizeAxes = Axes.X,
                            Height = owner.boxHeight,
                            Alpha = 0,
                            AlwaysPresent = true,
                            Child = sizing = owner.glyph("0"),
                        },
                        ribbon = new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = owner.boxHeight * 2,
                            Children = new Drawable[]
                            {
                                new Container
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    AutoSizeAxes = Axes.X,
                                    Height = owner.boxHeight,
                                    Child = current = owner.glyph("0"),
                                },
                                new Container
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Y = owner.boxHeight,
                                    AutoSizeAxes = Axes.X,
                                    Height = owner.boxHeight,
                                    Child = next = owner.glyph("1"),
                                },
                            }
                        },
                    },
                };
            }

            public void Set(long target)
            {
                end = target;
                position = target;
                rolling = false;
                sizing.Text = digit(target).ToString();
                show();
            }

            public void RollTo(long target, double now)
            {
                if (target == end)
                    return;

                end = target;
                start = position;
                startTime = now;
                rolling = true;
                sizing.Text = digit(target).ToString();
            }

            /// <returns>Whether it's still rolling.</returns>
            public bool Update(double now)
            {
                if (rolling)
                {
                    double progress = Math.Clamp((now - startTime) / DURATION, 0, 1);
                    position = Interpolation.ValueAt(progress, start, (double)end, 0, 1, Easing.Out);

                    if (progress >= 1)
                    {
                        position = end;
                        rolling = false;
                    }
                }

                show();
                return rolling;
            }

            private void show()
            {
                long whole = (long)Math.Floor(position);
                double fraction = position - whole;

                if (whole != shownWhole)
                {
                    shownWhole = whole;
                    current.Text = digit(whole).ToString();
                    next.Text = digit(whole + 1).ToString();
                }

                // Rising, the next digit comes up from below; falling, the same ribbon runs back down.
                ribbon.Y = -(float)fraction * owner.boxHeight;
            }

            private static long digit(long value) => ((value % 10) + 10) % 10;
        }
    }
}
