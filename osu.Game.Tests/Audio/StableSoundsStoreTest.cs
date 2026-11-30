// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Audio;

namespace osu.Game.Tests.Audio
{
    /// <summary>Reprise: osu!stable's sounds under the game's names (<see cref="StableSoundsStore"/>).</summary>
    [TestFixture]
    public class StableSoundsStoreTest
    {
        [Test]
        public void Retrying_IsStablesRetrySound()
        {
            // The groups in use are the game's (static): one store at a time.
            using var store = new StableSoundsStore(StableSoundGroups.SongSelect);

            int? restart = store.Get(@"Samples/Gameplay/restart.wav")?.Length;
            Assert.That(restart, Is.Not.Null);
            Assert.That(restart, Is.EqualTo(store.Get(@"Samples/pause-retry-click.wav")?.Length));
            Assert.That(restart, Is.Not.EqualTo(store.Get(@"Samples/SongSelect/confirm-selection.wav")?.Length));
        }

        [Test]
        public void StablesOwnSounds_AreThereWithEveryGroupOff()
        {
            using var store = new StableSoundsStore(StableSoundGroups.None);

            foreach (string name in new[] { "pause-hover", "pause-continue-click", "pause-retry-click", "pause-back-click", "pause-loop", "check-on", "check-off", "sliderbar" })
                Assert.That(store.Get($@"Samples/{name}.wav")?.Length, Is.GreaterThan(0), name);

            // The game's own sounds stay its own.
            Assert.That(store.Get(@"Samples/Gameplay/restart.wav") == null);
            Assert.That(store.Get(@"Samples/Gameplay/pause-loop.wav") == null);
        }
    }
}
