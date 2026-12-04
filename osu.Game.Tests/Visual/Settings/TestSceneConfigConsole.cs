// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;
using osu.Game.Overlays.Settings.Sections.Gameplay;
using osu.Game.Overlays.Settings.Sections.General;
using osu.Game.Rulesets;
using osu.Game.Skinning;

namespace osu.Game.Tests.Visual.Settings
{
    /// <summary>
    /// Reprise: the console and configs, as CS has them. The console at the top (as shift+` brings it in the game); below,
    /// the Configs panel and some settings as the game shows them (the same settings), to see commands change them.
    /// </summary>
    public partial class TestSceneConfigConsole : OsuTestScene
    {
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Purple);

        [Resolved]
        private RulesetStore rulesets { get; set; } = null!;

        [Resolved]
        private IRulesetConfigCache rulesetConfigs { get; set; } = null!;

        [Resolved]
        private GameHost host { get; set; } = null!;

        private Storage storage = null!;
        private OsuConfigManager config = null!;
        private ConfigConsole console = null!;
        private ConsoleOverlay overlay = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create console", () =>
            {
                storage = LocalStorage.GetStorageForDirectory($@"console-test-{Guid.NewGuid()}");
                config = new OsuConfigManager(storage);

                Realm.Write(r => r.RemoveAll<RealmKeyBinding>());
                new RealmKeyBindingStore(Realm, new ReadableKeyCombinationProvider()).Register(new GlobalActionContainer(null), rulesets.AvailableRulesets);

                console = new ConfigConsole(storage, config, rulesets, rulesetConfigs, Realm, host);

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(OsuConfigManager), config),
                        (typeof(ConfigConsole), console),
                    },
                    Children = new Drawable[]
                    {
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Top = 360 },
                            ColumnDimensions = new[] { new Dimension(GridSizeMode.Absolute, SettingsPanel.PANEL_WIDTH), new Dimension(GridSizeMode.Absolute, 40), new Dimension(GridSizeMode.Absolute, SettingsPanel.PANEL_WIDTH) },
                            Content = new[]
                            {
                                new Drawable?[]
                                {
                                    column(new ConfigSettings()),
                                    null,
                                    column(new BackgroundSettings(), new HUDSettings()),
                                }
                            }
                        },
                        overlay = new ConsoleOverlay(),
                    }
                };
            });

            AddStep("show the console", () => overlay.Show());
        }

        private static Drawable column(params Drawable[] sections) => new OsuScrollContainer(Direction.Vertical)
        {
            RelativeSizeAxes = Axes.Both,
            Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Children = sections,
            }
        };

        private void run(string command) => AddStep(command, () => console.Execute(command));

        private bool printedError => console.Log.Any(l => l.Type == ConsoleLineType.Error);

        [Test]
        public void TestSettingsByName()
        {
            run("help");
            run("dim_level 1");
            AddAssert("dim 100%", () => config.Get<double>(OsuSetting.DimLevel), () => Is.EqualTo(1));

            run("dim 0.25");
            AddAssert("\"dim\" is dim_level", () => config.Get<double>(OsuSetting.DimLevel), () => Is.EqualTo(0.25));

            run("stable_progress_display bottom");
            AddAssert("bottom bar", () => config.Get<LegacyProgressDisplay>(OsuSetting.StableProgressDisplay), () => Is.EqualTo(LegacyProgressDisplay.Bottom));

            run("hit_lighting 0");
            AddAssert("hit lighting off", () => config.Get<bool>(OsuSetting.HitLighting), () => Is.False);

            run("dim");
            AddAssert("shows it, and its default", () => console.Log.Any(l => l.Text.Contains("\"dim_level\" = \"0.25\" (default", StringComparison.Ordinal)));

            AddAssert("no errors yet", () => !printedError);

            run("stable_progress_display sideways");
            AddAssert("a choice it doesn't have: says which there are", () => console.Log.Last(l => l.Type == ConsoleLineType.Error).Text.Contains("pie, top_right", StringComparison.Ordinal));

            run("dim_levle 1");
            AddAssert("a typo: unknown", () => console.Log.Last(l => l.Type == ConsoleLineType.Error).Text.Contains("Unknown", StringComparison.Ordinal));

            run("toggle hit_lighting");
            AddAssert("toggled back on", () => config.Get<bool>(OsuSetting.HitLighting), () => Is.True);

            run("find progress");
            run("osu_snaking_in_sliders");
        }

        [Test]
        public void TestWriteAndExec()
        {
            run("dim 0.9; stable_progress_display top_right");
            run("bind osu left_button c mouse1");
            run("writecfg relax");

            AddAssert("written: only what's changed", () =>
            {
                string text = console.ReadConfig("relax")!;
                return text.Contains("dim_level 0.9", StringComparison.Ordinal)
                       && text.Contains("stable_progress_display top_right", StringComparison.Ordinal)
                       && text.Contains("bind osu left_button c mouse1", StringComparison.Ordinal)
                       && !text.Contains("blur_level", StringComparison.Ordinal);
            });

            run("reset dim_level stable_progress_display; bind osu left_button z");
            AddAssert("dim back", () => config.Get<double>(OsuSetting.DimLevel), () => Is.Not.EqualTo(0.9));

            run("exec relax");
            AddAssert("dim from relax", () => config.Get<double>(OsuSetting.DimLevel), () => Is.EqualTo(0.9));
            AddAssert("bar from relax", () => config.Get<LegacyProgressDisplay>(OsuSetting.StableProgressDisplay), () => Is.EqualTo(LegacyProgressDisplay.TopRight));
            AddAssert("keys from relax", () => osuLeftButton(), () => Is.EqualTo(new[] { "C", "MouseLeft" }));

            run("binds osu");
            AddAssert("no errors", () => !printedError);
        }

        [Test]
        public void TestBindsKeptOverRestart()
        {
            run("bind osu left_button c");
            AddAssert("one key", () => osuLeftButton(), () => Is.EqualTo(new[] { "C" }));

            AddStep("game starts again", () => new RealmKeyBindingStore(Realm, new ReadableKeyCombinationProvider()).Register(new GlobalActionContainer(null), rulesets.AvailableRulesets));
            AddAssert("still one key (the second default not put back)", () => osuLeftButton(), () => Is.EqualTo(new[] { "C" }));

            run("unbind osu left_button");
            AddAssert("no keys", () => osuLeftButton(), () => Is.Empty);

            run("bind osu smoke ctrl+q");
            run("bind mania4k key1 d");
            run("bind global quick_retry f2");
            AddAssert("no errors", () => !printedError);
        }

        [Test]
        public void TestShareCodes()
        {
            string code = string.Empty;

            run("dim 0.6; blur 0.5; bind osu left_button q w");
            AddStep("share", () =>
            {
                console.Execute("share");
                code = console.Log.Single(l => l.Text.StartsWith(ConfigConsole.SHARE_PREFIX, StringComparison.Ordinal)).Text;
            });
            AddAssert("one short line", () => code.Length, () => Is.LessThan(200));

            run("reset dim blur; bind osu left_button z x");
            AddStep("someone imports it", () => console.Execute($"import {code} friend"));
            AddAssert("saved as friend.cfg", () => console.Configs, () => Does.Contain("friend"));

            run("exec friend");
            AddAssert("their dim and blur", () => config.Get<double>(OsuSetting.DimLevel) == 0.6 && config.Get<double>(OsuSetting.BlurLevel) == 0.5);
            AddAssert("their keys", () => osuLeftButton(), () => Is.EqualTo(new[] { "Q", "W" }));

            run("import RPR1-notacode");
            AddAssert("a bad code: said so", () => console.Log.Last(l => l.Type == ConsoleLineType.Error).Text.Contains("isn't a share code", StringComparison.Ordinal));
        }

        [Test]
        public void TestShareCodesKeepTheirName()
        {
            string code = string.Empty;

            run("dim 0.4; writecfg tourney_stream");
            AddStep("share it", () =>
            {
                console.Execute("share tourney_stream");
                code = console.Log.Last(l => l.Text.StartsWith(ConfigConsole.SHARE_PREFIX, StringComparison.Ordinal)).Text;
            });

            AddStep("only someone else has it", () => console.DeleteConfig("tourney_stream"));
            AddStep("they import it, no name given", () => console.Execute($"import {code}"));
            AddAssert("saved under its own name", () => console.Configs, () => Does.Contain("tourney_stream"));

            AddStep("pasted again", () => console.Execute($"import {code}"));
            AddAssert("not saved twice", () => console.Configs.Count(c => c.StartsWith("tourney_stream", StringComparison.Ordinal)), () => Is.EqualTo(1));

            AddStep("a code pasted as the name", () => console.ImportShareCode(code, code));
            AddAssert("still its own name", () => console.Configs.Any(c => c.StartsWith(ConfigConsole.SHARE_PREFIX, StringComparison.OrdinalIgnoreCase)), () => Is.False);
        }

        [Test]
        public void TestRename()
        {
            run("dim 0.35; writecfg old_one");
            run("rename old_one new_one");
            AddAssert("renamed", () => console.Configs.Contains("new_one") && !console.Configs.Contains("old_one"));
            AddAssert("kept what's in it", () => console.ReadConfig("new_one"), () => Does.Contain("dim_level 0.35"));

            run("writecfg other; rename other new_one");
            AddAssert("not over another", () => console.Log.Last(l => l.Type == ConsoleLineType.Error).Text.Contains("already", StringComparison.Ordinal));
        }

        [Test]
        public void TestExecLoops()
        {
            AddStep("a config that execs itself", () => console.SaveConfig("loop", "dim 0.3\nexec loop\n"));
            run("exec loop");
            AddAssert("stopped, said why", () => console.Log.Any(l => l.Text.Contains("too deep", StringComparison.Ordinal)));
            AddAssert("ran it", () => config.Get<double>(OsuSetting.DimLevel), () => Is.EqualTo(0.3));
        }

        [Test]
        public void TestComplete()
        {
            AddAssert("dim_", () => console.Complete("dim_"), () => Does.Contain("dim_level"));
            AddAssert("bind o", () => console.Complete("bind o"), () => Does.Contain("osu"));
            AddAssert("bind osu left", () => console.Complete("bind osu left"), () => Does.Contain("left_button"));
            AddAssert("stable_progress_display b", () => console.Complete("stable_progress_display b"), () => Does.Contain("bottom").And.Contain("bottom_right"));
        }

        private string[] osuLeftButton() => Realm.Run(r => r.All<RealmKeyBinding>()
                                                           .Where(b => b.RulesetName == "osu" && b.Variant == 0)
                                                           .AsEnumerable()
                                                           .Where(b => b.ActionInt == 0)
                                                           .SelectMany(b => b.KeyCombination.Keys)
                                                           .Where(k => k != InputKey.None)
                                                           .Select(k => k.ToString())
                                                           .ToArray());
    }
}
