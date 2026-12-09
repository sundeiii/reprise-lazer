// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ManagedBass;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.SongSwap;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Tests.NonVisual
{
    /// <summary>
    /// Reprise: song swap's placement (the song's best part on the map's, moved by whole bars, looped when short) and its beats in the rendered
    /// audio, measured to the sample on click tracks.
    /// </summary>
    [TestFixture]
    public class SongSwapBeatTest
    {
        private static Beatmap map(double timingAt, double beatLength, params double[] objects)
        {
            var beatmap = new Beatmap();
            beatmap.ControlPointInfo.Add(timingAt, new TimingControlPoint { BeatLength = beatLength });
            foreach (double t in objects)
                beatmap.HitObjects.Add(new HitCircle { StartTime = t });
            return beatmap;
        }

        private static Beatmap withKiai(Beatmap beatmap, double from, double to)
        {
            beatmap.ControlPointInfo.Add(from, new EffectControlPoint { KiaiMode = true });
            beatmap.ControlPointInfo.Add(to, new EffectControlPoint { KiaiMode = false });
            return beatmap;
        }

        private static double placedAt(SongSwapTiming.Plan plan, double songTime)
        {
            var section = plan.Sections.First(s => songTime >= s.SongStart - 0.001 && songTime <= s.SongEnd + 0.001);
            return section.MapStart + (songTime - section.SongStart) / section.Stretch;
        }

        [Test]
        public void TestKiaiOnKiai()
        {
            // 120 BPM both. The map's chorus is at 30s, the song's at 50s: its chorus lands on the map's, not its first note on the map's.
            var target = withKiai(map(0, 500, 2000, 90000), 30000, 45000);
            var song = withKiai(map(0, 500, 1000, 170000), 50000, 70000);

            var plan = SongSwapTiming.Create(target, song, 180000);

            Assert.That(plan.By, Is.EqualTo(SongSwapTiming.Anchor.Kiai));
            Assert.That(placedAt(plan, 50000), Is.EqualTo(30000).Within(0.01));
            Assert.That(plan.Loops, Is.Zero);
        }

        [Test]
        public void TestShortKiaiFlashesSkipped()
        {
            // A one-beat kiai flash at 10s isn't the chorus; the long kiai at 30s is.
            var target = withKiai(withKiai(map(0, 500, 2000, 90000), 10000, 10500), 30000, 45000);
            Assert.That(SongSwapTiming.KiaiTime(target), Is.EqualTo(30000));
        }

        [Test]
        public void TestPreviewPointsWhenNoKiai()
        {
            var target = map(0, 500, 2000, 90000);
            target.Metadata.PreviewTime = 40000;
            var song = map(0, 500, 1000, 170000);
            song.Metadata.PreviewTime = 60000;

            var plan = SongSwapTiming.Create(target, song, 180000);

            Assert.That(plan.By, Is.EqualTo(SongSwapTiming.Anchor.Preview));
            Assert.That(placedAt(plan, 60000), Is.EqualTo(40000).Within(0.01));
        }

        [Test]
        public void TestSongsKiaiOnTheMapsPreviewWhenOnlyItHasOne()
        {
            // The map has no kiai, its preview point on its chorus; the song's preview point is 3 beats before its chorus (its kiai). The song's
            // chorus goes on the map's preview point (lining up the preview points left it a bar off).
            var target = map(0, 500, 2000, 90000);
            target.Metadata.PreviewTime = 40000;
            var song = withKiai(map(0, 500, 1000, 170000), 62000, 80000);
            song.Metadata.PreviewTime = 60500;

            var plan = SongSwapTiming.Create(target, song, 180000);

            Assert.That(plan.By, Is.EqualTo(SongSwapTiming.Anchor.Preview));
            Assert.That(placedAt(plan, 62000), Is.EqualTo(40000).Within(0.01));
        }

        [Test]
        public void TestSongsKiaiOnTheBarAfterTheMapsPreviewPoint()
        {
            // The map has no kiai, its preview point 2 1/4 beats before its chorus (Mahiru Shiina's Ano Band TV Size): the song's chorus (its
            // kiai) goes on the bar after it, not the nearer bar before it (the whole song a bar early).
            var target = map(0, 500, 2000, 90000);
            target.Metadata.PreviewTime = 38875;
            var song = withKiai(map(0, 500, 1000, 170000), 62000, 80000);

            var plan = SongSwapTiming.Create(target, song, 180000);

            Assert.That(plan.By, Is.EqualTo(SongSwapTiming.Anchor.Preview));
            Assert.That(placedAt(plan, 62000), Is.EqualTo(40000).Within(0.01));
        }

        [Test]
        public void TestOddBarKeepsBarsOnBarsBothSides()
        {
            // 120 BPM both. The map's bars start again 2 beats off at 61s (a 2/4 bar from 60s, as snow storm -euphoria-'s before its last
            // chorus); the song's chorus (80s) goes on it. Before it, the song's bars are on the map's old bar lines (not half a bar off), and at
            // the odd bar it jumps 2 beats on, its lead-in into the chorus (79-80s) played in the map's short bar.
            var target = map(0, 500, 2000, 100000);
            target.ControlPointInfo.Add(60000, new TimingControlPoint { BeatLength = 500, TimeSignature = new TimeSignature(2) });
            target.ControlPointInfo.Add(61000, new TimingControlPoint { BeatLength = 500 });
            target.Metadata.PreviewTime = 61000;
            var song = withKiai(map(0, 500, 1000, 170000), 80000, 100000);

            var plan = SongSwapTiming.Create(target, song, 180000);

            Assert.That(placedAt(plan, 80000), Is.EqualTo(61000).Within(0.01), "its chorus on the map's");
            Assert.That(placedAt(plan, 40000), Is.EqualTo(22000).Within(0.01), "its bars on the map's bars before the odd bar");
            var seam = plan.Sections.Single(s => s.Seam);
            Assert.That(seam.MapStart, Is.EqualTo(60000).Within(0.01));
            Assert.That(seam.SongStart, Is.EqualTo(79000).Within(0.01));
        }

        [Test]
        public void TestShortOddBarRunNotFollowed()
        {
            // Bars off for only 4 of the map's beats before its end: notation, not where its music's bars move. No jump.
            var target = map(0, 500, 2000, 100000);
            target.ControlPointInfo.Add(98000, new TimingControlPoint { BeatLength = 500 });
            target.ControlPointInfo.Add(99000, new TimingControlPoint { BeatLength = 500 });
            target.Metadata.PreviewTime = 40000;
            var song = withKiai(map(0, 500, 1000, 170000), 80000, 100000);

            var plan = SongSwapTiming.Create(target, song, 180000);

            Assert.That(plan.Sections.Any(s => s.Seam), Is.False);
            Assert.That(placedAt(plan, 80000), Is.EqualTo(40000).Within(0.01));
        }

        [Test]
        public void TestExactFirstNotesBeatAMovedKiai()
        {
            // The song's chorus on the map's would start the song after the map's first note, so it'd have to be moved anyway; its first
            // note on the map's fits as it is, so that's used.
            var target = withKiai(map(0, 500, 2000, 90000), 60000, 75000);
            var song = withKiai(map(0, 500, 4000, 170000), 10000, 30000);

            var plan = SongSwapTiming.Create(target, song, 180000);

            Assert.That(plan.By, Is.EqualTo(SongSwapTiming.Anchor.FirstNotes));
            Assert.That(placedAt(plan, 4000), Is.EqualTo(2000).Within(0.01));
        }

        [TestCase(40750, 60250, 40000)]   // both a beat and a half into a bar: the song's bar from 60000 on the map's from 40000
        [TestCase(40250, 61750, 40000)]   // the song's preview 3.5 beats in (its next bar, 62000, nearer), the map's 0.5: still bar on bar
        [TestCase(41750, 60250, 42000)]   // the map's 3.5 beats in: the song's bar on the map's next
        public void TestPreviewPointsMidBarKeepBarsOnBars(int mapPreview, int songPreview, double songBarOnMap)
        {
            // 120 BPM, 4/4 from 0 in both: bars every 2000ms. Mid-bar preview points lined up by the beat alone left the song's bars a beat off
            // the map's (on the beat, yet off).
            var target = map(0, 500, 2000, 90000);
            target.Metadata.PreviewTime = mapPreview;
            var song = map(0, 500, 1000, 170000);
            song.Metadata.PreviewTime = songPreview;

            var plan = SongSwapTiming.Create(target, song, 180000);
            double songBar = Math.Round(songPreview / 2000.0) * 2000;

            Assert.That(plan.By, Is.EqualTo(SongSwapTiming.Anchor.Preview));
            Assert.That(placedAt(plan, songBar), Is.EqualTo(songBarOnMap).Within(0.01));
        }

        [Test]
        public void TestFirstNotesOffBarsKeepBarsOnBars()
        {
            // The song's first note a pickup (beat 3 of its bar), the map's on a downbeat: the song's bars go on the map's, not its first note.
            var target = map(0, 500, 2000, 170000);
            var song = map(0, 500, 1000, 175000);

            var plan = SongSwapTiming.Create(target, song, 180000);

            Assert.That((placedAt(plan, 2000) % 2000 + 2000) % 2000, Is.EqualTo(0).Within(0.01));
        }

        [Test]
        public void TestMovedByWholeBarsToCover()
        {
            // A 95s song whose first note (8s) on the map's (2s) would end it before the map does: moved later by a whole bar (2s at
            // 120 BPM in 4/4), keeping its phrases on the map's bars, rather than by the 1s that would just about cover it.
            var target = map(0, 500, 2000, 90000);
            var song = map(0, 500, 8000, 94000);

            var plan = SongSwapTiming.Create(target, song, 95000);

            Assert.That(placedAt(plan, 8000) - 2000, Is.EqualTo(2000).Within(0.01));
            Assert.That(plan.Start, Is.LessThanOrEqualTo(2000));
            Assert.That(plan.End, Is.GreaterThanOrEqualTo(90000));
        }

        [Test]
        public void TestLongSongEndsWithItsOwnEnding()
        {
            // A full song (choruses 20-30s and 80-90s, its ending from 90s to its last note at 100s, its audio to 105s) on a 50s map (a TV size):
            // after its first chorus it carries on by whole phrases (4 bars, 8s) to where its ending's final hit lands nearest the map's last
            // note, and its ending's played from there (not faded out partway through its next verse).
            var target = map(0, 500, 2000, 50000);
            var song = withKiai(withKiai(map(0, 500, 2000, 100000), 20000, 30000), 80000, 90000);

            var plan = SongSwapTiming.Create(target, song, 105000);
            var seam = plan.Sections.Single(s => s.Seam);

            Assert.That(seam.SongStart, Is.EqualTo(90000).Within(0.01));
            Assert.That(seam.MapStart, Is.EqualTo(38000).Within(0.01));
            Assert.That(plan.Sections.Where(s => s.MapStart < seam.MapStart).Max(s => s.SongEnd), Is.EqualTo(38000).Within(0.01));
            Assert.That(placedAt(plan, 100000), Is.EqualTo(48000).Within(0.01));
            Assert.That(plan.End, Is.GreaterThanOrEqualTo(50000));
        }

        [Test]
        public void TestLongSongJumpsToItsLastChorusWhereTheMapDoes()
        {
            // A TV size that goes from the song's first chorus to its last (Ano Band's): choruses 20-30s, 46-56s and 66-76s, its final hit
            // at 76s ending its last chorus, on a map whose last note (50s) is the first chorus's end plus the song's last 20s exactly. After
            // the first chorus it goes to the end of the second, not on through its second verse to a moment of its ending.
            var target = map(0, 500, 2000, 50000);
            var song = withKiai(withKiai(withKiai(map(0, 500, 2000, 76000), 20000, 30000), 46000, 56000), 66000, 76000);

            var plan = SongSwapTiming.Create(target, song, 80000);
            var seam = plan.Sections.Single(s => s.Seam);

            Assert.That(seam.SongStart, Is.EqualTo(56000).Within(0.01));
            Assert.That(seam.MapStart, Is.EqualTo(30000).Within(0.01));
            Assert.That(placedAt(plan, 76000), Is.EqualTo(50000).Within(0.01));
        }

        [Test]
        public void TestLongSongNearItsEndNotCut()
        {
            // The map's over during the song's last chorus anyway: played straight through.
            var target = map(0, 500, 2000, 85000);
            var song = withKiai(withKiai(map(0, 500, 2000, 100000), 20000, 30000), 80000, 90000);

            Assert.That(SongSwapTiming.Create(target, song, 105000).Sections.Any(s => s.Seam), Is.False);
        }

        [Test]
        public void TestShortSongLoopedOnBars()
        {
            // A 40s song for a 90s map: looped on whole bars from its first note's bar, its last pass played out to its end.
            var target = map(0, 500, 2000, 90000);
            var song = map(0, 500, 2000, 38000);

            Assert.Throws<InvalidOperationException>(() => SongSwapTiming.Create(target, song, 40000));

            var plan = SongSwapTiming.Create(target, song, 40000, loop: true);

            Assert.That(plan.Loops, Is.GreaterThan(0));
            Assert.That(plan.Start, Is.LessThanOrEqualTo(2000));
            Assert.That(plan.End, Is.GreaterThanOrEqualTo(90000 + SongSwapping.TAIL));
            Assert.That(plan.Sections[^1].SongEnd, Is.EqualTo(40000).Within(0.01), "the last pass plays to the song's end");

            var seams = plan.Sections.Where(s => s.Seam).ToList();
            Assert.That(seams.Count, Is.EqualTo(plan.Loops + 1));

            foreach (var seam in seams)
            {
                Assert.That(seam.SongStart % 2000, Is.EqualTo(0).Within(0.01), "loops start on a bar");
                Assert.That(seam.MapStart % 500, Is.EqualTo(0).Within(0.01), "and land on the map's beat");
                Assert.That(seam.Join, Is.EqualTo(SongSwapTiming.SEAM_JOIN));
            }

            // Each pass picks up exactly where the previous one ended on the map.
            for (int i = 1; i < plan.Sections.Count; i++)
                Assert.That(plan.Sections[i].MapStart, Is.EqualTo(plan.Sections[i - 1].MapEnd).Within(0.01));
        }

        [Test]
        public void TestLoopedFromTheChorus()
        {
            var target = map(0, 500, 2000, 120000);
            var song = withKiai(map(0, 500, 2000, 58000), 20000, 40000);

            var plan = SongSwapTiming.Create(target, song, 60000, loop: true);

            Assert.That(plan.Sections.Where(s => s.Seam).All(s => Math.Abs(s.SongStart - 20000) < 0.01), Is.True);
        }

        [TestCase(130, 156, true)]
        [TestCase(180, 175, true)]
        [TestCase(170, 140, true)]
        [TestCase(200, 100, true)]
        [TestCase(170, 140, false)]
        [TestCase(150, 210, false)]
        public void TestRenderedBeatsLandOnTheMap(double songBpm, double mapBpm, bool keepPitch)
        {
            initBass();

            var errors = renderClicks(songBpm, mapBpm, songSeconds: 120, keepPitch, loop: false);

            Assert.That(errors.Count, Is.GreaterThan(50));
            Assert.That(Math.Abs(errors.Average()), Is.LessThan(1.5), "on average, on the beat (not early or late)");
            Assert.That(errors.Max(Math.Abs), Is.LessThan(5), "and each beat within a few milliseconds");
            Assert.That(errors.Take(10).Average() - errors.TakeLast(10).Average(), Is.EqualTo(0).Within(2), "without drifting");
        }

        [Test]
        public void TestLoopedBeatsLandOnTheMap()
        {
            initBass();

            var errors = renderClicks(130, 156, songSeconds: 20, keepPitch: true, loop: true);

            Assert.That(errors.Count, Is.GreaterThan(100), "the whole minute is covered");
            Assert.That(Math.Abs(errors.Average()), Is.LessThan(1.5));
            Assert.That(errors.Max(Math.Abs), Is.LessThan(5));
        }

        [Test]
        public void TestPreviewWindowAndTicks()
        {
            initBass();

            byte[] song = clicks(60, new List<double>());
            var target = map(0, 500, 1000, 50000);
            var plan = SongSwapTiming.Create(target, map(0, 500, 1000, 55000), SongSwapping.LengthOf(song));

            byte[] preview = SongSwapping.Render(song, plan, 50000, new SongSwapRenderOptions(From: 20000, To: 30000, Ticks: new[] { 25000.0 }));

            Assert.That(durationMs(preview), Is.EqualTo(10000).Within(5));
            Assert.That(onsets(preview).Select(o => o + 20000), Is.EqualTo(new[] { 25000.0 }).Within(1), "a tick on the map's note");
        }

        [TestCase(12)]
        [TestCase(-18)]
        [TestCase(35)]
        public void TestBeatFeelMeasured(double late)
        {
            initBass();

            // Clicks every beat of a 150 BPM map, and the same 'late' ms after the timing points (as a mapper's offset might leave them).
            // Only the difference between two measurements is used (to match one song's feel to another's), so that's what's checked.
            var grid = map(500, 400, 500, 60000);
            byte[] clicksAt(double shift) => clicks(62, Enumerable.Range(0, 200).Select(i => 500 + shift + i * 400.0).Where(t => t > 0 && t < 61900).ToList());

            var onTime = SongSwapAnalysis.Measure(SongSwapAnalysis.OnsetStrength(clicksAt(0)), 0, grid, 500, 60000);
            var shifted = SongSwapAnalysis.Measure(SongSwapAnalysis.OnsetStrength(clicksAt(late)), 0, grid, 500, 60000);

            Assert.That(onTime.Trusted && shifted.Trusted, Is.True);
            Assert.That(shifted.Lag - onTime.Lag, Is.EqualTo(late).Within(0.5));

            // Measured on a window (a preview's), its strength starting 20s into the map: within a millisecond (a shorter excerpt reads a
            // little differently; nobody feels a millisecond).
            byte[] window = SongSwapping.Render(clicksAt(late), new SongSwapTiming.Plan(new[] { new SongSwapTiming.Section(0, 62000, 0, 1) }), 60000,
                new SongSwapRenderOptions(From: 20000, To: 40000));
            var part = SongSwapAnalysis.Measure(SongSwapAnalysis.OnsetStrength(window), 20000, grid, 20000, 40000);
            Assert.That(part.Lag - onTime.Lag, Is.EqualTo(late).Within(1));
        }

        [Test]
        public void TestFeelMatchedSectionBySection()
        {
            initBass();

            // A 120 BPM map whose own song is right on its beats, and a song at the same tempo whose mapper put the music 8ms after their first
            // timing point and, after resetting the beat at 60s, 6ms before it.
            var target = map(0, 500, 1000, 118000);
            byte[] own = clicks(122, Enumerable.Range(0, 240).Select(i => i * 500.0).ToList());
            var song = map(0, 500, 1000, 118000);
            song.ControlPointInfo.Add(60000, new TimingControlPoint { BeatLength = 500 });
            byte[] songAudio = clicks(122, Enumerable.Range(0, 240).Select(i => i * 500.0 + (i < 120 ? 8 : -6)).Where(t => t > 0).ToList());

            var plan = SongSwapTiming.Create(target, song, SongSwapping.LengthOf(songAudio));
            Assert.That(plan.Sections.Count, Is.GreaterThanOrEqualTo(2), "kept apart at the song's own timing point");

            byte[] first = SongSwapping.Render(songAudio, plan, 118000);
            var matched = SongSwapAnalysis.MatchFeel(plan, target, SongSwapAnalysis.OnsetStrength(own), SongSwapAnalysis.OnsetStrength(first), 0, out _);
            byte[] rendered = SongSwapping.Render(songAudio, matched, 118000);

            var ownPhase = SongSwapAnalysis.Measure(SongSwapAnalysis.OnsetStrength(own), 0, target, 1000, 118000);
            var strength = SongSwapAnalysis.OnsetStrength(rendered);
            var before = SongSwapAnalysis.Measure(strength, 0, target, 2000, 58000);
            var after = SongSwapAnalysis.Measure(strength, 0, target, 62000, 117000);

            Assert.That(before.Lag - ownPhase.Lag, Is.EqualTo(0).Within(1.5), "its first part on the map's beats as the map's own song is");
            Assert.That(after.Lag - ownPhase.Lag, Is.EqualTo(0).Within(1.5), "and its second, moved by its own amount");
        }

        [Test]
        public void TestNoSilenceWhereAPartMovesLater()
        {
            initBass();

            // The second section moved 20ms later than where the first ends: the first plays on until it takes over.
            byte[] tone = clicks(25, new List<double>());
            for (int i = 44; i + 1 < tone.Length; i += 2)
                BitConverter.GetBytes((short)(Math.Sin(2 * Math.PI * 440 * ((i - 44) / 4) / 44100.0) * 12000)).CopyTo(tone, i);

            var plan = new SongSwapTiming.Plan(new[]
            {
                new SongSwapTiming.Section(0, 10000, 0, 1),
                new SongSwapTiming.Section(10000, 20000, 10020, 1, SongSwapTiming.TEMPO_JOIN),
            });
            byte[] rendered = SongSwapping.Render(tone, plan, 19000);

            for (double ms = 9900; ms < 10200; ms += 2)
                Assert.That(peakBetween(rendered, ms, ms + 3), Is.GreaterThan(3000), $"sound at {ms}ms");
        }

        private static int peakBetween(byte[] wave, double fromMs, double toMs)
        {
            int rate = BitConverter.ToInt32(wave, 24), channels = BitConverter.ToInt16(wave, 22);
            int max = 0;
            for (int f = (int)(fromMs * rate / 1000); f < (int)(toMs * rate / 1000); f++)
                max = Math.Max(max, Math.Abs((int)BitConverter.ToInt16(wave, 44 + f * channels * 2)));
            return max;
        }

        [TestCase(1.005, true, false)]
        [TestCase(0.991, true, false)]
        [TestCase(1.02, true, true)]
        [TestCase(0.8, true, true)]
        [TestCase(1.02, false, false)]
        public void TestSmallSpeedChangesResampled(double stretch, bool keepPitch, bool stretched) =>
            Assert.That(SongSwapAudio.TimeStretched(stretch, keepPitch), Is.EqualTo(stretched));

        [Test]
        public void TestMainBpmByNotes()
        {
            // A long 90 BPM intro with two notes, then a shorter 180 BPM part with most of the notes: the main BPM's 180 (as SongSwapper
            // picks it), though the intro lasts longer.
            var beatmap = map(0, 60000 / 90.0, 1000, 2000);
            beatmap.ControlPointInfo.Add(100000, new TimingControlPoint { BeatLength = 60000 / 180.0 });
            foreach (int i in Enumerable.Range(0, 100))
                beatmap.HitObjects.Add(new HitCircle { StartTime = 100000 + i * 500 });

            Assert.That(60000 / SongSwapTiming.MainBeatLength(beatmap), Is.EqualTo(180).Within(0.001));
            Assert.That(SongSwapTiming.SyncTime(beatmap), Is.EqualTo(100000));
        }

        [Test]
        public void TestSeamlessSectionsJoined()
        {
            var plan = new SongSwapTiming.Plan(new[]
            {
                new SongSwapTiming.Section(0, 10000, 0, 1),
                new SongSwapTiming.Section(10000, 20000, 10000, 1, SongSwapTiming.TEMPO_JOIN),
                new SongSwapTiming.Section(20000, 30000, 20005, 1, SongSwapTiming.TEMPO_JOIN),
                new SongSwapTiming.Section(5000, 15000, 30005, 1, SongSwapTiming.SEAM_JOIN, true),
            });

            var joined = plan.Joined();

            Assert.That(joined.Sections.Count, Is.EqualTo(3), "the first two carry straight on; the moved one and the loop stay apart");
            Assert.That(joined.Sections[0].SongEnd, Is.EqualTo(20000));
            Assert.That(joined.SameAs(plan.Joined()), Is.True);
            Assert.That(joined.SameAs(plan.Shifted(1).Joined()), Is.False);
        }

        [Test]
        public void TestNoBeatNotTrusted()
        {
            initBass();
            Assert.That(SongSwapAnalysis.Measure(SongSwapAnalysis.OnsetStrength(clicks(30, new List<double>())), 0, map(0, 400, 0, 29000), 0, 29000).Trusted, Is.False);
        }

        [Test]
        public void TestPlanShifted()
        {
            var plan = SongSwapTiming.Create(map(0, 500, 1000, 50000), map(0, 500, 1000, 55000), 60000).Shifted(-15);
            Assert.That(placedAt(plan, 1000), Is.EqualTo(985).Within(0.01));
        }

        [Test]
        public void TestLegacySpinnersSkipped()
        {
            // A map as read from its file: legacy objects (song swap reads maps this way), its spinner first.
            const string file = @"osu file format v14

[General]
AudioFilename: audio.mp3

[Difficulty]
SliderMultiplier:1.4
SliderTickRate:1

[TimingPoints]
0,500,4,2,0,60,1,0

[HitObjects]
256,192,100,12,0,1100,0:0:0:0:
256,192,1500,1,0,0:0:0:0:
";
            using var stream = new osu.Game.IO.LineBufferedReader(new MemoryStream(Encoding.UTF8.GetBytes(file)));
            var beatmap = osu.Game.Beatmaps.Formats.Decoder.GetDecoder<Beatmap>(stream).Decode(stream);

            Assert.That(SongSwapping.FirstObjectTime(beatmap), Is.EqualTo(1500));
        }

        private static List<double> renderClicks(double songBpm, double mapBpm, double songSeconds, bool keepPitch, bool loop)
        {
            double songBeat = 60000 / songBpm, mapBeat = 60000 / mapBpm;
            byte[] song = clicks(songSeconds, Enumerable.Range(0, 10000).Select(i => 300 + i * songBeat).Where(t => t < songSeconds * 1000 - 50).ToList());
            var plan = SongSwapTiming.Create(map(1000, mapBeat, 1000, 60000), map(300, songBeat, 300, songSeconds * 1000 - 1000), SongSwapping.LengthOf(song), loop);
            byte[] rendered = SongSwapping.Render(song, plan, 60000, new SongSwapRenderOptions(keepPitch));

            // Clicks on the song's beats (or half beats, for a song at double time) measured against the map's.
            return onsets(rendered).Where(o => o > 950 && o < 60000)
                                   .Select(o => o - (1000 + Math.Round((o - 1000) / mapBeat * 2) / 2 * mapBeat))
                                   .ToList();
        }

        private static void initBass()
        {
            if (!Bass.Init(0) && Bass.LastError != Errors.Already)
                Assert.Ignore($"BASS couldn't start here ({Bass.LastError}).");
        }

        private static List<double> onsets(byte[] wave)
        {
            int rate = BitConverter.ToInt32(wave, 24), channels = BitConverter.ToInt16(wave, 22);
            int frames = (wave.Length - 44) / 2 / channels;
            var result = new List<double>();
            int lastLoud = -rate;

            for (int f = 0; f < frames; f++)
            {
                if (Math.Abs((int)BitConverter.ToInt16(wave, 44 + f * channels * 2)) <= 6000)
                    continue;
                if (f - lastLoud > rate / 20)
                    result.Add(f * 1000.0 / rate);
                lastLoud = f;
            }

            return result;
        }

        private static double durationMs(byte[] wave) => BitConverter.ToInt32(wave, 40) / 2.0 / BitConverter.ToInt16(wave, 22) / BitConverter.ToInt32(wave, 24) * 1000;

        /// <summary>5ms 2kHz clicks (a sharp attack) at the given times, 16-bit stereo 44.1kHz.</summary>
        private static byte[] clicks(double seconds, List<double> at)
        {
            const int rate = 44100;
            int samples = (int)(rate * seconds);
            var data = new short[samples];

            foreach (double t in at)
            {
                int s = (int)Math.Round(t * rate / 1000);
                for (int i = 0; i < rate * 0.005 && s + i < samples; i++)
                    data[s + i] = (short)(Math.Sin(2 * Math.PI * 2000 * i / rate) * 20000 * (1 - i / (rate * 0.005)));
            }

            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + samples * 4);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)2);
            writer.Write(rate);
            writer.Write(rate * 4);
            writer.Write((short)4);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(samples * 4);

            foreach (short v in data)
            {
                writer.Write(v);
                writer.Write(v);
            }

            writer.Flush();
            return stream.ToArray();
        }
    }
}
