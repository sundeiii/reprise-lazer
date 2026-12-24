// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Online;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays.Notifications;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Online
{
    /// <summary>
    /// Reprise: what a download leaves in memory, during and after it.
    /// </summary>
    [HeadlessTest]
    public partial class TestSceneDownloadLeftovers : OsuTestScene
    {
        private TestScenePlaylistsBeatmapAvailabilityTracker.TestBeatmapModelDownloader downloader = null!;

        private Notification? completion;
        private WeakReference requestReference = null!;
        private WeakReference notificationReference = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
            dependencies.CacheAs<BeatmapModelDownloader>(downloader = new TestScenePlaylistsBeatmapAvailabilityTracker.TestBeatmapModelDownloader(parent.Get<BeatmapManager>(), API));
            return dependencies;
        }

        [Test]
        public void TestFinishedDownloadIsReleased()
        {
            AddStep("download", startDownload);
            AddStep("finish", () => getRequest().TriggerSuccess(TestResources.GetQuickTestBeatmapForImport()));
            AddUntilStep("completion notification posted", () => completion != null);
            AddUntilStep("no longer downloading", () => downloader.GetExistingDownload(createModel()) == null);
            AddUntilStep("request released", () => isCollected(requestReference));
            AddUntilStep("progress notification released", () => isCollected(notificationReference));
            AddAssert("completion notification still opens it", () => completion!.Activated, () => Is.Not.Null);
        }

        [Test]
        public void TestHiddenTrackerKeepsOnlyLatestProgress()
        {
            TestTracker tracker = null!;
            Container container = null!;

            AddStep("add tracker", () => Child = container = new Container { Child = tracker = new TestTracker(createModel()) });
            AddStep("download", startDownload);
            AddUntilStep("tracker downloading", () => tracker.State.Value == DownloadState.Downloading);

            AddStep("hide tracker", () => container.Hide());
            AddStep("receive many chunks", () =>
            {
                for (int i = 1; i <= 2000; i++)
                    getRequest().SetProgress(i / 4000f);
            });
            AddAssert("one update waiting", () => tracker.Waiting, () => Is.EqualTo(1));

            AddStep("show tracker", () => container.Show());
            AddUntilStep("has latest progress", () => tracker.Progress.Value, () => Is.EqualTo(0.5).Within(0.001));
            AddStep("cancel", () => getRequest().Cancel());
            AddUntilStep("not downloaded", () => tracker.State.Value == DownloadState.NotDownloaded);
        }

        // Kept out of the steps, so that nothing here holds on to what's meant to be released.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void startDownload()
        {
            completion = null;
            beatmaps.PresentImport = _ => { };

            downloader.PostNotification = n =>
            {
                notificationReference = new WeakReference(n);
                ((ProgressNotification)n).CompletionTarget = c => completion = c;
            };
            downloader.Download(createModel());
            requestReference = new WeakReference(downloader.GetExistingDownload(createModel()));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private TestScenePlaylistsBeatmapAvailabilityTracker.TestDownloadRequest getRequest()
            => (TestScenePlaylistsBeatmapAvailabilityTracker.TestDownloadRequest)downloader.GetExistingDownload(createModel())!;

        private static bool isCollected(WeakReference reference)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return !reference.IsAlive;
        }

        private static APIBeatmapSet createModel() => new APIBeatmapSet { OnlineID = 987654, Artist = "artist", Title = "title", Author = new APIUser { Username = "mapper" } };

        private partial class TestTracker : BeatmapDownloadTracker
        {
            public TestTracker(IBeatmapSetInfo set)
                : base(set)
            {
            }

            public int Waiting => ((ICollection)typeof(Scheduler).GetField("runQueue", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Scheduler)!).Count;
        }
    }
}
