// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;

namespace osu.Game.Beatmaps.SongSwap
{
    /// <summary>
    /// Reprise: a song with beats 2 and 4 of every bar swapped (the "beats 2 and 4 swapped" edit), on the map's own bars: the song is cut
    /// on the map's beats (where its music's beat sits on them, see <see cref="SongSwapAnalysis"/>) and the two beats traded places, with
    /// a few milliseconds' crossfade at each cut so nothing clicks.
    /// </summary>
    /// <param name="Grid">The map whose bars are used (its timing points: their times are bar lines). Only 4/4 bars are swapped.</param>
    /// <param name="Lag">Where the music's beat sits (ms) after the map's beats (negative: before): measured on the map's own song.</param>
    public record SongSwapBeats(IBeatmap Grid, double Lag)
    {
        /// <summary>How far before the music's beat (ms) a beat's cut, so its attack goes with it whole.</summary>
        public const double PRE_ROLL = 6;

        /// <summary>How long (ms) each cut is crossfaded over.</summary>
        public const double CROSSFADE = 4;

        /// <summary>For a map, its music's beat measured on its own song (wave or any format BASS reads).</summary>
        public static SongSwapBeats For(IBeatmap map, byte[] ownSong)
        {
            var phase = SongSwapAnalysis.Measure(SongSwapAnalysis.OnsetStrength(ownSong), 0, map, 0, SongSwapping.EndTime(map));
            return new SongSwapBeats(map, phase.Trusted ? phase.Lag : 0);
        }

        /// <summary>
        /// Swaps beats 2 and 4 of every whole bar in <paramref name="output"/> (interleaved samples starting at the map's
        /// <paramref name="baseFrame"/>). Bars not wholly in it (a preview's edges) are left as they are.
        /// </summary>
        public void Apply(float[] output, int channels, int rate, long baseFrame)
        {
            long frames = output.Length / channels;
            long fade = Math.Max(1, (long)Math.Round(CROSSFADE * rate / 1000));
            double shift = Lag - PRE_ROLL;
            long frameAt(double ms) => (long)Math.Round(ms * rate / 1000) - baseFrame;

            var source = (float[])output.Clone();
            var points = Grid.ControlPointInfo.TimingPoints;
            double end = Math.Max(SongSwapping.EndTime(Grid), (baseFrame + frames) * 1000.0 / rate) + 1;

            for (int p = 0; p < points.Count; p++)
            {
                var point = points[p];
                double beat = point.BeatLength;
                if (point.TimeSignature.Numerator != 4 || !(beat > 20))
                    continue;

                double sectionEnd = p + 1 < points.Count ? points[p + 1].Time : end;
                double bar = point.Time;

                // Before the first red line: its bars counted back to the song's start too.
                if (p == 0)
                    bar -= Math.Floor(Math.Max(0, bar) / (4 * beat)) * 4 * beat;

                for (; bar + 4 * beat <= sectionEnd + 1; bar += 4 * beat)
                {
                    long second = frameAt(bar + beat + shift);
                    long third = frameAt(bar + 2 * beat + shift);
                    long fourth = frameAt(bar + 3 * beat + shift);
                    long next = frameAt(bar + 4 * beat + shift);

                    if (second - fade < 0 || next + fade > frames)
                        continue;

                    place(output, source, channels, fade, second, third - second, fourth);
                    place(output, source, channels, fade, fourth, next - fourth, second);
                }
            }
        }

        // Puts source[from, from + length) at output[at, at + length), crossfaded in from (and out to) what's there.
        private static void place(float[] output, float[] source, int channels, long fade, long at, long length, long from)
        {
            long limit = Math.Min(length, source.Length / channels - from);

            for (long k = 0; k < limit; k++)
            {
                double inWeight = k < fade ? (double)k / fade : 1;
                double outWeight = length - k <= fade ? (double)(length - k) / fade : 1;
                double weight = Math.Min(inWeight, outWeight);

                // Equal power: the two sides are different music.
                double incoming = Math.Sin(weight * Math.PI / 2);
                double outgoing = Math.Cos(weight * Math.PI / 2);

                for (int c = 0; c < channels; c++)
                {
                    long o = (at + k) * channels + c;
                    output[o] = (float)(source[(from + k) * channels + c] * incoming + source[o] * outgoing);
                }
            }
        }

        /// <summary>Whether the map has any 4/4 bars to swap.</summary>
        public static bool HasBars(IBeatmap map) => map.ControlPointInfo.TimingPoints.Any(t => t.TimeSignature.Numerator == 4);
    }
}
