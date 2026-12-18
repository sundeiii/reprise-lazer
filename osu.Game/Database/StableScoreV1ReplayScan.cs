// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Logging;
using osu.Framework.Timing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Performance;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.Database
{
    /// <summary>
    /// Reprise: works out the exact osu!stable ScoreV1 of local lazer plays by running their replays through the ruleset's own judging,
    /// off-screen (nothing drawn or heard), as fast as frames allow, so they show the same number as their results after watching them.
    /// Started from settings (Maintenance → Scores), never by itself; waits while a map is played; cancellable from its notification.
    /// </summary>
    public partial class StableScoreV1ReplayScan : Container
    {
        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private ScoreManager scores { get; set; } = null!;

        [Resolved]
        private RulesetStore rulesets { get; set; } = null!;

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        [Resolved]
        private ILocalUserPlayInfo? localUserPlayInfo { get; set; }

        [Resolved]
        private IHighPerformanceSessionManager? highPerformanceSessionManager { get; set; }

        private Task? running;

        public bool IsRunning => running?.IsCompleted == false;

        public StableScoreV1ReplayScan()
        {
            RelativeSizeAxes = Axes.Both;
            AlwaysPresent = true;
            Alpha = 0;
        }

        // Never takes input (the judged replays bring their own).
        public override bool PropagatePositionalInputSubTree => false;
        public override bool PropagateNonPositionalInputSubTree => false;

        /// <summary>Starts a scan of every local lazer osu! play with a replay, unless one is running.</summary>
        /// <returns>The scan.</returns>
        public Task Start()
        {
            if (IsRunning)
                return running!;

            var notification = new ProgressNotification
            {
                Text = "Working out osu!stable ScoreV1 from replays...",
                CompletionText = "plays have their ScoreV1 from their replays.",
                State = ProgressNotificationState.Active,
            };
            notifications?.Post(notification);

            return running = Task.Factory.StartNew(() => run(notification), TaskCreationOptions.LongRunning).Unwrap();
        }

        private async Task run(ProgressNotification notification)
        {
            List<Guid> ids = realm.Run(r => r.All<ScoreInfo>()
                                              .Where(s => !s.IsLegacyScore && !s.DeletePending && s.BeatmapInfo != null)
                                              .AsEnumerable()
                                              .Where(s => s.Ruleset.OnlineID == 0 && !s.Mods.Any(m => m is ModScoreV2) && s.Files.Any())
                                              .Select(s => s.ID)
                                              .ToList());

            Logger.Log($"Working out ScoreV1 from the replays of {ids.Count} local play(s)...");

            int done = 0, failed = 0;
            var token = notification.CancellationToken;

            for (int i = 0; i < ids.Count; i++)
            {
                if (token.IsCancellationRequested)
                    break;

                notification.Text = $"Working out osu!stable ScoreV1 from replays ({i} of {ids.Count})";
                notification.Progress = (float)i / ids.Count;

                while (localUserPlayInfo?.PlayingState.Value is LocalUserPlayingState.Playing or LocalUserPlayingState.Break
                       || highPerformanceSessionManager?.IsSessionActive == true)
                {
                    if (token.IsCancellationRequested)
                        break;

                    await Task.Delay(2000, CancellationToken.None).ConfigureAwait(false);
                }

                try
                {
                    long? v1 = await judge(ids[i], token).ConfigureAwait(false);

                    if (v1 is not > 0)
                    {
                        if (!token.IsCancellationRequested)
                            failed++;
                        continue;
                    }

                    Guid id = ids[i];
                    realm.Write(r =>
                    {
                        var stored = r.Find<ScoreInfo>(id);
                        if (stored != null && !stored.IsLegacyScore)
                            stored.LegacyTotalScore = v1;
                    });
                    done++;
                }
                catch (Exception e)
                {
                    failed++;
                    Logger.Log($"Couldn't work out ScoreV1 from the replay of {ids[i]}: {e.Message}");
                }
            }

            Logger.Log($"ScoreV1 from replays: {done} of {ids.Count} done, {failed} couldn't be.");

            if (token.IsCancellationRequested || done < ids.Count)
            {
                notification.Text = $"{done} of {ids.Count} plays have their ScoreV1 from their replays"
                                    + (failed > 0 ? $" ({failed} couldn't be: no replay or map, or it didn't finish)." : ".");
                notification.State = ProgressNotificationState.Cancelled;
            }
            else
            {
                notification.CompletionText = $"{done} plays have their ScoreV1 from their replays.";
                notification.Progress = 1;
                notification.State = ProgressNotificationState.Completed;
            }
        }

        private async Task<long?> judge(Guid id, CancellationToken token)
        {
            var info = realm.Run(r => r.Find<ScoreInfo>(id)?.Detach());
            if (info == null)
                return null;

            var score = scores.GetScore(info);
            if (score?.Replay == null || score.Replay.Frames.Count == 0)
                return null;

            var working = beatmaps.GetWorkingBeatmap(info.BeatmapInfo);
            if (working is DummyWorkingBeatmap || working.BeatmapInfo.Hash != info.BeatmapHash && !string.IsNullOrEmpty(info.BeatmapHash))
                return null;

            var ruleset = rulesets.GetRuleset(info.Ruleset.OnlineID)?.CreateInstance();
            if (ruleset == null)
                return null;

            var judge = new ReplayScoreV1Judge(score, working, ruleset);

            using (token.Register(() => judge.Result.TrySetCanceled()))
            {
                Schedule(() =>
                {
                    if (!token.IsCancellationRequested)
                        LoadComponentAsync(judge, Add);
                });

                try
                {
                    return await judge.Result.Task.ConfigureAwait(false);
                }
                catch (TaskCanceledException)
                {
                    return null;
                }
                finally
                {
                    Schedule(() =>
                    {
                        if (judge.Parent == this)
                            Remove(judge, true);
                        else
                            judge.Dispose();
                    });
                }
            }
        }
    }

    /// <summary>
    /// One replay judged off-screen: the map's hit objects with the replay's input, a score processor counting stable's ScoreV1 (as it does
    /// while playing), time moved as fast as frame-stable catch-up allows. <see cref="Result"/> is its ScoreV1 once every object is judged.
    /// </summary>
    public partial class ReplayScoreV1Judge : CompositeDrawable, ISamplePlaybackDisabler
    {
        public readonly TaskCompletionSource<long?> Result = new TaskCompletionSource<long?>(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Real time at most for one replay.</summary>
        public double TimeoutMilliseconds { get; set; } = 5 * 60 * 1000;

        private readonly Score score;
        private readonly WorkingBeatmap working;
        private readonly Ruleset ruleset;

        private DrawableRuleset drawableRuleset = null!;
        private ScoreProcessor scoreProcessor = null!;
        private JudgeClock clock = null!;
        private double endTime;
        private int frames;
        private double startedAt = -1;

        private DependencyContainer dependencies = null!;

        public IBindable<bool> SamplePlaybackDisabled { get; } = new Bindable<bool>(true);

        public ReplayScoreV1Judge(Score score, WorkingBeatmap working, Ruleset ruleset)
        {
            this.score = score;
            this.working = working;
            this.ruleset = ruleset;

            RelativeSizeAxes = Axes.Both;
        }

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            => dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

        [BackgroundDependencyLoader]
        private void load()
        {
            try
            {
                // Fresh mod instances: some keep state while played.
                var mods = score.ScoreInfo.APIMods.Select(m => m.ToMod(ruleset)).ToArray();
                var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, mods);

                if (playable.HitObjects.Count == 0)
                {
                    Result.TrySetResult(null);
                    return;
                }

                endTime = playable.HitObjects.Max(h => h.GetEndTime());

                drawableRuleset = ruleset.CreateDrawableRulesetWith(playable, mods);
                dependencies.CacheAs(drawableRuleset);

                scoreProcessor = ruleset.CreateScoreProcessor();
                scoreProcessor.Mods.Value = mods;
                scoreProcessor.ApplyBeatmap(playable);
                dependencies.CacheAs(scoreProcessor);

                var healthProcessor = ruleset.CreateHealthProcessor(playable.HitObjects[0].StartTime);
                healthProcessor.ApplyBeatmap(playable);
                // As watching a replay: it never fails (judgements after a fail would count for nothing).
                healthProcessor.Failed += () => false;
                dependencies.CacheAs(healthProcessor);

                var replayScore = new Score { ScoreInfo = score.ScoreInfo.DeepClone(), Replay = score.Replay };
                replayScore.ScoreInfo.Mods = mods;
                dependencies.CacheAs(new GameplayState(playable, ruleset, mods, replayScore, scoreProcessor, healthProcessor));

                clock = new JudgeClock(drawableRuleset.GameplayStartTime);

                // As while playing: the rate mods' adjustments (spinners count their spins at the play's rate).
                foreach (var mod in mods.OfType<IApplicableToTrack>())
                {
                    if (GameplayOverrides.TimewarpEnabled && (mod is ModDoubleTime || mod is ModHalfTime))
                        continue;

                    mod.ApplyToTrack(clock.AdjustmentsFromMods);
                }

                if (GameplayOverrides.TimewarpEnabled)
                    clock.AdjustmentsFromMods.AddAdjustment(AdjustableProperty.Frequency, GameplayOverrides.TimewarpRate);

                dependencies.CacheAs<IGameplayClock>(clock);
                dependencies.CacheAs<ISamplePlaybackDisabler>(this);

                drawableRuleset.NewResult += r =>
                {
                    healthProcessor.ApplyResult(r);
                    scoreProcessor.ApplyResult(r);
                };
                drawableRuleset.RevertResult += r =>
                {
                    healthProcessor.RevertResult(r);
                    scoreProcessor.RevertResult(r);
                };

                foreach (var mod in mods.OfType<IApplicableToScoreProcessor>())
                    mod.ApplyToScoreProcessor(scoreProcessor);

                drawableRuleset.FrameStableComponents.Children = new Drawable[] { scoreProcessor, healthProcessor };
                this.replayScore = replayScore;

                // Muted besides (samples are disabled too).
                InternalChild = new AudioContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Volume = { Value = 0 },
                    Child = drawableRuleset,
                };
            }
            catch (Exception e)
            {
                Logger.Log($"Couldn't set up the replay of {score.ScoreInfo.ID} to judge: {e}");
                Result.TrySetResult(null);
            }
        }

        private Score? replayScore;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // As a player does once its ruleset is loaded.
            if (replayScore == null || Result.Task.IsCompleted)
                return;

            drawableRuleset.SetReplayScore(replayScore);

            // As a player then does for its mods: Relax is told the replay (its presses then made as they were while playing). Relax's
            // needs nothing of the player itself; the others' are the player's own (its HUD, background, fail), nothing judged.
            foreach (var mod in drawableRuleset.Mods.OfType<IApplicableToPlayer>().Where(m => m is ModRelax))
                mod.ApplyToPlayer(null!);
        }

        protected override void Update()
        {
            base.Update();

            if (Result.Task.IsCompleted || replayScore == null)
                return;

            if (startedAt < 0)
                startedAt = Time.Current;

            // The first frames at the start (frame stability takes its first time as it is), then straight for the end: it catches up frame by
            // frame, the replay's own frames included.
            if (++frames > 2)
                clock.Target = endTime + 5000;

            clock.ProcessFrame();

            if (scoreProcessor.HasCompleted.Value)
            {
                Result.TrySetResult(scoreProcessor.GetStableScore(ScoringMode.ScoreV1));
                return;
            }

            if (drawableRuleset.FrameStableClock.CurrentTime > endTime + 4000 || Time.Current - startedAt > TimeoutMilliseconds)
            {
                Logger.Log($"The replay of {score.ScoreInfo.ID} didn't judge every object ({scoreProcessor.JudgedHits} judged).");
                Result.TrySetResult(null);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            Result.TrySetResult(null);
            base.Dispose(isDisposing);
        }

        /// <summary>A gameplay clock at a time set (not following any track).</summary>
        private class JudgeClock : IGameplayClock
        {
            private readonly ManualClock source;
            private readonly FramedClock framed;

            public JudgeClock(double startTime)
            {
                StartTime = GameplayStartTime = startTime;
                source = new ManualClock { CurrentTime = startTime, Rate = 1, IsRunning = true };
                framed = new FramedClock(source);
            }

            public double Target
            {
                set => source.CurrentTime = value;
            }

            public double StartTime { get; }
            public double GameplayStartTime { get; }
            public IAdjustableAudioComponent AdjustmentsFromMods { get; } = new AudioAdjustments();
            public IBindable<bool> IsPaused { get; } = new Bindable<bool>();
            public bool IsRewinding => false;

            public void ProcessFrame() => framed.ProcessFrame();
            public double ElapsedFrameTime => framed.ElapsedFrameTime;
            public double FramesPerSecond => framed.FramesPerSecond;
            public double CurrentTime => framed.CurrentTime;
            public double Rate => framed.Rate;
            public bool IsRunning => framed.IsRunning;
        }
    }
}
