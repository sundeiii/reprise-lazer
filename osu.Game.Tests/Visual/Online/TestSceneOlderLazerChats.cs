// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;
using osu.Game.Overlays;
using osu.Game.Overlays.Chat;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.Online
{
    /// <summary>Reprise: lazer's older chats in the chat overlay's place (<see cref="OsuSetting.ChatLayout"/>).</summary>
    public partial class TestSceneOlderLazerChats : OsuManualInputManagerTestScene
    {
        private ChatOverlay chatOverlay = null!;
        private ChannelManager channelManager = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private readonly APIUser sender = new APIUser { Username = "peppy", Id = 2 };

        private readonly Channel osuChannel = new Channel { Id = 1, Name = "#osu", Type = ChannelType.Public, Topic = "The official osu! channel." };
        private readonly Channel lobbyChannel = new Channel { Id = 2, Name = "#lobby", Type = ChannelType.Public, Topic = "Multiplayer lobby discussion." };
        private readonly Channel englishChannel = new Channel { Id = 5, Name = "#english", Type = ChannelType.Public, Topic = "English-speaking chat." };

        private void setUp(ChatLayout layout)
        {
            AddStep("requests", () => ((DummyAPIAccess)API).HandleRequest = req =>
            {
                switch (req)
                {
                    case JoinChannelRequest join:
                        join.TriggerSuccess();
                        return true;

                    case ListChannelsRequest list:
                        list.TriggerSuccess(new List<Channel> { osuChannel, lobbyChannel, englishChannel });
                        return true;

                    case GetMessagesRequest getMessages:
                        getMessages.TriggerSuccess(new List<Message>
                        {
                            new Message(TestResources.GetNextTestID()) { ChannelId = 1, Content = "welcome to osu!", Sender = sender, Timestamp = DateTimeOffset.Now },
                        });
                        return true;
                }

                return false;
            });

            AddStep($"layout {layout}", () =>
            {
                config.SetValue(OsuSetting.StableChat, false);
                config.SetValue(OsuSetting.ChatLayout, layout);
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
                (channelManager.AvailableChannels as BindableList<Channel>)?.AddRange(new[] { osuChannel, lobbyChannel, englishChannel });
                channelManager.JoinChannel(osuChannel);
                channelManager.JoinChannel(lobbyChannel);
                channelManager.CurrentChannel.Value = osuChannel;
            });

            AddStep("show", () => chatOverlay.Show());
        }

        [TestCase(ChatLayout.Lazer2018)]
        [TestCase(ChatLayout.Lazer2017)]
        public void TestOlderChat(ChatLayout layout)
        {
            setUp(layout);

            AddUntilStep("the older chat in the overlay's place", () => older() is Drawable d && d.Alpha == 1);
            AddUntilStep("its tabs", () => text("#osu") && text("#lobby"));
            AddUntilStep("the message", () => text("welcome to osu!") || words("welcome"));

            AddStep("its channel list (the + tab)", () => older()!.SelectChannelSelectorTab());
            AddUntilStep("the channels listed", () => text("#english"));
        }

        [Test]
        public void TestBackToTodays()
        {
            setUp(ChatLayout.Lazer2018);
            AddUntilStep("older chat", () => older() is Drawable d && d.Alpha == 1);
            AddStep("today's layout", () => config.SetValue(OsuSetting.ChatLayout, ChatLayout.Current));
            AddUntilStep("older chat gone", () => older() is not Drawable d || d.Alpha == 0);
        }

        private IOlderLazerChat? older() => chatOverlay.ChildrenOfType<IOlderLazerChat>().FirstOrDefault();

        private bool text(string content) => ((Drawable?)older())?.ChildrenOfType<SpriteText>().Any(t => t.Text.ToString().Trim() == content && t.IsPresent) == true;

        private bool words(string word) => ((Drawable?)older())?.ChildrenOfType<SpriteText>().Any(t => t.Text.ToString().Trim() == word) == true;

        protected override void Dispose(bool isDisposing)
        {
            config?.SetValue(OsuSetting.ChatLayout, ChatLayout.Current);
            base.Dispose(isDisposing);
        }
    }
}
