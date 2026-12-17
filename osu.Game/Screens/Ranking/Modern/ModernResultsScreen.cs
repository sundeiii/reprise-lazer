// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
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
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Framework.Testing;
using osu.Game.Rulesets.Difficulty;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Scoring;
using osu.Game.Localisation;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Beatmaps;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Skinning;
using osu.Game.Skinning.Ranking;
using osu.Game.Users.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Ranking.Modern
{
    /// <summary>
    /// The redesigned results screen (osu!'s design team's "Client / Result Screen"). The main page is osu!'s own pieces of it (its new
    /// results screen in the making, osu.Game.Screens.RankingV2.Argon): the beatmap, the player, the total score and the statistics
    /// down the left and the grade ring on the right. Ours, in the design's 1920x1080 (revision 11): the actions along the bottom, and
    /// the advanced info and ranking pages. Shown over <see cref="ResultsScreen"/> with
    /// <see cref="Configuration.OsuSetting.NewResultsScreen"/>.
    /// </summary>
    public partial class ModernResultsScreen : CompositeDrawable
    {
        /// <summary>The design's slant: its boxes lean 10 to the right over 80 of height.</summary>
        public const float SHEAR = 0.125f;

        // The design's colours (its b5/b4/b3 backgrounds and c2 sub-content).
        public static readonly Color4 BACKGROUND_5 = Color4Extensions.FromHex("222a27");
        public static readonly Color4 BACKGROUND_4 = Color4Extensions.FromHex("2e3835");
        public static readonly Color4 BACKGROUND_3 = Color4Extensions.FromHex("394642");
        public static readonly Color4 SUB_CONTENT = Color4Extensions.FromHex("dbf0e9");

        /// <summary>The design's light-blue fade on its big numbers.</summary>
        public static readonly ColourInfo NUMBER_GRADIENT = ColourInfo.GradientVertical(Color4.White, Color4Extensions.FromHex("b2e5fe"));

        private readonly ScoreInfo score;
        private readonly Action? retry;
        private readonly Action? watchReplay;
        private readonly LegacyRankingDetails details;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private IBindable<double?> performance = null!;

        private Container mainPage = null!;
        private Container pages = null!;
        private Drawable? moreStatisticsPage;
        private RankingPage? rankingPage;
        private Page currentPage;

        private enum Page
        {
            Main,
            AdvancedInfo,
            Ranking,
        }

        // The main page is osu!'s own new results screen's pieces (osu.Game.Screens.RankingV2.Argon, the same design), placed as
        // osu!'s Argon skin places them; they read the score from this. The statistics have their own, with the pp, which can come
        // in late (the server's).
        private readonly Bindable<IScoreInfo> shownScore = new Bindable<IScoreInfo>();

        private Container statisticsHolder = null!;
        private ArgonScoreStatisticsGrid statisticsGrid = null!;
        private double? statisticsPP;

        private readonly List<IAnimatableSkinnable> animatables = new List<IAnimatableSkinnable>();
        private bool animationStarted;
        private RankChangePanel rankChangePanel = null!;

        // Whether the play just set is the player's new best on the beatmap, by the server's scores (null until it's known).
        private readonly Bindable<bool?> personalBest = new Bindable<bool?>();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        // The play's star rating with its mods: osu!'s beatmap panel takes it from the screen showing it (the map's stored one until worked out).
        [Cached(typeof(IBindable<StarDifficulty>))]
        private readonly Bindable<StarDifficulty> starDifficulty = new Bindable<StarDifficulty>();

        // The play's pp against a perfect play's, for osu!'s breakdown chart in More Info (it takes it from the screen too). Only there:
        // osu!'s statistics grid would show its pp over the score's, and the main page shows the server's (reprise.pw's Relax/Autopilot pp).
        private readonly Bindable<PerformanceBreakdown?> performanceBreakdown = new Bindable<PerformanceBreakdown?>();

        [Resolved(canBeNull: true)]
        private BeatmapDifficultyCache? difficultyCache { get; set; }

        private readonly CancellationTokenSource difficultyCancellation = new CancellationTokenSource();

        // Whether the grade ring plays the results' sounds (score ticks, the rank, applause): for the play just finished (the game's
        // own results underneath are silent under this screen, so they come in time with this reveal, not the unseen one's).
        private readonly bool sounds;

        // The results screen's applause, for the play's grade.
        private readonly Action<ScoreRank>? applause;
        private ScheduledDelegate? pendingApplause;

        // As long after the grade lands as the game's own grade ring has it (AccuracyCircle).
        private const double applause_delay = 545;

        private ArgonScoreRankDisplay rankDisplay = null!;

        protected override void Dispose(bool isDisposing)
        {
            difficultyCancellation.Cancel();
            base.Dispose(isDisposing);
        }

        public ModernResultsScreen(ScoreInfo score, Action? retry, Action? watchReplay, LegacyRankingDetails? details = null, bool sounds = false,
                                   Action<ScoreRank>? applause = null)
        {
            this.sounds = sounds;
            this.applause = applause;
            this.score = score;
            this.retry = retry;
            this.watchReplay = watchReplay;
            this.details = details ?? new LegacyRankingDetails();

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            shownScore.Value = withDetails(details.Performance.Value ?? score.PP);

            starDifficulty.Value = new StarDifficulty(score.BeatmapInfo?.StarRating ?? 0, 0);
            if (difficultyCache != null && score.BeatmapInfo != null)
            {
                var cancellationToken = difficultyCancellation.Token;
                Task.Run(async () =>
                {
                    if (await difficultyCache.GetDifficultyAsync(score.BeatmapInfo, score.Ruleset, score.Mods, cancellationToken).ConfigureAwait(false) is not StarDifficulty stars)
                        return;

                    Schedule(() => starDifficulty.Value = stars);

                    if (stars.DifficultyAttributes == null || stars.PerformanceAttributes == null)
                        return;

                    var calculator = score.Ruleset.CreateInstance().CreatePerformanceCalculator();
                    if (calculator == null)
                        return;

                    var breakdown = new PerformanceBreakdown(
                        await calculator.CalculateAsync(score, stars.DifficultyAttributes, cancellationToken).ConfigureAwait(false),
                        stars.PerformanceAttributes);
                    Schedule(() => performanceBreakdown.Value = breakdown);
                }, cancellationToken).ContinueWith(t => Logger.Log($@"Results: working out the difficulty failed: {t.Exception}"), TaskContinuationOptions.OnlyOnFaulted);
            }

            ArgonBeatmapInfoPanel beatmapPanel;
            ArgonPlayerInfoPanel playerPanel;
            ArgonTotalScorePanel totalScorePanel;

            // As osu!'s Argon skin places them (ArgonSkin, GlobalSkinnableContainers.Results): the wedges down the left, each further
            // left by the slant the lower it is.
            var leftWedgeBase = new Vector2(-ShearedButton.CORNER_RADIUS);
            static Vector2 leftWedgeOffset(float y) => new Vector2(-y * OsuGame.SHEAR.X, y);

            InternalChildren = new Drawable[]
            {
                // The beatmap's background shows through, darkened a little (the design's 25% black).
                new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = 0.25f },
                pages = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    // At the game's own scale, as osu!'s screen has them.
                    Child = mainPage = new ScoreProvider(shownScore)
                    {
                        RelativeSizeAxes = Axes.Both,
                        // Hidden until the animation starts (the pieces would show finished for a frame before), but updated meanwhile:
                        // the pieces only set themselves up (LoadComplete) when it is.
                        Alpha = 0,
                        AlwaysPresent = true,
                        Children = new Drawable[]
                        {
                            // Silent unless this screen plays the results' sounds (see sounds).
                            new AudioContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Volume = { Value = sounds ? 1 : 0 },
                                Child = rankDisplay = new ArgonScoreRankDisplay
                                {
                                    // Where osu!'s Argon skin puts it (it no longer places itself): on the right, in the middle above the bottom bar.
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Position = new Vector2(0, -ScreenFooter.HEIGHT / 2f),
                                },
                            },
                            beatmapPanel = new ArgonBeatmapInfoPanel { Position = leftWedgeBase },
                            playerPanel = new ArgonPlayerInfoPanel { Position = leftWedgeBase + leftWedgeOffset(161) },
                            // Reprise: what the play did to the player's rank and pp, next to them (once the server says).
                            rankChangePanel = new RankChangePanel { Position = leftWedgeBase + leftWedgeOffset(161) + new Vector2(ArgonBeatmapInfoPanel.WIDTH + 24, 0) },
                            totalScorePanel = new ArgonTotalScorePanel
                            {
                                Position = leftWedgeBase + leftWedgeOffset(233),
                                // "Personal best" for a play just set by the server's scores (osu!'s goes by the scores stored here,
                                // which missed it); a score looked at later keeps osu!'s.
                                PersonalBest = this.details.HasSecondPage ? personalBest : null,
                                // And by how much it beat the last best.
                                PreviousBest = this.details.HasSecondPage ? this.details.PreviousBest : null,
                            },
                            statisticsHolder = new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = createStatistics(details.Performance.Value ?? score.PP),
                            },
                        }
                    },
                },
            };

            animatables.AddRange(new IAnimatableSkinnable[] { rankDisplay, beatmapPanel, playerPanel, totalScorePanel, statisticsGrid });
        }

        /// <summary>The statistics (accuracy, combo, pp, the judgements and mods), with the given pp, reading a score of their own.</summary>
        private Drawable createStatistics(double? pp)
        {
            statisticsPP = pp;

            return new ScoreProvider(new Bindable<IScoreInfo>(withDetails(pp)))
            {
                RelativeSizeAxes = Axes.Both,
                Child = statisticsGrid = new ArgonScoreStatisticsGrid { Position = new Vector2(20, 354) },
            };
        }

        /// <summary>
        /// Laid out in the design's 1920x1080, scaled to fit; things on the right stay on the right on wider screens.
        /// </summary>
        private static Drawable designScale(Drawable content) => new DrawSizePreservingFillContainer
        {
            TargetDrawSize = new Vector2(1920, 1080),
            Strategy = DrawSizePreservationStrategy.Minimum,
            Child = content,
        };

        /// <summary>
        /// The score with what the results screen knows of it beyond the score itself: its pp (the server's, by Reprise's rules, else
        /// what the results screen worked out) and the player's place on the beatmap.
        /// </summary>
        private ScoreInfo withDetails(double? pp)
        {
            var shown = score.DeepClone();
            shown.PP = pp;
            shown.Position = details.UserBestPosition.Value ?? score.Position;
            return shown;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // The play's pp: the server's (Reprise's rules), else what the results screen worked out, else the score's own.
            performance = details.Performance.GetBoundCopy();
            performance.BindValueChanged(pp =>
            {
                if (pp.NewValue == null || pp.NewValue == statisticsPP)
                    return;

                // The statistics made again with it (as they end up, if they've already animated): a score bindable won't take a copy of
                // the same score with another pp (realm objects' equality), and changing the others' would start their animations over.
                animatables.Remove(statisticsGrid);
                statisticsHolder.Child = createStatistics(pp.NewValue);
                animatables.Add(statisticsGrid);
            }, true);

            loadOverallRanking();

            if (details.HasSecondPage)
            {
                details.PreviousBest.BindValueChanged(_ => updatePersonalBest());
                details.StatisticsUpdate.BindValueChanged(_ => updatePersonalBest(), true);
                details.StatisticsUpdate.BindValueChanged(_ => showRankChange());
            }
        }

        // Set a moment into the reveal (once the wedges are in).
        private bool rankChangeReady;

        // Reprise: the rank and pp change, once the reveal has got going and the server's update for the play is in (whichever is later).
        private void showRankChange()
        {
            if (rankChangeReady && details.StatisticsUpdate.Value is ScoreBasedUserStatisticsUpdate update)
                rankChangePanel.Show(update);
        }

        private void updatePersonalBest()
        {
            var previous = details.PreviousBest.Value;

            // Beat the last best; with none, the first play there (known once the server's update for this play arrived).
            if (previous != null)
                personalBest.Value = score.TotalScore > previous.TotalScore;
            else if (details.StatisticsUpdate.Value != null)
                personalBest.Value = true;
        }

        protected override void Update()
        {
            base.Update();

            // Once the pieces have set themselves up (their LoadComplete runs after this screen's).
            if (!animationStarted && animatables.All(a => ((Drawable)a).IsLoaded))
            {
                animationStarted = true;

                // Reprise: a full combo just played gets its moment first (the storyboard's), the results after it.
                if (sounds && FullComboIntro.IsFullCombo(score))
                {
                    AddInternal(fullComboIntro = new FullComboIntro { Finished = beginReveal });
                    return;
                }

                beginReveal();
            }
        }

        private FullComboIntro? fullComboIntro;

        /// <summary>The results' own reveal (after the full combo moment, when there's one).</summary>
        private void beginReveal()
        {
            startAnimation();
            mainPage.Show();

            // The rank and pp change once the wedges are in.
            if (details.HasSecondPage)
            {
                Scheduler.AddDelayed(() =>
                {
                    rankChangeReady = true;
                    showRankChange();
                }, 800);
            }
        }

        /// <summary>
        /// The pieces' reveal, in the order of their groups as osu!'s skinnable results screen sequences them (the wedges, then the
        /// statistics, then the grade ring filling up).
        /// </summary>
        private void startAnimation()
        {
            foreach (var a in animatables)
                a.FinishAnimating();

            double endTime = Time.Current;

            foreach (var group in animatables.GroupBy(a => a.GroupNumber).OrderBy(g => g.Key))
            {
                double groupStart = endTime;

                foreach (var a in group)
                {
                    endTime = Math.Max(endTime, a.StartAnimating(groupStart));

                    // The applause once the grade has landed (osu!'s ring lands it when the total score has finished rolling).
                    if (a == rankDisplay && sounds && applause != null)
                    {
                        pendingApplause?.Cancel();
                        pendingApplause = Scheduler.AddDelayed(playApplause,
                            groupStart + ArgonTotalScorePanel.TotalScoreCounter.ROLLING_DURATION + applause_delay - Time.Current);
                    }
                }
            }
        }

        private void playApplause()
        {
            pendingApplause = null;
            applause?.Invoke(score.Rank);
        }

        /// <summary>
        /// Ends the reveal at once (everything as it ends up).
        /// </summary>
        public void FinishAnimation()
        {
            // Past the full combo moment too (the reveal starts from its end, then finishes).
            fullComboIntro?.Skip();

            foreach (var a in animatables)
                a.FinishAnimating();

            // Skipped to the end: the applause now rather than after the reveal that's no longer running.
            if (pendingApplause != null)
            {
                pendingApplause.Cancel();
                playApplause();
            }
        }

        /// <summary>The score the pieces inside read (osu!'s results pieces resolve it), and the player's rank and pp change from it.</summary>
        private partial class ScoreProvider : Container
        {
            [Cached(typeof(IBindable<IScoreInfo>))]
            private readonly Bindable<IScoreInfo> score;

            [Cached(typeof(IBindable<ScoreBasedUserStatisticsUpdate?>))]
            private readonly IBindable<ScoreBasedUserStatisticsUpdate?> statisticsUpdate;

            private readonly IBindable<OpenedScoreRanking?>? openedScoreRanking;

            public IBindable<PerformanceBreakdown?>? PerformanceBreakdown { get; init; }

            public ScoreProvider(Bindable<IScoreInfo> score, IBindable<ScoreBasedUserStatisticsUpdate?>? statisticsUpdate = null,
                                 IBindable<OpenedScoreRanking?>? openedScoreRanking = null)
            {
                this.score = score;
                this.statisticsUpdate = statisticsUpdate ?? new Bindable<ScoreBasedUserStatisticsUpdate?>();
                this.openedScoreRanking = openedScoreRanking;
            }

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

                // (Only for a score opened later: the panel shows the rank change otherwise.)
                if (openedScoreRanking != null)
                    dependencies.CacheAs(openedScoreRanking);

                if (PerformanceBreakdown != null)
                    dependencies.CacheAs(PerformanceBreakdown);

                return dependencies;
            }
        }

        /// <summary>
        /// "More Info": osu!'s own extended statistics view of its new results screen (osu.Game.Screens.RankingV2.Extended, the same
        /// design): the beatmap, the player, the score with its timing, the ruleset's statistics, the health graph, the pp breakdown and
        /// the rank and pp change; as osu!'s screen shows it (over 60% black, scrolling), above the bottom bar. And the beatmap's tags,
        /// which osu!'s has nowhere yet.
        /// </summary>
        private Drawable createMoreStatistics() => new ScoreProvider(shownScore, overallRanking, details.StatisticsUpdateExpected ? null : openedScoreRanking)
        {
            PerformanceBreakdown = performanceBreakdown,
            RelativeSizeAxes = Axes.Both,
            Alpha = 0,
            Children = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = 0.6f },
                new OsuScrollContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    // Clear of the game's footer.
                    Padding = new MarginPadding { Bottom = ScreenFooter.HEIGHT },
                    Child = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            new MoreStatisticsView(),
                            new TagsPanel(score.BeatmapInfo!),
                        }
                    }
                },
            }
        };

        // What Overall Ranking shows: the server's update to the player's rank and pp after a play they just set; for a score opened later
        // (someone else's, or one's own from before: no update's coming, it waited forever on those), its place on the beatmap and its pp.
        private readonly Bindable<ScoreBasedUserStatisticsUpdate?> overallRanking = new Bindable<ScoreBasedUserStatisticsUpdate?>();
        private readonly Bindable<OpenedScoreRanking?> openedScoreRanking = new Bindable<OpenedScoreRanking?>();
        private IBindable<ScoreBasedUserStatisticsUpdate?>? serverUpdate;
        private int? openedScorePosition;
        private bool openedScorePositionKnown;

        private void loadOverallRanking()
        {
            if (details.StatisticsUpdateExpected)
            {
                serverUpdate = details.StatisticsUpdate.GetBoundCopy();
                serverUpdate.BindValueChanged(u => overallRanking.Value = u.NewValue, true);
                return;
            }

            // Its pp as the screen has it (the server's, coming in later).
            performance.BindValueChanged(_ => updateOpenedScoreRanking());

            // Its place on the beatmap's global board (a Relax or Autopilot play: that mode's), found among its top scores or as the
            // player's own best. Not the place on the board it was opened from: opened from Country or Friends, #1 there isn't #1 on
            // the map. Not on it (not the player's best, or not ranked): none.
            if (!api.IsLoggedIn || score.BeatmapInfo?.OnlineID is not > 0 || score.OnlineID <= 0 && score.LegacyOnlineID <= 0)
            {
                setOpenedScorePosition(null);
                return;
            }

            var request = new GetScoresRequest(score.BeatmapInfo, score.Ruleset.ForMods(score.Mods), BeatmapLeaderboardScope.Global);
            request.Success += scores => Schedule(() =>
            {
                int index = scores.Scores.FindIndex(isThisScore);

                if (index >= 0)
                    setOpenedScorePosition(index + 1);
                else
                    setOpenedScorePosition(scores.UserScore != null && isThisScore(scores.UserScore.Score) ? scores.UserScore.Position : null);
            });
            request.Failure += _ => Schedule(() => setOpenedScorePosition(null));
            api.Queue(request);

            bool isThisScore(SoloScoreInfo s) => score.OnlineID > 0 && s.ID == (ulong)score.OnlineID
                                                 || score.LegacyOnlineID > 0 && s.LegacyScoreId == (ulong)score.LegacyOnlineID;
        }

        private void setOpenedScorePosition(int? position)
        {
            openedScorePosition = position;
            openedScorePositionKnown = true;
            updateOpenedScoreRanking();
        }

        private void updateOpenedScoreRanking()
        {
            if (openedScorePositionKnown)
                openedScoreRanking.Value = new OpenedScoreRanking(openedScorePosition, performance.Value ?? score.PP);
        }

        /// <summary>The beatmap's tags to vote on, in a panel like osu!'s extended view's.</summary>
        private partial class TagsPanel : CompositeDrawable
        {
            private readonly BeatmapInfo beatmap;

            public TagsPanel(BeatmapInfo beatmap)
            {
                this.beatmap = beatmap;
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                Padding = new MarginPadding { Horizontal = 30, Bottom = 20 };
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                InternalChild = new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = 10,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = colourProvider.Background4 },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(10),
                            Padding = new MarginPadding(20),
                            Children = new Drawable[]
                            {
                                new OsuSpriteText { Text = "Tag the beatmap", Font = OsuFont.Style.Heading2 },
                                new UserTagControl(beatmap) { RelativeSizeAxes = Axes.X },
                            }
                        },
                    }
                };
            }
        }

        /// <summary>Over to a page (the footer's buttons), or back to the main one from it.</summary>
        private void togglePage(Page page) => showPage(currentPage == page ? Page.Main : page);

        /// <summary>Back to the main page from another (the back button's first press there, as osu!'s results screen has it).</summary>
        public bool CloseExtendedPage()
        {
            if (currentPage == Page.Main)
                return false;

            showPage(Page.Main);
            return true;
        }

        // The footer's buttons can be made before this screen has loaded (its colours resolved).
        private static readonly OsuColour footerColours = new OsuColour();

        private ScreenFooterButton? rankingButton;
        private ScreenFooterButton? moreStatisticsButton;

        /// <summary>
        /// The game's footer as osu!'s new results screen has it (ArgonResultsFooter): Ranking and More statistics on the left (lit while
        /// their page is open), Watch Replay and Play Again on the right, the game's back button. Ours third (where osu!'s unfinished Catalogue
        /// is; three fit at 4:3): Save Replay. (Screenshots: the game's own key.)
        /// </summary>
        public ScreenFooterContent CreateFooterContent() => ScreenFooterContent.Argon(
            leftButtons: () => new[]
            {
                rankingButton = new ScreenFooterButton
                {
                    Icon = OsuIcon.Ranking,
                    Text = ResultsScreenStrings.RankingFooterButtonText,
                    AccentColour = footerColours.Green1,
                    Action = () => togglePage(Page.Ranking),
                },
                moreStatisticsButton = new ScreenFooterButton
                {
                    Icon = OsuIcon.Information,
                    Text = ResultsScreenStrings.MoreStatisticsFooterButtonText,
                    AccentColour = footerColours.Blue1,
                    Action = () => togglePage(Page.AdvancedInfo),
                },
                new ScreenFooterButton
                {
                    Icon = FontAwesome.Solid.Download,
                    Text = "Save Replay",
                    AccentColour = footerColours.Blue1,
                    Action = details.ExportReplay,
                    Enabled = { Value = details.ExportReplay != null },
                },
            },
            rightButtons: () => new ShearedButton[]
            {
                // As osu!'s: widths that don't overflow at 4:3.
                new ShearedButtonWithIcon
                {
                    Width = 150,
                    Text = ResultsScreenStrings.WatchReplayFooterButtonText,
                    Icon = OsuIcon.Reel,
                    Action = watchReplay,
                    Enabled = { Value = watchReplay != null },
                    DarkerColour = footerColours.Lime3,
                    LighterColour = footerColours.Lime1,
                },
                new ShearedButtonWithIcon
                {
                    Width = 150,
                    Text = ResultsScreenStrings.PlayAgainFooterButtonText,
                    Icon = OsuIcon.ArrowCycle,
                    Action = retry,
                    Enabled = { Value = retry != null },
                    DarkerColour = footerColours.Blue3,
                    LighterColour = footerColours.Blue1,
                },
            });

        /// <summary>A page (the advanced info and ranking made the first time they're shown).</summary>
        private void showPage(Page page)
        {
            currentPage = page;

            if (page == Page.AdvancedInfo && moreStatisticsPage == null)
                pages.Add(moreStatisticsPage = createMoreStatistics());
            // In the design's 1920x1080, as the bottom bar.
            if (page == Page.Ranking && rankingPage == null)
                pages.Add(designScale(rankingPage = new RankingPage(score) { Alpha = 0 }));

            mainPage.FadeTo(page == Page.Main ? 1 : 0, 200, Easing.OutQuint);
            moreStatisticsPage?.FadeTo(page == Page.AdvancedInfo ? 1 : 0, 200, Easing.OutQuint);
            rankingPage?.FadeTo(page == Page.Ranking ? 1 : 0, 200, Easing.OutQuint);

            rankingButton?.OverlayState.Value = page == Page.Ranking ? Visibility.Visible : Visibility.Hidden;
            moreStatisticsButton?.OverlayState.Value = page == Page.AdvancedInfo ? Visibility.Visible : Visibility.Hidden;
        }

        // ── the bottom bar ───────────────────────────────────────────────────────────────────

        // ── parts ────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// One of the design's boxes: leaning right (<see cref="SHEAR"/>, its top further right than its bottom), with rounded corners,
        /// within its own size (as the design's shapes are: the slant doesn't reach past it, so boxes side by side keep a gap).
        /// </summary>
        public partial class SlantedBox : CompositeDrawable
        {
            private readonly Container shape;

            public SlantedBox(ColourInfo colour, float alpha = 1, Color4? edge = null, float cornerRadius = 8)
            {
                InternalChild = shape = new Container
                {
                    Shear = new Vector2(SHEAR, 0),
                    Masking = true,
                    CornerRadius = cornerRadius,
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colour, Alpha = alpha },
                };

                if (edge is Color4 border)
                {
                    shape.BorderThickness = 2;
                    shape.BorderColour = border;
                }
            }

            protected override void Update()
            {
                base.Update();

                // Sheared about its top: the top stays, the bottom moves left by the slant; so it starts that far in.
                float slant = SHEAR * DrawHeight;
                shape.X = slant;
                shape.Size = new Vector2(Math.Max(0, DrawWidth - slant), DrawHeight);
            }
        }

        /// <summary>
        /// A difficulty's name in its stars' colour, as the design has it; from 6.5 stars (where those turn dark, unreadable on the dark band)
        /// in the light orange lazer writes those stars in.
        /// </summary>
        public static Color4 DifficultyNameColour(OsuColour colours, double stars) => stars >= 6.5 ? colours.Orange1 : colours.ForStarDifficulty(stars);
    }
}
