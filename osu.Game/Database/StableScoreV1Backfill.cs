// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Development;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Performance;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.Database
{
    /// <summary>
    /// Reprise: local lazer plays from before their ScoreV1 was kept get an estimated one (from their counts and max combo on the
    /// map), so local leaderboards in ScoreV1 show stable's numbers rather than Classic's. Only while ScoreV1 is the scoring shown:
    /// it starts as ScoreV1 is picked (or at start-up in it) and stops when another is; it waits while a map is played. The estimate
    /// is kept as the play's stable score (as a new play's own ScoreV1 is), once.
    /// </summary>
    public partial class StableScoreV1Backfill : Component
    {
        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private ILocalUserPlayInfo? localUserPlayInfo { get; set; }

        [Resolved]
        private IHighPerformanceSessionManager? highPerformanceSessionManager { get; set; }

        private readonly Bindable<ScoringMode> scoringMode = new Bindable<ScoringMode>();
        private Task? running;

        /// <summary>The pass running (or the last one), for tests.</summary>
        public Task? Running => running;

        protected virtual bool SkipProcessing => DebugUtils.IsNUnitRunning;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            config.BindWith(OsuSetting.ScoreDisplayMode, scoringMode);
            scoringMode.BindValueChanged(m =>
            {
                if (m.NewValue == ScoringMode.ScoreV1 && !SkipProcessing)
                    Start();
            }, true);
        }

        /// <summary>Starts a pass over the plays without a ScoreV1, unless one is running.</summary>
        public void Start()
        {
            if (running?.IsCompleted == false)
                return;

            running = Task.Factory.StartNew(run, TaskCreationOptions.LongRunning);
        }

        /// <summary>
        /// A lazer play saved with its first hit's ScoreV1 (300 at most) as its whole: from 2026.1218.2 until the player's refreshes kept it
        /// up to date. A play of more than one hit has more; such plays are estimated again (the replay scan in settings makes them exact).
        /// </summary>
        public static bool KeptAtFirstHit(ScoreInfo score)
            => !score.IsLegacyScore && score.LegacyTotalScore is long v && v <= 300 && score.MaxCombo > 1;

        private void run()
        {
            List<Guid> ids = realm.Run(r => r.All<ScoreInfo>()
                                              .Where(s => !s.IsLegacyScore && !s.DeletePending && s.BeatmapInfo != null)
                                              .AsEnumerable()
                                              .Where(s => s.LegacyTotalScore == null || KeptAtFirstHit(s))
                                              // osu! only (the only ruleset with stable's ScoreV1 here); a ScoreV2 play's stable score is its ScoreV2.
                                              .Where(s => s.Ruleset.OnlineID == 0 && !s.Mods.Any(m => m is ModScoreV2))
                                              .Select(s => s.ID)
                                              .ToList());

            redoRelax();
            redoStuck();

            if (ids.Count == 0)
                return;

            Logger.Log($"Estimating osu!stable ScoreV1 for {ids.Count} local play(s)...");
            int done = 0;

            foreach (var id in ids)
            {
                if (scoringMode.Value != ScoringMode.ScoreV1)
                {
                    Logger.Log($"ScoreV1 estimates stopped (another scoring picked) after {done} of {ids.Count}.");
                    return;
                }

                while (localUserPlayInfo?.PlayingState.Value is LocalUserPlayingState.Playing or LocalUserPlayingState.Break
                       || highPerformanceSessionManager?.IsSessionActive == true)
                    Thread.Sleep(5000);

                try
                {
                    var score = realm.Run(r => r.Find<ScoreInfo>(id)?.Detach());
                    if (score == null || (score.LegacyTotalScore != null && !KeptAtFirstHit(score)))
                        continue;

                    var working = beatmaps.GetWorkingBeatmap(score.BeatmapInfo);
                    long? estimate = score.Ruleset.CreateInstance().GetStableScoreV1Estimate(score, working);

                    if (estimate is not > 0)
                    {
                        Logger.Log($"No ScoreV1 estimate for {id} ({estimate?.ToString() ?? "none"}; the map's objects: {working.Beatmap.HitObjects.Count}).");
                        continue;
                    }

                    realm.Write(r =>
                    {
                        var stored = r.Find<ScoreInfo>(id);
                        if (stored != null && (stored.LegacyTotalScore == null || KeptAtFirstHit(stored)))
                            stored.LegacyTotalScore = estimate;
                    });
                    done++;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception e)
                {
                    Logger.Log($"Couldn't estimate ScoreV1 for {id}: {e.Message}");
                }
            }

            Logger.Log($"Estimated osu!stable ScoreV1 for {done} of {ids.Count} local play(s).");
        }

        private static bool isRelax(ScoreInfo s) => s.Mods.Any(m => m is ModRelax || m.Acronym == "AP");

        /// <summary>
        /// The first estimates (v2026.1218.2) gave Relax and Autopilot plays no combo score: each still holding one is estimated again, once.
        /// A play's own ScoreV1 (kept as it was played) isn't that, so stays.
        /// </summary>
        private void redoRelax()
        {
            if (config.Get<bool>(OsuSetting.StableScoreV1RelaxRedone))
                return;

            List<Guid> ids = realm.Run(r => r.All<ScoreInfo>()
                                              .Where(s => !s.IsLegacyScore && s.LegacyTotalScore != null && !s.DeletePending && s.BeatmapInfo != null)
                                              .AsEnumerable()
                                              .Where(s => s.Ruleset.OnlineID == 0 && isRelax(s) && !s.Mods.Any(m => m is ModScoreV2))
                                              .Select(s => s.ID)
                                              .ToList());

            int redone = 0;

            foreach (var id in ids)
            {
                if (scoringMode.Value != ScoringMode.ScoreV1)
                    return;

                while (localUserPlayInfo?.PlayingState.Value is LocalUserPlayingState.Playing or LocalUserPlayingState.Break
                       || highPerformanceSessionManager?.IsSessionActive == true)
                    Thread.Sleep(5000);

                try
                {
                    var score = realm.Run(r => r.Find<ScoreInfo>(id)?.Detach());
                    if (score?.LegacyTotalScore == null)
                        continue;

                    var working = beatmaps.GetWorkingBeatmap(score.BeatmapInfo);
                    var ruleset = score.Ruleset.CreateInstance();
                    long? first = ruleset.GetStableScoreV1Estimate(score, working, relaxWithoutCombo: true);
                    if (first != score.LegacyTotalScore)
                        continue;

                    long? estimate = ruleset.GetStableScoreV1Estimate(score, working);
                    if (estimate is not > 0)
                        continue;

                    realm.Write(r =>
                    {
                        var stored = r.Find<ScoreInfo>(id);
                        if (stored != null && stored.LegacyTotalScore == first)
                            stored.LegacyTotalScore = estimate;
                    });
                    redone++;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception e)
                {
                    Logger.Log($"Couldn't estimate ScoreV1 again for {id}: {e.Message}");
                }
            }

            if (ids.Count > 0)
                Logger.Log($"Estimated osu!stable ScoreV1 again for {redone} Relax/Autopilot local play(s).");

            config.SetValue(OsuSetting.StableScoreV1RelaxRedone, true);
        }

        /// <summary>
        /// From v2026.1218.2 until the HUD's pp counters stopped taking it over, a play's own ScoreV1 could stop following the play once a
        /// counter filled in a score of its own: kept at its first hit's, or at the hit where the counter's attributes came in. Each local play
        /// since then whose stable score is under half its estimate is estimated again, once (the replay scan in settings makes it exact).
        /// </summary>
        private void redoStuck()
        {
            if (config.Get<bool>(OsuSetting.StableScoreV1StuckRedone))
                return;

            var since = new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero);

            List<Guid> ids = realm.Run(r => r.All<ScoreInfo>()
                                              .Where(s => !s.IsLegacyScore && s.LegacyTotalScore != null && !s.DeletePending && s.BeatmapInfo != null && s.Date >= since)
                                              .AsEnumerable()
                                              .Where(s => s.Ruleset.OnlineID == 0 && !s.Mods.Any(m => m is ModScoreV2))
                                              .Select(s => s.ID)
                                              .ToList());

            int redone = 0;

            foreach (var id in ids)
            {
                if (scoringMode.Value != ScoringMode.ScoreV1)
                    return;

                while (localUserPlayInfo?.PlayingState.Value is LocalUserPlayingState.Playing or LocalUserPlayingState.Break
                       || highPerformanceSessionManager?.IsSessionActive == true)
                    Thread.Sleep(5000);

                try
                {
                    var score = realm.Run(r => r.Find<ScoreInfo>(id)?.Detach());
                    if (score?.LegacyTotalScore is not long stuck)
                        continue;

                    long? estimate = score.Ruleset.CreateInstance().GetStableScoreV1Estimate(score, beatmaps.GetWorkingBeatmap(score.BeatmapInfo));
                    if (estimate is not > 0 || stuck * 2 >= estimate)
                        continue;

                    realm.Write(r =>
                    {
                        var stored = r.Find<ScoreInfo>(id);
                        if (stored != null && stored.LegacyTotalScore == stuck)
                            stored.LegacyTotalScore = estimate;
                    });
                    redone++;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception e)
                {
                    Logger.Log($"Couldn't estimate ScoreV1 again for {id}: {e.Message}");
                }
            }

            if (redone > 0)
                Logger.Log($"Estimated osu!stable ScoreV1 again for {redone} local play(s) whose own had stopped partway.");

            config.SetValue(OsuSetting.StableScoreV1StuckRedone, true);
        }
    }
}
