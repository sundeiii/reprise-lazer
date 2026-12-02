// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Localisation;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Matchmaking;
using osu.Game.Online.Matchmaking.Requests;
using osu.Game.Online.Multiplayer;
using osu.Game.Online.Rooms;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Screens.OnlinePlay.Matchmaking.Intro;

namespace osu.Game.Screens.OnlinePlay.Matchmaking.Queue
{
    /// <summary>
    /// A component which acts as a bridge between the online component (ie <see cref="MultiplayerClient"/>)
    /// and the visual representations and flow of queueing for matchmaking.
    ///
    /// Includes support for deferring to background.
    /// </summary>
    public partial class QueueController : Component
    {
        public readonly Bindable<ScreenQueue.MatchmakingScreenState> CurrentState = new Bindable<ScreenQueue.MatchmakingScreenState>();
        public readonly Bindable<MatchmakingPool?> SelectedPool = new Bindable<MatchmakingPool?>();

        /// <summary>
        /// Timer since the queue was joined.
        /// </summary>
        public readonly Stopwatch QueueTimer = new Stopwatch();

        [Resolved]
        private MultiplayerClient client { get; set; } = null!;

        [Resolved]
        private UserLookupCache users { get; set; } = null!;

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        private BackgroundQueueNotification? backgroundNotification;

        private bool isBackgrounded = true;

        private IBindable<bool> isConnected = null!;

        private IReadOnlyList<MatchmakingPool>? availablePools { get; set; }
        private Task poolFetchTask = Task.CompletedTask;

        private int? lastDuelUser;
        private MatchmakingPool? lastDuelPool;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            client.MatchmakingQueueStatusChanged += onMatchmakingQueueStatusChanged;
            client.RoomUpdated += onRoomUpdated;
            client.MatchmakingQueueJoined += onMatchmakingQueueJoined;
            client.MatchmakingQueueLeft += onMatchmakingQueueLeft;
            client.MatchmakingRoomInvited += onMatchmakingRoomInvited;
            client.MatchmakingRoomReady += onMatchmakingRoomReady;
            client.MatchmakingDuelIssued += onMatchmakingDuelIssued;

            isConnected = client.IsConnected.GetBoundCopy();
            isConnected.BindValueChanged(e => Schedule(() =>
            {
                // If we've already fetched the pools during this session (presumably because we've lost
                // connectivity and now are reconnecting) assume they haven't changed as they should remain
                // unchanged for the duration of the entire season.
                if (e.NewValue && availablePools == null)
                {
                    poolFetchTask = populateAvailablePools();
                    poolFetchTask.FireAndForget();
                }

                // Reprise: on connecting (after a crash, the game's started again), a ranked play match still waiting for this user is offered.
                if (e.NewValue)
                    Scheduler.AddDelayed(checkForRejoinableMatch, 1000);
            }), true);
        }

        private async Task populateAvailablePools()
        {
            var pools = new List<MatchmakingPool>();

            // Reprise: both pool types (ppy only asks for ranked play), and while the server restarts the connection still counts
            // as there but can't be used, and nothing asks again once it's back: try a few more times before showing no pools.
            foreach (var type in new[] { MatchmakingPoolType.RankedPlay, MatchmakingPoolType.QuickPlay })
            {
                for (int attempt = 1; attempt <= 5; attempt++)
                {
                    try
                    {
                        pools.AddRange(await client.GetMatchmakingPoolsOfType(type).ConfigureAwait(false));
                        break;
                    }
                    catch (Exception ex)
                    {
                        Logger.Log($"[RankedPlayDebug] Failed to load matchmaking pools for type={type} (attempt {attempt}): {ex.Message}", LoggingTarget.Network);
                        if (attempt < 5)
                            await Task.Delay(TimeSpan.FromSeconds(2 * attempt)).ConfigureAwait(false);
                    }
                }
            }

            Logger.Log($"[RankedPlayDebug] Got {pools.Count} matchmaking pools: {string.Join(", ", pools.Select(p => $"id={p.Id} name={p.Name} ruleset={p.RulesetId} type={p.Type}"))}",
                LoggingTarget.Network);

            // Nothing came back (the server's down): ask again on the next connection.
            availablePools = pools.Count > 0 ? pools : null;
        }

        public async Task<IReadOnlyList<MatchmakingPool>> GetMatchmakingPools()
        {
            await Task.WhenAll(poolFetchTask).ConfigureAwait(false);

            // Return empty list on the off chance the fetch task fails.
            return availablePools ?? [];
        }

        [Resolved]
        private OsuGame? game { get; set; }

        private void checkForRejoinableMatch()
        {
            if (!client.IsConnected.Value || client.Room != null)
                return;

            client.GetRejoinableRankedPlayMatch().ContinueWith(t => Schedule(() =>
            {
                if (!t.IsCompletedSuccessfully || t.GetResultSafely() is not var (roomId, password) || client.Room != null)
                    return;

                notifications?.Post(new SimpleNotification
                {
                    Text = "Your ranked play match is waiting for you (the round's being replayed). Click to rejoin: you have 2 minutes.",
                    Icon = FontAwesome.Solid.Redo,
                    IsImportant = true,
                    Activated = () =>
                    {
                        RejoinRankedPlayMatch(roomId, password);
                        return true;
                    },
                });
            }));
        }

        /// <summary>
        /// Reprise: back into a ranked play match, the way a found match goes: the matchmaking intro (it gives the queue screen its colours;
        /// pushing the queue screen alone crashed), whose queue screen takes the game into the match once its room is joined.
        /// </summary>
        public void RejoinRankedPlayMatch(long roomId, string password)
        {
            game?.PerformFromScreen(screen =>
            {
                onMatchmakingRoomReady(roomId, password);

                if (screen is ScreenIntro || screen is ScreenQueue)
                    return;

                screen.Push(new ScreenIntro(MatchmakingPoolType.RankedPlay));
            }, new[] { typeof(osu.Game.Screens.Menu.MainMenu), typeof(ScreenIntro), typeof(ScreenQueue) });
        }

        /// <summary>
        /// Joins the matchmaking queue.
        /// </summary>
        /// <param name="pool">The pool to join.</param>
        public void JoinQueue(MatchmakingPool pool)
        {
            lastDuelUser = null;
            lastDuelPool = null;
            QueueTimer.Restart();

            client.MatchmakingJoinQueue(pool.Id).FireAndForget();
        }

        /// <summary>
        /// Leaves the matchmaking queue.
        /// </summary>
        public void LeaveQueue()
        {
            lastDuelUser = null;
            lastDuelPool = null;
            QueueTimer.Stop();

            client.MatchmakingLeaveQueue().FireAndForget();
        }

        public void IssueDuel(MatchmakingPool pool, int userId)
        {
            if (client.Room?.Settings.MatchType.IsMatchmakingType() == true)
                return;

            lastDuelUser = userId;
            lastDuelPool = pool;
            QueueTimer.Restart();

            client.MatchmakingIssueDuel(new MatchmakingIssueDuelRequest
            {
                PoolId = pool.Id,
                UserId = userId
            }).FireAndForget();
        }

        public void AcceptDuel(MatchmakingDuelIssuedParams duel)
        {
            lastDuelUser = duel.UserId;
            lastDuelPool = duel.Pool;

            client.MatchmakingAcceptDuel(new MatchmakingAcceptDuelRequest
            {
                Id = duel.Id
            }).FireAndForget();
        }

        /// <summary>
        /// Rejoins the last joined matchmaking queue.
        /// </summary>
        public void RejoinQueue()
        {
            if (lastDuelUser != null && lastDuelPool != null)
                IssueDuel(lastDuelPool, lastDuelUser.Value);
            else if (SelectedPool.Value != null)
                JoinQueue(SelectedPool.Value);
        }

        /// <summary>
        /// Moves the matchmaking queue search to the background.
        /// </summary>
        public void SearchInBackground()
        {
            if (isBackgrounded)
                return;

            isBackgrounded = true;
            postNotification();
        }

        /// <summary>
        /// Moves the matchmaking queue search to the foreground.
        /// </summary>
        public void SearchInForeground()
        {
            if (!isBackgrounded)
                return;

            isBackgrounded = false;
            closeNotification();
        }

        private void onMatchmakingQueueStatusChanged(MatchmakingQueueStatus status) => Scheduler.Add(() =>
        {
            if (status is MatchmakingQueueStatus.JoiningMatch)
                CurrentState.Value = ScreenQueue.MatchmakingScreenState.AcceptedWaitingForRoom;
        });

        private void onRoomUpdated() => Scheduler.Add(() =>
        {
            if (client.Room == null)
                CurrentState.Value = ScreenQueue.MatchmakingScreenState.Idle;
        });

        private void onMatchmakingQueueJoined() => Scheduler.Add(() =>
        {
            CurrentState.Value = ScreenQueue.MatchmakingScreenState.Queueing;

            postNotification();
        });

        private void onMatchmakingQueueLeft() => Scheduler.Add(() =>
        {
            CurrentState.Value = ScreenQueue.MatchmakingScreenState.Idle;

            closeNotification();
        });

        private void onMatchmakingRoomInvited(MatchmakingRoomInvitationParams invitation) => Scheduler.Add(() =>
        {
            CurrentState.Value = ScreenQueue.MatchmakingScreenState.PendingAccept;
            QueueTimer.Stop();

            postNotification();
            backgroundNotification?.Complete(invitation);
        });

        private void onMatchmakingRoomReady(long roomId, string password) => Scheduler.Add(() =>
        {
            CurrentState.Value = ScreenQueue.MatchmakingScreenState.InRoom;

            client.JoinRoom(new Room { RoomID = roomId }, password).FireAndForget(onError: _ => Scheduler.Add(() =>
            {
                // TODO: in the future this should allow the user to retry joining the room
                //       once rejoining is in place
                CurrentState.Value = ScreenQueue.MatchmakingScreenState.Idle;
                notifications?.Post(new SimpleErrorNotification { Text = "Failed to join room." });
            }));
        });

        private void onMatchmakingDuelIssued(MatchmakingDuelIssuedParams duel)
        {
            Task.Run(async () =>
            {
                APIUser? user = await users.GetUserAsync(duel.UserId).ConfigureAwait(false);

                if (user == null)
                    return;

                Scheduler.Add(() => notifications?.Post(new DuelNotification(this, user, duel)));
            }).FireAndForget();
        }

        private void postNotification()
        {
            // Check if we can re-use an existing notification.
            if (backgroundNotification?.State == ProgressNotificationState.Active || backgroundNotification?.State == ProgressNotificationState.Queued)
                return;

            // Existing notification could be in a post-completion state.
            closeNotification();

            if (!isBackgrounded)
                return;

            if (CurrentState.Value != ScreenQueue.MatchmakingScreenState.Queueing)
                return;

            notifications?.Post(backgroundNotification = new BackgroundQueueNotification(this));
        }

        private void closeNotification()
        {
            if (backgroundNotification == null)
                return;

            backgroundNotification.State = ProgressNotificationState.Cancelled;
            backgroundNotification.CloseAll();
            backgroundNotification = null;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (client.IsNotNull())
            {
                client.MatchmakingQueueStatusChanged -= onMatchmakingQueueStatusChanged;
                client.RoomUpdated -= onRoomUpdated;
                client.MatchmakingQueueJoined -= onMatchmakingQueueJoined;
                client.MatchmakingQueueLeft -= onMatchmakingQueueLeft;
                client.MatchmakingRoomInvited -= onMatchmakingRoomInvited;
                client.MatchmakingRoomReady -= onMatchmakingRoomReady;
                client.MatchmakingDuelIssued -= onMatchmakingDuelIssued;
            }
        }

        private partial class BackgroundQueueNotification : ProgressNotification
        {
            [Resolved]
            private IPerformFromScreenRunner? performer { get; set; }

            [Resolved]
            private MultiplayerClient client { get; set; } = null!;

            private readonly QueueController controller;

            private Notification? foundNotification;
            private Sample? matchFoundSample;

            public BackgroundQueueNotification(QueueController controller)
            {
                this.controller = controller;
            }

            [BackgroundDependencyLoader]
            private void load(AudioManager audio)
            {
                Text = MultiplayerMatchStrings.SearchingForOpponents;

                Activated = () =>
                {
                    performer?.PerformFromScreen(s =>
                    {
                        if (s is ScreenIntro || s is ScreenQueue)
                            return;

                        s.Push(new ScreenIntro(MatchmakingPoolType.RankedPlay));
                    }, [typeof(ScreenIntro), typeof(ScreenQueue)]);

                    // Closed when appropriate by SearchInForeground().
                    return false;
                };

                CancelRequested = () =>
                {
                    client.MatchmakingLeaveQueue().FireAndForget();
                    return true;
                };

                matchFoundSample = audio.Samples.Get(@"Multiplayer/Matchmaking/match-found");
            }

            public void Complete(MatchmakingRoomInvitationParams invitation)
            {
                if (State != ProgressNotificationState.Active && State != ProgressNotificationState.Queued)
                    return;

                CompletionClickAction = () =>
                {
                    performer?.PerformFromScreen(s =>
                    {
                        client.MatchmakingAcceptInvitation().FireAndForget();
                        controller.CurrentState.Value = ScreenQueue.MatchmakingScreenState.AcceptedWaitingForRoom;

                        if (s is ScreenIntro || s is ScreenQueue)
                            return;

                        s.Push(new ScreenIntro(invitation.Type));
                    }, [typeof(ScreenIntro), typeof(ScreenQueue)]);

                    Close(false);
                    return true;
                };

                State = ProgressNotificationState.Completed;
            }

            protected override Notification CreateCompletionNotification()
            {
                // Playing here means it will play even if notification overlay is hidden.
                //
                // If we add support for the completion notification to be processed during gameplay,
                // this can be moved inside the `MatchFoundNotification` implementation.
                matchFoundSample?.Play();

                return foundNotification = new MatchFoundNotification
                {
                    Activated = CompletionClickAction,
                    Text = MultiplayerMatchStrings.MatchIsReady,
                };
            }

            public void CloseAll()
            {
                foundNotification?.Close(false);
                Close(false);
            }

            public partial class MatchFoundNotification : ProgressCompletionNotification
            {
                protected override IconUsage CloseButtonIcon => FontAwesome.Solid.Times;

                public MatchFoundNotification()
                {
                    IsCritical = true;
                }

                [BackgroundDependencyLoader]
                private void load(OsuColour colours)
                {
                    Icon = FontAwesome.Solid.Bolt;
                    IconContent.Colour = ColourInfo.GradientVertical(colours.YellowDark, colours.YellowLight);
                }
            }
        }

        private partial class DuelNotification : SimpleNotification
        {
            public DuelNotification(QueueController controller, APIUser user, MatchmakingDuelIssuedParams duel)
            {
                Text = NotificationsStrings.UserChallengedYouToDuel(user.Username, duel.Pool.DisplayName);

                Activated = () =>
                {
                    controller.AcceptDuel(duel);
                    return true;
                };
            }
        }
    }
}
