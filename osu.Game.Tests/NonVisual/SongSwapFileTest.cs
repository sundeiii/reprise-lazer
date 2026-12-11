// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Text;
using ManagedBass;
using NUnit.Framework;
using osu.Game.Beatmaps.SongSwap;

namespace osu.Game.Tests.NonVisual
{
    /// <summary>
    /// Reprise: a song from the player's computer, its timing found in it (tempo, first downbeat, loud sections as kiai).
    /// </summary>
    [TestFixture]
    public class SongSwapFileTest
    {
        [SetUp]
        public void SetUp()
        {
            if (!Bass.Init(0) && Bass.LastError != Errors.Already)
                Assert.Ignore($"BASS couldn't start here ({Bass.LastError}).");
        }

        [TestCase(143.7, 250)]
        [TestCase(191, 119)]
        [TestCase(87.5, 40)]
        public void TestTimingFound(double bpm, double firstBeat)
        {
            double beat = 60000 / bpm;

            // 16 quiet bars, 24 loud ones from a downbeat (the chorus), 16 quiet again.
            var song = SongSwapFile.FromAudio("clicks", clicks(firstBeat, beat, 56 * 4, b => b / 4 is >= 16 and < 40 ? 1 : 0.25));
            var timing = song.Timing.ControlPointInfo.TimingPoints.Single();

            Assert.That(song.BPM, Is.EqualTo(bpm).Within(0.02), "tempo");
            Assert.That(song.Clarity, Is.GreaterThan(SongSwapFile.MIN_CLARITY), "beat stands out");

            // The timing point on a downbeat (a whole number of bars before the chorus).
            double bars = (firstBeat + 16 * 4 * beat - timing.Time) / (4 * beat);
            Assert.That(bars - Math.Round(bars), Is.EqualTo(0).Within(0.01), $"timing point at {timing.Time:0.0} is on a downbeat");

            var kiai = SongSwapTiming.KiaiRanges(song.Timing).Single();
            Assert.That(kiai.start, Is.EqualTo(firstBeat + 16 * 4 * beat).Within(5), "kiai on the chorus");
            Assert.That(kiai.end, Is.EqualTo(firstBeat + 40 * 4 * beat).Within(5), "kiai ends with it");
            Assert.That(song.Timing.Metadata.PreviewTime, Is.EqualTo(kiai.start).Within(1));
        }

        [Test]
        public void TestNoBeatRefused()
        {
            var random = new Random(1);
            var noise = clicks(0, 1, 0, _ => 0, random);
            Assert.Throws<InvalidOperationException>(() => SongSwapFile.FromAudio("noise", noise));
        }

        /// <summary>A real song file (SONG_SWAP_FILE): its timing found, written out.</summary>
        [Test]
        [Explicit("Needs a real song.")]
        public void TestRealFile()
        {
            string path = Environment.GetEnvironmentVariable("SONG_SWAP_FILE") ?? throw new IgnoreException("No song given.");
            var song = SongSwapFile.Read(path);

            TestContext.Out.WriteLine($"{song.Name}: {song.BPM:0.###} BPM, clarity x{song.Clarity:0.0}, first downbeat {song.Timing.ControlPointInfo.TimingPoints[0].Time:0}ms, "
                                      + $"{song.Timing.HitObjects.Count} beats played, kiai {string.Join(", ", SongSwapTiming.KiaiRanges(song.Timing).Select(k => $"{k.start / 1000:0.0}-{k.end / 1000:0.0}s"))}");
        }

        /// <summary>A short kick-like thump on each beat (louder by <paramref name="level"/>), over noise if given, 16-bit stereo 44.1kHz.</summary>
        private static byte[] clicks(double first, double beatLength, int beats, Func<int, double> level, Random? noise = null)
        {
            const int rate = 44100;
            double seconds = noise != null ? 60 : (first + beats * beatLength) / 1000 + 2;
            int samples = (int)(rate * seconds);
            var data = new double[samples];

            if (noise != null)
            {
                for (int i = 0; i < samples; i++)
                    data[i] = (noise.NextDouble() * 2 - 1) * 4000 * (1 + Math.Sin(i / (double)rate * 0.7));
            }

            for (int b = 0; b < beats; b++)
            {
                int s = (int)Math.Round((first + b * beatLength) * rate / 1000);
                int length = (int)(rate * 0.06);
                for (int i = 0; i < length && s + i < samples; i++)
                    data[s + i] += Math.Sin(2 * Math.PI * (60 + 600 * Math.Exp(-i / (rate * 0.004))) * i / rate) * 24000 * level(b) * Math.Exp(-i / (rate * 0.02));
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

            foreach (double v in data)
            {
                short s = (short)Math.Clamp(v, short.MinValue, short.MaxValue);
                writer.Write(s);
                writer.Write(s);
            }

            writer.Flush();
            return stream.ToArray();
        }
    }
}
