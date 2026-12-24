// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.IO;
using osu.Game.Graphics.Sprites;
using osu.Game.Skinning;
using osu.Game.Screens.Play.HUD.Counters;
using osuTK;

namespace osu.Game.Tests.Visual.Gameplay
{
    /// <summary>Reprise: The Roundtable's pp counter in a real (autoplayed) play.</summary>
    public partial class TestSceneRoundtableCounter : OsuPlayerTestScene
    {
        public static Action<string>? Screenshot;

        [osu.Framework.Allocation.Resolved]
        private SkinManager skins { get; set; } = null!;

        protected override bool Autoplay => true;

        protected override bool HasCustomSteps => true;

        [Test]
        public void TestInPlay()
        {
            CreateTest();

            // Under The Roundtable's own skin when it's on this computer (its digits and judgements), else the game's.
            AddStep("add the counter", () =>
            {
                var counter = new RoundtablePerformancePointsCounter
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-10, 80),
                    Scale = new Vector2(1.3f),
                };

                Player.HUDOverlay.Add(Directory.Exists(skin_path)
                    ? new SkinProvidingContainer(new FolderSkin(skin_path, skins)) { RelativeSizeAxes = Axes.Both, Child = counter }
                    : counter);
            });

            AddUntilStep("max pp known", () => stats().MaxPerformancePoints.Value > 0);
            AddAssert("star rating is the map's", () => stats().StarRating.Value,
                () => Is.EqualTo(Player.GameplayState.Ruleset.CreateDifficultyCalculator(Beatmap.Value).Calculate(Player.GameplayState.Mods).StarRating).Within(0.0001));
            AddAssert("star rating shown", () => texts().Contains(stats().StarRating.Value.ToString(@"0.00", System.Globalization.CultureInfo.InvariantCulture)));
            AddUntilStep("into the map", () => Player.GameplayClockContainer.CurrentTime > Beatmap.Value.Beatmap.HitObjects[40].StartTime);
            AddUntilStep("pp going up", () => stats().PerformancePoints.Value > 0);
            AddAssert("no more than the most", () => stats().PerformancePoints.Value <= stats().MaxPerformancePoints.Value);
            AddAssert("if FC shown", () => texts().Any(t => t == $"/ {stats().FullComboPerformancePoints.Value:#,0} pp if FC"));
            AddAssert("map shown", () => texts().Any(t => t == Beatmap.Value.BeatmapInfo.DifficultyName));
            AddAssert("hits shown", () => texts().Count(t => t == "0") >= 3);
            AddWaitStep("settle", 5);
            AddStep("screenshot", () => Screenshot?.Invoke("roundtable"));
            AddWaitStep("saved", 5);
        }

        private const string skin_path = @"D:\osu!\Skins\- {S} The Roundtable 2026";

        private class FolderSkin : LegacySkin
        {
            public FolderSkin(string path, IStorageResourceProvider resources)
                : base(new SkinInfo { Name = "The Roundtable 2026" }, resources, new StorageBackedResourceStore(new NativeStorage(path)))
            {
            }
        }

        private LivePlayStats stats() => Player.ChildrenOfType<RoundtablePerformancePointsCounter>().Single().ChildrenOfType<LivePlayStats>().Single();

        private string[] texts() => Player.ChildrenOfType<RoundtablePerformancePointsCounter>().Single().ChildrenOfType<OsuSpriteText>()
                                          .Select(t => t.Text.ToString()).ToArray();
    }
}
