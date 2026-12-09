// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Graphics;
using osu.Game.Screens.Play.HUD.Counters;

namespace osu.Game.Tests.Visual.Gameplay
{
    /// <summary>Reprise: the odometer's digits (the BTMC pp counters').</summary>
    public partial class TestSceneOdometerText : OsuTestScene
    {
        private OdometerText odometer = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create", () => Child = odometer = new OdometerText(OsuFont.Torus.With(size: 32), 1f)
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddStep("at 1,030", () => odometer.RollTo(1030, true));
        }

        [Test]
        public void TestLeadingDigitGoesWhileOthersStillRoll()
        {
            double fell = 0;
            int step = 0;

            // As pp does mid-play: a new value every 100ms (under the 300ms roll), so the lower digits never stop.
            AddStep("fall to 984, then keep changing", () =>
            {
                fell = Time.Current;
                odometer.RollTo(984);
                Scheduler.AddDelayed(() => odometer.RollTo(980 + ++step % 10), 100, true);
            });
            double trimmedAfter = double.MaxValue;
            AddUntilStep("three digits, no comma", () =>
            {
                if (odometer.Children.Count != 3)
                    return false;

                trimmedAfter = Time.Current - fell;
                return true;
            });
            AddAssert("as its own roll ended", () => trimmedAfter, () => Is.LessThan(OdometerText.DURATION * 2));
            AddStep("back over 1,000", () =>
            {
                Scheduler.CancelDelayedTasks();
                odometer.RollTo(1012);
            });
            AddUntilStep("four digits and a comma", () => odometer.Children.Count == 5);
        }
    }
}
