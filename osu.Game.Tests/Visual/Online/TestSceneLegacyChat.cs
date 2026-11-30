// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;
using osu.Game.Overlays;
using osu.Game.Overlays.Chat.Legacy;
using osu.Game.Overlays.Chat.Listing;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Online
{
    /// <summary>Reprise: osu!stable's chat in place of the game's (<see cref="OsuSetting.StableChat"/>) and its online users (Ctrl+F9).</summary>
    public partial class TestSceneLegacyChat : OsuManualInputManagerTestScene
    {
        private ChatOverlay chatOverlay = null!;
        private ChannelManager channelManager = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        private readonly APIUser sender = new APIUser { Username = "peppy", Id = 2 };

        private readonly Channel osuChannel = new Channel { Id = 1, Name = "#osu", Type = ChannelType.Public };
        private readonly Channel lobbyChannel = new Channel { Id = 2, Name = "#lobby", Type = ChannelType.Public };

        private LegacyChat legacy => chatOverlay.ChildrenOfType<LegacyChat>().Single();

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("requests", () => ((DummyAPIAccess)API).HandleRequest = req =>
            {
                switch (req)
                {
                    case JoinChannelRequest join:
                        join.TriggerSuccess();
                        return true;

                    case GetMessagesRequest getMessages:
                        getMessages.TriggerSuccess(new List<Message>
                        {
                            new Message(TestResources.GetNextTestID()) { ChannelId = 1, Content = "welcome to osu!", Sender = sender, Timestamp = DateTimeOffset.Now },
                        });
                        return true;

                    case PostMessageRequest post:
                        post.TriggerSuccess(new Message(TestResources.GetNextTestID())
                        {
                            Content = post.Message.Content,
                            ChannelId = post.Message.ChannelId,
                            Sender = post.Message.Sender,
                            Timestamp = DateTimeOffset.Now,
                        });
                        return true;
                }

                return false;
            });

            AddStep("legacy skin, stable chat", () =>
            {
                skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo;
                config.SetValue(OsuSetting.StableChat, true);
            });

            AddStep("chat", () =>
            {
                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[] { (typeof(ChannelManager), channelManager = new ChannelManager(API)) },
                    Children = new Drawable[] { channelManager, chatOverlay = new ChatOverlay() },
                };
            });

            AddStep("join channels", () =>
            {
                channelManager.JoinChannel(osuChannel);
                channelManager.JoinChannel(lobbyChannel);
                channelManager.CurrentChannel.Value = osuChannel;
            });
        }

        [Test]
        public void TestStableChat()
        {
            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("stable's chat", () => legacy.Alpha == 1 && legacy.IsPresent);
            AddUntilStep("its tabs", () => text("#osu") && text("#lobby"));
            AddUntilStep("the message, with its time and sender", () => text($"{DateTimeOffset.Now.ToLocalTime():HH:mm} peppy:") && text("welcome"));

            AddStep("type and send", () =>
            {
                // The line being typed has the keyboard as soon as the chat's out.
                ((osu.Framework.Graphics.UserInterface.TextBox)InputManager.FocusedDrawable).Text = "hi";
                InputManager.Key(Key.Enter);
            });
            AddUntilStep("sent", () => osuChannel.Messages.Any(m => m.Content == "hi"));
            AddUntilStep("shown", () => text("hi"));

            AddStep("online users", () => chatOverlay.ToggleStableOnlineUsers());
            AddAssert("above the chat", () => legacy.ShowingUsers && text("osu!Bancho"));
            AddStep("and away again", () => chatOverlay.ToggleStableOnlineUsers());
            AddAssert("gone", () => !legacy.ShowingUsers);

            AddStep("hide", () => chatOverlay.Hide());
            // It stays on the screen (for its ticker), its own parts gone.
            AddUntilStep("chat hidden", () => !legacy.ChatShown);
        }

        // A private chat from the server knows its player by id only: its tab is named as the channel is. Stable's chat always has a
        // channel open (the game's may have none, or its channel list).
        [Test]
        public void TestPrivateChatTabAndOpenChannel()
        {
            AddStep("a private chat from the server", () => channelManager.JoinChannel(new Channel
            {
                Id = 3, Name = "BanchoBot", Type = ChannelType.PM, Users = { new APIUser { Id = 3 } },
            }));
            AddStep("the game's channel list open", () => channelManager.CurrentChannel.Value = new ChannelListing.ChannelListingChannel());
            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("its tab named", () => text("BanchoBot"));
            AddUntilStep("#osu open", () => channelManager.CurrentChannel.Value == osuChannel);
        }

        // Stable's ticker: while the chat's hidden, a new message shows along the bottom for a few seconds (only when it's turned on).
        [Test]
        public void TestTicker()
        {
            AddStep("ticker off", () => config.SetValue(OsuSetting.StableChatTicker, false));
            AddStep("show then hide", () =>
            {
                chatOverlay.Show();
                chatOverlay.Hide();
            });
            AddUntilStep("hidden", () => !legacy.ChatShown);

            AddStep("a message", () => osuChannel.AddNewMessages(new Message(TestResources.GetNextTestID())
            {
                Content = "quiet", ChannelId = osuChannel.Id, Sender = new APIUser { Id = 2, Username = "peppy" }, Timestamp = DateTimeOffset.Now,
            }));
            AddWaitStep("wait", 3);
            AddAssert("not shown", () => !text("peppy: quiet"));

            AddStep("ticker on", () => config.SetValue(OsuSetting.StableChatTicker, true));
            AddStep("another", () => osuChannel.AddNewMessages(new Message(TestResources.GetNextTestID())
            {
                Content = "hello there", ChannelId = osuChannel.Id, Sender = new APIUser { Id = 2, Username = "peppy" }, Timestamp = DateTimeOffset.Now,
            }));
            AddUntilStep("along the bottom", () => text("peppy: hello there"));
            AddStep("ticker off", () => config.SetValue(OsuSetting.StableChatTicker, false));
        }

        [Test]
        public void TestOnlineUsersWithTheGamesChat()
        {
            AddStep("the game's chat", () => config.SetValue(OsuSetting.StableChat, false));
            AddStep("online users (Ctrl+F9)", () => chatOverlay.ToggleStableOnlineUsers());
            AddUntilStep("stable's chat with them", () => legacy.Alpha == 1 && legacy.ShowingUsers);
            AddStep("hide", () => chatOverlay.Hide());
            AddUntilStep("back to the game's", () => !chatOverlay.IsPresent && legacy.Alpha == 0);
        }

        private bool text(string content) => legacy.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString().Trim() == content && t.IsPresent);

        protected override void Dispose(bool isDisposing)
        {
            config?.SetValue(OsuSetting.StableChat, false);
            base.Dispose(isDisposing);
        }
    }
}
