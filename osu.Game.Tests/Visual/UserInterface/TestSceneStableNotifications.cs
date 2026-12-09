// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Skinning;
using osuTK.Input;

namespace osu.Game.Tests.Visual.UserInterface
{
    /// <summary>
    /// Reprise: osu!stable's notification bubbles (OsuSetting.StableNotifications, with a legacy skin).
    /// </summary>
    public partial class TestSceneStableNotifications : OsuManualInputManagerTestScene
    {
        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private NotificationOverlay notifications = null!;

        private LegacyNotificationTray tray => notifications.ChildrenOfType<LegacyNotificationTray>().Single();

        private CompositeDrawable[] bubbles => tray.ChildrenOfType<CompositeDrawable>().Where(d => d.GetType().Name == "Bubble").ToArray();

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddStep("use stable notifications", () => config.SetValue(OsuSetting.StableNotifications, true));
            AddStep("create notifications", () =>
            {
                notifications?.Expire();
                Child = notifications = new NotificationOverlay
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                };
            });
        }

        [Test]
        public void TestBubbleShownAndKept()
        {
            AddStep("post", () => notifications.Post(new SimpleNotification { Text = "Saved screenshot to screenshot001.png" }));
            AddUntilStep("a bubble", () => bubbles.Length == 1 && bubbles[0].Alpha > 0);
            AddAssert("no toast", () => notifications.ToastCount == 0);
            AddAssert("kept in the list, unread", () => notifications.AllNotifications.Count() == 1 && notifications.UnreadCount.Value == 1);
        }

        [Test]
        public void TestNewerPushesOlderUp()
        {
            AddStep("post one", () => notifications.Post(new SimpleNotification { Text = "First" }));
            AddUntilStep("shown", () => bubbles.Length == 1 && bubbles[0].IsLoaded);
            AddStep("post another", () => notifications.Post(new SimpleErrorNotification { Text = "Second, a little longer than the first one so it wraps onto more lines" }));
            AddUntilStep("both", () => bubbles.Length == 2 && bubbles.All(b => b.IsLoaded));
            AddUntilStep("the first above the second", () => bubbles[0].ScreenSpaceDrawQuad.BottomLeft.Y <= bubbles[1].ScreenSpaceDrawQuad.TopLeft.Y + 1);
        }

        [Test]
        public void TestSeveralAtOnceDontOverlap()
        {
            // As at the game's start: several in the same frame, one wrapping onto three lines.
            AddStep("post three at once", () =>
            {
                notifications.Post(new SimpleNotification { Text = "You are now running osu! v2026.1129.9-lazer. Click to see what's new!" });
                notifications.Post(new SimpleNotification { Text = "Connected to reprise.pw" });
                notifications.Post(new SimpleErrorNotification { Text = "This is not an official build of the game. Scores will not be submitted and other online systems may not work as intended." });
            });
            AddUntilStep("all shown", () => bubbles.Length == 3 && bubbles.All(b => b.Alpha > 0.9f));
            AddWaitStep("let them settle", 10);
            AddAssert("none overlap", () =>
            {
                var quads = bubbles.Select(b => b.ScreenSpaceDrawQuad).OrderBy(q => q.TopLeft.Y).ToArray();
                return quads.Zip(quads.Skip(1)).All(p => p.First.BottomLeft.Y <= p.Second.TopLeft.Y + 1);
            });
        }

        [Test]
        public void TestClickDoesItsAction()
        {
            bool activated = false;

            AddStep("post", () => notifications.Post(new SimpleNotification
            {
                Text = "Click me",
                Activated = () =>
                {
                    activated = true;
                    return true;
                }
            }));
            AddUntilStep("shown", () => bubbles.Length == 1 && bubbles[0].Alpha > 0.9f);
            AddStep("click it", () =>
            {
                InputManager.MoveMouseTo(bubbles[0]);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("its action ran", () => activated);
            AddUntilStep("gone", () => bubbles.Length == 0);
        }

        private static string textOf(Drawable bubble) =>
            string.Concat(bubble.ChildrenOfType<osu.Framework.Graphics.Sprites.SpriteText>().Select(t => t.Text.ToString())).Trim();

        [Test]
        public void TestProgressBubbleFollowsItsTask()
        {
            ProgressNotification progress = null!;
            bool clicked = false;

            double posted = 0;

            AddStep("post a task", () =>
            {
                posted = Time.Current;
                notifications.Post(progress = new ProgressNotification
                {
                    Text = "Beatmap import is initialising...",
                    State = ProgressNotificationState.Active,
                });
            });
            AddUntilStep("a bubble at once", () => bubbles.Length == 1 && bubbles[0].Alpha > 0.9f && Time.Current - posted < 500);
            AddStep("it gets on", () => progress.Text = "Importing (1 of 3)");
            AddUntilStep("its text follows", () => textOf(bubbles[0]) == "Importing (1 of 3)");
            AddWaitStep("longer than a bubble's time", 40);
            AddAssert("still up while it runs", () => bubbles.Length == 1 && bubbles[0].Alpha > 0.9f);
            AddStep("click it", () =>
            {
                clicked = true;
                InputManager.MoveMouseTo(bubbles[0]);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("the task isn't cancelled", () => clicked && progress.State == ProgressNotificationState.Active);
            AddStep("post another task", () => notifications.Post(progress = new ProgressNotification
            {
                Text = "Beatmap import is initialising...",
                State = ProgressNotificationState.Active,
            }));
            AddUntilStep("its bubble", () => bubbles.Length == 1 && bubbles[0].Alpha > 0.9f);
            AddStep("it ends", () => progress.State = ProgressNotificationState.Completed);
            AddUntilStep("its bubble goes at once", () => bubbles.All(b => !textOf(b).Contains("initialising", System.StringComparison.Ordinal)));
        }

        [Test]
        public void TestToastsWithoutTheSetting()
        {
            AddStep("stop using stable notifications", () => config.SetValue(OsuSetting.StableNotifications, false));
            AddStep("post", () => notifications.Post(new SimpleNotification { Text = "A toast" }));
            AddUntilStep("a toast", () => notifications.ToastCount == 1);
            AddAssert("no bubble", () => bubbles.Length == 0);
        }

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("reset", () =>
            {
                config.SetValue(OsuSetting.StableNotifications, false);
                skins.CurrentSkinInfo.SetDefault();
            });
        }
    }
}
