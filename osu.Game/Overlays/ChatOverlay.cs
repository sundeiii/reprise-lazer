// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Online.Chat;
using osu.Game.Overlays.Chat;
using osu.Game.Overlays.Chat.ChannelList;
using osu.Game.Overlays.Chat.Listing;

namespace osu.Game.Overlays
{
    public partial class ChatOverlay : OsuFocusedOverlayContainer, INamedOverlayComponent, IKeyBindingHandler<PlatformAction>
    {
        public IconUsage Icon => OsuIcon.Chat;
        public LocalisableString Title => ChatStrings.HeaderTitle;
        public LocalisableString Description => ChatStrings.HeaderDescription;
        private IDisposable? customUiHueBinding;
        private Box backgroundBox = null!;
        private ChatOverlayTopBar topBar = null!;
        private ChannelList channelList = null!;
        private LoadingLayer loading = null!;
        private ChannelListing channelListing = null!;
        private ChatTextBar textBar = null!;
        private Container<DrawableChannel> currentChannelContainer = null!;

        private readonly Dictionary<Channel, DrawableChannel> loadedChannels = new Dictionary<Channel, DrawableChannel>();

        protected IEnumerable<DrawableChannel> DrawableChannels => loadedChannels.Values;

        private readonly BindableFloat chatHeight = new BindableFloat();
        private bool isDraggingTopBar;
        private float dragStartChatHeight;

        public const float DEFAULT_HEIGHT = 0.4f;

        private const int transition_length = 500;
        private const float top_bar_height = 40;
        private const float side_bar_width = 190;

        // Reprise: osu!stable's chat comes in silently.
        protected override string? PopInSampleName => stable ? null : @"UI/overlay-big-pop-in";
        protected override string? PopOutSampleName => stable ? null : @"UI/overlay-big-pop-out";

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private ChannelManager channelManager { get; set; } = null!;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Pink);

        [Cached]
        private readonly Bindable<Channel?> currentChannel = new Bindable<Channel?>();

        private readonly IBindableList<Channel> availableChannels = new BindableList<Channel>();
        private readonly IBindableList<Channel> joinedChannels = new BindableList<Channel>();

        public ChatOverlay()
        {
            Height = DEFAULT_HEIGHT;

            Masking = true;

            const float corner_radius = 7f;

            CornerRadius = corner_radius;

            // Hack to hide the bottom edge corner radius off-screen.
            Margin = new MarginPadding { Bottom = -corner_radius };
            Padding = new MarginPadding { Bottom = corner_radius };

            RelativeSizeAxes = Axes.Both;
            Anchor = Anchor.BottomCentre;
            Origin = Anchor.BottomCentre;
        }
        private void updateColours()
        {
            backgroundBox.Colour = colourProvider.Background4;
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            customUiHueBinding = CustomUiHueHelper.BindFullScheme(
                config,
                colourProvider,
                colourProvider.Hue,
                CustomUiHueScope.Overlays,
                null
            );

            colourProvider.ColoursChanged += updateColours;
            // Required for the pop in/out animation
            RelativePositionAxes = Axes.Both;

            Children = new Drawable[]
            {
                topBar = new ChatOverlayTopBar
                {
                    RelativeSizeAxes = Axes.X,
                    Height = top_bar_height,
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = top_bar_height },
                    Children = new Drawable[]
                    {
                        backgroundBox = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                        new OnlineViewContainer("Sign in to chat")
                        {
                            RelativeSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                channelList = new ChannelList
                                {
                                    RelativeSizeAxes = Axes.Y,
                                    Width = side_bar_width,
                                },
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Anchor = Anchor.TopRight,
                                    Origin = Anchor.TopRight,
                                    Padding = new MarginPadding
                                    {
                                        Left = side_bar_width,
                                        Bottom = ChatTextBar.HEIGHT,
                                    },
                                    Children = new Drawable[]
                                    {
                                        new PopoverContainer
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Child = new OsuContextMenuContainer
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Child = currentChannelContainer = new Container<DrawableChannel>
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                }
                                            }
                                        },
                                        loading = new LoadingLayer(true),
                                        channelListing = new ChannelListing
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                        },
                                    },
                                },
                                textBar = new ChatTextBar
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Anchor = Anchor.BottomRight,
                                    Origin = Anchor.BottomRight,
                                    Padding = new MarginPadding { Left = side_bar_width },
                                },
                            }
                        }
                    }
                }
            };
            updateColours();

            // Reprise: osu!stable's chat in its place (OsuSetting.StableChat, with a legacy skin), or for its online users (Ctrl+F8).
            lazerParts = Children.ToArray();
            Add(legacyChat = new Chat.Legacy.LegacyChat
            {
                RequestHide = Hide,
                Alpha = 0,
            });
            stableChatSetting = config.GetBindable<bool>(OsuSetting.StableChat);
            stableAutoHide = config.GetBindable<bool>(OsuSetting.StableChatAutoHide);
            chatLayout = config.GetBindable<ChatLayout>(OsuSetting.ChatLayout);
        }

        // Reprise: one of lazer's older chats in its place (OsuSetting.ChatLayout), made when it's picked.
        private Bindable<ChatLayout> chatLayout = null!;
        private IOlderLazerChat? olderChat;
        private ChatLayout olderChatLayout;

        private bool older => !stable && chatLayout.Value != ChatLayout.Current;

        private void updateOlderChat()
        {
            if (!older)
            {
                if (olderChat != null)
                    ((Drawable)olderChat).Alpha = 0;
                return;
            }

            if (olderChat == null || olderChatLayout != chatLayout.Value)
            {
                if (olderChat != null)
                    Remove((Drawable)olderChat, true);

                olderChatLayout = chatLayout.Value;
                olderChat = chatLayout.Value == ChatLayout.Lazer2017
                    ? new Chat.Lazer2017.Lazer2017Chat()
                    : new Chat.Lazer2018.Lazer2018Chat();
                Add((Drawable)olderChat);
            }

            ((Drawable)olderChat).Alpha = 1;
        }

        private Drawable[] lazerParts = null!;
        private Chat.Legacy.LegacyChat legacyChat = null!;
        private Bindable<bool>? stableChatSetting;
        private bool stableForUsers;

        [Resolved]
        private Skinning.SkinManager skinManager { get; set; } = null!;

        private bool stable => stableForUsers || (stableChatSetting?.Value == true && skinManager.CurrentSkin.Value is Skinning.LegacySkin);

        private bool stableShown;
        private (bool, bool, ChatLayout)? shownMode;

        private void updateStableMode()
        {
            bool s = stable;
            bool o = older;
            var mode = (s, o, chatLayout.Value);

            if (mode == shownMode && IsLoaded)
                return;

            shownMode = mode;
            stableShown = s;

            foreach (var part in lazerParts)
                part.Alpha = s || o ? 0 : 1;

            legacyChat.Alpha = s ? 1 : 0;
            updateOlderChat();

            // The game's chat has its own rounded box at the chat's height; stable's and the older ones lay themselves out over the screen.
            bool own = !s && !o;
            Masking = own;
            CornerRadius = own ? 7f : 0;
            Margin = new MarginPadding { Bottom = own ? -7f : 0 };
            Padding = new MarginPadding { Bottom = own ? 7f : 0 };
            Height = own ? chatHeight.Value : 1;

            if (State.Value == Visibility.Visible)
            {
                Y = 0;

                if (s)
                    legacyChat.ShowChat();
            }
            else if (s)
            {
                // Stable's chat stays on the screen while it's hidden, for its ticker (its own parts out of the way).
                Y = 0;
                Alpha = 1;
            }
            else
                Alpha = 0;
        }

        [Resolved]
        private OsuGame? game { get; set; }

        private Bindable<bool> stableAutoHide = null!;
        private bool openWhileAllowed;
        private bool reopenAfterPlay;

        // Stable's auto-hide: the chat out of the way while playing, and back after.
        private void updateAutoHide()
        {
            if (game == null || !stable)
                return;

            if (game.OverlayActivationMode.Value == OverlayActivation.All)
            {
                if (reopenAfterPlay)
                {
                    reopenAfterPlay = false;

                    if (stableAutoHide.Value && State.Value != Visibility.Visible)
                        Show();
                }

                openWhileAllowed = State.Value == Visibility.Visible;
            }
            else if (openWhileAllowed)
            {
                openWhileAllowed = false;
                reopenAfterPlay = true;
            }
        }

        protected override void Update()
        {
            base.Update();
            updateAutoHide();
        }

        /// <summary>osu!stable's online users above its chat (stable's F9, here Ctrl+F8), even with the game's own chat otherwise.</summary>
        public void ToggleStableOnlineUsers()
        {
            if (State.Value == Visibility.Visible && stable)
            {
                legacyChat.SetShowingUsers(!legacyChat.ShowingUsers);
                return;
            }

            stableForUsers = true;
            updateStableMode();
            Show();
            legacyChat.SetShowingUsers(true);
        }

        // Stable's chat leaves the rest of the screen as it is: not dimmed, and its mouse to what's under it.
        protected override bool DimMainContent => !stable;

        public override bool BlockScreenWideMouse => !stable && base.BlockScreenWideMouse;

        public override bool ReceivePositionalInputAt(osuTK.Vector2 screenSpacePos) => stable
            ? legacyChat.TakesMouseAt(screenSpacePos)
            : older && olderChat != null
                ? olderChat.TakesMouseAt(screenSpacePos)
                : base.ReceivePositionalInputAt(screenSpacePos);

        protected override void LoadComplete()
        {
            base.LoadComplete();

            config.BindWith(OsuSetting.ChatDisplayHeight, chatHeight);

            chatHeight.BindValueChanged(height =>
            {
                if (!stable && !older)
                    Height = height.NewValue;
            }, true);

            stableChatSetting!.BindValueChanged(_ => updateStableMode());
            chatLayout.BindValueChanged(_ => updateStableMode());
            skinManager.CurrentSkin.BindValueChanged(_ => updateStableMode());
            updateStableMode();

            currentChannel.BindTo(channelManager.CurrentChannel);
            joinedChannels.BindTo(channelManager.JoinedChannels);
            availableChannels.BindTo(channelManager.AvailableChannels);

            Schedule(() =>
            {
                currentChannel.BindValueChanged(currentChannelChanged, true);
                joinedChannels.BindCollectionChanged(joinedChannelsChanged, true);
                availableChannels.BindCollectionChanged(availableChannelsChanged, true);
            });

            channelList.OnRequestSelect += channel => channelManager.CurrentChannel.Value = channel;
            channelList.OnRequestLeave += channel => channelManager.LeaveChannel(channel);

            channelListing.OnRequestJoin += channel => channelManager.JoinChannel(channel);
            channelListing.OnRequestLeave += channel => channelManager.LeaveChannel(channel);

            textBar.OnSearchTermsChanged += searchTerms => channelListing.SearchTerm = searchTerms;
            textBar.OnChatMessageCommitted += handleChatMessage;
        }

        /// <summary>
        /// Highlights a certain message in the specified channel.
        /// </summary>
        /// <param name="message">The message to highlight.</param>
        /// <param name="channel">The channel containing the message.</param>
        public void HighlightMessage(Message message, Channel channel)
        {
            Debug.Assert(channel.Id == message.ChannelId);

            if (currentChannel.Value?.Id != channel.Id)
            {
                if (!channel.Joined.Value)
                    channel = channelManager.JoinChannel(channel);

                channelManager.CurrentChannel.Value = channel;
            }

            channel.HighlightedMessage.Value = message;

            Show();
        }

        public bool OnPressed(KeyBindingPressEvent<PlatformAction> e)
        {
            switch (e.Action)
            {
                case PlatformAction.TabNew:
                    if (older && olderChat != null)
                        olderChat.SelectChannelSelectorTab();
                    else
                        currentChannel.Value = channelList.ChannelListingChannel;
                    return true;

                case PlatformAction.DocumentClose:
                    if (currentChannel.Value?.Type != ChannelType.Team)
                        channelManager.LeaveChannel(currentChannel.Value);
                    return true;

                case PlatformAction.TabRestore:
                    channelManager.JoinLastClosedChannel();
                    return true;

                case PlatformAction.DocumentPrevious:
                    cycleChannel(-1);
                    return true;

                case PlatformAction.DocumentNext:
                    cycleChannel(1);
                    return true;

                default:
                    return false;
            }
        }

        public void OnReleased(KeyBindingReleaseEvent<PlatformAction> e)
        {
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            isDraggingTopBar = topBar.DragBar.IsHovered;
            return base.OnMouseDown(e);
        }

        protected override bool OnDragStart(DragStartEvent e)
        {
            if (!isDraggingTopBar)
                return base.OnDragStart(e);

            dragStartChatHeight = chatHeight.Value;
            return true;
        }

        protected override void OnDrag(DragEvent e)
        {
            if (!isDraggingTopBar)
                return;

            float targetChatHeight = dragStartChatHeight - (e.MousePosition.Y - e.MouseDownPosition.Y) / Parent!.DrawSize.Y;
            chatHeight.Value = targetChatHeight;
        }

        protected override void OnDragEnd(DragEndEvent e)
        {
            isDraggingTopBar = false;
            base.OnDragEnd(e);
        }

        protected override void PopIn()
        {
            if (stable)
            {
                this.MoveToY(0);
                this.FadeIn();
                legacyChat.ShowChat();
                return;
            }

            this.MoveToY(0, transition_length, Easing.OutQuint);
            this.FadeIn(transition_length, Easing.OutQuint);

            if (older)
                olderChat?.FocusTextBox();
        }

        protected override void PopOut()
        {
            base.PopOut();

            if (stable)
            {
                legacyChat.HideChat();
                // Stays on the screen (its ticker); back to the game's chat after showing online users with it.
                Scheduler.AddDelayed(() =>
                {
                    if (State.Value == Visibility.Visible || !stableForUsers)
                        return;

                    stableForUsers = false;
                    updateStableMode();
                }, 400);
                textBar.TextBoxKillFocus();
                return;
            }

            this.MoveToY(Height, transition_length, Easing.InSine);
            this.FadeOut(transition_length, Easing.InSine);

            textBar.TextBoxKillFocus();

            if (older)
                olderChat?.OnHidden();
        }

        protected override void OnFocus(FocusEvent e)
        {
            if (stable)
                legacyChat.FocusTextBox();
            else if (older && olderChat != null)
                olderChat.FocusTextBox();
            else
                textBar.TextBoxTakeFocus();
            base.OnFocus(e);
        }

        private void currentChannelChanged(ValueChangedEvent<Channel?> channel)
        {
            Channel? newChannel = channel.NewValue;

            // null channel denotes that we should be showing the listing.
            if (newChannel == null)
            {
                currentChannel.Value = channelList.ChannelListingChannel;
                return;
            }

            if (newChannel is ChannelListing.ChannelListingChannel)
            {
                currentChannelContainer.Clear(false);
                channelListing.Show();
                textBar.ShowSearch.Value = true;
            }
            else
            {
                channelListing.Hide();
                textBar.ShowSearch.Value = false;

                if (loadedChannels.TryGetValue(newChannel, out var loadedChannel))
                {
                    currentChannelContainer.Clear(false);
                    currentChannelContainer.Add(loadedChannel);
                }
                else
                {
                    loading.Show();

                    // Ensure the drawable channel is stored before async load to prevent double loading
                    DrawableChannel drawableChannel = CreateDrawableChannel(newChannel);
                    loadedChannels.Add(newChannel, drawableChannel);

                    LoadComponentAsync(drawableChannel, loadedDrawable =>
                    {
                        // Ensure the current channel hasn't changed by the time the load completes
                        if (currentChannel.Value != loadedDrawable.Channel)
                            return;

                        // Ensure the cached reference hasn't been removed from leaving the channel
                        if (!loadedChannels.ContainsKey(loadedDrawable.Channel))
                            return;

                        currentChannelContainer.Clear(false);
                        currentChannelContainer.Add(loadedDrawable);
                        loading.Hide();
                    });
                }
            }

            // Mark channel as read when channel switched
            if (newChannel.Messages.Any())
                channelManager.MarkChannelAsRead(newChannel);
        }

        protected virtual DrawableChannel CreateDrawableChannel(Channel newChannel) => new DrawableChannel(newChannel);

        private void joinedChannelsChanged(object? sender, NotifyCollectionChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    Debug.Assert(args.NewItems != null);

                    IEnumerable<Channel> newChannels = args.NewItems.OfType<Channel>().Where(isChatChannel);

                    foreach (var channel in newChannels)
                        channelList.AddChannel(channel);

                    break;

                case NotifyCollectionChangedAction.Remove:
                    Debug.Assert(args.OldItems != null);

                    IEnumerable<Channel> leftChannels = args.OldItems.OfType<Channel>().Where(isChatChannel);

                    foreach (var channel in leftChannels)
                    {
                        channelList.RemoveChannel(channel);

                        if (loadedChannels.Remove(channel, out var loaded))
                        {
                            // DrawableChannel removed from cache must be manually disposed
                            loaded.Dispose();
                        }
                    }

                    break;
            }
        }

        private void availableChannelsChanged(object? sender, NotifyCollectionChangedEventArgs args)
            => channelListing.UpdateAvailableChannels(channelManager.AvailableChannels);

        private void handleChatMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            if (message[0] == '/')
                channelManager.PostCommand(message.Substring(1));
            else
                channelManager.PostMessage(message);
        }

        private void cycleChannel(int direction)
        {
            List<Channel> overlayChannels = channelList.Channels.ToList();

            if (overlayChannels.Count < 2 || currentChannel.Value == null)
                return;

            int currentIndex = overlayChannels.IndexOf(currentChannel.Value);

            currentChannel.Value = overlayChannels[(currentIndex + direction + overlayChannels.Count) % overlayChannels.Count];

            channelList.ScrollChannelIntoView(currentChannel.Value);
        }

        /// <summary>
        /// Whether a channel should be displayed in this overlay, based on its type.
        /// </summary>
        private static bool isChatChannel(Channel channel)
        {
            switch (channel.Type)
            {
                case ChannelType.Multiplayer:
                case ChannelType.Spectator:
                case ChannelType.Temporary:
                    return false;

                default:
                    return true;
            }
        }
        protected override void Dispose(bool isDisposing)
        {
            customUiHueBinding?.Dispose();
            colourProvider.ColoursChanged -= updateColours;

            base.Dispose(isDisposing);
        }
    }
}
