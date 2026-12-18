// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Replays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Database;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Play.PlayerSettings;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Resources;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestSceneReplayPlayer : RateAdjustedBeatmapTestScene
    {
        protected TestReplayPlayer Player = null!;

        [Test]
        public void TestFailedBeatmapLoad()
        {
            loadPlayerWithBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo, withHitObjects: false));

            AddUntilStep("wait for exit", () => Player.IsCurrentScreen());
        }

        [Test]
        public void TestPauseViaSpace()
        {
            loadPlayerWithBeatmap();

            double? lastTime = null;

            AddUntilStep("wait for first hit", () => Player.ScoreProcessor.TotalScore.Value > 0);

            AddStep("Pause playback with space", () => InputManager.Key(Key.Space));

            AddAssert("player not exited", () => Player.IsCurrentScreen());

            AddUntilStep("Time stopped progressing", () =>
            {
                double current = Player.GameplayClockContainer.CurrentTime;
                bool changed = lastTime != current;
                lastTime = current;

                return !changed;
            });

            AddWaitStep("wait some", 10);

            AddAssert("Time still stopped", () => lastTime == Player.GameplayClockContainer.CurrentTime);
        }

        [Test]
        public void TestDoesNotFailOnExit()
        {
            loadPlayerWithBeatmap();

            AddUntilStep("wait for first hit", () => Player.ScoreProcessor.TotalScore.Value > 0);
            AddAssert("ensure rank is not fail", () => Player.ScoreProcessor.Rank.Value, () => Is.Not.EqualTo(ScoreRank.F));
            AddStep("exit player", () => Player.Exit());
            AddUntilStep("wait for exit", () => Player.Parent == null);
            AddAssert("ensure rank is not fail", () => Player.ScoreProcessor.Rank.Value, () => Is.Not.EqualTo(ScoreRank.F));
        }

        [Test]
        public void TestPauseViaSpaceWithSkip()
        {
            loadPlayerWithBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo)
            {
                AudioLeadIn = 60000
            });

            AddUntilStep("wait for skip overlay", () => Player.ChildrenOfType<SkipOverlay>().First().IsButtonVisible);

            AddStep("Skip with space", () => InputManager.Key(Key.Space));

            AddAssert("Player not paused", () => !Player.DrawableRuleset.IsPaused.Value);

            double? lastTime = null;

            AddUntilStep("wait for first hit", () => Player.ScoreProcessor.TotalScore.Value > 0);

            AddStep("Pause playback with space", () => InputManager.Key(Key.Space));

            AddAssert("player not exited", () => Player.IsCurrentScreen());

            AddUntilStep("Time stopped progressing", () =>
            {
                double current = Player.GameplayClockContainer.CurrentTime;
                bool changed = lastTime != current;
                lastTime = current;

                return !changed;
            });

            AddWaitStep("wait some", 10);

            AddAssert("Time still stopped", () => lastTime == Player.GameplayClockContainer.CurrentTime);
        }

        [Test]
        public void TestPauseViaMiddleMouse()
        {
            loadPlayerWithBeatmap();

            double? lastTime = null;

            AddUntilStep("wait for first hit", () => Player.ScoreProcessor.TotalScore.Value > 0);

            AddStep("Pause playback with middle mouse", () => InputManager.Click(MouseButton.Middle));

            AddAssert("player not exited", () => Player.IsCurrentScreen());

            AddUntilStep("Time stopped progressing", () =>
            {
                double current = Player.GameplayClockContainer.CurrentTime;
                bool changed = lastTime != current;
                lastTime = current;

                return !changed;
            });

            AddWaitStep("wait some", 10);

            AddAssert("Time still stopped", () => lastTime == Player.GameplayClockContainer.CurrentTime);
        }

        [Test]
        public void TestSeekBackwards()
        {
            loadPlayerWithBeatmap();

            double? lastTime = null;

            AddUntilStep("wait for first hit", () => Player.ScoreProcessor.TotalScore.Value > 0);

            AddStep("Seek backwards", () =>
            {
                lastTime = Player.GameplayClockContainer.CurrentTime;
                InputManager.Key(Key.Left);
            });

            AddAssert("Jumped backwards", () => Player.GameplayClockContainer.CurrentTime - lastTime < 0);
        }

        [Test]
        public void TestSeekForwards()
        {
            loadPlayerWithBeatmap();

            double? lastTime = null;

            AddUntilStep("wait for first hit", () => Player.ScoreProcessor.TotalScore.Value > 0);

            AddStep("Seek forwards", () =>
            {
                lastTime = Player.GameplayClockContainer.CurrentTime;
                InputManager.Key(Key.Right);
            });

            AddAssert("Jumped forwards", () => Player.GameplayClockContainer.CurrentTime - lastTime > 500);
        }

        [Test]
        public void TestReplayDoesNotFailUntilRunningOutOfFrames()
        {
            var score = new Score
            {
                ScoreInfo = TestResources.CreateTestScoreInfo(Beatmap.Value.BeatmapInfo),
                Replay = new Replay
                {
                    Frames =
                    {
                        new OsuReplayFrame(0, Vector2.Zero),
                        new OsuReplayFrame(10000, Vector2.Zero),
                    }
                }
            };
            score.ScoreInfo.Mods = [];
            score.ScoreInfo.Rank = ScoreRank.F;
            AddStep("set global state", () =>
            {
                Beatmap.Value = CreateWorkingBeatmap(new OsuRuleset().RulesetInfo);
                Ruleset.Value = Beatmap.Value.BeatmapInfo.Ruleset;
                SelectedMods.Value = score.ScoreInfo.Mods;
            });
            AddStep("create player", () => Player = new TestReplayPlayer(score, showResults: false));
            AddStep("load player", () => LoadScreen(Player));
            AddUntilStep("wait for loaded", () => Player.IsCurrentScreen());
            AddStep("seek to 8000", () => Player.Seek(8000));
            AddUntilStep("fail indicator visible", () => Player.ChildrenOfType<ReplayFailIndicator>().Any(indicator => indicator.IsAlive && indicator.IsPresent));
        }

        [Test]
        public void TestPlayerLoaderSettingsHover()
        {
            loadPlayerWithBeatmap();

            AddUntilStep("wait for settings overlay hidden", () => settingsOverlay().Expanded.Value, () => Is.False);
            AddStep("move mouse to right of screen", () => InputManager.MoveMouseTo(Player.ScreenSpaceDrawQuad.TopRight));
            AddUntilStep("wait for settings overlay visible", () => settingsOverlay().Expanded.Value, () => Is.True);
            AddStep("move mouse to centre of screen", () => InputManager.MoveMouseTo(Player.ScreenSpaceDrawQuad.Centre));
            AddUntilStep("wait for settings overlay hidden", () => settingsOverlay().Expanded.Value, () => Is.False);

            ReplaySettingsOverlay settingsOverlay() => Player.ChildrenOfType<ReplaySettingsOverlay>().Single();
        }

        [Test]
        public void TestFocusReleasedOnSettingsHidden()
        {
            loadPlayerWithBeatmap();

            AddUntilStep("wait for settings overlay hidden", () => settingsOverlay().Expanded.Value, () => Is.False);
            AddStep("move mouse to right of screen", () => InputManager.MoveMouseTo(Player.ScreenSpaceDrawQuad.TopRight));
            AddUntilStep("wait for settings overlay visible", () => settingsOverlay().Expanded.Value, () => Is.True);
            AddUntilStep("click to focus on a slider on the settings overlay", () =>
            {
                InputManager.MoveMouseTo(settingsSlider().Bar);
                InputManager.Click(MouseButton.Left);

                return settingsSlider().Bar.HasFocus;
            });
            AddStep("move mouse to centre of screen", () => InputManager.MoveMouseTo(Player.ScreenSpaceDrawQuad.Centre));
            AddUntilStep("wait for settings overlay hidden", () => settingsOverlay().Expanded.Value, () => Is.False);
            AddAssert("focus not on the settings slider", () => settingsSlider().Bar.HasFocus, () => Is.False);

            ReplaySettingsOverlay settingsOverlay() => Player.ChildrenOfType<ReplaySettingsOverlay>().Single();
            PlayerSliderBar<double> settingsSlider() => settingsOverlay().ChildrenOfType<PlaybackSettings>().Single().ChildrenOfType<PlayerSliderBar<double>>().Single();
        }

        [Test]
        public void TestChangePlaybackRateViaHoldingShift()
        {
            loadPlayerWithBeatmap();

            double? lastRate = null;

            AddUntilStep("wait for first hit", () => Player.ScoreProcessor.TotalScore.Value > 0);
            AddStep("Change playback rate with shift", () =>
            {
                lastRate = Player.GameplayClockContainer.Rate;
                InputManager.PressKey(Key.ShiftLeft);
            });

            AddWaitStep("wait some", 5);

            AddAssert("rate changed", () => lastRate != Player.GameplayClockContainer.Rate);

            AddStep("Change playback rate by releasing shift", () =>
            {
                lastRate = Player.GameplayClockContainer.Rate;
                InputManager.ReleaseKey(Key.ShiftLeft);
            });
            AddWaitStep("wait some", 5);
            AddAssert("rate changed", () => lastRate != Player.GameplayClockContainer.Rate);
        }

        // Reprise: a stored local play watched to its end keeps its replay's ScoreV1 (exact) in place of an estimate.
        [Test]
        public void TestWatchedLocalPlayKeepsItsReplaysScoreV1()
        {
            var id = Guid.NewGuid();
            ReplayPlayer player = null!;

            AddStep("a stored play, estimated", () => Realm.Write(r => r.Add(new ScoreInfo(ruleset: r.Find<RulesetInfo>("osu"), beatmap: new BeatmapInfo
            {
                BeatmapSet = new BeatmapSetInfo(),
                Ruleset = r.Find<RulesetInfo>("osu")!,
            })
            {
                ID = id,
                LegacyTotalScore = 1234,
            })));

            AddStep("watch its replay", () =>
            {
                Beatmap.Value = CreateWorkingBeatmap(new OsuRuleset().RulesetInfo);
                SelectedMods.Value = Array.Empty<Mod>();
                LoadScreen(player = new ReplayPlayer((beatmap, mods) =>
                {
                    var score = new OsuRuleset().GetAutoplayMod().CreateScoreFromReplayData(beatmap, mods);
                    score.ScoreInfo.ID = id;
                    score.ScoreInfo.Mods = Array.Empty<Mod>();
                    return score;
                }));
            });

            AddUntilStep("to its end", () => player.IsLoaded && !player.IsCurrentScreen());
            AddUntilStep("the replay's ScoreV1 kept", () => Realm.Run(r => r.Find<ScoreInfo>(id)!.LegacyTotalScore), () => Is.GreaterThan(1234));
        }

        // Reprise: the settings' replay scan judges a replay off-screen to the same ScoreV1 as watching it (misses, spinners, rate mods).
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void TestReplayScanJudgesAsWatching(bool doubleTime, bool relax)
        {
            Mod[] mods = new Mod[] { doubleTime ? new OsuModDoubleTime() : null!, relax ? new OsuModRelax() : null! }.Where(m => m != null).ToArray();
            Replay replay = null!;
            ReplayPlayer player = null!;
            long watched = 0;
            int misses = 0;
            ReplayScoreV1Judge judge = null!;

            Score scoreOf(Replay r) => new Score
            {
                ScoreInfo = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo, Mods = mods },
                Replay = r,
            };

            AddStep("a replay with misses", () =>
            {
                // Its first minute (spinners and sliders in it), to watch quickly.
                var map = new TestBeatmap(new OsuRuleset().RulesetInfo);
                map.HitObjects.RemoveAll(h => h.StartTime > 60000);
                Beatmap.Value = CreateWorkingBeatmap(map);
                SelectedMods.Value = mods;
                var playable = Beatmap.Value.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, mods);
                replay = new OsuRuleset().GetAutoplayMod().CreateScoreFromReplayData(playable, mods).Replay;

                // No presses around some circles: missed (not in sliders, where when a tick counts depends on how frames fall, watching too).
                var missed = playable.HitObjects.Where((h, i) => i % 3 == 1 && h is HitCircle).Select(h => h.StartTime).ToArray();
                foreach (var frame in replay.Frames.OfType<OsuReplayFrame>())
                {
                    if (missed.Any(t => Math.Abs(frame.Time - t) < 100))
                        frame.Actions.Clear();
                }
            });

            AddStep("watch it", () => LoadScreen(player = new ReplayPlayer((_, _) => scoreOf(replay))));
            AddUntilStep("to its end", () => player.IsLoaded && player.GameplayState.ScoreProcessor.HasCompleted.Value);
            AddStep("its ScoreV1", () =>
            {
                watched = player.GameplayState.ScoreProcessor.GetStableScore(ScoringMode.ScoreV1)!.Value;
                misses = player.GameplayState.ScoreProcessor.Statistics.GetValueOrDefault(HitResult.Miss);
            });
            AddStep("exit", () => player.Exit());
            AddUntilStep("exited", () => player.Parent == null);

            AddStep("judge it off-screen", () => LoadComponentAsync(judge = new ReplayScoreV1Judge(scoreOf(replay), Beatmap.Value, new OsuRuleset()), Add));
            AddUntilStep("judged", () => judge.Result.Task.IsCompleted);
            AddAssert("some missed", () => misses, () => Is.GreaterThan(0));
            AddAssert("the same ScoreV1", () => judge.Result.Task.GetResultSafely(), () => Is.EqualTo(watched));
            AddStep("remove", () => Remove(judge, true));
        }

        private void loadPlayerWithBeatmap(IBeatmap? beatmap = null)
        {
            AddStep("create player", () =>
            {
                CreatePlayer(new OsuRuleset(), beatmap);
            });

            AddStep("Load player", () => LoadScreen(Player));
            AddUntilStep("player loaded", () => Player.IsLoaded);
        }

        protected void CreatePlayer(Ruleset ruleset, IBeatmap? beatmap = null)
        {
            Beatmap.Value = beatmap != null
                ? CreateWorkingBeatmap(beatmap)
                : CreateWorkingBeatmap(ruleset.RulesetInfo);

            SelectedMods.Value = new[] { ruleset.GetAutoplayMod() };

            Player = new TestReplayPlayer(false);
        }
    }
}
