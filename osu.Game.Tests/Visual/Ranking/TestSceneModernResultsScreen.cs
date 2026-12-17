// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Users;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Game.Screens.Ranking.Modern;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osu.Game.Skinning.Ranking;

namespace osu.Game.Tests.Visual.Ranking
{
    /// <summary>The redesigned results screen's main score screen with a full play, to compare with the design (1920x1080).</summary>
    public partial class TestSceneModernResultsScreen : OsuTestScene
    {
        /// <summary>Set by a screenshot runner: called with a name once the screen is shown.</summary>
        public static Action<string>? Screenshot;

        private bool exported;
        private ModernResultsScreen modern = null!;
        private ScreenFooter footer = null!;
        private readonly Bindable<double?> performance = new Bindable<double?>();
        private readonly Bindable<ScoreBasedUserStatisticsUpdate?> statisticsUpdate = new Bindable<ScoreBasedUserStatisticsUpdate?>();
        private readonly Bindable<bool> favourited = new Bindable<bool>();

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("load screen", () => loadScreen(false));
            AddUntilStep("screen loaded", () => this.ChildrenOfType<ModernResultsScreen>().SingleOrDefault()?.IsLoaded == true);
        }

        /// <param name="justSet">As a play just set (its numbers count up), rather than one looked at later.</param>
        private void loadScreen(bool justSet)
        {
            {
                var score = TestSceneLegacyRankingPanel.CreateScore();
                score.TotalScore = 956_789;
                score.Accuracy = 0.9768;
                score.MaxCombo = 1_402;
                score.Rank = ScoreRank.S;
                // #1 on the board it was opened from (as from Country), 3rd on the map's global board: the place shown is the global one.
                score.Position = 1;
                score.OnlineID = 102;
                score.PP = 284;
                score.Mods = new osu.Game.Rulesets.Mods.Mod[] { new OsuModHardRock(), new OsuModHidden(), new OsuModDoubleTime { SpeedChange = { Value = 1.16 } } };
                score.Statistics[HitResult.Great] = 1_201;
                score.Statistics[HitResult.Ok] = 41;
                score.Statistics[HitResult.Meh] = 3;
                score.Statistics[HitResult.Miss] = 0;
                score.Statistics[HitResult.SliderTailHit] = 300;
                score.Statistics[HitResult.LargeBonus] = 4;
                score.Statistics[HitResult.SmallBonus] = 40;
                score.MaximumStatistics[HitResult.Great] = 1_245;
                score.MaximumStatistics[HitResult.LargeTickHit] = 0;
                score.MaximumStatistics[HitResult.SliderTailHit] = 302;
                score.MaximumStatistics[HitResult.LargeBonus] = 10;
                score.MaximumStatistics[HitResult.SmallBonus] = 60;
                score.HitEvents = createHitEvents();
                score.BeatmapInfo!.OnlineID = 1_234;
                score.BeatmapInfo.Status = BeatmapOnlineStatus.Ranked;
                // A long difficulty name on a high star map (cut short, readable).
                score.BeatmapInfo.DifficultyName = "Ascending from Fallen Elegance, the Reign of the Kingdom Roams Free Forevermore";
                score.BeatmapInfo.StarRating = 7.98;

                // The leaderboard: a page of players, the player's own best among them.
                ((DummyAPIAccess)API).HandleRequest = request =>
                {
                    if (request is not GetScoresRequest scores)
                        return false;

                    var top = Enumerable.Range(0, 12).Select(i => createOnlineScore(i)).ToList();
                    scores.TriggerSuccess(new APIScoresCollection
                    {
                        Scores = top,
                        ScoresCount = 12,
                        UserScore = new APIScoreWithPosition { Position = 4, Score = top[3] },
                    });
                    return true;
                };

                exported = false;
                performance.Value = null;
                statisticsUpdate.Value = null;
                favourited.Value = false;

                var details = new LegacyRankingDetails
                {
                    HasSecondPage = justSet,
                    Performance = performance,
                    StatisticsUpdate = statisticsUpdate,
                    PreviousBest = new Bindable<SoloScoreInfo?>(new SoloScoreInfo { TotalScore = 912_345, Accuracy = 0.9681, MaxCombo = 1_120, PP = 261 }),
                    OnlineBeatmap = new Bindable<APIBeatmap?>(new APIBeatmap { BeatmapSet = new APIBeatmapSet { FavouriteCount = 4_231 } }),
                    ExportReplay = () => exported = true,
                    ToggleFavourite = () => favourited.Value = !favourited.Value,
                    Favourited = favourited,
                    Back = () => { },
                };

                Children = new Drawable[]
                {
                    // Something colourful behind, as a beatmap's background would be.
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ColourInfo.GradientVertical(Color4Extensions.FromHex("e05a7a"), Color4Extensions.FromHex("6a3a8c")),
                    },
                    modern = new ModernResultsScreen(score, () => { }, () => { }, details),
                    // The game's footer, with what the screen puts in it (as the results screen has it shown).
                    new PopoverContainer { RelativeSizeAxes = Axes.Both, Child = footer = new ScreenFooter() },
                };

                footer.OnLoadComplete += _ =>
                {
                    footer.Show();
                    var content = modern.CreateFooterContent();
                    footer.SetButtons(content.LeftButtons!().ToList(), content.RightButtons!().ToList(), Direction.Horizontal);
                };
            }
        }

        private static readonly string[] names = { "Alice", "mrekk", "Lilian", "Accolibed", "lifeline", "aetrna", "Mrekk2", "Rafis", "Cookiezi", "WhiteCat", "Vaxei", "Chicony" };
        private static readonly string[] countries = { "MY", "AU", "TH", "KR", "US", "DE", "AU", "PL", "KR", "DE", "US", "TW" };

        private static SoloScoreInfo createOnlineScore(int i) => new SoloScoreInfo
        {
            ID = 100 + (ulong)i,
            BeatmapID = 1_234,
            RulesetID = 0,
            TotalScore = 1_000_000 - i * 23_456,
            Accuracy = 0.9950 - i * 0.004,
            MaxCombo = 1_402 - i * 37,
            Rank = i < 2 ? ScoreRank.X : i < 7 ? ScoreRank.S : ScoreRank.A,
            PP = 420 - i * 13.7,
            Passed = true,
            EndedAt = DateTimeOffset.Now.AddDays(-i * i * 9),
            User = new APIUser { Id = 2 + i, Username = names[i], CountryCode = Enum.Parse<CountryCode>(countries[i]) },
            Statistics = new Dictionary<HitResult, int>
            {
                [HitResult.Great] = 1_240 - i * 6,
                [HitResult.Ok] = 5 + i * 5,
                [HitResult.Meh] = i / 3,
                [HitResult.Miss] = i / 4,
            },
            Mods = i % 3 == 0 ? new[] { new APIMod(new OsuModHidden()), new APIMod(new OsuModDoubleTime()) } : i % 3 == 1 ? new[] { new APIMod(new OsuModHardRock()) } : Array.Empty<APIMod>(),
        };

        /// <summary>A play's worth of hits on a 3-minute map: mostly on time, a little late, a few 100s and 50s and two misses.</summary>
        private static List<HitEvent> createHitEvents()
        {
            var random = new Random(1);
            var events = new List<HitEvent>();
            HitCircle? last = null;

            for (int i = 0; i < 1_245; i++)
            {
                var circle = new HitCircle { StartTime = i * 145 };
                circle.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty { OverallDifficulty = 8 });

                // A normal spread (Box-Muller) around 3ms late, wider through the middle of the map.
                double spread = 12 + 8 * Math.Sin(Math.PI * i / 1_245);
                double offset = 3 + spread * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
                var result = circle.HitWindows.ResultFor(offset);

                if (i is 400 or 901 || result == HitResult.None)
                    events.Add(new HitEvent(0, 1, HitResult.Miss, circle, last, null));
                else
                    events.Add(new HitEvent(offset, 1, result, circle, last, null));

                last = circle;
            }

            return events;
        }

        [Test]
        public void TestEditableLayout()
        {
            AddStep("load as just set", () => loadScreen(true));
            AddUntilStep("revealed", () => this.ChildrenOfType<ArgonTotalScorePanel>().SingleOrDefault()?.Parent!.Alpha == 1);

            // What the skin editor edits: our own layout, not osu!'s results screen's (a legacy skin's is stable's).
            AddAssert("the skin's layout for it", () => layout().Lookup.Lookup == GlobalSkinnableContainers.ModernResults);
            AddAssert("all the pieces in it", () => layout().Components.Select(c => c.GetType()), () => Is.EquivalentTo(new[]
            {
                typeof(ArgonScoreRankDisplay), typeof(ArgonBeatmapInfoPanel), typeof(ArgonPlayerInfoPanel), typeof(RankChangePanel),
                typeof(ArgonTotalScorePanel), typeof(ArgonScoreStatisticsGrid),
            }));

            // Saved into the skin and read back (as a skin's layout file is).
            AddAssert("saves and loads", () => ((ISerialisableDrawableContainer)layout()).CreateSerialisedInfo().Select(i => i.CreateInstance().GetType()),
                () => Is.EquivalentTo(layout().Components.Select(c => c.GetType())));

            AddStep("a layout without the rank change", () => layout().Reload(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[] { new ArgonTotalScorePanel(), new ArgonScoreStatisticsGrid() },
            }));
            AddUntilStep("as the layout has it", () => layout().ComponentsLoaded && !this.ChildrenOfType<RankChangePanel>().Any());
            AddUntilStep("shown in full", () => this.ChildrenOfType<ArgonTotalScorePanel>().Single().ChildrenOfType<Drawable>().OfType<IHasText>()
                                                    .Any(t => new string(t.Text.ToString().Where(char.IsDigit).ToArray()) == "956789"));

            ModernResultsScreen.ModernResultsContainer layout() => this.ChildrenOfType<ModernResultsScreen.ModernResultsContainer>().Single();
        }

        [Test]
        public void TestShown()
        {
            AddWaitStep("let it settle", 15);
            AddStep("screenshot", () => Screenshot?.Invoke("modern-main"));
            AddWaitStep("saved", 5);
        }

        [Test]
        public void TestCountUp()
        {
            AddStep("load as just set", () => loadScreen(true));
            AddUntilStep("screen loaded", () => this.ChildrenOfType<ModernResultsScreen>().SingleOrDefault()?.IsLoaded == true);
            AddWaitStep("partway", 6);
            AddStep("screenshot", () => Screenshot?.Invoke("modern-counting"));
            AddUntilStep("revealing", () => this.ChildrenOfType<ArgonTotalScorePanel>().Single().Parent!.Alpha == 1);
            AddStep("finish", () => this.ChildrenOfType<ModernResultsScreen>().Single().FinishAnimation());
            // (osu!'s total score draws each digit on its own to make them jump: the whole number is the text holding them.)
            AddAssert("score in full", () => this.ChildrenOfType<ArgonTotalScorePanel>().Single().ChildrenOfType<Drawable>().OfType<IHasText>()
                                                 .Any(t => new string(t.Text.ToString().Where(char.IsDigit).ToArray()) == "956789"));
        }

        [Test]
        public void TestServerPerformanceShown()
        {
            AddStep("load as just set", () => loadScreen(true));
            AddUntilStep("revealed", () => this.ChildrenOfType<ArgonTotalScorePanel>().SingleOrDefault()?.Parent!.Alpha == 1);
            AddAssert("rank on the right", () =>
            {
                var screen = this.ChildrenOfType<ModernResultsScreen>().Single().ScreenSpaceDrawQuad;
                return this.ChildrenOfType<ArgonScoreRankDisplay>().Single().ScreenSpaceDrawQuad.Centre.X > screen.Centre.X;
            });
            AddAssert("score's pp", () => ppTexts().Any(t => t == "284pp"));
            AddStep("server's pp comes in", () => performance.Value = 301.4);
            AddUntilStep("server's pp", () => ppTexts().Any(t => t == "301pp"));

            string[] ppTexts() => this.ChildrenOfType<ArgonScoreStatisticsGrid>().Single().ChildrenOfType<OsuSpriteText>().Select(t => t.Text.ToString()).ToArray();
        }

        [Test]
        public void TestPersonalBestMargin()
        {
            AddStep("load as just set", () => loadScreen(true));
            AddUntilStep("revealed", () => this.ChildrenOfType<ArgonTotalScorePanel>().SingleOrDefault()?.Parent!.Alpha == 1);
            AddStep("finish", () => this.ChildrenOfType<ModernResultsScreen>().Single().FinishAnimation());

            // 956,789 over the last best's 912,345.
            AddUntilStep("by how much", () => this.ChildrenOfType<ArgonTotalScorePanel>().Single().ChildrenOfType<OsuSpriteText>()
                                                  .Any(t => t.Text.ToString() == "+44,444" && t.Alpha == 1));
        }

        [Test]
        public void TestRankChange()
        {
            AddStep("load as just set", () => loadScreen(true));
            AddUntilStep("revealed", () => this.ChildrenOfType<ArgonTotalScorePanel>().SingleOrDefault()?.Parent!.Alpha == 1);
            AddAssert("not shown before the server says", () => this.ChildrenOfType<RankChangePanel>().Single().Alpha == 0);

            AddStep("server's update comes in", () => statisticsUpdate.Value = new ScoreBasedUserStatisticsUpdate(new ScoreInfo(),
                new UserStatistics { GlobalRank = 1_234, PP = 4_321.4m },
                new UserStatistics { GlobalRank = 1_180, PP = 4_350.2m }));

            AddUntilStep("shown", () => this.ChildrenOfType<RankChangePanel>().Single().Alpha == 1);
            AddUntilStep("counted to after", () => texts(), () => Does.Contain("#1,180").And.Contain("4,350pp"));
            AddAssert("how much it went up", () => texts(), () => Does.Contain("▲54").And.Contain("+29"));

            string[] texts() => this.ChildrenOfType<RankChangePanel>().Single().ChildrenOfType<OsuSpriteText>().Select(t => t.Text.ToString()).ToArray();
        }

        [Test]
        public void TestNoRankChangeForAScoreLookedAtLater()
        {
            AddStep("server's update", () => statisticsUpdate.Value = new ScoreBasedUserStatisticsUpdate(new ScoreInfo(),
                new UserStatistics { GlobalRank = 1_234, PP = 4_321 }, new UserStatistics { GlobalRank = 1_180, PP = 4_350 }));
            AddWaitStep("wait", 10);
            AddAssert("not shown", () => this.ChildrenOfType<RankChangePanel>().Single().Alpha == 0);
        }

        [Test]
        public void TestRingSilentUnderTheGamesResults()
        {
            AddAssert("muted", () => this.ChildrenOfType<ArgonScoreRankDisplay>().Single().FindClosestParent<osu.Framework.Graphics.Containers.AudioContainer>()?.Volume.Value == 0);
        }

        [Test]
        public void TestAdvancedInfo()
        {
            AddStep("open more statistics", () => footerButton("More statistics").TriggerClick());
            // osu!'s extended statistics view, on its page (shown over the main one).
            AddUntilStep("more statistics shown", () => this.ChildrenOfType<MoreStatisticsView>().SingleOrDefault()?.FindClosestParent<OsuScrollContainer>()?.Parent?.Alpha == 1);
            AddAssert("its button lit", () => footerButton("More statistics").OverlayState.Value == Visibility.Visible);
            // A score looked at later (no rank update coming for it): Overall Ranking has its place on the beatmap and its pp.
            AddUntilStep("overall ranking filled in", () =>
            {
                var texts = this.ChildrenOfType<GlobalStatisticsUpdatePanel>().Single().ChildrenOfType<OsuSpriteText>().Select(t => t.Text.ToString()).ToList();
                return texts.Contains("#3") && texts.Any(t => t.EndsWith("pp", StringComparison.Ordinal));
            });
            AddWaitStep("let it settle", 15);
            AddStep("screenshot", () => Screenshot?.Invoke("modern-advanced"));
            AddWaitStep("saved", 5);
            AddStep("back", () => modern.CloseExtendedPage());
            AddUntilStep("main page again", () => this.ChildrenOfType<MoreStatisticsView>().Single().FindClosestParent<OsuScrollContainer>()!.Parent!.Alpha == 0);
            AddAssert("its button off", () => footerButton("More statistics").OverlayState.Value == Visibility.Hidden);
            AddAssert("back from the main page leaves", () => !modern.CloseExtendedPage());
        }

        [Test]
        public void TestRanking()
        {
            AddStep("open ranking", () => footerButton("Ranking").TriggerClick());
            AddUntilStep("ranking shown", () => this.ChildrenOfType<RankingPage>().SingleOrDefault()?.Alpha == 1);
            AddWaitStep("let it settle", 15);
            AddStep("screenshot", () => Screenshot?.Invoke("modern-ranking"));
            AddWaitStep("saved", 5);
        }

        private ScreenFooterButton footerButton(string text) =>
            footer.ChildrenOfType<ScreenFooterButton>().First(b => b.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == text));

        [Test]
        public void TestFavouriteAndExport()
        {
            AddAssert("not exported", () => !exported);
            AddStep("toggle favourite", () => favourited.Value = !favourited.Value);
            AddAssert("favourited", () => favourited.Value);
            AddStep("save replay", () => footerButton("Save Replay").TriggerClick());
            AddAssert("exported", () => exported);
        }
    }
}
