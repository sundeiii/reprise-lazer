// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Input;
using osu.Framework.Input.StateChanges;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Input.Handlers;
using osu.Game.Replays;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Configuration;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osuTK;
using static osu.Game.Input.Handlers.ReplayInputHandler;

namespace osu.Game.Rulesets.Osu.UI
{
    public partial class DrawableOsuRuleset : DrawableRuleset<OsuHitObject>
    {
        private Bindable<bool>? cursorHideEnabled;

        public new OsuInputManager KeyBindingInputManager =>
            (OsuInputManager)base.KeyBindingInputManager;

        public new OsuPlayfield Playfield =>
            (OsuPlayfield)base.Playfield;

        protected new OsuRulesetConfigManager Config =>
            (OsuRulesetConfigManager)base.Config;

        // Hidden Relax state.
        private readonly RelaxHitTiming relaxTiming = new RelaxHitTiming();

        private bool relaxWasEnabled;
        private bool relaxIsDown;
        private bool relaxWasLeft;
        private double relaxLastStateChangeTime;

        // Companion Relax tapping like a real player (GameplayOverrides.RelaxTappingProfileName); null for perfect tapping.
        private RelaxTapper? overrideTapper;
        private string overrideProfileName = string.Empty;
        private RelaxTappingProfile? overrideProfile;
        private bool overrideCopyTiming;

        // Aim correction glides the cursor onto this circle, from where it was when the pull locked on, reaching it by the hit.
        // How long before the hit the glide begins, and the ease it follows, come from the picked player's measured aim
        // (RelaxTappingProfile.AimMovement, from their replays) so it moves like them; without one, this short window and a smoothstep.
        private const double aim_correction_lead_fallback = 35;

        // The farthest a pull ever covers (AimCorrectionStrength caps at 60): the start distance the player's approach timing is read at.
        private const double aim_pull_cap = 60;

        private DrawableHitCircle? aimCorrectionCircle;
        private Vector2 aimCorrectionStart;
        private double aimCorrectionLockTime;

        // The aim correction moves like xootynator by default — you don't have to pick her as the companion player. If the picked
        // player has their own measured aim, it uses theirs instead; otherwise (anyone, or no one, picked) it stays xootynator's.
        private static readonly RelaxTappingProfile.AimMovement? default_aim_movement = RelaxTappingProfile.Load("xootynator")?.Aim;
        private string? aimProfileName;
        private RelaxTappingProfile.AimMovement? aimMovement = default_aim_movement;

        // While a glide is in progress we block the user's own cursor movement (as Autopilot does), so the glide is the only
        // thing writing the cursor position. Otherwise the pass-through input manager re-pushes the user's live position every
        // frame (it requires high-frequency mouse position) and our override has to fight it back each frame — which reads as
        // constant jitter under raw input, where the user's position diverges fast from the glide.
        private bool aimCorrectionBlockedMovement;

        public DrawableOsuRuleset(
            Ruleset ruleset,
            IBeatmap beatmap,
            IReadOnlyList<Mod>? mods = null)
            : base(ruleset, beatmap, mods)
        {
        }

        [BackgroundDependencyLoader]
        private void load(ReplayPlayer? replayPlayer)
        {
            if (replayPlayer != null)
            {
                ReplayAnalysisOverlay analysisOverlay;

                PlayfieldAdjustmentContainer.Add(
                    analysisOverlay =
                        new ReplayAnalysisOverlay(
                            replayPlayer.Score.Replay));

                Overlays.Add(
                    analysisOverlay.CreateProxy().With(
                        proxy =>
                            proxy.Depth =
                                float.NegativeInfinity));

                replayPlayer.AddSettings(
                    new ReplayAnalysisSettings(Config));

                cursorHideEnabled =
                    Config.GetBindable<bool>(
                        OsuRulesetSetting
                            .ReplayCursorHideEnabled);

                cursorHideEnabled.BindValueChanged(
                    enabled =>
                        Playfield.Cursor.FadeTo(
                            enabled.NewValue ? 0 : 1),
                    true);
            }
        }

        protected override void Update()
        {
            base.Update();

            updateOverrideRelax();
            updateOverrideAimCorrection();
        }

        private void updateOverrideRelax()
        {
            bool enabled = GameplayOverrides.Relax;

            /*
             * Never generate Relax input while watching a replay.
             */
            bool hasReplay =
                KeyBindingInputManager.ReplayInputHandler != null;

            if (hasReplay)
            {
                if (relaxWasEnabled)
                    disableOverrideRelax();

                relaxWasEnabled = false;
                return;
            }

            /*
             * Detect live setting changes.
             */
            if (enabled != relaxWasEnabled)
            {
                relaxWasEnabled = enabled;

                if (enabled)
                    enableOverrideRelax();
                else
                    disableOverrideRelax();
            }

            if (!enabled)
                return;

            /*
             * Reprise: a picked tapping profile taps like that player; otherwise the simple alternating press below.
             */
            string profileName = GameplayOverrides.RelaxTappingProfileName;

            if (profileName != overrideProfileName)
            {
                overrideProfileName = profileName;
                overrideProfile = RelaxTappingProfile.Load(string.IsNullOrEmpty(profileName) ? null : profileName);
                overrideTapper?.ReleaseAll();
                overrideTapper = null;
            }

            if (overrideProfile != null)
            {
                if (overrideTapper == null || overrideCopyTiming != GameplayOverrides.RelaxCopyTiming)
                {
                    releaseRelaxInput();
                    overrideTapper?.ReleaseAll();
                    overrideCopyTiming = GameplayOverrides.RelaxCopyTiming;
                    overrideTapper = new RelaxTapper(KeyBindingInputManager, Beatmap.HitObjects, overrideRelaxRate(), overrideProfile, overrideCopyTiming);
                }

                overrideTapper.Update(Playfield);
                return;
            }

            if (overrideTapper != null)
            {
                overrideTapper.ReleaseAll();
                overrideTapper = null;
            }

            bool requiresHold = false;
            bool requiresHit = false;

            double time = Playfield.Clock.CurrentTime;

            foreach (DrawableOsuHitObject drawable in
                     Playfield.HitObjectContainer
                              .AliveObjects
                              .OfType<DrawableOsuHitObject>())
            {
                /*
                 * Not close enough to the object's hit time.
                 */
                if (time <
                    drawable.HitObject.StartTime -
                    OsuModRelax.RELAX_LENIENCY)
                {
                    break;
                }

                if (drawable.Judged)
                    forgetRelaxTiming(drawable);

                /*
                 * Already judged, or beyond the object's
                 * hittable duration.
                 */
                if (drawable.IsHit ||
                    drawable.HitObject is IHasDuration duration &&
                    time > duration.EndTime)
                {
                    continue;
                }

                switch (drawable)
                {
                    case DrawableHitCircle circle:
                        handleHitCircle(circle);
                        break;

                    case DrawableSlider slider:
                        /*
                         * Handles overlapping / 2B slider heads.
                         */
                        if (!slider.HeadCircle.IsHit)
                            handleHitCircle(slider.HeadCircle);

                        /*
                         * Holding presses the key, which would hit the slider
                         * head early, so only hold once the hit time is reached.
                         */
                        if (time >=
                            getRelaxHitTime(
                                slider.HeadCircle.HitObject))
                        {
                            requiresHold |=
                                slider.SliderInputManager
                                      .IsMouseInFollowArea(
                                          slider.Tracking.Value);
                        }

                        break;

                    case DrawableSpinner spinner:
                        requiresHold |=
                            spinner.HitObject.SpinsRequired > 0;
                        break;
                }
            }

            if (requiresHit)
            {
                changeRelaxState(false, time);
                changeRelaxState(true, time);
            }

            if (requiresHold)
            {
                changeRelaxState(true, time);
            }
            else if (relaxIsDown &&
                     time - relaxLastStateChangeTime >
                     AutoGenerator.KEY_UP_DELAY)
            {
                changeRelaxState(false, time);
            }

            void handleHitCircle(
                DrawableHitCircle circle)
            {
                if (!circle.HitArea.IsHovered)
                    return;

                double hitTime =
                    getRelaxHitTime(circle.HitObject);

                if (time < hitTime)
                    return;

                Debug.Assert(
                    circle.HitObject.HitWindows != null);

                requiresHit |=
                    circle.HitObject.HitWindows.CanBeHit(
                        time -
                        circle.HitObject.StartTime);
            }
        }

        private double getRelaxHitTime(OsuHitObject hitObject) =>
            relaxTiming.GetHitTime(
                hitObject,
                GameplayOverrides.RelaxOffset,
                GameplayOverrides.RelaxJitter);

        private double overrideRelaxRate() =>
            Mods.OfType<IApplicableToRate>().Aggregate(1.0, (r, m) => m.ApplyToRate(0, r));

        private void forgetRelaxTiming(DrawableOsuHitObject drawable)
        {
            relaxTiming.Forget(drawable.HitObject);

            if (drawable is DrawableSlider slider)
                relaxTiming.Forget(slider.HeadCircle.HitObject);
        }

        private void updateOverrideAimCorrection()
        {
            if (!GameplayOverrides.AimAssist || KeyBindingInputManager.ReplayInputHandler != null)
            {
                releaseAimCorrection();
                return;
            }

            // Default to xootynator's aim; a picked player with their own measured aim uses theirs instead.
            string profileName = GameplayOverrides.RelaxTappingProfileName;

            if (profileName != aimProfileName)
            {
                aimProfileName = profileName;
                aimMovement = RelaxTappingProfile.Load(profileName)?.Aim ?? default_aim_movement;
            }

            double time = Playfield.Clock.CurrentTime;

            DrawableOsuHitObject? target =
                Playfield.HitObjectContainer.AliveObjects
                         .OfType<DrawableOsuHitObject>()
                         .Where(drawable => !drawable.IsHit)
                         .OrderBy(drawable => drawable.HitObject.StartTime)
                         .FirstOrDefault();

            if (target == null || target is DrawableSpinner)
            {
                releaseAimCorrection();
                return;
            }

            DrawableHitCircle? targetCircle = getJudgementCircle(target);

            if (aimCorrectionCircle?.IsHit == true)
                aimCorrectionCircle = null;

            if (targetCircle == null || targetCircle.IsHit)
            {
                releaseAimCorrection();
                return;
            }

            /*
             * Relax clicks at its hit time, so aim at that; otherwise at the object's start.
             * Rather than stable Skooter's instant jump to the circle (held for a couple of
             * updates), glide the cursor onto it over a short window before the hit, from where
             * the cursor was when the window opened, so it arrives there smoothly by the hit.
             */
            double hitTime = GameplayOverrides.Relax
                ? getRelaxHitTime(targetCircle.HitObject)
                : targetCircle.HitObject.StartTime;

            // When the glide may begin: the player's own approach duration (real ms), converted to the gameplay clock (map ms,
            // which runs rate times faster), so a DT play glides over the same real time they did. A snappy fallback without a profile.
            double leadReal = aimMovement?.ApproachMs(aim_pull_cap) ?? aim_correction_lead_fallback;
            double lead = Math.Clamp(leadReal, 25, 150) * overrideRelaxRate();

            if (time < hitTime - lead)
            {
                releaseAimCorrection();
                return;
            }

            Vector2 cursorPosition =
                Playfield.ToLocalSpace(
                    KeyBindingInputManager.CurrentState.Mouse.Position);

            if (targetCircle != aimCorrectionCircle)
            {
                /*
                 * Starting on a new circle: not if the cursor is already over a hittable one
                 * (stable's FindCircleAt(..., hittableRangeOnly: true) == null), nor if the
                 * circle is further than the pull range from where the cursor is now.
                 */
                if (isCursorOverHittableCircle(cursorPosition, time))
                {
                    releaseAimCorrection();
                    return;
                }

                float correctionRange =
                    GameplayOverrides.AimCorrectionStrength.Value;

                if (GameplayOverrides.AimCorrectionRelative)
                    correctionRange += (float)targetCircle.HitObject.Radius + 1;

                correctionRange = Math.Min(correctionRange, 60f);

                if (Vector2.Distance(cursorPosition, targetCircle.Position) > correctionRange)
                {
                    releaseAimCorrection();
                    return;
                }

                aimCorrectionCircle = targetCircle;
                aimCorrectionStart = cursorPosition;
                aimCorrectionLockTime = time;
            }

            // The glide is the only thing that should move the cursor now; block the user's own movement so the
            // pass-through input manager stops re-pushing their live position on top of ours every frame (the fight
            // that reads as jitter under raw input). Restored the moment we stop correcting (releaseAimCorrection).
            if (!aimCorrectionBlockedMovement)
            {
                KeyBindingInputManager.AllowUserCursorMovement = false;
                aimCorrectionBlockedMovement = true;
            }

            // Ease from where the cursor was when the pull locked on to the circle, reaching it by the hit — so a late
            // lock (the cursor only just came into range) still lands on time, just over a shorter, quicker glide. The ease
            // is the player's measured closing curve (their velocity profile), so it flows on like them instead of the
            // maths smoothstep that decelerated to a dead stop on every circle; a smoothstep still stands in without a profile.
            double span = hitTime - aimCorrectionLockTime;
            double progress = span > 0 ? Math.Clamp((time - aimCorrectionLockTime) / span, 0, 1) : 1;
            float eased = (float)(aimMovement?.Closing(progress) ?? progress * progress * (3 - 2 * progress));
            Vector2 glided = aimCorrectionStart + (targetCircle.Position - aimCorrectionStart) * eased;

            KeyBindingInputManager.ApplyAimCorrection(Playfield.ToScreenSpace(glided));
        }

        // Gives the player back control of the cursor whenever no glide is in progress.
        private void releaseAimCorrection()
        {
            aimCorrectionCircle = null;

            if (aimCorrectionBlockedMovement)
            {
                KeyBindingInputManager.AllowUserCursorMovement = true;
                aimCorrectionBlockedMovement = false;
            }
        }

        private bool isCursorOverHittableCircle(
            Vector2 cursorPosition,
            double currentTime)
        {
            foreach (DrawableOsuHitObject drawable in
                     Playfield.HitObjectContainer
                              .AliveObjects
                              .OfType<DrawableOsuHitObject>())
            {
                DrawableHitCircle? circle =
                    getJudgementCircle(drawable);

                if (circle == null)
                    continue;

                if (!isCircleHittable(
                        circle,
                        currentTime))
                {
                    continue;
                }

                float distance =
                    Vector2.Distance(
                        cursorPosition,
                        circle.Position);

                if (distance <=
                    circle.HitObject.Radius)
                {
                    return true;
                }
            }

            return false;
        }

        private static DrawableHitCircle?
            getJudgementCircle(
                DrawableOsuHitObject drawable)
        {
            return drawable switch
            {
                DrawableHitCircle circle =>
                    circle,

                DrawableSlider slider
                    when !slider.HeadCircle.IsHit =>
                    slider.HeadCircle,

                _ => null,
            };
        }

        private static bool isCircleHittable(
            DrawableHitCircle circle,
            double currentTime)
        {
            if (circle.IsHit)
                return false;

            if (circle.HitObject.HitWindows == null)
                return false;

            return circle.HitObject
                         .HitWindows
                         .CanBeHit(
                             currentTime -
                             circle.HitObject.StartTime);
        }

        private void enableOverrideRelax()
        {
            /*
             * Prevent physical keyboard/mouse tapping from
             * being sent as gameplay input while hidden
             * Relax is active.
             */
            KeyBindingInputManager.AllowGameplayInputs =
                false;

            /*
             * Start from a released input state.
             */
            releaseRelaxInput();
        }

        private void disableOverrideRelax()
        {
            /*
             * Release any generated key before restoring
             * normal tapping.
             */
            releaseRelaxInput();

            overrideTapper?.ReleaseAll();
            overrideTapper = null;
            overrideProfileName = string.Empty;
            overrideProfile = null;

            KeyBindingInputManager.AllowGameplayInputs =
                true;
        }

        private void changeRelaxState(
            bool down,
            double time)
        {
            if (relaxIsDown == down)
                return;

            relaxIsDown = down;
            relaxLastStateChangeTime = time;

            var state = new ReplayState<OsuAction>
            {
                PressedActions =
                    new List<OsuAction>()
            };

            if (down)
            {
                state.PressedActions.Add(
                    relaxWasLeft
                        ? OsuAction.LeftButton
                        : OsuAction.RightButton);

                relaxWasLeft = !relaxWasLeft;
            }

            state.Apply(
                KeyBindingInputManager.CurrentState,
                KeyBindingInputManager);
        }

        private void releaseRelaxInput()
        {
            if (!relaxIsDown)
                return;

            relaxIsDown = false;

            var state = new ReplayState<OsuAction>
            {
                PressedActions =
                    new List<OsuAction>()
            };

            state.Apply(
                KeyBindingInputManager.CurrentState,
                KeyBindingInputManager);
        }

        public override DrawableHitObject<OsuHitObject>?
            CreateDrawableRepresentation(
                OsuHitObject hitObject) => null;

        public override bool ReceivePositionalInputAt(
            Vector2 screenSpacePos) => true;

        protected override Playfield CreatePlayfield() =>
            new OsuPlayfield();

        protected override PassThroughInputManager
            CreateInputManager() =>
                new OsuInputManager(
                    Ruleset.RulesetInfo);

        public override PlayfieldAdjustmentContainer
            CreatePlayfieldAdjustmentContainer() =>
                new OsuPlayfieldAdjustmentContainer
                {
                    AlignWithStoryboard = true
                };

        protected override ResumeOverlay
            CreateResumeOverlay()
        {
            if (Mods.Any(
                    mod =>
                        mod is OsuModAutopilot
                            or OsuModTouchDevice))
            {
                return new DelayedResumeOverlay
                {
                    Scale = new Vector2(0.65f)
                };
            }

            return new OsuResumeOverlay();
        }

        protected override ReplayInputHandler
            CreateReplayInputHandler(
                Replay replay) =>
                    new OsuFramedReplayInputHandler(
                        replay);

        protected override ReplayRecorder
            CreateReplayRecorder(
                Score score) =>
                    new OsuReplayRecorder(score);

        public override double GameplayStartTime
        {
            get
            {
                if (Objects.FirstOrDefault()
                    is OsuHitObject first)
                {
                    return first.StartTime -
                           Math.Max(
                               2000,
                               first.TimePreempt);
                }

                return 0;
            }
        }
    }
}