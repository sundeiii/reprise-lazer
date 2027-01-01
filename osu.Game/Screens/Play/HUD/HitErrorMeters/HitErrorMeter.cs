// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.HUD.HitErrorMeters
{
    public abstract partial class HitErrorMeter : CompositeDrawable, ISerialisableDrawable
    {
        protected HitWindows HitWindows { get; private set; }

        [Resolved]
        private ScoreProcessor processor { get; set; }

        [Resolved]
        private OsuColour colours { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayClockContainer gameplayClockContainer { get; set; }

        public bool UsesFixedAnchor { get; set; }

        /// <summary>
        /// Reprise: the player's own size for hit error meters (<see cref="OsuSetting.HitErrorMeterScale"/>), on top of the
        /// skin's. One setting instead of resizing the meter in every skin; a skin's layout keeps its own size (it's
        /// divided back out when the layout is saved, see <see cref="SerialisedDrawableInfo"/>).
        /// </summary>
        public float AppliedUserScale { get; private set; } = 1;

        private Bindable<float> userScale;

        protected virtual bool SupportsUserScale => true;

        [BackgroundDependencyLoader(true)]
        private void load(DrawableRuleset drawableRuleset, OsuConfigManager config)
        {
            HitWindows = drawableRuleset?.FirstAvailableHitWindows ?? HitWindows.Empty;

            // This is to allow the visual state to be correct after HUD comes visible after being hidden.
            AlwaysPresent = true;

            if (SupportsUserScale)
                userScale = config?.GetBindable<float>(OsuSetting.HitErrorMeterScale);
        }

        /// <summary>The skin's layout set <see cref="Drawable.Scale"/> to its own: the player's size goes on top again.</summary>
        public void ReapplyUserScale()
        {
            AppliedUserScale = 1;
            if (userScale != null)
                applyUserScale(userScale.Value);
        }

        private void applyUserScale(float scale)
        {
            if (scale <= 0 || scale == AppliedUserScale)
                return;

            Scale = Scale / AppliedUserScale * scale;
            AppliedUserScale = scale;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            userScale?.BindValueChanged(e => applyUserScale(e.NewValue), true);

            if (gameplayClockContainer != null)
                gameplayClockContainer.OnSeek += Clear;

            processor.NewJudgement += processorNewJudgement;
        }

        // Scheduled as meter implementations are likely going to change/add drawables when reacting to this.
        private void processorNewJudgement(JudgementResult j) => Schedule(() => OnNewJudgement(j));

        /// <summary>
        /// Fired when a new judgement arrives.
        /// </summary>
        /// <param name="judgement">The new judgement.</param>
        protected abstract void OnNewJudgement(JudgementResult judgement);

        protected Color4 GetColourForHitResult(HitResult result)
        {
            return colours.ForHitResult(result);
        }

        /// <summary>
        /// Invoked by <see cref="GameplayClockContainer.OnSeek"/>.
        /// Any inheritors of <see cref="HitErrorMeter"/> should have this method clear their container that displays the hit error results.
        /// </summary>
        public abstract void Clear();

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (processor != null)
                processor.NewJudgement -= processorNewJudgement;

            if (gameplayClockContainer != null)
                gameplayClockContainer.OnSeek -= Clear;
        }
    }
}
