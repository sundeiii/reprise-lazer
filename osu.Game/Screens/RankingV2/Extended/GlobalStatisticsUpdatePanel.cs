// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Utils;

namespace osu.Game.Screens.RankingV2.Extended
{
    public partial class GlobalStatisticsUpdatePanel : StatisticItemPanel
    {
        private LoadingLayer loadingLayer = null!;
        private GridContainer statsGrid = null!;

        private StatisticValue globalRank = null!;
        private StatisticValue pp = null!;
        private StatisticValue maxCombo = null!;
        private StatisticValue rankedScore = null!;
        private StatisticValue accuracy = null!;
        private StatisticValue totalScore = null!;

        [Resolved]
        private IBindable<ScoreBasedUserStatisticsUpdate?> statisticsUpdate { get; set; } = null!;

        // Reprise: given for a score opened later, shown instead of the rank change (none's coming).
        [Resolved(canBeNull: true)]
        private IBindable<OpenedScoreRanking?>? openedScoreRanking { get; set; }

        private StatisticValue mapRank = null!;
        private StatisticValue scorePP = null!;

        public GlobalStatisticsUpdatePanel()
            : base(ResultsScreenStrings.GlobalStatisticsUpdatePanelHeader)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (openedScoreRanking != null)
            {
                Children = new Drawable[]
                {
                    loadingLayer = new LoadingLayer
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    statsGrid = new GridContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        AlwaysPresent = true,
                        ColumnDimensions = [new Dimension(), new Dimension()],
                        RowDimensions = [new Dimension(GridSizeMode.AutoSize)],
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                mapRank = new StatisticValue
                                {
                                    Caption = "Rank on map",
                                    Margin = new MarginPadding { Right = 15 },
                                    AutoSizeAxes = Axes.X,
                                    Height = 50,
                                },
                                scorePP = new StatisticValue
                                {
                                    Caption = RankingsStrings.StatPerformance,
                                    AutoSizeAxes = Axes.X,
                                    Height = 50,
                                },
                            },
                        },
                    },
                };
                return;
            }

            Children = new Drawable[]
            {
                loadingLayer = new LoadingLayer
                {
                    RelativeSizeAxes = Axes.Both,
                },
                statsGrid = new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    AlwaysPresent = true,
                    ColumnDimensions =
                    [
                        new Dimension(),
                        new Dimension(),
                    ],
                    RowDimensions =
                    [
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.AutoSize),
                    ],
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            globalRank = new StatisticValue
                            {
                                Caption = UsersStrings.ShowRankGlobalSimple,
                                Margin = new MarginPadding { Right = 15, Bottom = 5, },
                                AutoSizeAxes = Axes.X,
                                Height = 50,
                            },
                            pp = new StatisticValue
                            {
                                Caption = RankingsStrings.StatPerformance,
                                Margin = new MarginPadding { Bottom = 5, },
                                AutoSizeAxes = Axes.X,
                                Height = 50,
                            },
                        },
                        new Drawable[]
                        {
                            maxCombo = new StatisticValue
                            {
                                Caption = UsersStrings.ShowStatsMaximumCombo,
                                Margin = new MarginPadding { Right = 15, Bottom = 5, },
                                AutoSizeAxes = Axes.X,
                                Height = 50,
                            },
                            rankedScore = new StatisticValue
                            {
                                Caption = UsersStrings.ShowStatsRankedScore,
                                Margin = new MarginPadding { Bottom = 5, },
                                AutoSizeAxes = Axes.X,
                                Height = 50,
                            },
                        },
                        new Drawable[]
                        {
                            accuracy = new StatisticValue
                            {
                                Caption = UsersStrings.ShowStatsHitAccuracy,
                                Margin = new MarginPadding { Right = 15, },
                                AutoSizeAxes = Axes.X,
                                Height = 50,
                            },
                            totalScore = new StatisticValue
                            {
                                Caption = UsersStrings.ShowStatsTotalScore,
                                AutoSizeAxes = Axes.X,
                                Height = 50,
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (openedScoreRanking != null)
                openedScoreRanking.BindValueChanged(_ => updateOpenedState(), true);
            else
                statisticsUpdate.BindValueChanged(_ => updateState(), true);
        }

        private void updateOpenedState()
        {
            var ranking = openedScoreRanking!.Value;

            if (ranking == null)
            {
                loadingLayer.Show();
                statsGrid.FadeOut(200, Easing.OutQuint);
                return;
            }

            loadingLayer.Hide();
            statsGrid.FadeIn(200, Easing.OutQuint);

            mapRank.Value = ranking.Position != null ? LocalisableString.Interpolate($@"#{ranking.Position:N0}") : "-";
            scorePP.Value = ranking.PP != null ? LocalisableString.Interpolate($@"{Math.Round(ranking.PP.Value):N0}pp") : "-";
        }

        private void updateState()
        {
            if (statisticsUpdate.Value == null)
            {
                loadingLayer.Show();
                statsGrid.FadeOut(200, Easing.OutQuint);
                return;
            }

            loadingLayer.Hide();
            statsGrid.FadeIn(200, Easing.OutQuint);

            globalRank.Value = statisticsUpdate.Value.After.GlobalRank != null
                ? LocalisableString.Interpolate($@"#{statisticsUpdate.Value.After.GlobalRank:N0}")
                : "-";
            int? globalRankDelta = statisticsUpdate.Value.After.GlobalRank - statisticsUpdate.Value.Before.GlobalRank;

            if (globalRankDelta != null)
            {
                (globalRank.Difference, globalRank.DifferenceKind) = globalRankDelta switch
                {
                    < 0 => (LocalisableString.Interpolate($"+{Math.Abs(globalRankDelta.Value):N0}"), StatisticValue.Kind.Gain),
                    > 0 => ((-globalRankDelta).ToLocalisableString(@"N0"), StatisticValue.Kind.Loss),
                    _ => ("+0", StatisticValue.Kind.NoChange),
                };
            }
            else
            {
                globalRank.Difference = default;
            }

            int? ppBefore = statisticsUpdate.Value.Before.PP != null ? (int)Math.Round(statisticsUpdate.Value.Before.PP.Value) : null;
            int? ppAfter = statisticsUpdate.Value.After.PP != null ? (int)Math.Round(statisticsUpdate.Value.After.PP.Value) : null;
            pp.Value = ppAfter != null
                ? LocalisableString.Interpolate($@"{ppAfter:N0}pp")
                : "-";

            decimal? ppDelta = ppAfter - ppBefore;

            if (ppDelta != null)
            {
                (pp.Difference, pp.DifferenceKind) = ppDelta switch
                {
                    < 0 => (LocalisableString.Interpolate($@"{ppDelta:N0}pp"), StatisticValue.Kind.Loss),
                    > 0 => (LocalisableString.Interpolate($@"+{ppDelta:N0}pp"), StatisticValue.Kind.Gain),
                    _ => (@"+0pp", StatisticValue.Kind.NoChange),
                };
            }
            else
            {
                pp.Difference = default;
            }

            maxCombo.Value = LocalisableString.Interpolate($"{statisticsUpdate.Value.After.MaxCombo:N0}x");

            int maxComboDelta = statisticsUpdate.Value.After.MaxCombo - statisticsUpdate.Value.Before.MaxCombo;
            (maxCombo.Difference, maxCombo.DifferenceKind) = maxComboDelta switch
            {
                < 0 => (LocalisableString.Interpolate($@"{maxComboDelta:N0}x"), StatisticValue.Kind.Loss),
                > 0 => (LocalisableString.Interpolate($@"+{maxComboDelta:N0}x"), StatisticValue.Kind.Gain),
                _ => (@"+0x", StatisticValue.Kind.NoChange),
            };

            rankedScore.Value = statisticsUpdate.Value.After.RankedScore.ToLocalisableString(@"N0");

            long rankedScoreDelta = statisticsUpdate.Value.After.RankedScore - statisticsUpdate.Value.Before.RankedScore;
            (rankedScore.Difference, rankedScore.DifferenceKind) = rankedScoreDelta switch
            {
                < 0 => (rankedScoreDelta.ToLocalisableString(@"N0"), StatisticValue.Kind.Loss),
                > 0 => (LocalisableString.Interpolate($@"+{rankedScoreDelta:N0}"), StatisticValue.Kind.Gain),
                _ => (@"+0", StatisticValue.Kind.NoChange),
            };

            accuracy.Value = (statisticsUpdate.Value.After.Accuracy / 100).FormatAccuracy();

            // Reprise: the statistics' accuracy is a percentage (hit_accuracy, 98.07), and FormatAccuracy takes a fraction (it showed 9807.72%).
            double accuracyDelta = (statisticsUpdate.Value.After.Accuracy - statisticsUpdate.Value.Before.Accuracy) / 100;
            (accuracy.Difference, accuracy.DifferenceKind) = accuracyDelta switch
            {
                < 0 => (accuracyDelta.FormatAccuracy(), StatisticValue.Kind.Loss),
                > 0 => (LocalisableString.Interpolate($@"+{accuracyDelta.FormatAccuracy()}"), StatisticValue.Kind.Gain),
                _ => (LocalisableString.Interpolate($@"+{0d.FormatAccuracy()}"), StatisticValue.Kind.NoChange),
            };

            totalScore.Value = statisticsUpdate.Value.After.TotalScore.ToLocalisableString(@"N0");

            long totalScoreDelta = statisticsUpdate.Value.After.TotalScore - statisticsUpdate.Value.Before.TotalScore;
            (totalScore.Difference, totalScore.DifferenceKind) = totalScoreDelta switch
            {
                < 0 => (totalScoreDelta.ToLocalisableString(@"N0"), StatisticValue.Kind.Loss),
                > 0 => (LocalisableString.Interpolate($@"+{totalScoreDelta:N0}"), StatisticValue.Kind.Gain),
                _ => (@"+0", StatisticValue.Kind.NoChange),
            };
        }
    }
}
