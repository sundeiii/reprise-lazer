// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps.ControlPoints;

namespace osu.Game.Beatmaps.SongSwap
{
    /// <summary>
    /// Matches musical beat positions across both timelines without changing the map's timing data: the song's best part on the map's
    /// (their kiai, else their preview points, else their first notes), every beat on the map's beats, through tempo changes on either side,
    /// and, when the song's too short, a bar-aligned part of it looped to the end.
    /// </summary>
    public static class SongSwapTiming
    {
        /// <summary>How long (ms) the crossfade into a loop's seam is; it ends on the seam's downbeat, which is kept sharp.</summary>
        public const double SEAM_JOIN = 60;

        /// <summary>How long (ms) the crossfade between two tempo sections of continuous audio is.</summary>
        public const double TEMPO_JOIN = 10;

        /// <summary>A stretch of the song (ms) played at one speed from a point of the map (ms).</summary>
        /// <param name="Join">How long (ms) before <paramref name="MapStart"/> it fades in over the previous section.</param>
        /// <param name="Seam">Whether it jumps in the song (a loop) rather than carrying on from the previous section.</param>
        public record Section(double SongStart, double SongEnd, double MapStart, double Stretch, double Join = 0, bool Seam = false)
        {
            public double MapEnd => MapStart + (SongEnd - SongStart) / Stretch;
        }

        /// <summary>How the song's lined up on the map.</summary>
        public enum Anchor
        {
            /// <summary>The song's kiai on the map's (its chorus on the map's).</summary>
            Kiai,

            /// <summary>Their preview points (their highlights, as song select plays them).</summary>
            Preview,

            /// <summary>Their first main-tempo notes (as SongSwapper lines songs up).</summary>
            FirstNotes,
        }

        public record Plan(IReadOnlyList<Section> Sections, Anchor By = Anchor.FirstNotes, int Loops = 0)
        {
            public double Start => Sections[0].MapStart;
            public double End => Sections[^1].MapEnd;

            /// <summary>The same plan, all of it later on the map by <paramref name="ms"/> (earlier, if negative).</summary>
            public Plan Shifted(double ms) => this with { Sections = Sections.Select(s => s with { MapStart = s.MapStart + ms }).ToList() };

            /// <summary>
            /// The same plan with sections that carry straight on from each other (the same song, speed and place on the map) made one: it's
            /// rendered as one stream, without a join (a join between two separately stretched streams can be heard).
            /// </summary>
            public Plan Joined()
            {
                var joined = new List<Section>();

                foreach (var section in Sections)
                {
                    if (joined.Count > 0 && !section.Seam
                                         && Math.Abs(section.SongStart - joined[^1].SongEnd) < 1e-6
                                         && Math.Abs(section.Stretch - joined[^1].Stretch) < 1e-9
                                         && Math.Abs(section.MapStart - joined[^1].MapEnd) < 1e-6)
                        joined[^1] = joined[^1] with { SongEnd = section.SongEnd };
                    else
                        joined.Add(section);
                }

                return this with { Sections = joined };
            }

            /// <summary>Whether another plan places the song the same way.</summary>
            public bool SameAs(Plan other) =>
                Sections.Count == other.Sections.Count
                && Sections.Zip(other.Sections).All(p => Math.Abs(p.First.MapStart - p.Second.MapStart) < 1e-6
                                                         && Math.Abs(p.First.SongStart - p.Second.SongStart) < 1e-6
                                                         && Math.Abs(p.First.SongEnd - p.Second.SongEnd) < 1e-6);
        }

        /// <summary>
        /// A map's main beat length: the one most of its notes are played at (as SongSwapper picks it; the faster on a tie), so a long intro
        /// or outro with few notes doesn't count for more than where the map's actually played.
        /// </summary>
        public static double MainBeatLength(IBeatmap beatmap)
        {
            var mostNotes = beatmap.HitObjects.Where(h => !SongSwapping.IsSpinner(h))
                                   .GroupBy(h => Math.Round(beatmap.ControlPointInfo.TimingPointAt(h.StartTime).BeatLength, 3))
                                   .Where(g => g.Key > 0)
                                   .OrderByDescending(g => g.Count())
                                   .ThenBy(g => g.Key)
                                   .FirstOrDefault();

            return mostNotes != null ? beatmap.ControlPointInfo.TimingPointAt(mostNotes.First().StartTime).BeatLength : beatmap.GetMostCommonBeatLength();
        }

        /// <summary>The first playable note in the main BPM section, falling back to the first non-spinner.</summary>
        public static double SyncTime(IBeatmap beatmap)
        {
            double mainBeatLength = MainBeatLength(beatmap);
            return beatmap.HitObjects.FirstOrDefault(h => !SongSwapping.IsSpinner(h)
                                                        && Math.Abs(beatmap.ControlPointInfo.TimingPointAt(h.StartTime).BeatLength - mainBeatLength) < 0.01)?.StartTime
                   ?? SongSwapping.FirstObjectTime(beatmap);
        }

        /// <summary>When a map's chorus starts: its first kiai of at least 5 seconds (else its first kiai), if it has one.</summary>
        public static double? KiaiTime(IBeatmap beatmap)
        {
            var effects = beatmap.ControlPointInfo.EffectPoints;
            double? first = null;

            for (int i = 0; i < effects.Count; i++)
            {
                if (!effects[i].KiaiMode || (i > 0 && effects[i - 1].KiaiMode))
                    continue;

                double start = effects[i].Time;
                double end = effects.Skip(i + 1).FirstOrDefault(e => !e.KiaiMode)?.Time ?? double.PositiveInfinity;
                first ??= start;
                if (end - start >= 5000)
                    return start;
            }

            return first;
        }

        /// <summary>A map's preview point, if it has one.</summary>
        public static double? PreviewTime(IBeatmap beatmap) => beatmap.Metadata.PreviewTime > 0 ? beatmap.Metadata.PreviewTime : null;

        /// <summary>The moment of the map its best part's heard from (for previews): its kiai, else its preview point, else its first note.</summary>
        public static double HighlightTime(IBeatmap beatmap) => KiaiTime(beatmap) ?? PreviewTime(beatmap) ?? SyncTime(beatmap);

        /// <summary>
        /// Plans the song on the map. Pulse interpretation is chosen once, so a tempo change cannot unexpectedly flip a song between
        /// half and double time.
        /// </summary>
        /// <param name="loop">Whether a song too short for the map may be looped (else it's refused).</param>
        /// <exception cref="InvalidOperationException">The song can't cover the map (and isn't to be looped), or needs an unsupported speed.</exception>
        public static Plan Create(IBeatmap map, IBeatmap song, double songLength, bool loop = false)
        {
            if (!double.IsFinite(songLength) || songLength <= 0)
                throw new ArgumentOutOfRangeException(nameof(songLength));

            var target = new BeatTimeline(SteadyTimingPoints(map.ControlPointInfo.TimingPoints));
            var source = new BeatTimeline(SteadyTimingPoints(song.ControlPointInfo.TimingPoints));
            var fit = SongSwapping.Fit(60000 / MainBeatLength(map), 60000 / MainBeatLength(song))
                      ?? throw new InvalidOperationException("The song has unsupported timing data.");
            double factor = fit.Factor;
            double playStart = map.HitObjects.Count == 0 ? 0 : map.HitObjects.Min(h => h.StartTime);
            double playEnd = Math.Max(playStart + 1, SongSwapping.EndTime(map));

            double sourceFirst = source.BeatAt(0);
            double sourceLast = source.BeatAt(songLength);

            // Offsets (map beat = factor * song beat + offset) that start the song by the map's first note / last it to the map's end.
            double latest = target.BeatAt(playStart) - factor * sourceFirst;
            double earliest = target.BeatAt(playEnd) - factor * sourceLast;

            // A bar of the map (its meter where it's lined up), for moving the song without breaking its phrases.
            double bar = Math.Max(1, map.ControlPointInfo.TimingPointAt(SyncTime(map)).TimeSignature.Numerator);

            // Each with the map beat (a downbeat) it's lined up on.
            var anchors = new List<(Anchor by, double offset, double mapBeat)>();
            addAnchor(Anchor.Kiai, KiaiTime(map), KiaiTime(song));
            // Each one's best part: its kiai, else its preview point. A kiai starts exactly on its chorus, a preview point only roughly where
            // its mapper liked (a bootleg's 3 beats before its chorus, the map's on its own), so where only one has a kiai, its kiai's start is
            // lined up with the other's preview point rather than the two preview points (which left a song a bar off the map's).
            // A preview point sits on its chorus or a little before it (Mahiru Shiina's Ano Band TV Size: 2 1/4 beats), never after it, so
            // that kiai goes on the bar at or after the preview point, not the nearest bar (the one before, there: the song a bar early).
            addAnchor(Anchor.Preview, KiaiTime(map) ?? PreviewTime(map), KiaiTime(song) ?? PreviewTime(song),
                mapLoose: KiaiTime(map) == null && KiaiTime(song) != null, songLoose: KiaiTime(song) == null && KiaiTime(map) != null);
            addAnchor(Anchor.FirstNotes, SyncTime(map), SyncTime(song));

            Anchor by;
            double offset;
            // Where on the map the song's bars are lined up with the map's (null: only by beats, not bars).
            double? alignedAt = null;
            bool looping = false;
            int exact = anchors.FindIndex(a => fits(a.offset));

            if (exact >= 0)
                (by, offset, alignedAt) = anchors[exact];
            else if (earliest <= latest + 1e-7)
            {
                // Long enough, but not where it'd be best: moved by whole bars (its phrases kept on the map's), else whole beats, else as
                // little as covering the map takes (a tight fit can need a fractional offset).
                var shifted = anchors.Select(a => (a.by, preferred: a.offset, offset: shiftedIntoRange(a.offset, bar), a.mapBeat))
                                     .Where(a => a.offset != null)
                                     .OrderBy(a => Math.Abs(a.offset!.Value - a.preferred))
                                     .ThenBy(a => a.by)
                                     .ToList();

                if (shifted.Count > 0)
                    (by, offset, alignedAt) = (shifted[0].by, shifted[0].offset!.Value, shifted[0].mapBeat);
                else
                {
                    by = anchors[0].by;
                    double firstBeat = Math.Ceiling(earliest - 1e-7);
                    double lastBeat = Math.Floor(latest + 1e-7);
                    offset = firstBeat <= lastBeat ? Math.Clamp(anchors[0].offset, firstBeat, lastBeat) : Math.Clamp(anchors[0].offset, earliest, Math.Max(earliest, latest));
                }
            }
            else
            {
                if (!loop)
                    throw new InvalidOperationException("The replacement song is too short after matching the map's tempo. Pick a longer song, or turn on looping.");

                // Its best part where it's best; only moved (by whole bars) if it'd start after the map's first note. The end's looped.
                (by, offset, alignedAt) = anchors[0];
                if (offset > latest + 1e-7)
                    offset -= Math.Ceiling((offset - latest - 1e-7) / bar) * bar;
                looping = true;
            }

            var pieces = new List<(double from, double to, double mapBeat, bool seam)>();
            int loops = 0;

            if (!looping)
            {
                // A song much longer than the map (a full song on a TV size): after the chorus heard last on the map, its own ending, so it
                // finishes with the map rather than being faded out partway through its next verse.
                var ending = endingJump(map, song, source, sourceLast, factor, offset, target, playStart, playEnd, bar);

                if (ending is var (cut, outro))
                {
                    pieces.Add((sourceFirst, cut, factor * sourceFirst + offset, false));
                    pieces.Add((outro, sourceLast, factor * cut + offset, true));
                }
                else
                    pieces.Add((sourceFirst, sourceLast, factor * sourceFirst + offset, false));
            }
            else
            {
                var (loopStart, loopEnd) = loopRange(song, source, songLength);
                pieces.Add((sourceFirst, loopEnd, factor * sourceFirst + offset, false));

                // Looped until a last pass, played out to the song's own ending, carries past the map's end.
                double outro = playEnd + SongSwapping.TAIL;

                while (true)
                {
                    double at = pieces[^1].mapBeat + factor * (pieces[^1].to - pieces[^1].from);

                    if (target.TimeAt(at + factor * (sourceLast - loopStart)) >= outro || loops >= 500)
                    {
                        pieces.Add((loopStart, sourceLast, at, true));
                        break;
                    }

                    pieces.Add((loopStart, loopEnd, at, true));
                    loops++;
                }
            }

            if (alignedAt != null)
                pieces = withOddBars(pieces, alignedAt.Value);

            var sections = new List<Section>();
            foreach (var piece in pieces)
                addPiece(piece.from, piece.to, piece.mapBeat, piece.seam);

            return new Plan(sections, by, loops);

            void addAnchor(Anchor anchor, double? mapTime, double? songTime, bool mapLoose = false, bool songLoose = false)
            {
                if (mapTime == null || songTime == null)
                    return;

                // The song's downbeat by its anchor on one of the map's, which also aligns the pulse where the anchors sit between beats.
                // Anchors (preview points especially) often sit mid-bar, and lining up their beats alone left a song's every bar a beat or two
                // off the map's (its choruses landing on the map's 4th beat: on the beat, yet off). The nearest downbeat, or for a preview
                // point lined up with a kiai (loose), the one at or after it.
                double songBeat = source.BeatAt(Math.Clamp(songTime.Value, 0, songLength));
                double songPhase = barPhase(song, source, songBeat, out double songBar);
                double songDownbeat = songBeat + toDownbeat(songPhase, songBar, songLoose);

                double at = target.BeatAt(mapTime.Value) + factor * (songDownbeat - songBeat);
                double mapPhase = barPhase(map, target, at, out double mapBar);
                double mapDownbeat = at + toDownbeat(mapPhase, mapBar, mapLoose);
                double o = mapDownbeat - factor * songDownbeat;

                anchors.Add((anchor, Math.Round(o, 6), mapDownbeat));
            }

            // Beats to a downbeat from this far into a bar: the nearest one, or (loose) the one at or after it, within half a beat before.
            static double toDownbeat(double phase, double bar, bool loose) =>
                loose ? (phase <= 0.5 ? -phase : bar - phase) : (phase <= bar / 2 ? -phase : bar - phase);

            bool fits(double o) => o >= earliest - 1e-7 && o <= latest + 1e-7;

            // Reprise: the song's bars kept on the map's on both sides of each of the map's odd bars (snow storm -euphoria-'s 2 beats before its
            // last chorus: its bars start again 2 beats off the old ones there). The song, with no odd bar of its own there, lined up on the
            // map's chorus was half a bar off the map's phrases before it (84 seconds of the map: on the beat, yet off), so it jumps there as
            // the map's music does: at the odd bar's start, by as many beats as it's short (forward, its lead-in into the chorus kept).
            List<(double from, double to, double mapBeat, bool seam)> withOddBars(List<(double from, double to, double mapBeat, bool seam)> plan, double alignedBeat)
            {
                var regions = BarRegions(map, target, bar, target.BeatAt(playStart), target.BeatAt(playEnd));
                if (regions.Count < 2)
                    return plan;

                int aligned = regions.FindLastIndex(r => r.start <= alignedBeat + 1e-6);
                if (aligned < 0)
                    aligned = 0;

                // How much later (map beats) the song is in each region than where it's lined up.
                double[] delta = new double[regions.Count];
                for (int r = aligned - 1; r >= 0; r--)
                    delta[r] = delta[r + 1] + jump(regions[r].phase - regions[r + 1].phase);
                for (int r = aligned + 1; r < regions.Count; r++)
                    delta[r] = delta[r - 1] - jump(regions[r - 1].phase - regions[r].phase);

                // Still from the map's first note to its end (else the other way round by a bar: beats repeated rather than skipped).
                if (offset + delta[0] > latest + 1e-7)
                    delta[0] -= bar;
                if (!looping && plan.Count == 1 && offset + delta[^1] < earliest - 1e-7)
                    delta[^1] += bar;
                if (offset + delta[0] > latest + 1e-7 || (!looping && plan.Count == 1 && offset + delta[^1] < earliest - 1e-7))
                    return plan;

                var result = new List<(double from, double to, double mapBeat, bool seam)>();

                foreach (var piece in plan)
                {
                    // Each piece as it was, as much later as its region's song is, jumping at each odd bar it reaches.
                    int r = regionAt(piece.mapBeat);
                    double from = piece.from;
                    double at = piece.mapBeat + delta[r];
                    bool seam = piece.seam;

                    while (true)
                    {
                        double next = r + 1 < regions.Count ? regions[r + 1].start : double.PositiveInfinity;
                        double reaches = from + (next - at) / factor;

                        if (reaches >= piece.to - 1e-9)
                        {
                            if (piece.to > from + 1e-9)
                                result.Add((from, piece.to, at, seam));
                            break;
                        }

                        if (reaches > from + 1e-9)
                            result.Add((from, reaches, at, seam));

                        from = Math.Max(sourceFirst, reaches + (delta[r] - delta[r + 1]) / factor);
                        at = next;
                        seam = true;
                        r++;
                    }
                }

                return result;

                int regionAt(double beat) => Math.Max(0, regions.FindLastIndex(x => x.start <= beat + 1e-9));

                // Beats the song jumps (forward, if positive) between two regions: the fewest, forward on a tie (a half bar).
                double jump(double d)
                {
                    d = (d % bar + bar) % bar;
                    return d > bar / 2 + 1e-9 ? d - bar : d;
                }
            }

            double? shiftedIntoRange(double o, double step)
            {
                if (o > latest)
                    o -= Math.Ceiling((o - latest - 1e-7) / step) * step;
                else if (o < earliest)
                    o += Math.Ceiling((earliest - o - 1e-7) / step) * step;
                return fits(o) ? o : null;
            }

            // Split only where either timeline changes slope. This also includes the beat approaching a timing reset,
            // allowing its phase correction to happen over that beat rather than as a jump in the audio position.
            void addPiece(double fromBeat, double toBeat, double mapBeat, bool seam)
            {
                double start = source.TimeAt(fromBeat);
                double end = source.TimeAt(toBeat);
                var boundaries = new SortedSet<double> { start, end };
                foreach (var point in source.Points)
                    addBoundary(point.Time);
                foreach (var point in target.Points)
                    addBoundary(source.TimeAt(fromBeat + (point.Beat - mapBeat) / factor));

                double[] times = boundaries.ToArray();
                bool first = true;

                for (int i = 1; i < times.Length; i++)
                {
                    double a = times[i - 1];
                    double b = times[i];
                    double mapA = target.TimeAt(mapBeat + factor * (source.BeatAt(a) - fromBeat));
                    double mapB = target.TimeAt(mapBeat + factor * (source.BeatAt(b) - fromBeat));
                    double stretch = (b - a) / (mapB - mapA);
                    if (!double.IsFinite(stretch) || stretch < 0.05 || stretch > 51)
                        throw new InvalidOperationException("These timing changes need an unsupported playback speed. Pick another song.");

                    // Kept apart at the song's own timing points even at the same speed: each can be off from the music by its own amount,
                    // which matching the map's feel corrects section by section (see SongSwapAnalysis.MatchFeel).
                    bool songTimingPoint = song.ControlPointInfo.TimingPoints.Any(t => Math.Abs(t.Time - a) < 0.5);

                    if (!first && !songTimingPoint && Math.Abs(sections[^1].Stretch - stretch) < 1e-9)
                        sections[^1] = sections[^1] with { SongEnd = b };
                    else
                    {
                        double join = sections.Count == 0 ? 0 : first && seam ? SEAM_JOIN : TEMPO_JOIN;
                        sections.Add(new Section(a, b, mapA, stretch, join, first && seam));
                    }

                    first = false;
                }

                void addBoundary(double time)
                {
                    if (time > start + 1e-7 && time < end - 1e-7)
                        boundaries.Add(time);
                }
            }
        }

        /// <summary>How close (ms) to the beat grid it left a run of short timing sections must come back for the run to be only notation.</summary>
        private const double notation_return = 3;

        /// <summary>The longest a timing section in such a run is (its own beats).</summary>
        private const double notation_section_beats = 4;

        /// <summary>The longest such a run is (beats of the tempo it left).</summary>
        private const double notation_run_beats = 64;

        /// <summary>
        /// A map's timing points without the runs that only notate a rhythm: short sections of other BPMs (a mapper's way of placing
        /// syncopated or tuplet notes: Amateurre's Ano Band alternates 180, 202, 204, 175 and 210 BPM for a few beats each through its
        /// break) that come back to the BPM they left exactly on its beat grid, 32 beats later there, which the music never left. Followed
        /// as tempo changes, a song swapped in sped up and slowed down every half second through them (0.43x to 0.76x), warbling.
        /// A real slower or faster part is one long section (or doesn't come back on the grid), and is kept.
        /// </summary>
        public static IReadOnlyList<TimingControlPoint> SteadyTimingPoints(IReadOnlyList<TimingControlPoint> points)
        {
            var steady = new List<TimingControlPoint>();

            for (int i = 0; i < points.Count; i++)
            {
                steady.Add(points[i]);

                var grid = points[i];
                if (!(grid.BeatLength > 0))
                    continue;

                // The first later point back at this BPM, on this grid, after only short sections.
                for (int k = i + 1; k < points.Count; k++)
                {
                    var previous = points[k - 1];
                    if (k > i + 1 && (previous.BeatLength <= 0 || (points[k].Time - previous.Time) / previous.BeatLength > notation_section_beats + 1e-6))
                        break;

                    if (k > i + 1 && (points[k].Time - points[i + 1].Time) / grid.BeatLength > notation_run_beats + 1e-6)
                        break;

                    double beats = (points[k].Time - grid.Time) / grid.BeatLength;

                    bool sameBpm = Math.Abs(points[k].BeatLength - grid.BeatLength) < 0.01;
                    bool onGrid = Math.Abs(beats - Math.Round(beats)) * grid.BeatLength <= notation_return;
                    bool otherBpmBetween = points.Skip(i + 1).Take(k - i - 1).Any(p => Math.Abs(p.BeatLength - grid.BeatLength) >= 0.01);

                    if (sameBpm && onGrid && otherBpmBetween && points[k].TimeSignature.Equals(grid.TimeSignature))
                    {
                        // The run's left out; the point it comes back on carries on the same grid.
                        i = k - 1;
                        break;
                    }
                }
            }

            return steady;
        }

        /// <summary>
        /// The part of a song that's looped (song beats): whole bars from its chorus (its kiai, if at least 8 bars of the song follow it) or
        /// its first main-tempo note, to the last whole bar before its last note.
        /// </summary>
        private static (double start, double end) loopRange(IBeatmap song, BeatTimeline source, double songLength)
        {
            double bar = Math.Max(1, song.ControlPointInfo.TimingPointAt(SyncTime(song)).TimeSignature.Numerator);
            double lastNote = SongSwapping.EndTime(song);
            double limit = source.BeatAt(Math.Min(songLength - 300, lastNote > 0 ? lastNote : songLength));
            // The renderer needs a little of the song before the loop's start for its crossfade.
            double minimum = source.BeatAt(Math.Min(songLength, 300));

            // Bars counted from the song's first timing point (its first downbeat).
            double startAt(double time)
            {
                double beat = Math.Round(source.BeatAt(time) / bar) * bar;
                while (beat < minimum)
                    beat += bar;
                return beat;
            }

            double start = startAt(SyncTime(song));
            if (KiaiTime(song) is double kiai && limit - startAt(kiai) >= bar * 8)
                start = startAt(kiai);

            double end = start + Math.Floor((limit - start + 1e-7) / bar) * bar;
            if (end - start < bar * 2)
                throw new InvalidOperationException("The replacement song is too short to loop. Pick a longer song.");

            return (start, end);
        }

        /// <summary>
        /// A continuous musical beat clock. Red timing points establish a fresh beat grid, not just a new BPM.
        /// A reset slightly off the previous grid adjusts the last beat's duration instead of carrying its phase error forward.
        /// </summary>
        /// <summary>
        /// Where a song placed on a much shorter map jumps to its own ending (song beats): from the end of the last of its choruses (kiai) heard on
        /// the map, carried on by whole phrases (4 of the map's bars) when its ending would be over before the map is, to the end of its last
        /// chorus (or of a later chorus before it, see the loop), the ending played from there to the song's end. Null when it isn't needed (the map's over within its ending, or close to the
        /// song's end anyway) or can't be done (no choruses to tell its ending by, or no jump that lasts it to the map's end).
        /// </summary>
        private static (double cut, double outro)? endingJump(IBeatmap map, IBeatmap song, BeatTimeline source, double sourceLast, double factor, double offset,
                                                            BeatTimeline target, double playStart, double playEnd, double bar)
        {
            var ends = KiaiRanges(song).Select(k => source.BeatAt(k.end)).Where(double.IsFinite).ToList();
            if (ends.Count < 2)
                return null;

            double outro = ends[^1];
            // Its last note (its final hit, best near the map's last) and its audio's end (which must last the map out: no silence while it plays).
            double lastNote = source.BeatAt(song.HitObjects.Count == 0 ? song.ControlPointInfo.TimingPoints[^1].Time : song.HitObjects.Max(h => h.StartTime));
            double mapLastNote = target.BeatAt(map.HitObjects.Count == 0 ? playEnd : map.HitObjects.Max(h => h.StartTime));
            double mapBeatOf(double songBeat) => factor * songBeat + offset;
            double mapStartBeat = target.BeatAt(playStart);
            double mapEndBeat = target.BeatAt(playEnd);

            // Already in (or near) its ending by the map's end: nothing to cut.
            if (mapBeatOf(outro) <= mapEndBeat + 4 * bar)
                return null;

            // The last chorus that ends while the map's still playing, then whole phrases on until its ending would last the map out.
            double? from = ends.Take(ends.Count - 1).Where(e => mapBeatOf(e) > mapStartBeat && mapBeatOf(e) < mapEndBeat).Cast<double?>().LastOrDefault();
            if (from == null)
                return null;

            double phrase = 4 * bar / factor;
            (double cut, double outro)? best = null;
            double bestDistance = double.PositiveInfinity;

            // Reprise: to the end of its last chorus, or of an earlier one after the cut: a TV size often goes on from its first chorus to the
            // song's last (Ano Band's: its first, then the full song's last 8 bars of chorus and its ending), which jumping only past the last
            // chorus left playing the song's second verse under the map's last chorus. Whichever lands the song's last note on the map's last;
            // an earlier chorus only where that's within a beat, as such an edit does (not by chance, as whole phrases on can land anywhere).
            foreach (double to in ends.Where(e => e > from.Value).OrderBy(e => e != outro))
            {
                for (double cut = from.Value; cut < to && mapBeatOf(cut) < mapEndBeat; cut += phrase)
                {
                    double at = mapBeatOf(cut);
                    if (at + factor * (sourceLast - to) < mapEndBeat)
                        continue;

                    double distance = Math.Abs(at + factor * (lastNote - to) - mapLastNote);
                    if (distance < bestDistance && (to == outro || distance <= 1))
                        (best, bestDistance) = ((cut, to), distance);
                }
            }

            return best;
        }

        /// <summary>The fewest of a map's beats on either side of an odd bar for its bars to be taken to start again there (8 bars of 4/4).</summary>
        private const double odd_bar_region_bars = 8;

        /// <summary>
        /// Reprise: the stretches of a map whose bars are on one grid (map beats): each from the start of the odd bar its bars start again
        /// after (a timing point a whole number of beats off the old bar lines: snow storm -euphoria-'s 2/4 bar before its last chorus), with
        /// where in a bar of the map's first grid its bars start. Only stretches of at least 8 bars within the map's notes count (shorter runs
        /// are notation, or after its end); one region where its bars never move.
        /// </summary>
        public static IReadOnlyList<(double start, double phase)> BarRegions(IBeatmap map, double startBeat, double endBeat)
        {
            var target = new BeatTimeline(SteadyTimingPoints(map.ControlPointInfo.TimingPoints));
            double bar = Math.Max(1, map.ControlPointInfo.TimingPointAt(SyncTime(map)).TimeSignature.Numerator);
            return BarRegions(map, target, bar, startBeat, endBeat);
        }

        private static List<(double start, double phase)> BarRegions(IBeatmap map, BeatTimeline target, double bar, double startBeat, double endBeat)
        {
            var points = map.ControlPointInfo.TimingPoints;
            var single = new List<(double start, double phase)> { (double.NegativeInfinity, 0) };

            if (points.Count < 2)
                return single;

            // Where each grid starts (its first timing point's beat) and its phase. Only the map's own meter's timing points say where its bars
            // are: one in another meter is the odd bar itself (snow storm's 2/4 at 83975), its next in the map's meter where the bars go on.
            var grids = new List<(double beat, double phase)>();

            foreach (var point in points.Where(p => p.TimeSignature.Numerator == (int)bar))
            {
                double beat = Math.Round(target.BeatAt(point.Time));
                double phase = (beat % bar + bar) % bar;

                if (grids.Count > 0 && beat >= endBeat)
                    break;
                if (grids.Count == 0 || phase != grids[^1].phase)
                    grids.Add((grids.Count == 0 ? double.NegativeInfinity : beat, phase));
            }

            double minimum = odd_bar_region_bars * bar;
            bool changed = true;

            while (changed && grids.Count > 1)
            {
                changed = false;

                for (int i = 0; i < grids.Count; i++)
                {
                    double from = Math.Max(grids[i].beat, startBeat);
                    double to = i + 1 < grids.Count ? Math.Min(grids[i + 1].beat, endBeat) : endBeat;
                    if (to - from >= minimum)
                        continue;

                    if (i == 0)
                        grids[1] = (double.NegativeInfinity, grids[1].phase);
                    grids.RemoveAt(i);
                    changed = true;
                    break;
                }

                for (int i = grids.Count - 1; i > 0; i--)
                {
                    if (grids[i].phase != grids[i - 1].phase)
                        continue;

                    grids.RemoveAt(i);
                    changed = true;
                }
            }

            if (grids.Count < 2)
                return single;

            // Each from its odd bar's start: the old grid's last bar line before it.
            return grids.Select((g, i) => (i == 0 ? double.NegativeInfinity : g.beat - ((g.beat - grids[i - 1].phase) % bar + bar) % bar, g.phase)).ToList();
        }

        /// <summary>A map's kiai sections of at least 5 seconds (its choruses), in order.</summary>
        public static IReadOnlyList<(double start, double end)> KiaiRanges(IBeatmap beatmap)
        {
            var effects = beatmap.ControlPointInfo.EffectPoints;
            var ranges = new List<(double, double)>();

            for (int i = 0; i < effects.Count; i++)
            {
                if (!effects[i].KiaiMode || (i > 0 && effects[i - 1].KiaiMode))
                    continue;

                double start = effects[i].Time;
                double end = effects.Skip(i + 1).FirstOrDefault(e => !e.KiaiMode)?.Time ?? double.PositiveInfinity;
                if (end - start >= 5000 && double.IsFinite(end))
                    ranges.Add((start, end));
            }

            return ranges;
        }

        /// <summary>
        /// How far (beats) <paramref name="beat"/> is into its bar: bars start at each of the timing points (as osu! counts them), each its meter
        /// long; <paramref name="bar"/> is that meter.
        /// </summary>
        private static double barPhase(IBeatmap beatmap, BeatTimeline timeline, double beat, out double bar)
        {
            var point = beatmap.ControlPointInfo.TimingPointAt(timeline.TimeAt(beat));
            bar = Math.Max(1, point.TimeSignature.Numerator);
            double into = beat - Math.Round(timeline.BeatAt(point.Time));
            double phase = (into % bar + bar) % bar;
            // Within a hair of the next bar is on it.
            return phase > bar - 1e-6 ? 0 : phase;
        }

        private sealed class BeatTimeline
        {
            public record Point(double Time, double Beat);

            public readonly List<Point> Points = new List<Point>();
            private readonly double firstBeatLength;
            private readonly double lastBeatLength;

            public BeatTimeline(IReadOnlyList<TimingControlPoint> timings)
            {
                if (timings.Count == 0)
                    timings = new[] { TimingControlPoint.DEFAULT };
                firstBeatLength = timings[0].BeatLength;
                lastBeatLength = timings[^1].BeatLength;
                Points.Add(new Point(timings[0].Time, 0));

                double beat = 0;
                for (int i = 1; i < timings.Count; i++)
                {
                    var previous = timings[i - 1];
                    var next = timings[i];
                    double distance = (next.Time - previous.Time) / previous.BeatLength;
                    double beats = Math.Round(distance);
                    // Sub-beat timing corrections must not manufacture a whole additional beat.
                    if (beats < 1)
                        beats = distance;
                    if (beats <= 0)
                        continue;
                    if (beats > 1)
                        Points.Add(new Point(previous.Time + (beats - 1) * previous.BeatLength, beat + beats - 1));
                    beat += beats;
                    Points.Add(new Point(next.Time, beat));
                }
            }

            public double BeatAt(double time) => convert(time, true);
            public double TimeAt(double beat) => convert(beat, false);

            private double convert(double value, bool fromTime)
            {
                double x(Point p) => fromTime ? p.Time : p.Beat;
                double y(Point p) => fromTime ? p.Beat : p.Time;
                if (value <= x(Points[0]))
                    return y(Points[0]) + (value - x(Points[0])) * (fromTime ? 1 / firstBeatLength : firstBeatLength);
                if (value >= x(Points[^1]))
                    return y(Points[^1]) + (value - x(Points[^1])) * (fromTime ? 1 / lastBeatLength : lastBeatLength);

                int lower = 0;
                int upper = Points.Count - 1;
                while (upper - lower > 1)
                {
                    int middle = (lower + upper) / 2;
                    if (x(Points[middle]) <= value)
                        lower = middle;
                    else
                        upper = middle;
                }
                return y(Points[lower]) + (value - x(Points[lower])) / (x(Points[upper]) - x(Points[lower])) * (y(Points[upper]) - y(Points[lower]));
            }
        }
    }
}
