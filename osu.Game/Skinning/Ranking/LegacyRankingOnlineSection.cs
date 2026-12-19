// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Skinning.Ranking
{
    /// <summary>
    /// The "ONLINE" band of a legacy ranking screen's second page, as modern stable's: "Beatmap Ranking" (this play against the player's
    /// best before it: its place, accuracy, combo, score and pp) and "Overall Ranking" (the player's rank, accuracy, max combo, ranked
    /// and total score and pp), each with how much it changed, green where it went up.
    /// </summary>
    /// <remarks>
    /// Measured against stable's ranking screen at 1024x768, scrolled down. 272px tall.
    /// </remarks>
    public partial class LegacyRankingOnlineSection : CompositeDrawable
    {
        public const float HEIGHT = 272;

        // The column titles just over the rows (stable's at 1080p: 12 pixels above them).
        private const float header_y = 81;
        private const float row_y = 85;
        private const float row_height = 36;
        private const float row_spacing = 38;

        private static readonly Color4 band_colour = new Color4(255, 0, 170, 70);
        private static readonly Color4 label_colour = new Color4(255, 190, 40, 255);
        private static readonly Color4 dark_cell = new Color4(30, 30, 30, 200);

        // Stable's (its ranking screen's): green where it went up, red where an overall number went down.
        private static readonly Color4 better_cell = new Color4(103, 157, 17, 255);
        private static readonly Color4 worse_cell = new Color4(203, 35, 18, 255);

        // A first play on the map: blue, "new!" under each number.
        private static readonly Color4 new_cell = new Color4(33, 158, 212, 255);

        /// <summary>Below the band's title strip, stable's band is darker (the strip about 1.6 times as bright).</summary>
        public const float TITLE_STRIP_HEIGHT = 52;

        // Stable's sizes (measured at 1080p): the numbers and their change alike, the labels a little larger, "your best" small.
        private const float value_size = 18;
        private const float label_size = 18;
        private const float best_size = 12;

        // Columns: left edge and width, measured against stable at 1920x1080 (the layout centred: 171 in).
        private static readonly (float X, float Width) label_column = (5, 158);
        private static readonly (float X, float Width) overall_column = (165, 110);
        private static readonly (float X, float Width) accuracy_column = (277, 110);
        private static readonly (float X, float Width) max_combo_column = (389, 110);
        private static readonly (float X, float Width) ranked_score_column = (501, 174);
        private static readonly (float X, float Width) total_score_column = (677, 174);
        private static readonly (float X, float Width) performance_column = (853, 110);

        private readonly Bindable<ScoringMode> scoringMode = new Bindable<ScoringMode>();

        private readonly ScoreInfo score;
        private readonly LegacyRankingDetails details;

        private Container cells = null!;
        private bool decorated;

        public LegacyRankingOnlineSection(ScoreInfo score, LegacyRankingDetails details)
        {
            this.score = score;
            this.details = details;

            RelativeSizeAxes = Axes.X;
            Height = HEIGHT;
        }

        [BackgroundDependencyLoader]
        private void load(ISkinSource skin, OsuConfigManager config)
        {
            config.BindWith(OsuSetting.ScoreDisplayMode, scoringMode);

            // With a skin that draws the second page, only the numbers show (over the skin's cells).
            decorated = !LegacyRankingScreen.HasSecondPageArt(skin);

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = band_colour,
                    Alpha = decorated ? 1 : 0,
                },
                // Darker below the title strip (stable's).
                new Box
                {
                    Y = TITLE_STRIP_HEIGHT,
                    Height = HEIGHT - TITLE_STRIP_HEIGHT,
                    RelativeSizeAxes = Axes.X,
                    Colour = new Color4(0, 0, 0, 90),
                    Alpha = decorated ? 1 : 0,
                },
                LegacyRankingScreen.CreateSectionTitle("ONLINE").With(t => t.Alpha = decorated ? 1 : 0),
                // Stable's: the mode's big icon on the right (100 in, 0.8 of its size, added on), fading in to a tenth and turning a little.
                modeIcon = new Sprite
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.Centre,
                    Position = new Vector2(-100 * LegacySkin.STABLE_MAGIC_SCALE_FACTOR, 163),
                    Scale = new Vector2(0.8f),
                    Texture = skin.GetTexture($@"mode-{modeName(score)}"),
                    Blending = BlendingParameters.Additive,
                    Alpha = 0,
                }.With(icon =>
                {
                    // Without the skin's big one (lazer's default skins have only the small ones): the small one at the big one's size.
                    if (icon.Texture != null)
                        return;

                    icon.Texture = skin.GetTexture($@"mode-{modeName(score)}-small");
                    icon.Size = new Vector2(248);
                    icon.FillMode = FillMode.Fit;
                }),
                LegacyRankingScreen.CreateCentredContent(
                    header(StableStrings.Overall, overall_column),
                    header(StableStrings.Accuracy, accuracy_column),
                    header(StableStrings.MaxCombo, max_combo_column),
                    header(StableStrings.RankedScore, ranked_score_column),
                    header(StableStrings.TotalScore, total_score_column),
                    header(StableStrings.Performance, performance_column),
                    cells = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                    }).With(c =>
                {
                    // The headers.
                    foreach (var header in c.Children.OfType<OsuSpriteText>())
                        header.Alpha = decorated ? 1 : 0;
                }),
                // Stable's, while the server's reply to the play is awaited: in the middle of the rows, faded out once it comes.
                loadingText = new OsuSpriteText
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.Centre,
                    Y = row_y + (row_spacing + row_height) / 2,
                    Text = StableStrings.LoadingResults,
                    Font = StableFont.Like(OsuFont.GetFont(size: 22)),
                    Shadow = true,
                    Alpha = 0,
                },
            };
        }

        private OsuSpriteText loadingText = null!;

        private void setWaiting(bool waiting)
        {
            if (waiting == waitingForServer)
                return;

            waitingForServer = waiting;

            if (waiting)
            {
                // Stable's: in over 200ms, growing to 1.2 and settling.
                loadingText.FadeIn(200, Easing.Out);
                loadingText.ScaleTo(0).ScaleTo(1.2f, 200, Easing.Out).Then().ScaleTo(1, 1000, Easing.Out);
            }
            else
                loadingText.FadeOut(500);
        }

        private Sprite modeIcon = null!;

        // Stable's four (a Relax or Autopilot mode's is its ruleset's).
        private static string modeName(ScoreInfo score) => score.Ruleset.ShortName switch
        {
            var s when s.StartsWith(@"taiko", StringComparison.Ordinal) => @"taiko",
            var s when s.StartsWith(@"fruits", StringComparison.Ordinal) => @"fruits",
            var s when s.StartsWith(@"mania", StringComparison.Ordinal) => @"mania",
            _ => @"osu",
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (decorated)
            {
                modeIcon.FadeTo(0.1f, 2000);
                modeIcon.RotateTo(MathHelper.RadiansToDegrees(0.1f), 5000, Easing.Out);
            }

            // Stable's numbers come with the server's reply to the play: for a play just finished, nothing until then (or for a while at
            // most), rather than the player's numbers from before it and then, redrawn, the new ones.
            // Reprise: and for the play's global place, which comes after (asked of the leaderboard once the server has the play).
            setWaiting(details.StatisticsUpdateExpected && (details.StatisticsUpdate.Value == null || !placeKnown));

            if (waitingForServer)
            {
                Scheduler.AddDelayed(() =>
                {
                    setWaiting(false);
                    showCells();
                }, server_wait);
            }

            details.StatisticsUpdate.BindValueChanged(_ =>
            {
                setWaiting(waitingForServer && !placeKnown);
                showCells();
            });
            details.UserBestPosition.BindValueChanged(_ => placeChanged());
            details.RunPosition.BindValueChanged(_ => placeChanged());
            details.PreviousBest.BindValueChanged(_ => showCells());
            details.Performance.BindValueChanged(_ => showCells());
            scoringMode.BindValueChanged(_ => showCells());
            details.CurrentStatistics.BindValueChanged(_ => showCells(), true);
        }

        private const double server_wait = 10000;

        // The play's place on the map: its own (as the leaderboard has it), the player's best's, or where it would place.
        private bool placeKnown => score.Position != null || details.UserBestPosition.Value != null || details.RunPosition.Value != null;

        private void placeChanged()
        {
            if (waitingForServer && details.StatisticsUpdate.Value != null && placeKnown)
                setWaiting(false);

            showCells();
        }

        private bool waitingForServer;

        private void showCells()
        {
            if (waitingForServer)
            {
                cells.Clear();
                return;
            }

            var update = details.StatisticsUpdate.Value;

            // Without a before-and-after from the server: the player's statistics now, without changes.
            var before = update?.Before;
            var after = update?.After ?? details.CurrentStatistics.Value;

            float second = row_y + row_spacing;

            cells.Children = beatmapRow(row_y).Concat(new[]
            {
                cell(label_column, second, dark_cell, StableStrings.OverallRanking, null, label_colour, label_size, bold: true).With(c => c.Alpha = decorated ? 1 : 0),
                // A rank goes up as its number goes down.
                compare(overall_column, second, after?.GlobalRank, before?.GlobalRank, r => $"#{r.ToString(@"#,0", culture)}", d => signed(-d, @"#,0", "#"), lowerIsBetter: true),
                // Stable's: to two places before comparing (a change too small to see is "-", not "(+0.00%)").
                compare(accuracy_column, second, round2(after?.Accuracy), round2(before?.Accuracy), a => $"{a.ToString(@"0.00", culture)}%", d => signed(d, @"0.00") + "%"),
                cell(max_combo_column, second, dark_cell, after != null ? $"{after.MaxCombo.ToString(@"#,0", culture)}x" : "-", "-"),
                compare(ranked_score_column, second, after?.RankedScore, before?.RankedScore, v => v.ToString(@"#,0", culture), d => signed(d, @"#,0")),
                compare(total_score_column, second, after?.TotalScore, before?.TotalScore, v => v.ToString(@"#,0", culture), d => signed(d, @"#,0")),
                compare(performance_column, second, (double?)after?.PP, (double?)before?.PP, p => $"{p.ToString(@"#,0", culture)}pp", d => signed(d, @"#,0") + "pp"),
            }).ToArray();

            // Stable's: once the numbers come, each cell fades in to 0.9, starting 200ms in and the further right and down the later and
            // slower (from (x + y - 150) / 4 to (x + y - 150) * 2 milliseconds more, in its units: the rows at 180 and 204, the first
            // column at 103), so they sweep in from the top left.
            if (update == shownUpdate)
                return;

            shownUpdate = update;

            foreach (var c in cells.Children)
            {
                float target = c.Alpha * 0.9f;
                float k = Math.Max(0, (c.X / LegacySkin.STABLE_MAGIC_SCALE_FACTOR + 3) + (c.Y - row_y) / LegacySkin.STABLE_MAGIC_SCALE_FACTOR + 180 - 150);

                c.Alpha = 0;
                c.Delay(200 + k / 4).FadeTo(target, k * 2 - k / 4);
            }
        }

        private object? shownUpdate = new object();

        // Numbers as the player's system writes them, as stable does.
        private static CultureInfo culture => CultureInfo.CurrentCulture;

        // "Beatmap Ranking": this play against the player's best before it (green where this one is better, or where there wasn't one).
        private IEnumerable<Drawable> beatmapRow(float y)
        {
            var previous = details.PreviousBest.Value;
            var mode = scoringMode.Value;

            // (The leaderboard's, once the server has the play, over the one worked out as the results opened.)
            int? position = details.UserBestPosition.Value ?? score.Position;

            yield return cell(label_column, y, dark_cell, StableStrings.BeatmapRanking, null, label_colour, label_size, bold: true).With(c => c.Alpha = decorated ? 1 : 0);
            yield return mapPlace(y, previous, position);
            yield return compare(accuracy_column, y, score.Accuracy * 100, previous?.Accuracy * 100, a => $"{a.ToString(@"0.00", culture)}%", d => signed(d, @"0.00") + "%",
                newIsBetter: previous == null, worseShowsBest: true);
            yield return compare(max_combo_column, y, score.MaxCombo, previous?.MaxCombo, c => $"{c.ToString(@"#,0", culture)}x", d => signed(d, @"#,0") + "x",
                newIsBetter: previous == null, worseShowsBest: true);
            yield return compare(ranked_score_column, y, score.GetDisplayScore(mode), previous?.GetDisplayScore(mode), v => v.ToString(@"#,0", culture), d => signed(d, @"#,0"),
                newIsBetter: previous == null, worseShowsBest: true);
            yield return cell(total_score_column, y, dark_cell, "-", null);
            yield return compare(performance_column, y, details.Performance.Value, previous?.PP, pp => $"{pp.ToString(@"#,0", culture)}pp", d => signed(d, @"#,0") + "pp",
                newIsBetter: previous == null, worseShowsBest: true);
        }

        /// <summary>
        /// The beatmap row's place, as stable's: a first play blue with "new!"; better than the player's best before, green with how far it
        /// moved ("(+#65)"); not their best, greyed with "your best: #..." under it; no change, "-".
        /// </summary>
        private Drawable mapPlace(float y, Online.API.Requests.Responses.SoloScoreInfo? previous, int? position)
        {
            string place(int p) => $"#{p.ToString(@"#,0", culture)}";

            if (previous == null)
                return position is int first ? cell(overall_column, y, new_cell, place(first), StableStrings.New) : cell(overall_column, y, dark_cell, "-", null);

            int? before = details.PreviousPosition;
            bool improved = score.TotalScore > previous.TotalScore;

            if (!improved)
            {
                int? run = details.RunPosition.Value;
                return before is int best
                    ? cell(overall_column, y, dark_cell, run is int r ? place(r) : "-", null, valueColour: new Color4(255, 255, 255, 100), best: StableStrings.YourBest(place(best)))
                    : cell(overall_column, y, dark_cell, position is int p ? place(p) : "-", "-");
            }

            if (position is not int now)
                return cell(overall_column, y, better_cell, "-", null);

            if (before is not int was || was == now)
                return cell(overall_column, y, before == now ? dark_cell : better_cell, place(now), "-");

            int moved = was - now;
            return cell(overall_column, y, moved > 0 ? better_cell : worse_cell, place(now), $"({(moved > 0 ? "+" : "-")}#{Math.Abs(moved).ToString(@"#,0", culture)})");
        }

        /// <summary>
        /// A value with how much it changed under it, as stable's: green when it went up (or down, for ranks). When it went down: on the
        /// overall row red, with the change; on the beatmap row (<paramref name="worseShowsBest"/>) greyed, with the player's best under it.
        /// A first play on the map is blue with "new!"; no change at all is "-".
        /// </summary>
        private static Drawable compare<T>((float X, float Width) column, float y, T? now, T? before, Func<T, string> format, Func<double, string> change,
                                           bool lowerIsBetter = false, bool newIsBetter = false, bool worseShowsBest = false)
            where T : struct, IConvertible
        {
            if (now is not T value)
                return cell(column, y, dark_cell, "-", null);

            double current = value.ToDouble(CultureInfo.InvariantCulture);
            double? previous = before?.ToDouble(CultureInfo.InvariantCulture);
            double difference = previous is double b ? current - b : 0;

            if (previous == null)
                return newIsBetter ? cell(column, y, new_cell, format(value), StableStrings.New) : cell(column, y, dark_cell, format(value), "-");

            // Only no change at all is "-" (stable shows "(+0pp)", green, for less than one).
            if (difference == 0)
                return cell(column, y, dark_cell, format(value), "-");

            string changeText = change(difference);

            bool better = lowerIsBetter ? difference < 0 : difference > 0;

            if (better)
                return cell(column, y, better_cell, format(value), $"({changeText})");

            return worseShowsBest
                ? cell(column, y, dark_cell, format(value), null, valueColour: new Color4(255, 255, 255, 100), best: StableStrings.YourBest(format(before!.Value)))
                : cell(column, y, worse_cell, format(value), $"({changeText})");
        }

        private static Drawable header(LocalisableString text, (float X, float Width) column) => new OsuSpriteText
        {
            X = column.X + column.Width / 2,
            Y = header_y,
            Origin = Anchor.BottomCentre,
            Text = text,
            Font = StableFont.Like(OsuFont.GetFont(size: 14, weight: FontWeight.Bold)),
            // Stable's text has its shadow.
            Shadow = true,
        };

        private static Drawable cell((float X, float Width) column, float y, Color4 background, LocalisableString value, LocalisableString? change, Color4? textColour = null,
                                     float size = value_size, bool bold = false, float? backingWidth = null, Color4? valueColour = null, LocalisableString? best = null) => new Container
        {
            Position = new Vector2(column.X, y),
            Size = new Vector2(column.Width, row_height),
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = backingWidth == null ? Axes.Both : Axes.Y,
                    Width = backingWidth ?? 1,
                    Colour = background,
                },
                // From the top, as stable's (one line stays at the top, not in the middle), its lines close together.
                new FillFlowContainer
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Y = 0,
                    Spacing = new Vector2(0, -2),
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Text = value,
                            Font = StableFont.Like(OsuFont.GetFont(size: size, weight: bold ? FontWeight.Bold : FontWeight.Regular)),
                            // Stable's text has its shadow.
                            Shadow = true,
                            Colour = valueColour ?? textColour ?? Color4.White,
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Text = change ?? default,
                            Font = StableFont.Like(OsuFont.GetFont(size: value_size)),
                            // Stable's text has its shadow.
                            Shadow = true,
                            Alpha = change == null ? 0 : 1,
                        },
                        // Stable's for a play worse than the player's best: "your best: ..." small, under the greyed value.
                        new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Margin = new MarginPadding { Top = 3 },
                            Text = best ?? default,
                            Font = StableFont.Like(OsuFont.GetFont(size: best_size)),
                            // Stable's text has its shadow.
                            Shadow = true,
                            Colour = new Color4(255, 255, 255, 180),
                            Alpha = best == null ? 0 : 1,
                        },
                    }
                },
            }
        };

        private static double? round2(double? value) => value is double v ? Math.Round(v, 2) : null;

        // "+12" / "-12" ("+#12" for ranks, as stable's).
        private static string signed(double value, string format, string prefix = "") =>
            (value > 0 ? "+" : "-") + prefix + Math.Abs(value).ToString(format, culture);
    }
}
