// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Logging;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Gameplay
{
    [Description("player pause/fail screens")]
    public partial class TestSceneGameplayMenuOverlay : OsuManualInputManagerTestScene
    {
        private FailOverlay failOverlay = null!;
        private PauseOverlay pauseOverlay = null!;

        private GlobalActionContainer globalActionContainer = null!;

        private bool triggeredRetryButton;

        [BackgroundDependencyLoader]
        private void load(OsuGameBase game)
        {
            Children = new Drawable[]
            {
                globalActionContainer = new GlobalActionContainer(game)
            };
        }

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            triggeredRetryButton = false;

            globalActionContainer.Children = new Drawable[]
            {
                pauseOverlay = new PauseOverlay
                {
                    OnResume = () => Logger.Log(@"Resume"),
                    OnRetry = () =>
                    {
                        Logger.Log(@"Retry");
                        triggeredRetryButton = true;
                    },
                    OnQuit = () => Logger.Log(@"Quit"),
                    GameplayKeys = () => new[] { new osu.Framework.Input.Bindings.KeyCombination(osu.Framework.Input.Bindings.InputKey.Z) },
                },
                failOverlay = new FailOverlay

                {
                    OnRetry = () => Logger.Log(@"Retry"),
                    OnQuit = () => Logger.Log(@"Quit"),
                }
            };

            InputManager.MoveMouseTo(Vector2.Zero);
        });

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("random background", () =>
                ChangeBackgroundColour(new Colour4(RNG.NextSingle(), RNG.NextSingle(), RNG.NextSingle(), 1)));
        }

        [Test]
        public void TestBasic()
        {
            showOverlay();
        }

        /// <summary>Reprise: a gameplay key (K1) clicks the button under the cursor, as in osu!stable.</summary>
        [Test]
        public void TestGameplayKeyClicksHoveredButton()
        {
            showOverlay();

            AddStep("hover retry", () => InputManager.MoveMouseTo(getButton(1)));
            AddStep("press X (not a gameplay key)", () => InputManager.Key(osuTK.Input.Key.X));
            AddAssert("not retried", () => !triggeredRetryButton);
            AddStep("press Z (K1)", () => InputManager.Key(osuTK.Input.Key.Z));
            AddAssert("retried", () => triggeredRetryButton);
        }

        /// <summary>Reprise: the same with osu!stable's pause screen.</summary>
        [Test]
        public void TestGameplayKeyClicksStableButton()
        {
            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddStep("use stable layouts", () => config.SetValue(Configuration.OsuSetting.StablePauseMenu, true));

            showOverlay();

            AddUntilStep("stable pause screen", () => pauseOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().SingleOrDefault()?.IsLoaded == true);
            AddStep("hover retry", () => InputManager.MoveMouseTo(stableButtons(pauseOverlay).ElementAt(1)));
            AddStep("press Z (K1)", () => InputManager.Key(osuTK.Input.Key.Z));
            AddAssert("retried", () => triggeredRetryButton);
            AddStep("stop using stable layouts", () => config.SetValue(Configuration.OsuSetting.StablePauseMenu, false));
        }

        [Resolved]
        private Configuration.OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private Skinning.SkinManager skins { get; set; } = null!;

        [Test]
        public void TestStableLayout()
        {
            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddStep("use stable layouts", () => config.SetValue(Configuration.OsuSetting.StablePauseMenu, true));

            showOverlay();

            // Stable's: continue, retry, back (the skin's images, or ones like stable's default).
            AddUntilStep("stable pause screen", () => pauseOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().SingleOrDefault()?.IsLoaded == true);
            AddAssert("three buttons", () => stableButtons(pauseOverlay).Count() == 3);
            AddStep("click retry", () => stableButtons(pauseOverlay).ElementAt(1).TriggerClick());
            AddAssert("retried", () => triggeredRetryButton);

            AddStep("show fail screen", () => failOverlay.Show());
            AddUntilStep("stable fail screen without continue", () => failOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().SingleOrDefault()?.IsLoaded == true
                                                                       && stableButtons(failOverlay).Count() == 2);

            AddStep("stop using stable layouts", () => config.SetValue(Configuration.OsuSetting.StablePauseMenu, false));
            AddStep("show again", () =>
            {
                pauseOverlay.Hide();
                pauseOverlay.Show();
            });
            AddUntilStep("lazer's again", () => !pauseOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().Any());

            AddStep("reset skin", () => skins.CurrentSkinInfo.SetDefault());
        }

        [Test]
        public void TestStableLayoutFollowsChangesWhileShown()
        {
            Skinning.LegacyGameplayMenu? first = null;

            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddStep("use stable layouts", () => config.SetValue(Configuration.OsuSetting.StablePauseMenu, true));

            showOverlay();
            AddUntilStep("stable pause screen", () => (first = pauseOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().SingleOrDefault())?.IsLoaded == true);

            // Another skin while it's showing: its look straight away.
            AddStep("set lazer's skin", () => skins.CurrentSkinInfo.SetDefault());
            AddUntilStep("lazer's menu", () => !pauseOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().Any());
            AddStep("set legacy skin again", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddUntilStep("stable's again, made anew", () => pauseOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().SingleOrDefault() is { IsLoaded: true } menu && menu != first);

            // osu!stable's font picked (the game follows the setting with StableFont.Enabled).
            AddStep("use stable fonts", () =>
            {
                first = pauseOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().Single();
                Skinning.StableFont.Enabled = true;
                config.SetValue(Configuration.OsuSetting.StableFonts, true);
            });
            AddUntilStep("made anew in Aller", () => pauseOverlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().SingleOrDefault() is { IsLoaded: true } menu && menu != first
                                                     && menu.ChildrenOfType<Graphics.Sprites.OsuSpriteText>().All(t => t.Font.Family == "Aller"));

            AddStep("reset", () =>
            {
                Skinning.StableFont.Enabled = false;
                config.SetValue(Configuration.OsuSetting.StableFonts, false);
                config.SetValue(Configuration.OsuSetting.StablePauseMenu, false);
                skins.CurrentSkinInfo.SetDefault();
            });
        }

        private static System.Collections.Generic.IEnumerable<ClickableContainer> stableButtons(GameplayMenuOverlay overlay) =>
            overlay.ChildrenOfType<Skinning.LegacyGameplayMenu>().Single().ChildrenOfType<ClickableContainer>();

        [Test]
        public void TestAdjustRetryCount()
        {
            showOverlay();

            int retryCount = 0;

            AddRepeatStep("Add retry", () =>
            {
                retryCount++;
                pauseOverlay.Retries = failOverlay.Retries = retryCount;
            }, 10);
        }

        /// <summary>
        /// Tests that pressing enter after an overlay shows doesn't trigger an event because a selection hasn't occurred.
        /// </summary>
        [Test]
        public void TestEnterWithoutSelection()
        {
            showOverlay();

            AddStep("Press select", () => press(GlobalAction.Select));
            AddAssert("Overlay still open", () => pauseOverlay.State.Value == Visibility.Visible);
        }

        /// <summary>
        /// Tests that pressing the up arrow from the initial state selects the last button.
        /// </summary>
        [Test]
        public void TestKeyUpFromInitial()
        {
            showOverlay();

            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("Last button selected", () => pauseOverlay.Buttons.Last().State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that pressing the down arrow from the initial state selects the first button.
        /// </summary>
        [Test]
        public void TestKeyDownFromInitial()
        {
            showOverlay();

            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("First button selected", () => getButton(0).State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that pressing the up arrow repeatedly causes the selected button to wrap correctly.
        /// </summary>
        [Test]
        public void TestKeyUpWrapping()
        {
            AddStep("Show overlay", () => failOverlay.Show());

            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("Last button selected", () => failOverlay.Buttons.Last().State == SelectionState.Selected);
            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("First button selected", () => failOverlay.Buttons.First().State == SelectionState.Selected);
            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("Last button selected", () => failOverlay.Buttons.Last().State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that pressing the down arrow repeatedly causes the selected button to wrap correctly.
        /// </summary>
        [Test]
        public void TestKeyDownWrapping()
        {
            AddStep("Show overlay", () => failOverlay.Show());

            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("First button selected", () => failOverlay.Buttons.First().State == SelectionState.Selected);
            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("Last button selected", () => failOverlay.Buttons.Last().State == SelectionState.Selected);
            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("First button selected", () => failOverlay.Buttons.First().State == SelectionState.Selected);
        }

        /// <summary>
        /// Test that hiding the overlay after hovering a button will reset the overlay to the initial state with no buttons selected.
        /// </summary>
        [Test]
        public void TestHideResets()
        {
            AddStep("Show overlay", () => failOverlay.Show());

            AddStep("Hover first button", () => InputManager.MoveMouseTo(failOverlay.Buttons.First()));
            AddStep("Hide overlay", () => failOverlay.Hide());

            AddAssert("Overlay state is reset", () => failOverlay.Buttons.All(b => b.State == SelectionState.NotSelected));
        }

        /// <summary>
        /// Tests that entering menu with cursor initially on button doesn't selects it immediately.
        /// This is to allow for stable keyboard navigation.
        /// </summary>
        [Test]
        public void TestInitialButtonHover()
        {
            showOverlay();

            AddStep("Hover first button", () => InputManager.MoveMouseTo(getButton(0)));

            AddStep("Hide overlay", () => pauseOverlay.Hide());
            showOverlay();

            AddAssert("First button not selected", () => getButton(0).State == SelectionState.NotSelected);

            AddStep("Move slightly", () => InputManager.MoveMouseTo(InputManager.CurrentState.Mouse.Position + new Vector2(1)));

            AddAssert("First button selected", () => getButton(0).State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that hovering a button that was previously selected with the keyboard correctly selects the new button and deselects the previous button.
        /// </summary>
        [Test]
        public void TestMouseSelectionAfterKeySelection()
        {
            showOverlay();

            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddStep("Hover second button", () => InputManager.MoveMouseTo(getButton(1)));
            AddAssert("First button not selected", () => getButton(0).State == SelectionState.NotSelected);
            AddAssert("Second button selected", () => getButton(1).State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that pressing a key after selecting a button with a hover event correctly selects a new button and deselects the previous button.
        /// </summary>
        [Test]
        public void TestKeySelectionAfterMouseSelection()
        {
            AddStep("Show overlay", () =>
            {
                pauseOverlay.Show();
            });

            AddStep("Hover second button", () => InputManager.MoveMouseTo(getButton(1)));
            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("Second button not selected", () => getButton(1).State == SelectionState.NotSelected);
            AddAssert("First button selected", () => getButton(0).State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that deselecting with the mouse by losing hover will reset the overlay to the initial state.
        /// </summary>
        [Test]
        public void TestMouseDeselectionResets()
        {
            showOverlay();

            AddStep("Hover second button", () => InputManager.MoveMouseTo(getButton(1)));
            AddStep("Unhover second button", () => InputManager.MoveMouseTo(Vector2.Zero));
            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("First button selected", () => getButton(0).State == SelectionState.Selected); // Initial state condition
        }

        /// <summary>
        /// Tests that clicking on a button correctly causes a click event for that button.
        /// </summary>
        [Test]
        public void TestClickSelection()
        {
            showOverlay();

            AddStep("Click retry button", () => getButton(1).TriggerClick());

            AddAssert("Retry was triggered", () => triggeredRetryButton);
            AddAssert("Overlay is closed", () => pauseOverlay.State.Value == Visibility.Hidden);
        }

        /// <summary>
        /// Tests that pressing the enter key with a button selected correctly causes a click event for that button.
        /// </summary>
        [Test]
        public void TestEnterKeySelection()
        {
            showOverlay();

            AddStep("Select second button", () =>
            {
                InputManager.Key(Key.Down);
                InputManager.Key(Key.Down);
            });

            AddStep("Press enter", () => InputManager.Key(Key.Enter));

            AddAssert("Retry was triggered", () => triggeredRetryButton);
            AddAssert("Overlay is closed", () => pauseOverlay.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestSelectionResetOnVisibilityChange()
        {
            showOverlay();
            AddStep("Select last button", () => InputManager.Key(Key.Up));

            hideOverlay();
            showOverlay();

            AddAssert("No button selected",
                () => pauseOverlay.Buttons.All(button => button.State == SelectionState.NotSelected));
        }

        private void showOverlay() => AddStep("Show overlay", () => pauseOverlay.Show());
        private void hideOverlay() => AddStep("Hide overlay", () => pauseOverlay.Hide());

        private DialogButton getButton(int index) => pauseOverlay.Buttons.Skip(index).First();

        private void press(GlobalAction action)
        {
            globalActionContainer.TriggerPressed(action);
            globalActionContainer.TriggerReleased(action);
        }
    }
}
