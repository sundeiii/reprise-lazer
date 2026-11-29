// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Overlays.Volume;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays
{
    [Cached]
    public partial class VolumeOverlay : VisibilityContainer
    {
        public Bindable<bool> IsMuted { get; } = new Bindable<bool>();

        private const float offset = 10;

        private VolumeMeter volumeMeterMaster = null!;
        private VolumeMeter volumeMeterEffect = null!;
        private VolumeMeter volumeMeterMusic = null!;
        private VolumeMeter volumeMeterHitsound = null!;

        // ReSharper disable once NotAccessedField.Local
        private Bindable<double> volumeGameplay = null!;

        private SelectionCycleFillFlowContainer<VolumeMeter> volumeMeters = null!;

        // Reprise: osu!stable's volume control instead of these meters (OsuSetting.StableVolumeControl, with a legacy skin).
        private Container lazerContent = null!;
        private LegacyVolumeControl stable2015Control = null!;
        private StableVolumeControl stableCurrentControl = null!;
        private Bindable<bool> stableVolumeControl = null!;
        private Bindable<StableVolumeStyle> stableVolumeStyle = null!;

        // The one in use (its style's).
        private IStableVolumeControl stableControl => stableVolumeStyle.Value == StableVolumeStyle.Stable2015 ? stable2015Control : stableCurrentControl;

        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        private bool stable => stableVolumeControl.Value && skinManager.CurrentSkin.Value is LegacySkin;

        [BackgroundDependencyLoader]
        private void load(AudioManager audio, OsuColour colours, OsuConfigManager config)
        {
            // Reprise: the whole screen (stable's control is at the bottom in the middle); only the meters themselves take the mouse.
            RelativeSizeAxes = Axes.Both;
            stableVolumeControl = config.GetBindable<bool>(OsuSetting.StableVolumeControl);
            stableVolumeStyle = config.GetBindable<StableVolumeStyle>(OsuSetting.StableVolumeStyle);

            Add(lazerContent = new Container
            {
                AutoSizeAxes = Axes.X,
                RelativeSizeAxes = Axes.Y,
            });

            lazerContent.AddRange(new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Y,
                    Width = 300,
                    Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.75f), Color4.Black.Opacity(0))
                },
                new FillFlowContainer
                {
                    Direction = FillDirection.Vertical,
                    AutoSizeAxes = Axes.Both,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Spacing = new Vector2(0, offset),
                    Margin = new MarginPadding { Left = offset },
                    Children = new Drawable[]
                    {
                        volumeMeters = new SelectionCycleFillFlowContainer<VolumeMeter>
                        {
                            Direction = FillDirection.Vertical,
                            AutoSizeAxes = Axes.Both,
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Spacing = new Vector2(0, offset),
                            Children = new[]
                            {
                                volumeMeterMaster = new MasterVolumeMeter(AudioSettingsStrings.MasterVolume.ToUpper(), 140, colours.PinkDarker) { IsMuted = { BindTarget = IsMuted }, },
                                volumeMeterMusic = new VolumeMeter(AudioSettingsStrings.MusicVolume.ToUpper(), 100, colours.BlueDarker),
                                volumeMeterEffect = new VolumeMeter(AudioSettingsStrings.EffectVolume.ToUpper(), 100, colours.BlueDarker),
                                volumeMeterHitsound = new VolumeMeter(AudioSettingsStrings.HitsoundVolume.ToUpper(), 100, colours.BlueDarker),
                            }
                        },
                    },
                },
            });

            volumeMeterMaster.Bindable.BindTo(audio.Volume);
            volumeMeterEffect.Bindable.BindTo(audio.VolumeSample);
            volumeMeterMusic.Bindable.BindTo(audio.VolumeTrack);
            volumeMeterHitsound.Bindable.BindTo(volumeGameplay = config.GetBindable<double>(OsuSetting.HitsoundVolume));

            Add(stable2015Control = new LegacyVolumeControl(volumeMeterEffect.Bindable, volumeMeterMaster.Bindable, volumeMeterMusic.Bindable));
            Add(stableCurrentControl = new StableVolumeControl(volumeMeterEffect.Bindable, volumeMeterMaster.Bindable, volumeMeterMusic.Bindable));

            foreach (var control in new IStableVolumeControl[] { stable2015Control, stableCurrentControl })
            {
                control.Hidden += () =>
                {
                    if (stable && control == stableControl)
                        Hide();
                };
            }

            // Another style picked: the other one goes.
            stableVolumeStyle.BindValueChanged(_ =>
            {
                stable2015Control.HideNow();
                stableCurrentControl.HideNow();
            });
        }

        public override bool ReceivePositionalInputAt(osuTK.Vector2 screenSpacePos) =>
            stable ? stableControl.ReceivePositionalInputAt(screenSpacePos) : lazerContent.ReceivePositionalInputAt(screenSpacePos);

        protected override void LoadComplete()
        {
            base.LoadComplete();

            foreach (var volumeMeter in volumeMeters)
            {
                volumeMeter.Bindable.ValueChanged += _ =>
                {
                    // Stable's comes up from its own keys and scrolling only (not as settings' sliders move).
                    if (!stable)
                        Show();
                };
            }
        }

        public bool Adjust(GlobalAction action, float amount = 1, bool isPrecise = false)
        {
            if (!IsLoaded) return false;

            if (stable && action != GlobalAction.ToggleMute)
            {
                if (action is GlobalAction.NextVolumeMeter or GlobalAction.PreviousVolumeMeter && State.Value != Visibility.Visible)
                    return false;

                // Its own first (the first press only brings it up), then the overlay it's in.
                bool handled = stableControl.Adjust(action, amount, isPrecise);
                base.Show();
                return handled;
            }

            switch (action)
            {
                case GlobalAction.DecreaseVolume:
                    if (State.Value == Visibility.Hidden)
                        Show();
                    else
                        volumeMeters.Selected?.Decrease(amount, isPrecise);
                    return true;

                case GlobalAction.IncreaseVolume:
                    if (State.Value == Visibility.Hidden)
                        Show();
                    else
                        volumeMeters.Selected?.Increase(amount, isPrecise);
                    return true;

                case GlobalAction.NextVolumeMeter:
                    if (State.Value != Visibility.Visible)
                        return false;

                    volumeMeters.SelectNext();
                    Show();
                    return true;

                case GlobalAction.PreviousVolumeMeter:
                    if (State.Value != Visibility.Visible)
                        return false;

                    volumeMeters.SelectPrevious();
                    Show();
                    return true;

                case GlobalAction.ToggleMute:
                    Show();
                    volumeMeters.OfType<MasterVolumeMeter>().First().ToggleMute();
                    return true;
            }

            return false;
        }

        public void FocusMasterVolume()
        {
            volumeMeters.Select(volumeMeterMaster);
        }

        public override void Show()
        {
            // Focus on the master meter as a default if previously hidden
            if (State.Value == Visibility.Hidden)
                FocusMasterVolume();

            if (State.Value == Visibility.Visible)
                schedulePopOut();

            base.Show();
        }

        protected override void PopIn()
        {
            ClearTransforms();

            lazerContent.Alpha = stable ? 0 : 1;

            if (stable)
            {
                // Stable's comes and goes on its own.
                Alpha = 1;
                stableControl.Touch();
                return;
            }

            this.FadeIn(100);

            schedulePopOut();
        }

        protected override void PopOut()
        {
            this.FadeOut(100);
        }

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            if (stable)
                return base.OnMouseMove(e);

            // keep the scheduled event correctly timed as long as we have movement.
            schedulePopOut();
            return base.OnMouseMove(e);
        }

        protected override bool OnHover(HoverEvent e)
        {
            if (stable)
                return base.OnHover(e);

            schedulePopOut();
            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            if (!stable)
                schedulePopOut();
            base.OnHoverLost(e);
        }

        private ScheduledDelegate? popOutDelegate;

        private void schedulePopOut()
        {
            popOutDelegate?.Cancel();
            this.Delay(1000).Schedule(() =>
            {
                if (!IsHovered)
                    Hide();
            }, out popOutDelegate);
        }
    }
}
