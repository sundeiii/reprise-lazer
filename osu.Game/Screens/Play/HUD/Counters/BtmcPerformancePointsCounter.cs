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
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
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
    /// Reprise: Happy_24's BTMC tosu pp counter (its settings, and both its skins), in the game: the map's background, title, difficulty, star
    /// rating and BPM/CS/AR/OD/HP on the left, its 100s, 50s and misses and pp / full combo pp on the right, a mods tab behind it when the play
    /// has mods (other than Relax), and the map's difficulty graph hanging under it, filled as far into the song as the play is, with a mark for
    /// each 100, 50 and miss. Laid out as the overlay's page is (710×160, in its CSS pixels).
    /// <list type="bullet">
    /// <item>Default: a box outlined in yellow, in Baloo 2, its top edge cut off.</item>
    /// <item>FREEDOM DiVE REiMAGINED: the box drawn as a picture frame (its "cut off at the top" picture), in FOT-Yuruka; its positions measured
    /// off the overlay's own page at tosu's size.</item>
    /// </list>
    /// The star rating's colours are osu!'s own (its badge's background and text colours).
    /// </summary>
    public partial class BtmcPerformancePointsCounter : CompositeDrawable, ISerialisableDrawable
    {
        public enum BtmcSkin
        {
            Default,

            [System.ComponentModel.Description(@"FREEDOM DiVE REiMAGINED")]
            FreedomDive,
        }

        /// <summary>Reprise: which counter this is. The WhiteCat and reowoTuna counters are their own (<see cref="WhiteCatPerformancePointsCounter"/>,
        /// <see cref="TunaPerformancePointsCounter"/>), laid out and filled as this one is; only BTMC's follows the skin setting.</summary>
        protected enum CounterLook
        {
            Btmc,
            WhiteCat,
            Tuna,
        }

        protected virtual CounterLook Look => CounterLook.Btmc;

        /// <summary>The overlay's look: the game's setting (Gameplay → HUD), the same on every skin.</summary>
        public Bindable<BtmcSkin> Skin { get; } = new Bindable<BtmcSkin>();

        public bool UsesFixedAnchor { get; set; }

        private static readonly Color4 gradient1 = Color4Extensions.FromHex("1D3860");
        private static readonly Color4 gradient2 = Color4Extensions.FromHex("072045");
        private static readonly Color4 outline = Color4Extensions.FromHex("F3F589");
        private static readonly Color4 dashes = Color4Extensions.FromHex("254982");
        private static readonly Color4 hundred = Color4Extensions.FromHex("6EF063");
        private static readonly Color4 fifty = Color4Extensions.FromHex("F0E263");
        private static readonly Color4 miss = Color4Extensions.FromHex("F06363");
        private static readonly Color4 graphColour = Color4Extensions.FromHex("2A8270");
        private static readonly Color4 bpmColour = Color4Extensions.FromHex("FEFFB8");

        private const float box_x = 100;
        private const float box_width = 570;
        private const float box_height = 92;
        private const float border = 4.8f;
        private const float graph_width = 549;
        private const float graph_height = 64;

        // The left side (the background, title and map's numbers), in the box.
        private const float left_x = 104 - box_x;
        private const float left_width = 337.2f;
        private const float left_height = 88;

        // FREEDOM DiVE's left side (its .left, from the overlay's page).
        private const float fd_left_x = 111;
        private const float fd_left_width = 340.2f;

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

        private TextureStore textures = null!;

        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();

        private Container modsTab = null!;
        private Marquee modsText = null!;
        private Container background = null!;
        private float backgroundWidth;
        private float backgroundTop;
        private Marquee title = null!;
        private Marquee difficulty = null!;
        private Container starBox = null!;
        private Box starBoxColour = null!;
        private OsuSpriteText starText = null!;
        private Drawable starIcon = null!;
        private float starPadding;
        private OdometerText bpm = null!;
        private OsuSpriteText cs = null!;
        private OsuSpriteText ar = null!;
        private OsuSpriteText od = null!;
        private OsuSpriteText hp = null!;
        private CountingSpriteText oks = null!;
        private CountingSpriteText mehs = null!;
        private CountingSpriteText misses = null!;
        private OdometerText pp = null!;
        private OdometerText fullComboPp = null!;
        private StrainChart darker = null!;
        private StrainChart lighter = null!;
        private Container progress = null!;
        private Container judgements = null!;

        // The look's colours for the hit counts and their marks on the graph.
        private Color4 okColour = hundred;
        private Color4 mehColour = fifty;
        private Color4 missColour = miss;

        // The map's background: covering a box this high (0: as wide as the left side, from its top, as the default look has it).
        private float backgroundCoverHeight;

        private double rate = 1;
        private int lastSliderBreaks;
        private double? stars;
        private double[]? graphValues;

        public BtmcPerformancePointsCounter()
        {
            Size = new Vector2(710, 160);
            Scale = new Vector2(0.6f);
        }

        // A CSS line box of text: its font's line centred on it.
        private static float lineTop(float cssTop, float cssLineHeight, float size, float fontLineHeight) => cssTop + (cssLineHeight - fontLineHeight * size) / 2;

        private static OsuSpriteText text(float size, bool medium = false) => new OsuSpriteText
        {
            Font = medium ? TosuFonts.BalooMedium(size) : TosuFonts.BalooBold(size),
        };

        private static OsuSpriteText yuruka(float size) => new OsuSpriteText
        {
            Font = TosuFonts.Yuruka(size),
        };

        [BackgroundDependencyLoader]
        private void load(TextureStore textures, OsuConfigManager? config)
        {
            this.textures = textures;
            if (Look == CounterLook.Btmc)
                config?.BindWith(OsuSetting.BtmcCounterSkin, Skin);
        }

        // The layout for the skin picked (made again when it's changed in the skin editor).
        private void build()
        {
            ClearInternal(false);
            AddInternal(stats);

            okColour = hundred;
            mehColour = fifty;
            missColour = miss;
            backgroundCoverHeight = 0;

            switch (Look)
            {
                case CounterLook.WhiteCat:
                    buildWhiteCat();
                    return;

                case CounterLook.Tuna:
                    buildTuna();
                    return;
            }

            switch (Skin.Value)
            {
                case BtmcSkin.FreedomDive:
                    backgroundCoverHeight = 116;
                    buildFreedomDive();
                    break;

                default:
                    buildDefault();
                    break;
            }
        }

        private void buildDefault()
        {
            backgroundWidth = left_width;
            backgroundTop = 4.8f;
            starPadding = 4.8f;

            AddRangeInternal(new Drawable[]
            {
                // The mods tab, behind the box: slid out to the left while the play has mods (not just Relax), else tucked under it.
                modsTab = createModsTab(@"Btmc/mods", TosuFonts.BalooBold(16), TosuFonts.BalooBold(11.2f), TosuFonts.BALOO_BOLD_LINE_HEIGHT),
                // The box: its top edge cut off (the overlay's "Cut off position: Top"), outlined on the other three, rounded at the bottom.
                new Container
                {
                    Position = new Vector2(box_x, 0),
                    Size = new Vector2(box_width, box_height),
                    Masking = true,
                    Child = new Container
                    {
                        Y = -15,
                        Size = new Vector2(box_width, box_height + 15),
                        Masking = true,
                        CornerRadius = 15,
                        BorderThickness = border,
                        BorderColour = outline,
                        Child = new Container
                        {
                            Y = 15,
                            Size = new Vector2(box_width, box_height),
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientVertical(gradient1, gradient2) },
                                // The map's background, darkened, behind the left side.
                                new Container
                                {
                                    X = left_x,
                                    Size = new Vector2(left_width, box_height),
                                    Children = new Drawable[]
                                    {
                                        new Box { Y = 0.4f, Size = new Vector2(left_width, left_height), Colour = ColourInfo.GradientVertical(gradient1, gradient2) },
                                        background = new Container { RelativeSizeAxes = Axes.Both },
                                        new Box { Y = -0.5f, Size = new Vector2(left_width, left_height), Colour = Color4.Black.Opacity(0.6f) },
                                    },
                                },
                                title = new Marquee(TosuFonts.BalooBold(19.2f), TosuFonts.BALOO_BOLD_LINE_HEIGHT, 327.6f)
                                {
                                    Position = new Vector2(108.8f - box_x, lineTop(4.8f, 19.2f, 19.2f, TosuFonts.BALOO_BOLD_LINE_HEIGHT)),
                                },
                                difficulty = new Marquee(TosuFonts.BalooMedium(16), TosuFonts.BALOO_MEDIUM_LINE_HEIGHT, 327.6f)
                                {
                                    Position = new Vector2(108.8f - box_x, lineTop(24, 16, 16, TosuFonts.BALOO_MEDIUM_LINE_HEIGHT)),
                                    Colour = Color4Extensions.FromHex("c2c2c2"),
                                },
                                starBox = new Container
                                {
                                    Position = new Vector2(108.8f - box_x, 56),
                                    Size = new Vector2(81.9f, 27.2f),
                                    Masking = true,
                                    CornerRadius = 15 - 9.6f,
                                    EdgeEffect = new EdgeEffectParameters { Type = EdgeEffectType.Shadow, Colour = Color4.Black.Opacity(0.7f), Radius = 6 },
                                    Children = new Drawable[]
                                    {
                                        starBoxColour = new Box { RelativeSizeAxes = Axes.Both },
                                        starText = place(text(17.6f), 4.8f + 1, 17.6f, 17.6f, TosuFonts.BALOO_BOLD_LINE_HEIGHT),
                                        starIcon = new SpriteIcon { Icon = FontAwesome.Solid.Star, Size = new Vector2(16), Y = 4.8f + 0.8f },
                                    },
                                },
                                statistic(0, @"BPM", bpm = new OdometerText(TosuFonts.BalooBold(14.4f), TosuFonts.BALOO_BOLD_LINE_HEIGHT), bpmColour),
                                statistic(1, @"CS", cs = text(14.4f), Color4.White),
                                statistic(2, @"AR", ar = text(14.4f), Color4.White),
                                statistic(3, @"OD", od = text(14.4f), Color4.White),
                                statistic(4, @"HP", hp = text(14.4f), Color4.White),
                                // The right side: dashed off from the left, its hit counts dashed off from its pp.
                                dashedLine(new Vector2(441.2f - box_x, 0), left_height, vertical: true),
                                dashedLine(new Vector2(444.2f - box_x, 45.1f), 221.8f, vertical: false),
                                hit(0, oks = count(), hundred),
                                hit(1, mehs = count(), fifty),
                                hit(2, misses = count(), miss),
                                ppText(499.65f - box_x, 60, pp = new OdometerText(TosuFonts.BalooBold(16), TosuFonts.BALOO_BOLD_LINE_HEIGHT) { Counts = true }, TosuFonts.BalooBold(16),
                                    TosuFonts.BALOO_BOLD_LINE_HEIGHT),
                                place(text(16).With(t =>
                                {
                                    t.Text = @"/";
                                    t.Anchor = Anchor.TopLeft;
                                    t.Origin = Anchor.TopCentre;
                                    t.X = 555.1f - box_x;
                                }), 60.1f, 16, 16, TosuFonts.BALOO_BOLD_LINE_HEIGHT),
                                ppText(610.55f - box_x, 60, fullComboPp = new OdometerText(TosuFonts.BalooBold(16), TosuFonts.BALOO_BOLD_LINE_HEIGHT) { Counts = true }, TosuFonts.BalooBold(16),
                                    TosuFonts.BALOO_BOLD_LINE_HEIGHT),
                            },
                        },
                    },
                },
                // The difficulty graph under the box.
                createGraph(new Vector2(107, box_height)),
            });
        }

        // FREEDOM DiVE REiMAGINED, as the overlay's page lays it out at 710×160 (the CSS boxes measured off it).
        private void buildFreedomDive()
        {
            const float lh = TosuFonts.YURUKA_LINE_HEIGHT;

            backgroundWidth = fd_left_width;
            backgroundTop = 0;
            starPadding = 4.8f;

            AddRangeInternal(new Drawable[]
            {
                // Behind everything: the mods tab, then the graph, then the map's background; the frame over them, then the text.
                modsTab = createModsTab(@"Btmc/FreedomDive/fd-mods", TosuFonts.Yuruka(16), TosuFonts.Yuruka(11.2f), lh),
                createGraph(new Vector2(120, 88)),
                new Container
                {
                    // The page's top edge cuts off the background's top (it's drawn from above the page).
                    Size = new Vector2(710, 160),
                    Masking = true,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            Position = new Vector2(fd_left_x, -1.6f),
                            Size = new Vector2(fd_left_width, 91.6f),
                            Masking = true,
                            CornerRadius = 10,
                            Child = new Box { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientVertical(gradient1, gradient2) },
                        },
                        background = new Container
                        {
                            Position = new Vector2(fd_left_x, -27.4f),
                            Size = new Vector2(fd_left_width, 116),
                            Masking = true,
                            CornerRadius = 8,
                        },
                    },
                },
                // The frame ("cut off at the top"): its window darkens the background; the space on the right is part of it.
                new Sprite
                {
                    Position = new Vector2(85 + (630 - 665) / 2f, 0),
                    Size = new Vector2(665, 665f * 130 / 681),
                    Texture = textures.Get(@"Btmc/FreedomDive/fd-c-top"),
                },
                title = new Marquee(TosuFonts.Yuruka(15), lh, 324.2f)
                {
                    Position = new Vector2(119, lineTop(11, 15, 15, lh)),
                },
                difficulty = new Marquee(TosuFonts.Yuruka(11.2f), lh, 324.2f)
                {
                    Position = new Vector2(119, lineTop(31, 11.2f, 11.2f, lh)),
                    Colour = Color4Extensions.FromHex("c2c2c2"),
                },
                starBox = new Container
                {
                    Position = new Vector2(119, 59),
                    Size = new Vector2(79.4f, 24),
                    Masking = true,
                    CornerRadius = 15 - 9.6f,
                    EdgeEffect = new EdgeEffectParameters { Type = EdgeEffectType.Shadow, Colour = Color4.Black.Opacity(0.7f), Radius = 6 },
                    Children = new Drawable[]
                    {
                        starBoxColour = new Box { RelativeSizeAxes = Axes.Both },
                        starText = place(yuruka(12.8f), 65.6f - 59, 12.8f, 12.8f, lh),
                        starIcon = new Sprite
                        {
                            Size = new Vector2(16),
                            Y = 63 - 59,
                            Texture = textures.Get(@"Btmc/FreedomDive/fd-star"),
                        },
                    },
                },
                fdStatistic(0, @"BPM", bpm = new OdometerText(TosuFonts.Yuruka(11.2f), lh), bpmColour),
                fdStatistic(1, @"CS", cs = yuruka(11.2f), Color4.White),
                fdStatistic(2, @"AR", ar = yuruka(11.2f), Color4.White),
                fdStatistic(3, @"OD", od = yuruka(11.2f), Color4.White),
                fdStatistic(4, @"HP", hp = yuruka(11.2f), Color4.White),
                // The right side: the hit counts over their crayon bars, the pp under them.
                fdHit(484.8f, oks = fdCount()),
                fdHit(556.8f, mehs = fdCount()),
                fdHit(627.8f, misses = fdCount()),
                new Sprite
                {
                    Position = new Vector2(457.8f, 33),
                    Size = new Vector2(208 * 0.95f, 208 * 0.95f * 19 / 198),
                    Texture = textures.Get(@"Btmc/FreedomDive/fd-hitcounters"),
                },
                ppText(496.15f, 61.6f, pp = new OdometerText(TosuFonts.Yuruka(12.8f), lh) { Counts = true }, TosuFonts.Yuruka(12.8f), lh),
                place(yuruka(12.8f).With(t =>
                {
                    t.Text = @"/";
                    t.Origin = Anchor.TopCentre;
                    t.X = 558.5f;
                }), 62.6f, 12.8f, 12.8f, lh),
                ppText(620.9f, 61.6f, fullComboPp = new OdometerText(TosuFonts.Yuruka(12.8f), lh) { Counts = true }, TosuFonts.Yuruka(12.8f), lh),
            });
        }

        #region WhiteCat

        // cyperdark's WhiteCat skin: warm taupe panels darkening into a starry night, thick cream outlines, cream tabs with dark taupe
        // writing (its "White Cat" name tab), in a round bold face.
        private static readonly Color4 cat_cream = Color4Extensions.FromHex("F1EDE1");
        private static readonly Color4 cat_taupe = Color4Extensions.FromHex("4E4542");
        private static readonly Color4 cat_night = Color4Extensions.FromHex("1C1B28");
        private static readonly Color4 cat_ink = Color4Extensions.FromHex("4A403C");
        private static readonly Color4 cat_muted = Color4Extensions.FromHex("CDBFB6");

        private void buildWhiteCat()
        {
            const float lh = TosuFonts.BALOO_BOLD_LINE_HEIGHT;

            okColour = Color4Extensions.FromHex("A9D8A0");
            mehColour = Color4Extensions.FromHex("F2D58A");
            missColour = Color4Extensions.FromHex("EE8E8E");
            backgroundWidth = 330;
            backgroundCoverHeight = 72;
            starPadding = 6;

            var box = new Container
            {
                Position = new Vector2(box_x, 2),
                Size = new Vector2(box_width, 88),
                Masking = true,
                CornerRadius = 16,
                BorderThickness = 3.5f,
                BorderColour = cat_cream,
                EdgeEffect = new EdgeEffectParameters { Type = EdgeEffectType.Shadow, Colour = Color4.Black.Opacity(0.4f), Radius = 8 },
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientHorizontal(cat_taupe, cat_night) },
                    // The night sky's stars.
                    catStar(372, 14, 2, 0.7f),
                    catStar(455, 79, 1.5f, 0.5f),
                    catStar(560, 22, 2, 0.6f),
                    catStar(505, 6, 1.5f, 0.45f),
                    catStar(424, 81, 1.5f, 0.4f),
                    catStar(552, 80, 2, 0.5f),
                    // The map's background in a cream-outlined window, as the skin's panels are.
                    new Container
                    {
                        Position = new Vector2(8, 8),
                        Size = new Vector2(330, 72),
                        Masking = true,
                        CornerRadius = 10,
                        BorderThickness = 2,
                        BorderColour = cat_cream.Opacity(0.85f),
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = cat_night },
                            background = new Container { RelativeSizeAxes = Axes.Both },
                            new Box { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientHorizontal(cat_taupe.Opacity(0.55f), Color4.Black.Opacity(0.5f)) },
                        },
                    },
                    title = new Marquee(TosuFonts.BalooBold(17), lh, 310)
                    {
                        Position = new Vector2(18, lineTop(12, 17, 17, lh)),
                        Colour = cat_cream,
                    },
                    difficulty = new Marquee(TosuFonts.BalooMedium(13), TosuFonts.BALOO_MEDIUM_LINE_HEIGHT, 310)
                    {
                        Position = new Vector2(18, lineTop(31, 13, 13, TosuFonts.BALOO_MEDIUM_LINE_HEIGHT)),
                        Colour = cat_muted,
                    },
                    starBox = new Container
                    {
                        Position = new Vector2(18, 52),
                        Size = new Vector2(74, 22),
                        Masking = true,
                        CornerRadius = 11,
                        BorderThickness = 1.5f,
                        BorderColour = cat_cream,
                        Children = new Drawable[]
                        {
                            starBoxColour = new Box { RelativeSizeAxes = Axes.Both },
                            starText = place(text(14), 4, 14, 14, lh),
                            starIcon = new SpriteIcon { Icon = FontAwesome.Solid.Star, Size = new Vector2(12), Y = 5 },
                        },
                    },
                    catStatistic(0, @"BPM", bpm = new OdometerText(TosuFonts.BalooBold(13), lh), bpmColour),
                    catStatistic(1, @"CS", cs = text(13), cat_cream),
                    catStatistic(2, @"AR", ar = text(13), cat_cream),
                    catStatistic(3, @"OD", od = text(13), cat_cream),
                    catStatistic(4, @"HP", hp = text(13), cat_cream),
                    // The right side, off a faint cream line: the hit counts over their pastel pills, the pp in cream tabs.
                    new Box { Position = new Vector2(345, 14), Size = new Vector2(2, 60), Colour = cat_cream.Opacity(0.35f) },
                    catHit(382, oks = catCount(), okColour),
                    catHit(457, mehs = catCount(), mehColour),
                    catHit(532, misses = catCount(), missColour),
                    catTab(352),
                    catTab(466),
                    ppText(401, 54.5f, pp = new OdometerText(TosuFonts.BalooBold(15), lh) { Counts = true }, TosuFonts.BalooBold(15), lh).With(d => d.Colour = cat_ink),
                    place(text(15).With(t =>
                    {
                        t.Text = @"/";
                        t.Origin = Anchor.TopCentre;
                        t.X = 458;
                        t.Colour = cat_cream;
                    }), 54.5f, 15, 15, lh),
                    ppText(515, 54.5f, fullComboPp = new OdometerText(TosuFonts.BalooBold(15), lh) { Counts = true }, TosuFonts.BalooBold(15), lh).With(d => d.Colour = cat_ink),
                },
            };

            AddRangeInternal(new Drawable[]
            {
                modsTab = createModsTab(new Container
                {
                    Position = new Vector2(-6, 16),
                    Size = new Vector2(105, 62),
                    Masking = true,
                    CornerRadius = 12,
                    BorderThickness = 3,
                    BorderColour = cat_cream,
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = cat_taupe },
                }, TosuFonts.BalooBold(16), TosuFonts.BalooBold(11.2f), lh),
                createGraph(new Vector2(107, 90), cat_cream.Opacity(0.18f), cat_cream.Opacity(0.4f), cat_cream),
                box,
            });
        }

        private static Drawable catStar(float x, float y, float size, float alpha) => new Circle
        {
            Position = new Vector2(x, y),
            Size = new Vector2(size),
            Colour = cat_cream,
            Alpha = alpha,
        };

        // A cream tab (the skin's name tab) for a pp number.
        private static Drawable catTab(float x) => new Container
        {
            Position = new Vector2(x, 48),
            Size = new Vector2(98, 28),
            Masking = true,
            CornerRadius = 14,
            EdgeEffect = new EdgeEffectParameters { Type = EdgeEffectType.Shadow, Colour = Color4.Black.Opacity(0.35f), Radius = 4, Offset = new Vector2(0, 1) },
            Child = new Box { RelativeSizeAxes = Axes.Both, Colour = cat_cream },
        };

        private static Drawable catStatistic(int index, string name, Drawable value, Color4 colour)
        {
            value.Anchor = Anchor.TopCentre;
            value.Origin = Anchor.TopCentre;
            value.Y = value is OdometerText ? 67 : lineTop(67, 13, 13, TosuFonts.BALOO_BOLD_LINE_HEIGHT);

            return new Container
            {
                X = 108 + index * 44,
                Width = 36,
                Height = 88,
                Children = new[]
                {
                    text(10).With(t =>
                    {
                        t.Text = name;
                        t.Anchor = Anchor.TopCentre;
                        t.Origin = Anchor.TopCentre;
                        t.Y = lineTop(55, 10, 10, TosuFonts.BALOO_BOLD_LINE_HEIGHT);
                        t.Colour = cat_muted;
                    }),
                    value.With(v => v.Colour = colour),
                },
            };
        }

        private static CountingSpriteText catCount() => new CountingSpriteText
        {
            Origin = Anchor.TopCentre,
            Font = TosuFonts.BalooBold(20),
            Y = lineTop(7, 20, 20, TosuFonts.BALOO_BOLD_LINE_HEIGHT),
            Colour = cat_cream,
        };

        private static Drawable catHit(float x, CountingSpriteText number, Color4 colour)
        {
            number.X = x;

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    number,
                    new Container
                    {
                        Position = new Vector2(x - 15, 33),
                        Size = new Vector2(30, 6),
                        Masking = true,
                        CornerRadius = 3,
                        Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colour },
                    },
                },
            };
        }

        #endregion

        #region reowoTuna

        // Mekami and cyperdark's re;owoTuna skin (FlyingTuna's): near-black rounded panels with thick darker edges, small black tags in white
        // capitals hanging off them (its SCORE / ACC / TOP), white and light blue (its FLYINGTUNA name tag), its key pills' red, green and
        // orange, and its cursor's yellow.
        private static readonly Color4 tuna_panel = Color4Extensions.FromHex("1C1C1C");
        private static readonly Color4 tuna_edge = Color4Extensions.FromHex("0B0B0B");
        private static readonly Color4 tuna_grey = Color4Extensions.FromHex("9A9A9A");
        private static readonly Color4 tuna_blue = Color4Extensions.FromHex("8EC9FF");
        private static readonly Color4 tuna_yellow = Color4Extensions.FromHex("F5F000");

        /// <summary>Torus's line height, in ems (as baked: 100 at size 100).</summary>
        private const float torus_line_height = 1f;

        private static FontUsage torusFont(float size, FontWeight weight = FontWeight.Bold) => OsuFont.GetFont(Typeface.Torus, size, weight);

        private static OsuSpriteText torus(float size, FontWeight weight = FontWeight.Bold) => new OsuSpriteText { Font = torusFont(size, weight) };

        private void buildTuna()
        {
            const float lh = torus_line_height;

            okColour = Color4Extensions.FromHex("5BE3A3");
            mehColour = Color4Extensions.FromHex("EBAA5C");
            missColour = Color4Extensions.FromHex("E8585D");
            backgroundWidth = 334;
            backgroundCoverHeight = 80;
            starPadding = 6;

            var box = new Container
            {
                Position = new Vector2(box_x, 0),
                Size = new Vector2(box_width, box_height),
                Masking = true,
                CornerRadius = 14,
                BorderThickness = 4,
                BorderColour = tuna_edge,
                EdgeEffect = new EdgeEffectParameters { Type = EdgeEffectType.Shadow, Colour = Color4.Black.Opacity(0.5f), Radius = 10 },
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = tuna_panel },
                    new Container
                    {
                        Position = new Vector2(6, 6),
                        Size = new Vector2(334, 80),
                        Masking = true,
                        CornerRadius = 9,
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = tuna_edge },
                            background = new Container { RelativeSizeAxes = Axes.Both },
                            new Box { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientVertical(Color4.Black.Opacity(0.45f), Color4.Black.Opacity(0.8f)) },
                        },
                    },
                    title = new Marquee(torusFont(16), lh, 316)
                    {
                        Position = new Vector2(14, lineTop(10, 16, 16, lh)),
                    },
                    difficulty = new Marquee(torusFont(12.5f, FontWeight.SemiBold), lh, 316)
                    {
                        Position = new Vector2(14, lineTop(30, 12.5f, 12.5f, lh)),
                        Colour = tuna_blue,
                    },
                    starBox = new Container
                    {
                        Position = new Vector2(14, 55),
                        Size = new Vector2(72, 22),
                        Masking = true,
                        CornerRadius = 7,
                        Children = new Drawable[]
                        {
                            starBoxColour = new Box { RelativeSizeAxes = Axes.Both },
                            starText = place(torus(13), 4.5f, 13, 13, lh),
                            starIcon = new SpriteIcon { Icon = FontAwesome.Solid.Star, Size = new Vector2(11), Y = 5.5f },
                        },
                    },
                    tunaStatistic(0, @"BPM", bpm = new OdometerText(torusFont(13, FontWeight.SemiBold), lh), tuna_yellow),
                    tunaStatistic(1, @"CS", cs = torus(13, FontWeight.SemiBold), Color4.White),
                    tunaStatistic(2, @"AR", ar = torus(13, FontWeight.SemiBold), Color4.White),
                    tunaStatistic(3, @"OD", od = torus(13, FontWeight.SemiBold), Color4.White),
                    tunaStatistic(4, @"HP", hp = torus(13, FontWeight.SemiBold), Color4.White),
                    // The right side: the hit counts in dark slots, each over its key pill's colour; the pp, the full combo's in blue.
                    tunaHit(352, oks = tunaCount(), okColour),
                    tunaHit(424, mehs = tunaCount(), mehColour),
                    tunaHit(496, misses = tunaCount(), missColour),
                    ppText(392, 59, pp = new OdometerText(torusFont(16), lh) { Counts = true }, torusFont(16), lh),
                    place(torus(16).With(t =>
                    {
                        t.Text = @"/";
                        t.Origin = Anchor.TopCentre;
                        t.X = 457;
                        t.Colour = tuna_grey;
                    }), 59, 16, 16, lh),
                    ppText(522, 59, fullComboPp = new OdometerText(torusFont(16), lh) { Counts = true }, torusFont(16), lh).With(d => d.Colour = tuna_blue),
                },
            };

            AddRangeInternal(new Drawable[]
            {
                modsTab = createModsTab(new Container
                {
                    Position = new Vector2(-6, 16),
                    Size = new Vector2(105, 62),
                    Masking = true,
                    CornerRadius = 12,
                    BorderThickness = 4,
                    BorderColour = tuna_edge,
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = tuna_panel },
                }, torusFont(15), torusFont(11, FontWeight.SemiBold), lh),
                createGraph(new Vector2(107, box_height), Color4.White.Opacity(0.15f), tuna_yellow.Opacity(0.3f), tuna_yellow),
                box,
                // Its tags, hanging off the box's bottom edge.
                tunaTag(@"PP", box_x + 392, box_height - 7),
                tunaTag(@"IF FC", box_x + 522, box_height - 7),
            });
        }

        private static Drawable tunaStatistic(int index, string name, Drawable value, Color4 colour)
        {
            value.Anchor = Anchor.TopCentre;
            value.Origin = Anchor.TopCentre;
            value.Y = value is OdometerText ? 67 : lineTop(67, 13, 13, torus_line_height);

            return new Container
            {
                X = 98 + index * 46,
                Width = 38,
                Height = box_height,
                Children = new[]
                {
                    torus(10).With(t =>
                    {
                        t.Text = name;
                        t.Anchor = Anchor.TopCentre;
                        t.Origin = Anchor.TopCentre;
                        t.Y = lineTop(55, 10, 10, torus_line_height);
                        t.Colour = tuna_grey;
                    }),
                    value.With(v => v.Colour = colour),
                },
            };
        }

        private static CountingSpriteText tunaCount() => new CountingSpriteText
        {
            Anchor = Anchor.TopCentre,
            Origin = Anchor.TopCentre,
            Font = torusFont(20),
            Y = lineTop(9, 20, 20, torus_line_height),
        };

        private static Drawable tunaHit(float x, CountingSpriteText number, Color4 colour) => new Container
        {
            Position = new Vector2(x, 8),
            Size = new Vector2(64, 40),
            Children = new Drawable[]
            {
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 9,
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = tuna_edge },
                },
                number,
                new Container
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(40, 5),
                    Masking = true,
                    CornerRadius = 2.5f,
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colour },
                },
            },
        };

        // A black tag in small white capitals (the skin's SCORE / ACC tags), centred on x.
        private static Drawable tunaTag(string label, float x, float y) => new Container
        {
            Position = new Vector2(x, y),
            Origin = Anchor.TopCentre,
            AutoSizeAxes = Axes.X,
            Height = 14,
            Masking = true,
            CornerRadius = 7,
            Children = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = tuna_edge },
                new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Margin = new MarginPadding { Horizontal = 8 },
                    Text = label,
                    Font = torusFont(9),
                    Spacing = new Vector2(0.8f, 0),
                },
            },
        };

        #endregion

        private Container createModsTab(string texture, FontUsage titleFont, FontUsage modsFont, float fontLineHeight) => createModsTab(new Sprite
        {
            Position = new Vector2(-10, 14),
            Size = new Vector2(103 * 1.1f, 103 * 1.1f * 236 / 407),
            Texture = textures.Get(texture),
        }, titleFont, modsFont, fontLineHeight);

        private Container createModsTab(Drawable tab, FontUsage titleFont, FontUsage modsFont, float fontLineHeight) => new Container
        {
            Size = new Vector2(103, 104),
            X = 20 + 103,
            Children = new Drawable[]
            {
                tab,
                new Container
                {
                    Position = new Vector2(21, 25),
                    AutoSizeAxes = Axes.Both,
                    Child = place(new OsuSpriteText { Font = titleFont, Text = @"Mods" }, 0, 16, 16, fontLineHeight),
                },
                modsText = new Marquee(modsFont, fontLineHeight, 70)
                {
                    Position = new Vector2(13, lineTop(50, 11.2f, 11.2f, fontLineHeight)),
                },
            },
        };

        // The difficulty graph: all of it faint, as far into the song as the play is brighter and outlined, with the play's marks on it.
        private Container createGraph(Vector2 position) => createGraph(position, graphColour.Opacity(0.5f), graphColour.Opacity(0.5f), graphColour);

        private Container createGraph(Vector2 position, Color4 fill, Color4 playedFill, Color4 playedLine) => new Container
        {
            Position = position,
            Size = new Vector2(graph_width, graph_height),
            Children = new Drawable[]
            {
                darker = new StrainChart { RelativeSizeAxes = Axes.Both, FillColour = fill },
                progress = new Container
                {
                    RelativeSizeAxes = Axes.Y,
                    Width = 0,
                    Masking = true,
                    Child = lighter = new StrainChart
                    {
                        Size = new Vector2(graph_width, graph_height),
                        FillColour = playedFill,
                        LineColour = playedLine,
                    },
                },
                judgements = new Container
                {
                    Y = 4,
                    Size = new Vector2(graph_width, 32),
                },
            },
        };

        // Sets a text's top as CSS sets its line.
        private static T place<T>(T text, float cssTop, float cssLineHeight, float size, float fontLineHeight)
            where T : Drawable
        {
            text.Y = lineTop(cssTop, cssLineHeight, size, fontLineHeight);
            return text;
        }

        // A map statistic: its name over its value, 32px wide, the fifth of them 40px apart (line height 0.9).
        private static Drawable statistic(int index, string name, Drawable value, Color4 colour)
        {
            const float size = 14.4f;
            const float line = 12.96f;

            value.Anchor = Anchor.TopCentre;
            value.Origin = Anchor.TopCentre;
            value.Y = value is OdometerText ? 60 + line + (line - size) / 2 : lineTop(60 + line, line, size, TosuFonts.BALOO_BOLD_LINE_HEIGHT);

            return new Container
            {
                X = 244.4f - box_x + index * 40,
                Width = 32,
                Height = box_height,
                Colour = colour,
                Children = new[]
                {
                    text(size).With(t =>
                    {
                        t.Text = name;
                        t.Anchor = Anchor.TopCentre;
                        t.Origin = Anchor.TopCentre;
                        t.Y = lineTop(60, line, size, TosuFonts.BALOO_BOLD_LINE_HEIGHT);
                    }),
                    value,
                },
            };
        }

        // FREEDOM DiVE's map statistic: its name over its value (3px apart), 24px wide, 48px apart from the first at x 220.7.
        private static Drawable fdStatistic(int index, string name, Drawable value, Color4 colour)
        {
            const float size = 11.2f;
            const float line = 10.08f;
            const float top = 59.6f;

            value.Anchor = Anchor.TopCentre;
            value.Origin = Anchor.TopCentre;
            value.Y = value is OdometerText
                ? top + line + 3 + (line - size) / 2
                : lineTop(top + line + 3, line, size, TosuFonts.YURUKA_LINE_HEIGHT);

            return new Container
            {
                X = 220.7f + index * 48,
                Width = 24,
                Height = 160,
                Colour = colour,
                Children = new[]
                {
                    yuruka(size).With(t =>
                    {
                        t.Text = name;
                        t.Anchor = Anchor.TopCentre;
                        t.Origin = Anchor.TopCentre;
                        t.Y = lineTop(top, line, size, TosuFonts.YURUKA_LINE_HEIGHT);
                    }),
                    value,
                },
            };
        }

        private static CountingSpriteText count() => new CountingSpriteText
        {
            Anchor = Anchor.TopCentre,
            Origin = Anchor.TopCentre,
            Font = TosuFonts.BalooBold(22.4f),
            Y = lineTop(7.9f, 22.4f, 22.4f, TosuFonts.BALOO_BOLD_LINE_HEIGHT),
        };

        private static CountingSpriteText fdCount() => new CountingSpriteText
        {
            Origin = Anchor.TopCentre,
            Font = TosuFonts.Yuruka(19.2f),
            Y = lineTop(12, 19.2f, 19.2f, TosuFonts.YURUKA_LINE_HEIGHT),
            // The overlay's soft dark glow behind the numbers.
            Shadow = true,
            ShadowColour = Color4Extensions.FromHex("0a1a31").Opacity(0.8f),
            ShadowOffset = Vector2.Zero,
        };

        // A hit count centred on x (FREEDOM DiVE: its bars are one picture under the three).
        private static Drawable fdHit(float x, CountingSpriteText number)
        {
            number.X = x;
            return number;
        }

        // A hit count over its coloured pill, the three spaced evenly over the right side.
        private static Drawable hit(int index, CountingSpriteText number, Color4 colour) => new Container
        {
            X = 444.2f + 31.45f + index * 63.45f - box_x,
            Width = 32,
            Height = box_height,
            Children = new Drawable[]
            {
                number,
                new Container
                {
                    Y = 30.3f,
                    Size = new Vector2(32, 7),
                    Masking = true,
                    CornerRadius = 3.5f,
                    EdgeEffect = new EdgeEffectParameters { Type = EdgeEffectType.Shadow, Colour = Color4.Black.Opacity(0.5f), Radius = 4 },
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colour },
                },
            },
        };

        // A pp number and "pp", centred on x, its line at the CSS top given.
        private static Drawable ppText(float x, float cssTop, OdometerText number, FontUsage font, float fontLineHeight) => new FillFlowContainer
        {
            X = x,
            Y = cssTop,
            Origin = Anchor.TopCentre,
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Children = new Drawable[]
            {
                number,
                // In a line of its own: a flow sets its children's positions.
                new Container
                {
                    AutoSizeAxes = Axes.X,
                    Height = font.Size,
                    Child = place(new OsuSpriteText { Font = font, Text = @"pp" }, 0, font.Size, font.Size, fontLineHeight),
                },
            },
        };

        // A 3px dashed border line (Chrome's dashes for it: 6px, 3px apart).
        private static Drawable dashedLine(Vector2 position, float length, bool vertical)
        {
            var line = new Container
            {
                Position = position,
                Size = vertical ? new Vector2(3, length) : new Vector2(length, 3),
                Masking = true,
            };

            for (float at = 0; at < length; at += 9)
            {
                line.Add(new Box
                {
                    Position = vertical ? new Vector2(0, at) : new Vector2(at, 0),
                    Size = vertical ? new Vector2(3, 6) : new Vector2(6, 3),
                    Colour = dashes,
                });
            }

            return line;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            var beatmapInfo = gameplayState?.Beatmap.BeatmapInfo ?? working?.Value?.BeatmapInfo;
            var mods = gameplayState?.Mods ?? Array.Empty<Mod>();
            rate = ModUtils.CalculateRateWithMods(mods);

            Skin.BindValueChanged(_ =>
            {
                build();
                fill();
            }, true);

            // The play's own, or outside of one (the skin editor) the map's.
            stats.StarRating.BindValueChanged(v =>
            {
                if (v.NewValue > 0)
                    showStars(v.NewValue);
            }, true);

            if (beatmapInfo != null && gameplayState == null)
            {
                difficultyCache?.GetDifficultyAsync(beatmapInfo, null, mods, cancellation.Token)
                               .ContinueWith(t => Schedule(() =>
                               {
                                   if (t.GetResultSafely() is StarDifficulty difficultyStars)
                                       showStars(difficultyStars.Stars);
                               }), TaskContinuationOptions.OnlyOnRanToCompletion);
            }

            if (working?.Value != null)
                calculateGraph(working.Value);

            stats.PerformancePoints.BindValueChanged(v => pp.RollTo(v.NewValue));
            stats.FullComboPerformancePoints.BindValueChanged(v => fullComboPp.RollTo(v.NewValue));
            stats.Oks.BindValueChanged(v => onHit(v, oks, okColour, @"100"));
            stats.Mehs.BindValueChanged(v => onHit(v, mehs, mehColour, @"50"));
            stats.Misses.BindValueChanged(v => onHit(v, misses, missColour, @"x"));
        }

        // The map and the play so far, into the layout just made.
        private void fill()
        {
            var beatmapInfo = gameplayState?.Beatmap.BeatmapInfo ?? working?.Value?.BeatmapInfo;
            var mods = gameplayState?.Mods ?? Array.Empty<Mod>();

            if (beatmapInfo != null)
            {
                var metadata = beatmapInfo.Metadata;
                title.Text = $"{metadata.Artist} - {metadata.Title}";
                difficulty.Text = beatmapInfo.DifficultyName;

                if (gameplayState != null)
                {
                    var adjusted = gameplayState.Ruleset.GetAdjustedDisplayDifficulty(beatmapInfo, mods);
                    cs.Text = adjusted.CircleSize.ToString(@"0.##", CultureInfo.InvariantCulture);
                    ar.Text = adjusted.ApproachRate.ToString(@"0.##", CultureInfo.InvariantCulture);
                    od.Text = adjusted.OverallDifficulty.ToString(@"0.##", CultureInfo.InvariantCulture);
                    hp.Text = adjusted.DrainRate.ToString(@"0.##", CultureInfo.InvariantCulture);
                }

                showStars(stars ?? beatmapInfo.StarRating);
            }

            // The overlay's mods name: their acronyms run together (Classic left out: lazer adds it to stable's plays), spaced in twos.
            string modNames = string.Concat(mods.Where(m => m is not ModClassic).Select(m => m.Acronym));
            modsText.Text = string.Join(' ', Enumerable.Range(0, (modNames.Length + 1) / 2).Select(i => modNames.Substring(i * 2, Math.Min(2, modNames.Length - i * 2))));
            bool showMods = modNames.Length > 0 && modNames != @"RX";
            modsTab.X = showMods ? 20 : 20 + 103;

            var texture = working?.Value?.GetBackground();

            if (texture != null)
            {
                if (backgroundCoverHeight > 0)
                {
                    // object-fit: cover.
                    float scale = Math.Max(backgroundWidth / texture.Width, backgroundCoverHeight / texture.Height);
                    background.Add(new Sprite
                    {
                        Texture = texture,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(texture.Width * scale, texture.Height * scale),
                    });
                }
                else
                {
                    float height = backgroundWidth * texture.Height / texture.Width;
                    background.Add(new Sprite
                    {
                        Texture = texture,
                        Size = new Vector2(backgroundWidth, height),
                        Y = backgroundTop - 0.15f * height,
                    });
                }
            }

            if (graphValues != null)
            {
                darker.Values = graphValues;
                lighter.Values = graphValues;
            }

            pp.RollTo((long)stats.PerformancePoints.Value, true);
            fullComboPp.RollTo((long)stats.FullComboPerformancePoints.Value, true);
            oks.CountTo(stats.Oks.Value, true);
            mehs.CountTo(stats.Mehs.Value, true);
            misses.CountTo(stats.Misses.Value, true);
            lastSliderBreaks = stats.SliderBreaks.Value;
        }

        // osu!'s star rating badge colours: the background from its spectrum, the text and star black, amber, or its gradient for the hardest maps.
        private void showStars(double value)
        {
            stars = value;

            Color4 textColour = colours.ForStarDifficultyText(value);

            starBoxColour.Colour = value < 0.1 ? Color4Extensions.FromHex("AAAAAA") : colours.ForStarDifficulty(value);
            starText.Text = value.ToString(@"0.00", CultureInfo.InvariantCulture);
            starText.Colour = textColour;
            starIcon.Colour = textColour;
        }

        private void calculateGraph(WorkingBeatmap beatmap)
        {
            if (gameplayState == null)
                return;

            var ruleset = gameplayState.Ruleset;
            var playable = gameplayState.Beatmap;
            var mods = gameplayState.Mods.ToArray();
            double songLength = beatmap.Track.Length > 0 ? beatmap.Track.Length : playable.HitObjects.LastOrDefault()?.StartTime ?? 0;

            Task.Run(() => StrainGraph.Calculate(ruleset, beatmap, playable, mods, songLength, cancellation.Token), cancellation.Token)
                .ContinueWith(t => Schedule(() =>
                {
                    graphValues = t.GetResultSafely();
                    darker.Values = graphValues;
                    lighter.Values = graphValues;
                }), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        // A hit count changed: counted up, and a mark on the graph for a new one (a tall one for a 100 or 50 that came with a slider break).
        private void onHit(ValueChangedEvent<int> count, CountingSpriteText number, Color4 colour, string type)
        {
            number.CountTo(count.NewValue);

            if (stats.Oks.Value == 0 && stats.Mehs.Value == 0 && stats.Misses.Value == 0)
            {
                clearJudgements();
                return;
            }

            if (count.NewValue <= count.OldValue || count.NewValue == 0)
                return;

            bool sliderBreak = stats.SliderBreaks.Value != lastSliderBreaks;
            lastSliderBreaks = stats.SliderBreaks.Value;

            float height = type == @"x" || sliderBreak ? 24 : 12;
            var mark = new Container
            {
                X = (float)(stats.SongProgress.Value * graph_width) - 2,
                Size = new Vector2(4, 0),
                Masking = true,
                CornerRadius = 2,
                Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colour },
            };

            judgements.Add(mark);
            judgements.ChangeChildDepth(mark, type == @"x" ? -3 : type == @"50" ? -2 : -1);
            mark.Delay(50).ResizeHeightTo(height, 250, Easing.InOutSine);
        }

        private void clearJudgements()
        {
            lastSliderBreaks = 0;

            foreach (var mark in judgements.Children)
                mark.ResizeHeightTo(0, 250, Easing.InOutSine).Expire();
        }

        protected override void Update()
        {
            base.Update();

            // The overlay's width transition (600ms) following tosu's updates, as smoothly at any frame rate.
            progress.Width = (float)Interpolation.DampContinuously(progress.Width, stats.SongProgress.Value * graph_width, 60, Time.Elapsed);

            if (gameplayState != null)
            {
                double beatsPerMinute = gameplayState.Beatmap.ControlPointInfo.TimingPointAt(gameplayClock?.CurrentTime ?? 0).BPM * rate;
                bpm.RollTo((long)Math.Round(beatsPerMinute));
            }

            // The star rating's text and star, spaced evenly in its box.
            float free = starBox.DrawWidth - starPadding * 2 - starText.DrawWidth - starIcon.DrawWidth;
            starText.X = starPadding + free / 3;
            starIcon.X = starText.X + starText.DrawWidth + free / 3;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            cancellation.Cancel();
        }

        /// <summary>A line of text, scrolling round (8s a turn, its copy 20px behind) when it's wider than its place, as the overlay's titles do.</summary>
        /// <summary>A line of text that scrolls round (a gap, then itself again) when it's wider than its room.</summary>
        internal partial class Marquee : CompositeDrawable
        {
            private readonly FontUsage font;
            private readonly float lineHeight;
            private readonly FillFlowContainer flow;
            private string text = string.Empty;
            private bool layoutPending;

            public Marquee(FontUsage font, float lineHeight, float width)
            {
                this.font = font;
                this.lineHeight = lineHeight;

                // A line of the font tall, so its glyphs aren't cut (CSS draws them out of their 1em line); placed by the caller as CSS would its line.
                Size = new Vector2(width, font.Size * lineHeight);
                Masking = true;
                InternalChild = flow = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(20, 0),
                };
            }

            public string Text
            {
                set
                {
                    text = value;
                    flow.ClearTransforms();
                    flow.X = 0;
                    flow.Clear();
                    flow.Add(line());
                    layoutPending = true;
                }
            }

            public bool Shadow { get; init; }

            private OsuSpriteText line() => new OsuSpriteText
            {
                Text = text,
                Font = font,
                Shadow = Shadow,
            };

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (!layoutPending || flow.Count == 0 || flow[0].DrawWidth == 0)
                    return;

                layoutPending = false;
                float width = flow[0].DrawWidth;

                if (width < DrawWidth)
                    return;

                flow.Add(line());
                flow.MoveToX(0).MoveToX(-(width + 20), 8000).Loop();
            }
        }
    }
}
