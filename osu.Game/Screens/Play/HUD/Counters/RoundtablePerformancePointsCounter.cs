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
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Utils;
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
    /// Reprise: a pp counter in the look of The Roundtable (Spoo's "The Roundtable 2026" skin, BTMC's team's): a dark red space panel with its
    /// thin gold border, stars and a big striped red planet in it; the play's mods by the skin's ringed "MODS" planet; the map (its background,
    /// title, difficulty, star rating with the play's mods, BPM, CS, AR, OD and HP, labelled in the skin's gold); its 100s, 50s and misses over
    /// bars in the skin's judgement colours; and its pp, in the current skin's score digits, out of its pp if full combo'd.
    /// </summary>
    public partial class RoundtablePerformancePointsCounter : CompositeDrawable, ISerialisableDrawable
    {
        public bool UsesFixedAnchor { get; set; }

        private const float panel_width = 470;
        private const float panel_height = 100;
        private const float panel_y = 8;

        private const float mods_width = 86;
        private const float card_x = 92;
        private const float card_width = 224;
        private const float right_x = card_x + card_width;

        // The skin's: its gold, its planets' reds, its panels' dark red, and its judgements' colours.
        private static readonly Color4 gold = Color4Extensions.FromHex("f0cf78");
        private static readonly Color4 goldDark = Color4Extensions.FromHex("c9973f");
        private static readonly Color4 planetLight = Color4Extensions.FromHex("ec4a43");
        private static readonly Color4 planetRed = Color4Extensions.FromHex("d0302b");
        private static readonly Color4 planetBand = Color4Extensions.FromHex("a91f1f");
        private static readonly Color4 panelTop = Color4Extensions.FromHex("3a0d0f");
        private static readonly Color4 panelBottom = Color4Extensions.FromHex("140405");
        private static readonly Color4 pink = Color4Extensions.FromHex("f59a9a");
        private static readonly Color4 okColour = Color4Extensions.FromHex("7cf07a");
        private static readonly Color4 mehColour = Color4Extensions.FromHex("f7b347");
        private static readonly Color4 missColour = Color4Extensions.FromHex("f2453d");

        private readonly LivePlayStats stats = new LivePlayStats();

        [Resolved]
        private GameplayState? gameplayState { get; set; }

        [Resolved]
        private IBindable<WorkingBeatmap>? working { get; set; }

        [Resolved]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved]
        private BeatmapDifficultyCache? difficultyCache { get; set; }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();

        private LegacySpriteText pp = null!;
        private OsuSpriteText maxPp = null!;
        private OsuSpriteText oks = null!;
        private OsuSpriteText mehs = null!;
        private OsuSpriteText misses = null!;
        private OsuSpriteText mods = null!;
        private Container background = null!;
        private BtmcPerformancePointsCounter.Marquee title = null!;
        private OsuSpriteText difficultyName = null!;
        private OsuSpriteText stars = null!;
        private Box starsBackground = null!;
        private SpriteIcon starsIcon = null!;
        private OsuSpriteText bpm = null!;
        private OsuSpriteText cs = null!;
        private OsuSpriteText ar = null!;
        private OsuSpriteText od = null!;
        private OsuSpriteText hp = null!;

        private double shownPp;
        private double rate = 1;

        public RoundtablePerformancePointsCounter()
        {
            Size = new Vector2(panel_width + 16, panel_y + panel_height + 14);
        }

        private static FontUsage torus(float size) => OsuFont.GetFont(Typeface.Torus, size, FontWeight.Bold);
        private static FontUsage venera(float size) => OsuFont.GetFont(Typeface.Venera, size, FontWeight.Bold);

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChildren = new Drawable[]
            {
                stats,
                new Container
                {
                    Y = panel_y,
                    Size = new Vector2(panel_width, panel_height),
                    Children = new Drawable[]
                    {
                        createPanel(),
                        createMods(),
                        createCard(),
                        createScore(),
                    },
                },
                // A gold orb on the border and the line it sits on, as on the skin's song select and results.
                new Box
                {
                    Position = new Vector2(card_x + 30, panel_y),
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(120, 1.5f),
                    Colour = ColourInfo.GradientHorizontal(gold, gold.Opacity(0)),
                },
                orb(new Vector2(card_x + 24, panel_y), 11),
                // Its ringed red planet, over the panel's corner.
                planet(new Vector2(panel_width - 8, panel_y + panel_height - 4), 40, true),
            };
        }

        // The dark red panel, its gold border, a big striped planet low in it and a scatter of stars.
        private Drawable createPanel()
        {
            var starfield = new Container { RelativeSizeAxes = Axes.Both };
            var random = new Random(2026);

            for (int i = 0; i < 46; i++)
            {
                float size = (float)(0.8 + random.NextDouble() * 1.6);
                starfield.Add(new Circle
                {
                    Position = new Vector2((float)random.NextDouble() * panel_width, (float)random.NextDouble() * panel_height),
                    Origin = Anchor.Centre,
                    Size = new Vector2(size),
                    Colour = Color4.White,
                    Alpha = (float)(0.15 + random.NextDouble() * 0.45),
                });
            }

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 12,
                BorderThickness = 1.5f,
                BorderColour = gold,
                EdgeEffect = new EdgeEffectParameters
                {
                    Type = EdgeEffectType.Glow,
                    Colour = gold.Opacity(0.18f),
                    Radius = 8,
                },
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientVertical(panelTop, panelBottom), Alpha = 0.95f },
                    // A big planet rising out of the bottom right, faint, as in the skin's backgrounds.
                    planet(new Vector2(panel_width - 70, panel_height + 70), 190, false).With(p => p.Alpha = 0.32f),
                    // A red haze along the bottom.
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ColourInfo.GradientVertical(planetRed.Opacity(0), planetRed.Opacity(0.18f)),
                    },
                    starfield,
                    // Thin gold orbit lines across it.
                    new Box
                    {
                        Position = new Vector2(-20, 80),
                        Size = new Vector2(260, 0.8f),
                        Rotation = -9,
                        Colour = ColourInfo.GradientHorizontal(gold.Opacity(0), gold.Opacity(0.35f)),
                    },
                    new Box
                    {
                        Position = new Vector2(right_x - 10, 22),
                        Size = new Vector2(200, 0.8f),
                        Rotation = 7,
                        Colour = ColourInfo.GradientHorizontal(gold.Opacity(0.3f), gold.Opacity(0)),
                    },
                    // Gold dividers, each with a dot at its middle.
                    divider(mods_width),
                    divider(right_x + 4),
                },
            };
        }

        private static Drawable divider(float x) => new Container
        {
            X = x,
            RelativeSizeAxes = Axes.Y,
            Width = 6,
            Origin = Anchor.TopCentre,
            Children = new Drawable[]
            {
                new Box
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    RelativeSizeAxes = Axes.Y,
                    Width = 1,
                    Colour = ColourInfo.GradientVertical(gold.Opacity(0), gold.Opacity(0.6f)),
                    Height = 0.5f,
                },
                new Box
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    RelativeSizeAxes = Axes.Y,
                    Width = 1,
                    Colour = ColourInfo.GradientVertical(gold.Opacity(0.6f), gold.Opacity(0)),
                    Height = 0.5f,
                },
                new Circle
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(4),
                    Colour = gold,
                },
            },
        };

        // The skin's "MODS" planet (as on its results), the play's mods under it.
        private Drawable createMods() => new Container
        {
            Size = new Vector2(mods_width, panel_height),
            Children = new Drawable[]
            {
                planet(new Vector2(mods_width / 2, 36), 36, true),
                new OsuSpriteText
                {
                    Position = new Vector2(mods_width / 2, 36),
                    Origin = Anchor.Centre,
                    Text = @"MODS",
                    Font = venera(9),
                    Rotation = -12,
                    Shadow = true,
                    ShadowColour = Color4.Black.Opacity(0.6f),
                },
                mods = new OsuSpriteText
                {
                    Position = new Vector2(mods_width / 2, 72),
                    Origin = Anchor.TopCentre,
                    Font = torus(14),
                    Text = @"NM",
                    Shadow = true,
                },
            },
        };

        // The map: its background, darkened, in an inner gold-edged card, with its title, difficulty, stars and settings.
        private Drawable createCard()
        {
            string[] names = { @"BPM", @"CS", @"AR", @"OD", @"HP" };
            OsuSpriteText[] values =
            {
                bpm = value(),
                cs = value(),
                ar = value(),
                od = value(),
                hp = value(),
            };

            var settings = new FillFlowContainer
            {
                Anchor = Anchor.BottomRight,
                Origin = Anchor.BottomRight,
                Position = new Vector2(-8, -8),
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(3, 0),
            };

            for (int i = 0; i < names.Length; i++)
            {
                settings.Add(new FillFlowContainer
                {
                    Width = i == 0 ? 32 : 26,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 1),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Text = names[i],
                            Font = venera(7),
                            Colour = ColourInfo.GradientVertical(gold, goldDark),
                        },
                        values[i].With(v =>
                        {
                            v.Anchor = Anchor.TopCentre;
                            v.Origin = Anchor.TopCentre;
                        }),
                    },
                });
            }

            return new Container
            {
                Position = new Vector2(card_x, 8),
                Size = new Vector2(card_width, panel_height - 16),
                Masking = true,
                CornerRadius = 8,
                BorderThickness = 1,
                BorderColour = gold.Opacity(0.7f),
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = 0.5f },
                    background = new Container { RelativeSizeAxes = Axes.Both, Alpha = 0.45f },
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ColourInfo.GradientHorizontal(panelBottom.Opacity(0.85f), panelTop.Opacity(0.55f)),
                    },
                    title = new BtmcPerformancePointsCounter.Marquee(torus(15), 1.2f, card_width - 16)
                    {
                        X = 8,
                        Y = 6,
                        Shadow = true,
                    },
                    difficultyName = new TruncatingSpriteText
                    {
                        Position = new Vector2(8, 24),
                        MaxWidth = card_width - 16,
                        Font = torus(11),
                        Colour = pink,
                        Shadow = true,
                    },
                    // Its star rating in a pill coloured as osu! colours star ratings (blue, green, yellow, red, purple, then black), edged in gold.
                    new Container
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Position = new Vector2(8, -9),
                        AutoSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 9,
                        BorderThickness = 1,
                        BorderColour = gold.Opacity(0.8f),
                        Children = new Drawable[]
                        {
                            starsBackground = new Box { RelativeSizeAxes = Axes.Both },
                            new FillFlowContainer
                            {
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(3, 0),
                                Padding = new MarginPadding { Horizontal = 7, Vertical = 1 },
                                Children = new Drawable[]
                                {
                                    starsIcon = new SpriteIcon
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Icon = FontAwesome.Solid.Star,
                                        Size = new Vector2(10),
                                    },
                                    stars = new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Font = torus(16),
                                        Text = @"0.00",
                                    },
                                },
                            },
                        },
                    },
                    settings,
                },
            };
        }

        private static OsuSpriteText value() => new OsuSpriteText { Font = torus(13), Text = @"0", Shadow = true };

        // Its 100s, 50s and misses over bars in the skin's colours, and its pp out of its pp if full combo'd.
        private Drawable createScore() => new Container
        {
            X = right_x + 8,
            Size = new Vector2(panel_width - right_x - 8, panel_height),
            Children = new Drawable[]
            {
                new GridContainer
                {
                    Position = new Vector2(6, 10),
                    Size = new Vector2(panel_width - right_x - 28, 30),
                    Content = new[]
                    {
                        new[]
                        {
                            hit(oks = count(), okColour),
                            hit(mehs = count(), mehColour),
                            hit(misses = count(), missColour),
                        },
                    },
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(-6, 50),
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(4, 0),
                    Children = new Drawable[]
                    {
                        pp = new LegacySpriteText(LegacyFont.Score)
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Scale = new Vector2(0.5f),
                            Text = @"0",
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Margin = new MarginPadding { Bottom = 2 },
                            Text = @"PP",
                            Font = venera(10),
                            Colour = ColourInfo.GradientVertical(Color4.White, Color4Extensions.FromHex("98a2ae")),
                            Shadow = true,
                        },
                        maxPp = new OsuSpriteText
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Margin = new MarginPadding { Bottom = 1 },
                            Font = torus(12),
                            Colour = Color4Extensions.FromHex("c8b9b9"),
                            Shadow = true,
                        },
                    },
                },
            },
        };

        private static OsuSpriteText count() => new OsuSpriteText
        {
            Anchor = Anchor.TopCentre,
            Origin = Anchor.TopCentre,
            Font = torus(17),
            Text = @"0",
            Shadow = true,
        };

        private static Drawable hit(OsuSpriteText number, Color4 colour) => new FillFlowContainer
        {
            Anchor = Anchor.TopCentre,
            Origin = Anchor.TopCentre,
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
                    Size = new Vector2(32, 4),
                    Masking = true,
                    CornerRadius = 2,
                    EdgeEffect = new EdgeEffectParameters
                    {
                        Type = EdgeEffectType.Glow,
                        Colour = colour.Opacity(0.5f),
                        Radius = 5,
                    },
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colour },
                },
            },
        };

        private static Drawable orb(Vector2 position, float size) => new Circle
        {
            Position = position,
            Origin = Anchor.Centre,
            Size = new Vector2(size),
            Colour = ColourInfo.GradientVertical(Color4Extensions.FromHex("fbe7a8"), goldDark),
            EdgeEffect = new EdgeEffectParameters
            {
                Type = EdgeEffectType.Glow,
                Colour = gold.Opacity(0.45f),
                Radius = 5,
            },
        };

        // Its red planet: lighter at the top, banded darker, a gold ring round it (behind at the top, in front at the bottom).
        private static Drawable planet(Vector2 position, float size, bool ring)
        {
            var body = new CircularContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientVertical(planetLight, planetRed) },
                    band(size, -0.22f, 0.07f),
                    band(size, 0.02f, 0.05f),
                    band(size, 0.2f, 0.09f),
                    band(size, 0.36f, 0.04f),
                    // Shade on its lower right.
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0), Color4.Black.Opacity(0.25f)),
                    },
                },
            };

            var container = new Container
            {
                Position = position,
                Origin = Anchor.Centre,
                Size = new Vector2(size),
            };

            if (!ring)
            {
                container.Child = body;
                return container;
            }

            container.Children = new Drawable[]
            {
                ringHalf(size, false),
                body,
                ringHalf(size, true),
            };
            return container;
        }

        private static Drawable band(float size, float y, float thickness) => new Box
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            RelativePositionAxes = Axes.Both,
            Y = y,
            Size = new Vector2(size * 1.6f, size * thickness),
            Rotation = -14,
            Colour = planetBand,
        };

        // The ring as an ellipse's outline, cut to its top half (behind the planet) or its bottom half (in front).
        private static Drawable ringHalf(float size, bool front) => new Container
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Size = new Vector2(size * 1.9f, size * 0.55f),
            Rotation = -16,
            Children = new Drawable[]
            {
                new Container
                {
                    Anchor = front ? Anchor.BottomCentre : Anchor.TopCentre,
                    Origin = front ? Anchor.BottomCentre : Anchor.TopCentre,
                    RelativeSizeAxes = Axes.Both,
                    Height = 0.5f,
                    Masking = true,
                    Child = new CircularContainer
                    {
                        Anchor = front ? Anchor.BottomCentre : Anchor.TopCentre,
                        Origin = front ? Anchor.BottomCentre : Anchor.TopCentre,
                        RelativeSizeAxes = Axes.Both,
                        Height = 2,
                        Masking = true,
                        BorderThickness = Math.Max(1.5f, size / 16),
                        BorderColour = gold,
                        Child = new Box { RelativeSizeAxes = Axes.Both, Alpha = 0, AlwaysPresent = true },
                    },
                },
            },
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            var beatmapInfo = gameplayState?.Beatmap.BeatmapInfo ?? working?.Value?.BeatmapInfo;
            var playMods = gameplayState?.Mods ?? Array.Empty<Mod>();
            rate = ModUtils.CalculateRateWithMods(playMods);

            string acronyms = string.Join(' ', playMods.Where(m => m.Type != ModType.System).Select(m => m.Acronym));
            mods.Text = acronyms.Length > 0 ? acronyms : @"NM";
            if (mods.Width > mods_width - 8)
                mods.Scale = new Vector2((mods_width - 8) / mods.Width);

            if (beatmapInfo != null)
            {
                var metadata = beatmapInfo.Metadata;
                title.Text = $"{metadata.Artist} - {metadata.Title}";
                difficultyName.Text = beatmapInfo.DifficultyName;
                showStars(beatmapInfo.StarRating, false);

                var adjusted = gameplayState?.Ruleset.GetAdjustedDisplayDifficulty(beatmapInfo, playMods);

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
                        showStars(v.NewValue, true);
                }, true);

                if (gameplayState == null)
                {
                    difficultyCache?.GetDifficultyAsync(beatmapInfo, null, playMods, cancellation.Token)
                                   .ContinueWith(t => Schedule(() =>
                                   {
                                       if (t.GetResultSafely() is StarDifficulty difficulty)
                                           showStars(difficulty.Stars, true);
                                   }), TaskContinuationOptions.OnlyOnRanToCompletion);
                }
            }

            var texture = working?.Value?.GetBackground();

            if (texture != null)
            {
                float cover = Math.Max(card_width / texture.Width, (panel_height - 16) / texture.Height);
                background.Add(new Sprite
                {
                    Texture = texture,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(texture.Width * cover, texture.Height * cover),
                });
            }

            // Out of its pp if full combo'd (with its accuracy so far), not a perfect play's.
            stats.FullComboPerformancePoints.BindValueChanged(v => maxPp.Text = $"/ {v.NewValue.ToString(@"#,0", CultureInfo.InvariantCulture)} pp if FC", true);
            stats.Oks.BindValueChanged(v => oks.Text = v.NewValue.ToString(CultureInfo.InvariantCulture), true);
            stats.Mehs.BindValueChanged(v => mehs.Text = v.NewValue.ToString(CultureInfo.InvariantCulture), true);
            stats.Misses.BindValueChanged(v => misses.Text = v.NewValue.ToString(CultureInfo.InvariantCulture), true);
        }

        private void showStars(double starRating, bool animate)
        {
            stars.Text = starRating.ToString(@"0.00", CultureInfo.InvariantCulture);

            double duration = animate ? 400 : 0;
            starsBackground.FadeColour(colours.ForStarDifficulty(starRating), duration, Easing.OutQuint);
            stars.FadeColour(colours.ForStarDifficultyText(starRating), duration, Easing.OutQuint);
            starsIcon.FadeColour(colours.ForStarDifficultyText(starRating), duration, Easing.OutQuint);
        }

        protected override void Update()
        {
            base.Update();

            // Rolling up (and down) to the play's pp, as the skin's score does.
            double target = stats.PerformancePoints.Value;
            shownPp = Math.Abs(target - shownPp) < 0.5 ? target : Interpolation.DampContinuously(shownPp, target, 60, Time.Elapsed);

            string text = Math.Round(shownPp).ToString(CultureInfo.InvariantCulture);
            if (pp.Text != text)
                pp.Text = text;

            if (gameplayState != null)
            {
                string beatsPerMinute = Math.Round(gameplayState.Beatmap.ControlPointInfo.TimingPointAt(gameplayClock?.CurrentTime ?? 0).BPM * rate)
                                            .ToString(CultureInfo.InvariantCulture);
                if (bpm.Text != beatsPerMinute)
                    bpm.Text = beatsPerMinute;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            cancellation.Cancel();
        }
    }
}
