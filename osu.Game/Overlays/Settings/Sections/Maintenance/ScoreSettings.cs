// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Localisation;
using osu.Game.Database;
using osu.Game.Localisation;
using osu.Game.Scoring;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    public partial class ScoreSettings : SettingsSubsection
    {
        protected override LocalisableString Header => CommonStrings.Scores;

        private SettingsButtonV2 deleteScoresButton = null!;

        [BackgroundDependencyLoader]
        private void load(ScoreManager scores, IDialogOverlay? dialogOverlay, StableScoreV1ReplayScan? replayScan)
        {
            // Reprise: osu!stable's ScoreV1 of local plays, exact, from their replays (else estimated from their counts).
            if (replayScan != null)
            {
                SettingsButtonV2 scanButton = null!;

                Add(scanButton = new SettingsButtonV2
                {
                    Text = "Work out osu!stable ScoreV1 from replays",
                    TooltipText = "Runs each local play's replay (off-screen, quickly) to get its exact ScoreV1 for ScoreV1 leaderboards. Waits while you play; cancel it from its notification.",
                    Action = () =>
                    {
                        scanButton.Enabled.Value = false;
                        replayScan.Start().ContinueWith(_ => Schedule(() => scanButton.Enabled.Value = true));
                    }
                });
            }

            Add(deleteScoresButton = new DangerousSettingsButtonV2
            {
                Text = MaintenanceSettingsStrings.DeleteAllScores,
                Action = () =>
                {
                    dialogOverlay?.Push(new MassDeleteConfirmationDialog(() =>
                    {
                        deleteScoresButton.Enabled.Value = false;
                        Task.Run(() => scores.Delete()).ContinueWith(_ => Schedule(() => deleteScoresButton.Enabled.Value = true));
                    }, DeleteConfirmationContentStrings.Scores));
                }
            });
        }
    }
}
