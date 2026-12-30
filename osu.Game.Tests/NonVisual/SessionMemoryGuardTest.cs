// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Threading;
using NUnit.Framework;
using osu.Game.Performance;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    [NonParallelizable]
    public class SessionMemoryGuardTest
    {
        private const int megabyte = 1024 * 1024;

        private GCLatencyMode originalMode;

        [SetUp]
        public void SetUp()
        {
            GC.Collect();
            originalMode = GCSettings.LatencyMode;
            GCSettings.LatencyMode = GCLatencyMode.LowLatency;
        }

        [TearDown]
        public void TearDown() => GCSettings.LatencyMode = originalMode;

        [Test]
        public void TestMemoryFreedOnceMuchHasBuiltUp()
        {
            using var guard = new SessionMemoryGuard(64 * megabyte, 50);

            var thrownAway = throwAway(128);

            Assert.That(SpinWait.SpinUntil(() => !thrownAway.IsAlive, 10000), Is.True);
        }

        [Test]
        public void TestLittleMemoryLeftAlone()
        {
            using var guard = new SessionMemoryGuard(256 * megabyte, 50);

            var thrownAway = throwAway(32);

            Thread.Sleep(500);
            Assert.That(thrownAway.IsAlive, Is.True);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference throwAway(int megabytes)
        {
            var first = new WeakReference(new byte[megabyte]);

            for (int i = 1; i < megabytes; i++)
                GC.KeepAlive(new byte[megabyte]);

            return first;
        }
    }
}
