// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Cursor;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Multiplayer;
using osu.Game.Online.Multiplayer.MatchTypes.RankedPlay;
using osu.Game.Online.Rooms;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Profile;
using osu.Game.Overlays.Volume;
using osu.Game.Rulesets;
using osu.Game.Screens.Footer;
using osu.Game.Screens.OnlinePlay.Components;
using osu.Game.Screens.OnlinePlay.Matchmaking.Match.Gameplay;
using osu.Game.Screens.OnlinePlay.Matchmaking.Queue;
using osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay.Card;
using osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay.Components;
using osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay.Intro;
using osu.Game.Screens.OnlinePlay.Multiplayer;
using osu.Game.Users;
using osuTK;

namespace osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay
{
    [Cached]
    public sealed partial class RankedPlayScreen : OsuScreen, IPreviewTrackOwner, IHandlePresentBeatmap
    {
        public override bool? ApplyModTrackAdjustments => true;

        public override bool DisallowExternalBeatmapRulesetChanges => true;

        public override bool HideOverlaysOnEnter => true;

        public RankedPlaySubScreen? ActiveSubScreen { get; private set; }

        private RankedPlayBackgroundScreen rankedPlayBackground = null!;

        protected override BackgroundScreen CreateBackground() => rankedPlayBackground = new RankedPlayBackgroundScreen
        {
            ShowBeatmapBackground = { BindTarget = showBeatmapBackground }
        };

        public override float BackgroundParallaxAmount => 0;

        [Resolved]
        private MultiplayerClient client { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private UserLookupCache users { get; set; } = null!;

        [Resolved]
        private IDialogOverlay dialogOverlay { get; set; } = null!;

        [Resolved]
        private IOverlayManager overlayManager { get; set; } = null!;

        [Resolved]
        private AudioManager audio { get; set; } = null!;

        [Resolved]
        private PreviewTrackManager previewTrackManager { get; set; } = null!;

        [Resolved]
        private QueueController? controller { get; set; }

        private readonly MultiplayerRoom room;

        private APIUser localUser = null!;
        private APIUser opponentUser = null!;

        private readonly Container stageOverlayContainer;
        private readonly Container<RankedPlaySubScreen> screenContainer;

        private RankedPlayBottomOrnament ornament = null!;
        private IDisposable? ornamentOverlayRegistration;

        private IBindable<RankedPlayStage> stage = null!;

        private Sample? sampleStart;

        private readonly Bindable<Visibility> cornerPieceVisibility = new Bindable<Visibility>();
        private readonly Bindable<bool> showBeatmapBackground = new Bindable<bool>();

        private readonly Container content;

        [Cached]
        private readonly RankedPlayChatDisplay chat;

        [Cached]
        private readonly RankedPlayMatchInfo matchInfo;

        [Cached]
        private readonly CardDetailsOverlayContainer overlayContainer;

        [Cached]
        private readonly SongPreviewParticleContainer particleContainer;

        [Cached]
        private BackgroundMusicManager backgroundMusic;

        public RankedPlayScreen(MultiplayerRoom room)
        {
            this.room = room;

            Activity.Value = new UserActivity.InLobby(room);
            FooterContent.Value = ScreenFooterContent.None;

            InternalChildren = new Drawable[]
            {
                matchInfo = new RankedPlayMatchInfo(),
                backgroundMusic = new BackgroundMusicManager(),
                new RankedPlayBeatmapAvailabilityTracker(),
                new ScrollAdjustsVolume(),
                content = new ScaleRestrainingContainer
                {
                    MinScale = 0.9f,
                    MaxScale = 1.0f, // Would like to go higher than this. Lobby can support 1.1x but results screen cannot.
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Children = new Drawable[]
                    {
                        new PopoverContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Child = new OsuContextMenuContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Children = new Drawable[]
                                {
                                    screenContainer = new Container<RankedPlaySubScreen>
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                    },
                                    new HamburgerMenu
                                    {
                                        Size = new Vector2(56),
                                        ReportRequested = () => dialogOverlay.Push(new ReportUserDialog(opponentUser)),
                                    }
                                }
                            }
                        },
                        stageOverlayContainer = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                        overlayContainer = new CardDetailsOverlayContainer(),
                        particleContainer = new SongPreviewParticleContainer(),
                    },
                },
                chat = new RankedPlayChatDisplay(room)
                {
                    Anchor = Anchor.BottomRight,
                    Origin = Anchor.BottomRight,
                    Margin = new MarginPadding
                    {
                        Bottom = 10,
                        Right = 10
                    },
                    State = { Value = Visibility.Hidden }
                },
                // Reprise: the opponent's game dropped mid-match (they can rejoin).
                new OpponentDisconnectedBanner
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Margin = new MarginPadding { Top = 90 },
                },
            };
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            stage = matchInfo.Stage.GetBoundCopy();
            sampleStart = audio.Samples.Get(@"SongSelect/confirm-selection");

            LoadComponent(ornament = new RankedPlayBottomOrnament
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            client.RoomUpdated += onRoomUpdated;
            client.UserStateChanged += onUserStateChanged;
            client.LoadRequested += onLoadRequested;

            Scheduler.AddDelayed(() => ornament.Show(), VsSequence.INTRO_LENGTH);

            int localUserId = api.LocalUser.Value.OnlineID;
            int opponentUserId = ((RankedPlayRoomState)client.Room!.MatchState!).Users.Keys.Single(it => it != localUserId);

            localUser = users.GetUserAsync(localUserId).GetResultSafely() ?? api.LocalUser.Value;
            opponentUser = users.GetUserAsync(opponentUserId).GetResultSafely() ?? APIUser.UnknownUser(opponentUserId);

            content.AddRange([
                new RankedPlayCornerPiece(RankedPlayColourScheme.BLUE, Anchor.BottomLeft)
                {
                    State = { BindTarget = cornerPieceVisibility },
                    Child = new RankedPlayUserDisplay(localUser, Anchor.BottomLeft, RankedPlayColourScheme.BLUE)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Health = { BindTarget = matchInfo.PlayerHealth }
                    }
                },
                new RankedPlayCornerPiece(RankedPlayColourScheme.RED, Anchor.TopRight)
                {
                    State = { BindTarget = cornerPieceVisibility },
                    Child = new RankedPlayUserDisplay(opponentUser, Anchor.TopRight, RankedPlayColourScheme.RED)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Health = { BindTarget = matchInfo.OpponentHealth }
                    }
                },
            ]);

            ornamentOverlayRegistration = overlayManager.RegisterBlockingOverlay(ornament);

            stage.BindValueChanged(e => onStageChanged(e.NewValue));

            // Reprise: (re)joined mid-match (back after a crash): the stage it's at, which was otherwise only shown once the next began (an
            // empty screen meanwhile). Not the two that only finish what the stage before showed.
            if (stage.Value is not (RankedPlayStage.WaitForJoin or RankedPlayStage.FinishCardDiscard or RankedPlayStage.FinishCardPlay))
                onStageChanged(stage.Value);
        }

        public void ShowScreen(RankedPlaySubScreen screen)
        {
            if (screen == ActiveSubScreen)
                return;

            LoadComponent(screen);

            var previousScreen = ActiveSubScreen;

            screenContainer.Add(ActiveSubScreen = screen);
            screen.OnLoadComplete += _ =>
            {
                previousScreen?.OnExiting(screen);
                screen.OnEntering(previousScreen);
                previousScreen?.Expire();

                if (previousScreen != null)
                    cornerPieceVisibility.UnbindFrom(previousScreen.CornerPieceVisibility);

                cornerPieceVisibility.BindTo(screen.CornerPieceVisibility);
                showBeatmapBackground.Value = screen.ShowBeatmapBackground;

                if (screen.ShowStageOverlay)
                {
                    APIUser? pickingUser = null;
                    RankedPlayColourScheme colourScheme = RankedPlayColourScheme.BLUE;

                    if (matchInfo.Stage.Value == RankedPlayStage.CardPlay && matchInfo.RoomState.ActiveUser != null)
                    {
                        pickingUser = matchInfo.IsOwnTurn ? localUser : opponentUser;
                        colourScheme = matchInfo.IsOwnTurn ? RankedPlayColourScheme.BLUE : RankedPlayColourScheme.RED;
                    }

                    stageOverlayContainer.Add(new RankedPlayStageOverlay(screen.StageHeading, colourScheme)
                    {
                        PickingUser = pickingUser,
                    });

                    rankedPlayBackground.ColourScheme = colourScheme;
                }
                else
                {
                    rankedPlayBackground.ColourScheme = null;
                }
            };
        }

        private void onRoomUpdated()
        {
            if (this.IsCurrentScreen() && client.Room == null)
            {
                Logger.Log($"{this} exiting due to loss of room or connection");
                exitConfirmed = true;
                this.Exit();
            }
        }

        private void onUserStateChanged(MultiplayerRoomUser user, MultiplayerUserState state)
        {
            if (!user.Equals(client.LocalUser) || state != MultiplayerUserState.Idle)
                return;

            // Reprise: taken out of the map because the opponent's game dropped (the server called the round off): said over the map for a
            // few seconds first, rather than it just vanishing. (Their leaving arrives just after; anything else goes back at once.)
            if (gameplay?.IsCurrentScreen() == true)
            {
                int opponentId = matchInfo.OpponentId;

                // Timed by the map's screen: this one, behind it, doesn't run what it schedules.
                gameplay.TakenOut(opponentId,
                    () => client.Room?.Users.Any(u => u.UserID == opponentId) == false && stage.Value != RankedPlayStage.Ended,
                    () => this.MakeCurrent());
                return;
            }

            this.MakeCurrent();
        }

        private ScreenGameplay? gameplay;

        private void onLoadRequested() => Scheduler.Add(() =>
        {
            sampleStart?.Play();
            this.Push(new MultiplayerPlayerLoader(() => gameplay = new ScreenGameplay(new Room(room), new PlaylistItem(client.Room!.CurrentPlaylistItem), room.Users.ToArray())));
        });

        // Reprise: the stage last shown, so showing the one it's at on (re)joining mid-match and its change arriving too show it once.
        private RankedPlayStage? shownStage;

        private void onStageChanged(RankedPlayStage stage)
        {
            if (shownStage == stage)
                return;

            shownStage = stage;

            if (stage is RankedPlayStage.GameplayWarmup or RankedPlayStage.Gameplay)
                backgroundMusic.Stop();
            else
                backgroundMusic.Play();

            if (stage is RankedPlayStage.RoundWarmup && matchInfo.CurrentRound == 1)
                chat.State.Value = Visibility.Hidden;
            else
                chat.State.Value = Visibility.Visible;

            switch (stage)
            {
                case RankedPlayStage.RoundWarmup when matchInfo.CurrentRound == 1:
                    ShowScreen(new IntroScreen());
                    break;

                case RankedPlayStage.CardDiscard:
                    ShowScreen(new DiscardScreen());
                    break;

                case RankedPlayStage.FinishCardDiscard:
                    (ActiveSubScreen as DiscardScreen)?.PresentRemainingCards();
                    break;

                case RankedPlayStage.CardPlay:
                    ShowScreen(matchInfo.IsOwnTurn ? new PickScreen() : new OpponentPickScreen());
                    break;

                case RankedPlayStage.FinishCardPlay:
                    Debug.Assert(ActiveSubScreen is PickScreen || ActiveSubScreen is OpponentPickScreen);
                    break;

                case RankedPlayStage.GameplayWarmup:
                    ShowScreen(new GameplayWarmupScreen());
                    break;

                case RankedPlayStage.Gameplay:
                    ShowScreen(new GameplayScreen());
                    break;

                case RankedPlayStage.Results:
                    ShowScreen(new ResultsScreen());
                    break;

                case RankedPlayStage.Ended:
                    ShowScreen(new EndedScreen
                    {
                        ExitRequested = retry =>
                        {
                            retryRequested = retry;
                            exitConfirmed = true;

                            if (this.IsCurrentScreen())
                                this.Exit();
                        }
                    });
                    break;
            }
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            backgroundMusic.Stop();
            previewTrackManager.StopAnyPlaying(this);

            base.OnSuspending(e);
        }

        private bool exitConfirmed;
        private bool retryRequested;

        public override bool OnExiting(ScreenExitEvent e)
        {
            if (exitConfirmed || ActiveSubScreen is EndedScreen)
            {
                if (base.OnExiting(e))
                {
                    exitConfirmed = false;
                    return true;
                }

                ActiveSubScreen?.OnExiting(null);
                backgroundMusic.Stop();
                previewTrackManager.StopAnyPlaying(this);

                client.LeaveRoom().FireAndForget();

                ornamentOverlayRegistration?.Dispose();
                ornamentOverlayRegistration = null;

                if (retryRequested)
                    controller?.RejoinQueue();

                return false;
            }

            if (dialogOverlay.CurrentDialog is ConfirmDialog confirmDialog)
                confirmDialog.PerformOkAction();
            else
            {
                dialogOverlay.Push(new ConfirmExitMultiplayerMatchDialog(() =>
                {
                    exitConfirmed = true;
                    if (this.IsCurrentScreen())
                        this.Exit();
                }));
            }

            return true;
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);

            if (e.Last is not MultiplayerPlayerLoader playerLoader)
                return;

            // Reprise: as Multiplayer does, nothing to do when the server already ended gameplay (a round called off for a player who
            // dropped): aborting then only failed with an error.
            if (client.LocalUser?.State == MultiplayerUserState.Idle)
                return;

            if (!playerLoader.GameplayPassed)
            {
                client.AbortGameplay().FireAndForget();
                return;
            }

            client.ChangeState(MultiplayerUserState.Idle).FireAndForget();
        }

        public void PresentBeatmap(WorkingBeatmap beatmap, RulesetInfo ruleset)
        {
            // Do nothing to prevent the user from potentially being kicked out
            // of gameplay due to the screen performer's internal processes.
        }

        protected override void Dispose(bool isDisposing)
        {
            client.RoomUpdated -= onRoomUpdated;
            client.UserStateChanged -= onUserStateChanged;
            client.LoadRequested -= onLoadRequested;

            ornamentOverlayRegistration?.Dispose();
            ornamentOverlayRegistration = null;

            base.Dispose(isDisposing);
        }
    }
}
