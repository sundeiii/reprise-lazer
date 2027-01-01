// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Graphics.Carousel;

namespace osu.Game.Tests.Visual.SongSelect
{
    public partial class TestSceneCarouselRecycling : OsuTestScene
    {
        [Test]
        public void TestRapidJumpsReuseOffscreenPanels()
        {
            TestCarousel carousel = null!;
            int warmedPanelCount = 0;

            AddStep("create thousand-item carousel", () => Child = carousel = new TestCarousel { RelativeSizeAxes = Axes.Both });
            AddUntilStep("items ready", () => carousel.DisplayableItems == 1000 && carousel.VisibleItems > 0);
            AddStep("warm end of list", () => carousel.JumpToEnd());
            AddWaitStep("let pool warm", 5);
            AddStep("remember pool size", () => warmedPanelCount = carousel.CreatedPanels);

            for (int i = 0; i < 12; i++)
            {
                bool end = i % 2 != 0;
                AddStep("jump across library", () => { if (end) carousel.JumpToEnd(); else carousel.JumpToStart(); });
                AddAssert("pool stays bounded", () => carousel.CreatedPanels <= warmedPanelCount + 4);
            }

            AddStep("report panel creations", () => TestContext.WriteLine($"Panel creations: warm={warmedPanelCount}, after rapid jumps={carousel.CreatedPanels}"));
        }

        private partial class TestCarousel : Carousel<object>
        {
            private readonly CountingPool pool = new CountingPool();
            public int CreatedPanels => pool.Created;

            [BackgroundDependencyLoader]
            private void load()
            {
                AddInternal(pool);
                Items.AddRange(Enumerable.Range(0, 1000).Select(_ => new object()));
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                _ = FilterAsync();
            }

            public void JumpToEnd() => Scroll.ScrollToEnd(false);
            public void JumpToStart() => Scroll.ScrollTo(0, false);
            protected override Drawable GetDrawableForDisplay(CarouselItem item) => pool.Get();
        }

        private partial class CountingPool : DrawablePool<TestPanel>
        {
            public int Created { get; private set; }
            public CountingPool() : base(0) { }
            protected override TestPanel CreateNewDrawable()
            {
                Created++;
                return new TestPanel();
            }
        }

        private partial class TestPanel : PoolableDrawable, ICarouselPanel
        {
            public BindableBool Selected { get; } = new BindableBool();
            public BindableBool Expanded { get; } = new BindableBool();
            public BindableBool KeyboardSelected { get; } = new BindableBool();
            public double DrawYPosition { get; set; }
            public CarouselItem? Item { get; set; }

            public TestPanel()
            {
                Height = CarouselItem.DEFAULT_HEIGHT;
                Width = 200;
                InternalChild = new Box { RelativeSizeAxes = Axes.Both };
            }

            public void Activated() { }
            protected override void FreeAfterUse()
            {
                base.FreeAfterUse();
                Item = null;
            }
        }
    }
}
