// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online;
using osu.Game.Online.Chat;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Overlays.Chat.Lazer2018
{
    /// <summary>
    /// Reprise: lazer's chat as it was from 2018 to 2022 (its ChatOverlay before the redesign), shown in the game's chat overlay's place:
    /// along the bottom at the chat's height (dragged by its tabs), the channels and private chats as tabs along its top with the "+" one
    /// opening the channel list above it (sections, a search), the messages with their times, and the box to type in.
    /// </summary>
    public partial class Lazer2018Chat : CompositeDrawable, IOlderLazerChat
    {
        private const float text_box_height = 60;
        private const float channel_selection_min_height = 0.3f;

        public const float TAB_AREA_HEIGHT = 50;

        [Resolved]
        private ChannelManager channelManager { get; set; }

        private Container<DrawableChannel> currentChannelContainer;
        private readonly List<DrawableChannel> loadedChannels = new List<DrawableChannel>();

        private LoadingSpinner loading;
        private FocusedTextBox textBox;

        private ChannelTabControl channelTabControl;
        private Container chatContainer;
        private TabsArea tabsArea;
        private Box chatBackground;
        private Box tabBackground;

        private Bindable<float> chatHeight;

        private Container channelSelectionContainer;
        private ChannelSelectionOverlay channelSelectionOverlay;

        private readonly IBindableList<Channel> availableChannels = new BindableList<Channel>();
        private readonly IBindableList<Channel> joinedChannels = new BindableList<Channel>();
        private readonly Bindable<Channel> currentChannel = new Bindable<Channel>();

        /// <summary>Whether this is where the mouse is (the chat, or the channel list while it's open).</summary>
        public bool TakesMouseAt(Vector2 screenSpacePos) => chatContainer.ReceivePositionalInputAt(screenSpacePos)
                                                            || (channelSelectionOverlay.State.Value == Visibility.Visible
                                                                && channelSelectionOverlay.ReceivePositionalInputAt(screenSpacePos));

        public Lazer2018Chat()
        {
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config, OsuColour colours, TextureStore textures)
        {
            const float padding = 5;

            InternalChildren = new Drawable[]
            {
                channelSelectionContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    Child = channelSelectionOverlay = new ChannelSelectionOverlay
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                },
                chatContainer = new Container
                {
                    Name = @"chat container",
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            Name = @"chat area",
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Top = TAB_AREA_HEIGHT },
                            Children = new Drawable[]
                            {
                                chatBackground = new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                },
                                new OnlineViewContainer("Sign in to chat")
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        currentChannelContainer = new Container<DrawableChannel>
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Padding = new MarginPadding { Bottom = text_box_height },
                                        },
                                        new Container
                                        {
                                            Anchor = Anchor.BottomLeft,
                                            Origin = Anchor.BottomLeft,
                                            RelativeSizeAxes = Axes.X,
                                            Height = text_box_height,
                                            Padding = new MarginPadding
                                            {
                                                Top = padding * 2,
                                                Bottom = padding * 2,
                                                Left = ChatLine.LEFT_PADDING + padding * 2,
                                                Right = padding * 2,
                                            },
                                            Child = textBox = new OlderChatTextBox
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                PlaceholderText = Resources.Localisation.Web.ChatStrings.InputPlaceholder,
                                                ReleaseFocusOnCommit = false,
                                                HoldFocus = true,
                                            }
                                        },
                                        loading = new LoadingSpinner(),
                                    },
                                }
                            }
                        },
                        tabsArea = new TabsArea
                        {
                            Children = new Drawable[]
                            {
                                tabBackground = new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = Color4.Black,
                                },
                                // The chat's icon (its hexacon picture then: the game has only the icon now).
                                new SpriteIcon
                                {
                                    Icon = OsuIcon.Chat,
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Size = new Vector2(OverlayTitle.ICON_SIZE),
                                    Margin = new MarginPadding { Left = 10 },
                                },
                                channelTabControl = new ChannelTabControl
                                {
                                    Anchor = Anchor.BottomLeft,
                                    Origin = Anchor.BottomLeft,
                                    RelativeSizeAxes = Axes.Both,
                                    OnRequestLeave = channel => channelManager.LeaveChannel(channel),
                                    IsSwitchable = true,
                                },
                            }
                        },
                    },
                },
            };

            availableChannels.BindTo(channelManager.AvailableChannels);
            joinedChannels.BindTo(channelManager.JoinedChannels);
            currentChannel.BindTo(channelManager.CurrentChannel);

            textBox.OnCommit += postMessage;

            channelTabControl.Current.ValueChanged += current => currentChannel.Value = current.NewValue;
            channelTabControl.ChannelSelectorActive.ValueChanged += active => channelSelectionOverlay.State.Value = active.NewValue ? Visibility.Visible : Visibility.Hidden;
            channelSelectionOverlay.State.ValueChanged += state =>
            {
                channelTabControl.ChannelSelectorActive.Value = state.NewValue == Visibility.Visible;

                if (state.NewValue == Visibility.Visible)
                {
                    textBox.HoldFocus = false;
                    if (1f - chatHeight.Value < channel_selection_min_height)
                        this.TransformBindableTo(chatHeight, 1f - channel_selection_min_height, 800, Easing.OutQuint);
                }
                else
                    textBox.HoldFocus = true;
            };

            channelSelectionOverlay.OnRequestJoin = channel => channelManager.JoinChannel(channel);
            channelSelectionOverlay.OnRequestLeave = channel => channelManager.LeaveChannel(channel);

            chatHeight = config.GetBindable<float>(OsuSetting.ChatDisplayHeight);
            chatHeight.BindValueChanged(height =>
            {
                chatContainer.Height = height.NewValue;
                channelSelectionContainer.Height = 1f - height.NewValue;
                tabBackground.FadeTo(height.NewValue == 1f ? 1f : 0.8f, 200);
            }, true);

            chatBackground.Colour = colours.ChatBlue;

            loading.Show();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            joinedChannels.BindCollectionChanged(joinedChannelsChanged, true);
            availableChannels.BindCollectionChanged((_, _) => channelSelectionOverlay.UpdateAvailableChannels(availableChannels), true);
            currentChannel.BindValueChanged(currentChannelChanged, true);
        }

        private void currentChannelChanged(ValueChangedEvent<Channel> e)
        {
            // The game's own chat's channel list (a channel of its own) isn't a channel here: back to a real one, or to this one's list.
            if (e.NewValue is osu.Game.Overlays.Chat.Listing.ChannelListing.ChannelListingChannel)
            {
                var channel = channelTabControl.Items.FirstOrDefault(c => !(c is ChannelSelectorTabItem.ChannelSelectorTabChannel));

                if (channel != null)
                    Schedule(() => currentChannel.Value = channel);
                else
                    channelSelectionOverlay.Show();
                return;
            }

            if (e.NewValue == null)
            {
                textBox.Current.Disabled = true;
                currentChannelContainer.Clear(false);
                channelSelectionOverlay.Show();
                return;
            }

            if (e.NewValue is ChannelSelectorTabItem.ChannelSelectorTabChannel)
                return;

            textBox.Current.Disabled = e.NewValue.ReadOnly;

            if (channelTabControl.Current.Value != e.NewValue)
                Scheduler.Add(() => channelTabControl.Current.Value = e.NewValue);

            var loaded = loadedChannels.Find(d => d.Channel == e.NewValue);

            if (loaded == null)
            {
                currentChannelContainer.FadeOut(500, Easing.OutQuint);
                loading.Show();

                loaded = new DrawableChannel(e.NewValue);
                loadedChannels.Add(loaded);
                LoadComponentAsync(loaded, l =>
                {
                    if (currentChannel.Value != e.NewValue)
                        return;

                    if (!loadedChannels.Contains(loaded))
                        return;

                    loading.Hide();

                    currentChannelContainer.Clear(false);
                    currentChannelContainer.Add(loaded);
                    currentChannelContainer.FadeIn(500, Easing.OutQuint);
                });
            }
            else
            {
                currentChannelContainer.Clear(false);
                currentChannelContainer.Add(loaded);
            }

            if (e.NewValue.Messages.Any())
                channelManager.MarkChannelAsRead(e.NewValue);
        }

        private float startDragChatHeight;
        private bool isDragging;

        protected override bool OnDragStart(DragStartEvent e)
        {
            isDragging = tabsArea.IsHovered;

            if (!isDragging)
                return base.OnDragStart(e);

            startDragChatHeight = chatHeight.Value;
            return true;
        }

        protected override void OnDrag(DragEvent e)
        {
            if (!isDragging)
                return;

            float targetChatHeight = startDragChatHeight - (e.MousePosition.Y - e.MouseDownPosition.Y) / DrawSize.Y;

            // With the channel list open, it keeps its least height.
            if (channelSelectionOverlay.State.Value == Visibility.Visible && targetChatHeight > 1f - channel_selection_min_height)
                targetChatHeight = 1f - channel_selection_min_height;

            chatHeight.Value = targetChatHeight;
        }

        protected override void OnDragEnd(DragEndEvent e)
        {
            isDragging = false;
            base.OnDragEnd(e);
        }

        private void selectTab(int index)
        {
            var channel = channelTabControl.Items
                                           .Where(tab => !(tab is ChannelSelectorTabItem.ChannelSelectorTabChannel))
                                           .ElementAtOrDefault(index);
            if (channel != null)
                channelTabControl.Current.Value = channel;
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.AltPressed)
            {
                switch (e.Key)
                {
                    case >= Key.Number1 and <= Key.Number9:
                        selectTab((int)e.Key - (int)Key.Number1);
                        return true;

                    case Key.Number0:
                        selectTab(9);
                        return true;
                }
            }

            return base.OnKeyDown(e);
        }

        /// <summary>Opens the channel list (the game's "new tab" key).</summary>
        public void SelectChannelSelectorTab() => channelTabControl.SelectChannelSelectorTab();

        public void FocusTextBox()
        {
            textBox.HoldFocus = true;
            Schedule(() => textBox.TakeFocus());
        }

        /// <summary>As the chat goes away: its channel list too, and the box lets go of the keyboard.</summary>
        public void OnHidden()
        {
            channelSelectionOverlay.Hide();
            textBox.HoldFocus = false;
            textBox.KillFocus();
        }

        private void joinedChannelsChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    foreach (Channel channel in args.NewItems!.Cast<Channel>())
                    {
                        if (channel.Type != ChannelType.Multiplayer && channel.Type != ChannelType.Spectator && channel.Type != ChannelType.Team)
                            channelTabControl.AddChannel(channel);
                    }

                    break;

                case NotifyCollectionChangedAction.Remove:
                    foreach (Channel channel in args.OldItems!.Cast<Channel>())
                    {
                        if (!channelTabControl.Items.Contains(channel))
                            continue;

                        channelTabControl.RemoveChannel(channel);

                        var loaded = loadedChannels.Find(c => c.Channel == channel);

                        if (loaded != null)
                        {
                            loadedChannels.Remove(loaded);
                            currentChannelContainer.Remove(loaded, true);
                        }
                    }

                    break;

                case NotifyCollectionChangedAction.Reset:
                    foreach (var channel in channelTabControl.Items.Where(c => !(c is ChannelSelectorTabItem.ChannelSelectorTabChannel)).ToArray())
                        channelTabControl.RemoveChannel(channel);

                    foreach (var channel in joinedChannels)
                    {
                        if (channel.Type != ChannelType.Multiplayer && channel.Type != ChannelType.Spectator && channel.Type != ChannelType.Team)
                            channelTabControl.AddChannel(channel);
                    }

                    break;
            }
        }

        private void postMessage(TextBox sender, bool newText)
        {
            string text = sender.Text.Trim();

            if (string.IsNullOrWhiteSpace(text))
                return;

            if (text[0] == '/')
                channelManager.PostCommand(text.Substring(1));
            else
                channelManager.PostMessage(text);

            sender.Text = string.Empty;
        }

        private partial class TabsArea : Container
        {
            // IsHovered is used
            public override bool HandlePositionalInput => true;

            public TabsArea()
            {
                Name = @"tabs area";
                RelativeSizeAxes = Axes.X;
                Height = TAB_AREA_HEIGHT;
            }
        }
    }
}
