// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Mods;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.HUD.Counters
{
    /// <summary>
    /// Reprise: BTMC's 2024 stream overlay's pp counter (as in his "Same Song, Same Player, 5 Years apart" video), in the game, to go under the
    /// score and accuracy: the play's pp out of the map's most (a perfect play's, with its mods), its digits rolling; its 100s, 50s and misses
    /// over little bars in their colours; and a card with the map's background and title behind a slanted teal edge, its BPM, star rating, CS,
    /// AR, OD and HP in coloured pills stepping down the edge. Laid out in the video's pixels (1080p).
    /// </summary>
    public partial class BtmcSecondPerformancePointsCounter : CompositeDrawable, ISerialisableDrawable
    {
        public bool UsesFixedAnchor { get; set; }

        private const float width = 255;

        // The card: its slanted edge from (edge_top, 0) to (edge_top + card_height * slant, card_height).
        private const float card_y = 72;
        private const float card_height = 227;
        private const float edge_top = 58;
        private const float slant = 54f / card_height;
        private const float edge_width = 3;

        private const float pill_width = 50;
        private const float pill_height = 30;
        private const float pill_step = 36.5f;

        private static readonly Color4 teal = Color4Extensions.FromHex("45d0c8");

        private static readonly Color4 okColour = Color4Extensions.FromHex("5cbf5a");
        private static readonly Color4 mehColour = Color4Extensions.FromHex("7a6df2");
        private static readonly Color4 missColour = Color4Extensions.FromHex("f2576b");

        private readonly LivePlayStats stats = new LivePlayStats();

        [Resolved]
        private GameplayState? gameplayState { get; set; }

        [Resolved]
        private IBindable<WorkingBeatmap>? working { get; set; }

        [Resolved]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved]
        private BeatmapDifficultyCache? difficultyCache { get; set; }

        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();

        private OdometerText pp = null!;
        private OsuSpriteText maxPp = null!;
        private OsuSpriteText oks = null!;
        private OsuSpriteText mehs = null!;
        private OsuSpriteText misses = null!;
        private Container background = null!;
        private BtmcPerformancePointsCounter.Marquee title = null!;
        private OdometerText bpm = null!;
        private OsuSpriteText stars = null!;
        private OsuSpriteText cs = null!;
        private OsuSpriteText ar = null!;
        private OsuSpriteText od = null!;
        private OsuSpriteText hp = null!;

        private const float title_x = edge_top + 10 * slant + edge_width + 6;

        private double rate = 1;

        public BtmcSecondPerformancePointsCounter()
        {
            Size = new Vector2(width, card_y + card_height);
            // The video's pixels (1080p) in the HUD's (768 high).
            Scale = new Vector2(768f / 1080);
        }

        private static FontUsage torus(float size) => OsuFont.GetFont(Typeface.Torus, size, FontWeight.Bold);

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChildren = new Drawable[]
            {
                stats,
                // "766/1,180 pp", on the right.
                new FillFlowContainer
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Children = new Drawable[]
                    {
                        pp = new OdometerText(torus(32), 1f),
                        maxPp = new OsuSpriteText { Font = torus(32) },
                    },
                },
                // The 100s, 50s and misses, each over a bar in its colour.
                hit(115, oks = count(), okColour),
                hit(67, mehs = count(), mehColour),
                hit(27, misses = count(), missColour),
                createCard(),
            };
        }

        private Drawable createCard()
        {
            var pills = new Container { RelativeSizeAxes = Axes.Both };
            string[] names = { @"BPM", @"SR", @"CS", @"AR", @"OD", @"HP" };
            Color4[] colours =
            {
                Color4Extensions.FromHex("b53c4a"),
                Color4Extensions.FromHex("ad6a3e"),
                Color4Extensions.FromHex("b9a23b"),
                Color4Extensions.FromHex("5ea93b"),
                Color4Extensions.FromHex("3c90b2"),
                Color4Extensions.FromHex("a43db3"),
            };
            Drawable[] values =
            {
                bpm = new OdometerText(torus(11.5f), 1f),
                stars = value(),
                cs = value(),
                ar = value(),
                od = value(),
                hp = value(),
            };

            for (int i = 0; i < names.Length; i++)
            {
                float y = 8 + pill_step * i;
                // Its right side the edge (where the edge is at its top), its left a pill's width short of the edge at its middle.
                float edgeAtTop = edge_top + y * slant;
                float left = edge_top + (y + pill_height / 2) * slant - pill_width;
                pills.Add(pill(left, y, edgeAtTop - left, names[i], values[i], colours[i]));
            }

            return new Container
            {
                Y = card_y,
                Size = new Vector2(width, card_height),
                Masking = true,
                Children = new Drawable[]
                {
                    pills,
                    // The map's background, darkened, right of the slanted edge (the card's right side straight, as its box is).
                    new Container
                    {
                        X = edge_top,
                        Size = new Vector2(width, card_height),
                        // (Sheared about its top: a negative shear moves its bottom right.)
                        Shear = new Vector2(-slant, 0),
                        Masking = true,
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Shear = new Vector2(slant, 0),
                                Children = new Drawable[]
                                {
                                    // Opaque (with or without a background), so it hides the pills' ends: they're cut along the edge by it.
                                    new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black },
                                    background = new Container { RelativeSizeAxes = Axes.Both },
                                    new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = 0.55f },
                                },
                            },
                            new Box { RelativeSizeAxes = Axes.Y, Width = edge_width, Colour = teal },
                        },
                    },
                    // Along the bottom, from the edge to the right.
                    new Box
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        X = edge_top + card_height * slant,
                        Size = new Vector2(width, edge_width),
                        Colour = teal,
                    },
                    // Scrolling round when it's longer than the card.
                    title = new BtmcPerformancePointsCounter.Marquee(torus(15), 1.2f, width - title_x - 8)
                    {
                        X = title_x,
                        Y = 7,
                        Shadow = true,
                    },
                },
            };
        }

        private static OsuSpriteText value() => new OsuSpriteText { Font = torus(11.5f) };

        // A stat in a rounded pill of its colour (darker to the left): its name over its value, in white.
        // Cut off along the slanted edge (only its left side rounded): its right end goes on under the card, which is drawn over it
        // (`toEdge`: the edge from its left, at its top).
        private static Drawable pill(float x, float y, float toEdge, string name, Drawable value, Color4 colour)
        {
            const float under_card = 14;

            value.Anchor = Anchor.TopCentre;
            value.Origin = Anchor.TopCentre;

            return new Container
            {
                Position = new Vector2(x, y),
                Size = new Vector2(pill_width, pill_height),
                Children = new Drawable[]
                {
                    // Rounded, running on under the card (drawn over it), which cuts it along the slanted edge.
                    new Container
                    {
                        Size = new Vector2(toEdge + under_card, pill_height),
                        Masking = true,
                        CornerRadius = 6,
                        Child = new Box { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientHorizontal(colour.Darken(0.35f), colour) },
                    },
                    new FillFlowContainer
                    {
                        X = pill_width / 2,
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, -2),
                        Children = new[]
                        {
                            new OsuSpriteText
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Text = name,
                                Font = torus(11),
                            },
                            value,
                        },
                    },
                },
            };
        }

        private static OsuSpriteText count() => new OsuSpriteText
        {
            Anchor = Anchor.TopCentre,
            Origin = Anchor.TopCentre,
            Font = torus(12),
            Text = @"0",
        };

        private static Drawable hit(float fromRight, OsuSpriteText number, Color4 colour) => new FillFlowContainer
        {
            Anchor = Anchor.TopRight,
            Origin = Anchor.TopCentre,
            X = -fromRight,
            Y = 42,
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 3),
            Children = new Drawable[]
            {
                number,
                new Container
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Size = new Vector2(28, 3.5f),
                    Masking = true,
                    CornerRadius = 1.75f,
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colour },
                },
            },
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            var beatmapInfo = gameplayState?.Beatmap.BeatmapInfo ?? working?.Value?.BeatmapInfo;
            var mods = gameplayState?.Mods ?? Array.Empty<Mod>();
            rate = ModUtils.CalculateRateWithMods(mods);

            if (beatmapInfo != null)
            {
                var metadata = beatmapInfo.Metadata;
                title.Text = $"{metadata.Artist} - {metadata.Title}";
                stars.Text = beatmapInfo.StarRating.ToString(@"0.00", CultureInfo.InvariantCulture);

                var adjusted = gameplayState?.Ruleset.GetAdjustedDisplayDifficulty(beatmapInfo, mods);

                if (adjusted != null)
                {
                    cs.Text = adjusted.CircleSize.ToString(@"0.##", CultureInfo.InvariantCulture);
                    ar.Text = adjusted.ApproachRate.ToString(@"0.##", CultureInfo.InvariantCulture);
                    od.Text = adjusted.OverallDifficulty.ToString(@"0.##", CultureInfo.InvariantCulture);
                    hp.Text = adjusted.DrainRate.ToString(@"0.##", CultureInfo.InvariantCulture);
                }

                // The star rating with the play's mods: the play's own, or outside of one (the skin editor) the map's.
                stats.StarRating.BindValueChanged(v =>
                {
                    if (v.NewValue > 0)
                        stars.Text = v.NewValue.ToString(@"0.00", CultureInfo.InvariantCulture);
                }, true);

                if (gameplayState == null)
                {
                    difficultyCache?.GetDifficultyAsync(beatmapInfo, null, mods, cancellation.Token)
                                   .ContinueWith(t => Schedule(() =>
                                   {
                                       if (t.GetResultSafely() is StarDifficulty difficulty)
                                           stars.Text = difficulty.Stars.ToString(@"0.00", CultureInfo.InvariantCulture);
                                   }), TaskContinuationOptions.OnlyOnRanToCompletion);
                }
            }

            var texture = working?.Value?.GetBackground();

            if (texture != null)
            {
                // Covering the card.
                float cover = Math.Max(width / texture.Width, card_height / texture.Height);
                background.Add(new Sprite
                {
                    Texture = texture,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(texture.Width * cover, texture.Height * cover),
                });
            }

            stats.PerformancePoints.BindValueChanged(v => pp.RollTo(v.NewValue, v.OldValue == 0 && v.NewValue == 0), true);
            stats.MaxPerformancePoints.BindValueChanged(v => maxPp.Text = $"/{v.NewValue.ToString(@"#,0", CultureInfo.InvariantCulture)} pp", true);
            stats.Oks.BindValueChanged(v => oks.Text = v.NewValue.ToString(CultureInfo.InvariantCulture), true);
            stats.Mehs.BindValueChanged(v => mehs.Text = v.NewValue.ToString(CultureInfo.InvariantCulture), true);
            stats.Misses.BindValueChanged(v => misses.Text = v.NewValue.ToString(CultureInfo.InvariantCulture), true);
        }

        protected override void Update()
        {
            base.Update();

            if (gameplayState != null)
            {
                double beatsPerMinute = gameplayState.Beatmap.ControlPointInfo.TimingPointAt(gameplayClock?.CurrentTime ?? 0).BPM * rate;
                bpm.RollTo((long)Math.Round(beatsPerMinute));
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            cancellation.Cancel();
        }
    }
}
