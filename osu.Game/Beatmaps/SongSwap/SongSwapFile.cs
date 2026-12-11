// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using ManagedBass;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Beatmaps.SongSwap
{
    /// <summary>
    /// Reprise: a song from the player's computer to swap in, with no map of its own: its timing (one steady tempo, where its bars start, its
    /// loud sections as kiai) is found in the audio and kept as a map would have it (<see cref="Timing"/>), so it's planned like any other song.
    /// </summary>
    public class SongSwapFile
    {
        /// <summary>How clearly its beat must stand out (folded onto it, the peak over the average) to be used: a steady
        /// beat is 6 or more (a produced song) to 30+ (a click track); noise reaches 3.</summary>
        public const double MIN_CLARITY = 4;

        /// <summary>The file's name (without its extension), shown as the song's.</summary>
        public string Name { get; }

        public byte[] Audio { get; }

        /// <summary>Its timing as a map: one timing point on its first downbeat, kiai on its loud sections, a note on every beat it plays.</summary>
        public IBeatmap Timing { get; }

        public double BPM { get; }

        /// <summary>Its length (ms).</summary>
        public double Length { get; }

        /// <summary>How clearly its beat stands out (see <see cref="MIN_CLARITY"/>).</summary>
        public double Clarity { get; }

        private SongSwapFile(string name, byte[] audio, IBeatmap timing, double bpm, double length, double clarity)
        {
            Name = name;
            Audio = audio;
            Timing = timing;
            BPM = bpm;
            Length = length;
            Clarity = clarity;
        }

        /// <summary>Reads a song file and finds its timing (a few seconds: in the background; BASS must be set up).</summary>
        /// <exception cref="InvalidOperationException">It can't be read, or has no steady beat.</exception>
        public static SongSwapFile Read(string path) => FromAudio(Path.GetFileNameWithoutExtension(path), File.ReadAllBytes(path));

        public static SongSwapFile FromAudio(string name, byte[] audio)
        {
            double length = SongSwapping.LengthOf(audio);
            var beat = FindBeat(SongSwapAnalysis.OnsetStrength(audio));

            if (beat.Clarity < MIN_CLARITY)
                throw new InvalidOperationException("No steady beat was found in it (it needs one tempo all the way through).");

            double[] loudness = beatLoudness(audio, beat.BeatLength, beat.Offset, length);
            double firstDownbeat = beat.Offset + DownbeatPhase(loudness) * beat.BeatLength;
            double bar = 4 * beat.BeatLength;
            firstDownbeat -= Math.Floor(firstDownbeat / bar) * bar;

            var timing = new Beatmap
            {
                BeatmapInfo = new BeatmapInfo
                {
                    Metadata = new BeatmapMetadata { Title = name },
                    BPM = 60000 / beat.BeatLength,
                },
            };

            timing.ControlPointInfo.Add(firstDownbeat, new TimingControlPoint { BeatLength = beat.BeatLength, TimeSignature = TimeSignature.SimpleQuadruple });

            // Loudness per bar (from its first downbeat), its loud runs its kiai.
            int skip = (int)Math.Round((firstDownbeat - beat.Offset) / beat.BeatLength);
            var bars = new List<double>();
            for (int b = skip; b + 4 <= loudness.Length; b += 4)
                bars.Add(loudness.Skip(Math.Max(0, b)).Take(4).Average());

            foreach (var (start, end) in LoudSections(bars))
            {
                timing.ControlPointInfo.Add(firstDownbeat + start * bar, new EffectControlPoint { KiaiMode = true });
                timing.ControlPointInfo.Add(firstDownbeat + end * bar, new EffectControlPoint { KiaiMode = false });
            }

            double? kiai = SongSwapTiming.KiaiTime(timing);
            if (kiai != null)
                timing.Metadata.PreviewTime = (int)kiai.Value;

            // A note on each beat from where it starts playing to where it stops (its silence before and after left out).
            double peak = loudness.Length == 0 ? 0 : loudness.Max();
            int first = Array.FindIndex(loudness, l => l > peak - 30);
            int last = Array.FindLastIndex(loudness, l => l > peak - 30);

            for (int b = Math.Max(0, first); b <= last; b++)
                timing.HitObjects.Add(new HitObject { StartTime = beat.Offset + b * beat.BeatLength });

            return new SongSwapFile(name, audio, timing, 60000 / beat.BeatLength, length, beat.Clarity);
        }

        /// <param name="BeatLength">ms.</param>
        /// <param name="Offset">Where (ms) its first beat is.</param>
        /// <param name="Clarity">Its onset strength folded onto the beat: the peak over the average.</param>
        public record Beat(double BeatLength, double Offset, double Clarity);

        /// <summary>
        /// A song's steady beat from its onset strength (one value a millisecond, see <see cref="SongSwapAnalysis.OnsetStrength"/>): roughly by
        /// autocorrelation, then exactly by where folding the whole song onto it peaks most sharply (a beat length a hundredth of a millisecond
        /// off smears a thousand beats by ten).
        /// </summary>
        public static Beat FindBeat(float[] strength)
        {
            // Roughly, in 2ms steps, from 60 to 240 BPM.
            const int bin = 2;
            int count = strength.Length / bin;
            var binned = new double[count];
            for (int i = 0; i < count; i++)
                binned[i] = strength[i * bin] + strength[i * bin + 1];

            double mean = count == 0 ? 0 : binned.Average();
            for (int i = 0; i < count; i++)
                binned[i] -= mean;

            const int min_lag = 250 / bin, max_lag = 1000 / bin;
            var correlation = new double[max_lag + 1];

            for (int lag = min_lag / 2; lag <= max_lag && lag < count; lag++)
            {
                double sum = 0;
                for (int i = 0; i + lag < count; i++)
                    sum += binned[i] * binned[i + lag];
                correlation[lag] = sum;
            }

            int best = min_lag;
            for (int lag = min_lag; lag <= max_lag; lag++)
            {
                if (correlation[lag] > correlation[best])
                    best = lag;
            }

            // The faster pulse where it's nearly as strong (maps are mostly mapped at 100-240 BPM; a song's half time often correlates a hair more).
            while (best * bin > 600 && correlation[best / 2] >= 0.6 * correlation[best])
                best /= 2;

            // Exactly: the beat length (±1.5%, then finer) where the folded song peaks most sharply.
            double length = best * bin;
            var fold = foldAt(strength, length);

            foreach (double step in new[] { 0.05, 0.005 })
            {
                double span = step == 0.05 ? length * 0.015 : 0.06;
                double centre = length;

                for (double l = centre - span; l <= centre + span; l += step)
                {
                    var f = foldAt(strength, l);
                    if (f.Clarity > fold.Clarity)
                        (fold, length) = (f, l);
                }
            }

            return new Beat(length, fold.Offset, fold.Clarity);
        }

        private static (double Offset, double Clarity) foldAt(float[] strength, double beatLength)
        {
            int size = (int)Math.Ceiling(beatLength);
            var folded = new double[size];

            for (int t = 0; t < strength.Length; t++)
                folded[(int)(t % beatLength)] += strength[t];

            // Smoothed over ±3ms (around the fold).
            double best = 0, sum = 0;
            int at = 0;

            for (int i = 0; i < size; i++)
            {
                double s = 0;
                for (int j = -3; j <= 3; j++)
                    s += folded[(i + j + size) % size];

                sum += s;

                if (s > best)
                    (best, at) = (s, i);
            }

            return (at, sum > 0 ? best / (sum / size) : 0);
        }

        /// <summary>
        /// Which of the first four beats (from the loudness of every beat, dB) is a downbeat: where the music changes most, sections start (and
        /// breaks end), measured over the beats before and after each over a bar and over two.
        /// </summary>
        public static int DownbeatPhase(double[] loudness)
        {
            var score = new double[4];

            // Silence (before it starts, a gap) as a quiet part, not 100 dB under it: a song's first sound may be a pickup.
            double loudest = loudness.Length == 0 ? 0 : loudness.Max();
            loudness = loudness.Select(l => Math.Max(l, loudest - 30)).ToArray();

            foreach (int window in new[] { 4, 8 })
            {
                // The rise over each beat (the beats after it over those before it); a change is felt over the beats around it, so only
                // where it peaks counts.
                var rise = new double[loudness.Length];

                for (int b = window; b + window <= loudness.Length; b++)
                {
                    double before = 0, after = 0;
                    for (int i = 0; i < window; i++)
                    {
                        before += loudness[b - 1 - i];
                        after += loudness[b + i];
                    }

                    rise[b] = Math.Max(0, (after - before) / window);
                }

                for (int b = window; b + window <= loudness.Length; b++)
                {
                    bool peak = true;
                    for (int j = Math.Max(0, b - window + 1); j < Math.Min(rise.Length, b + window) && peak; j++)
                        peak = j == b || rise[j] < rise[b] || (rise[j] == rise[b] && j > b);

                    if (peak)
                        score[b % 4] += rise[b];
                }
            }

            return Array.IndexOf(score, score.Max());
        }

        /// <summary>
        /// A song's loud sections, in bars (from the loudness of each bar, dB): runs of 8 bars or more within 1.5 dB of its loudest (its 90th
        /// percentile), a quieter bar or two inside one (a break) kept in it; a start within a bar of a 4-bar phrase's put on it.
        /// </summary>
        public static IReadOnlyList<(int start, int end)> LoudSections(IReadOnlyList<double> bars)
        {
            var sections = new List<(int start, int end)>();
            if (bars.Count < 8)
                return sections;

            double threshold = bars.OrderBy(b => b).ElementAt((int)(bars.Count * 0.9)) - 1.5;
            int? start = null;
            int quiet = 0;

            for (int b = 0; b <= bars.Count; b++)
            {
                bool loud = b < bars.Count && bars[b] >= threshold;

                if (loud)
                {
                    start ??= b;
                    quiet = 0;
                    continue;
                }

                if (start == null)
                    continue;

                if (b < bars.Count && ++quiet <= 2)
                    continue;

                int end = b - (b < bars.Count ? quiet - 1 : quiet);

                if (end - start.Value >= 8)
                {
                    int s = start.Value;
                    int phrase = (int)Math.Round(s / 4.0) * 4;
                    if (Math.Abs(phrase - s) <= 1 && phrase < end)
                        s = phrase;
                    sections.Add((s, end));
                }

                start = null;
                quiet = 0;
            }

            return sections;
        }

        // The loudness (dB) of each beat from the first.
        private static double[] beatLoudness(byte[] audio, double beatLength, double offset, double length)
        {
            double[] energy = energyPerMs(audio);
            var beats = new List<double>();

            for (double t = offset; t + beatLength <= Math.Min(length, energy.Length); t += beatLength)
            {
                double sum = 0;
                int from = (int)t, to = (int)(t + beatLength);
                for (int m = from; m < to; m++)
                    sum += energy[m];

                beats.Add(10 * Math.Log10(Math.Max(sum / Math.Max(1, to - from), 1e-12)));
            }

            return beats.ToArray();
        }

        // Mean square (mono) of each millisecond.
        private static double[] energyPerMs(byte[] audio)
        {
            int decode = Bass.CreateStream(audio, 0, audio.Length, BassFlags.Decode | BassFlags.Prescan | BassFlags.Float);
            if (decode == 0)
                throw new InvalidOperationException($"The song couldn't be read ({Bass.LastError}).");

            var energy = new List<double>();

            try
            {
                var info = Bass.ChannelGetInfo(decode);
                int channels = info.Channels;
                double framesPerMs = info.Frequency / 1000.0;
                var buffer = new float[65536 - 65536 % channels];
                var pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);

                try
                {
                    long frame = 0;
                    double sum = 0;
                    int frames = 0;
                    int bytes;

                    while ((bytes = Bass.ChannelGetData(decode, pinned.AddrOfPinnedObject(), buffer.Length * sizeof(float))) > 0)
                    {
                        for (int i = 0; i + channels <= bytes / sizeof(float); i += channels, frame++)
                        {
                            float mono = 0;
                            for (int c = 0; c < channels; c++)
                                mono += buffer[i + c];
                            mono /= channels;

                            sum += mono * mono;
                            frames++;

                            if (frame + 1 >= (long)Math.Round((energy.Count + 1) * framesPerMs))
                            {
                                energy.Add(sum / frames);
                                sum = 0;
                                frames = 0;
                            }
                        }
                    }
                }
                finally
                {
                    pinned.Free();
                }
            }
            finally
            {
                Bass.StreamFree(decode);
            }

            return energy.ToArray();
        }
    }
}
