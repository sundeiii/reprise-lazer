// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens.Play;

namespace osu.Game.Tests.Visual.Gameplay
{
    /// <summary>
    /// Reprise: osu!stable's map start text, timed to the song: shown early on, gone after, and shown again when the song's sought back
    /// (a replay's start).
    /// </summary>
    public partial class TestSceneLegacyMapStart : OsuTestScene
    {
        private ManualClock song = null!;
        private LegacyMapStart start = null!;

        private OsuSpriteText titleText => start.ChildrenOfType<OsuSpriteText>().First(t => t.Text.ToString() == "Guitar to Kodoku to Aoi Hoshi");

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("map start at the song's beginning", () =>
            {
                song = new ManualClock { CurrentTime = 0 };
                Child = start = new LegacyMapStart(false, 0, LegacyMapStart.DisplayTitle("kessoku band", "Guitar to Kodoku to Aoi Hoshi"), new FramedClock(song));
            });
        }

        // The retry count: from the first retry, shown a second in, gone a few seconds later.
        [TestCase(1, "1 retry and counting...")]
        [TestCase(3, "3 retries and counting...")]
        public void TestRetryCount(int retries, string text)
        {
            AddStep("map start on a retry", () => Child = start = new LegacyMapStart(false, retries, string.Empty, null));
            AddUntilStep("retry count shown", () => start.ChildrenOfType<OsuSpriteText>().FirstOrDefault(t => t.Text.ToString() == text)?.Alpha > 0.9f);
            AddUntilStep("then gone", () => !start.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == text && t.Alpha > 0));
        }

        [Test]
        public void TestNoRetryCountOnFirstPlay()
        {
            AddStep("map start on a first play", () => Child = start = new LegacyMapStart(false, 0, string.Empty, null));
            AddWaitStep("wait", 10);
            AddAssert("no retry count", () => !start.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString().Contains("counting")));
        }

        [Test]
        public void TestShownAgainAfterSeekingBack()
        {
            AddStep("song at 2s", () => song.CurrentTime = 2000);
            AddUntilStep("title shown", () => titleText.Alpha > 0.9f);
            AddStep("song at 10s", () => song.CurrentTime = 10000);
            AddUntilStep("title gone", () => titleText.Alpha == 0);
            AddStep("seek back to 2s", () => song.CurrentTime = 2000);
            AddUntilStep("title shown again", () => titleText.Alpha > 0.9f);
        }
    }
}
