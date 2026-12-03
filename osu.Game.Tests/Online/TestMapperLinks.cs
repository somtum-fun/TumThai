// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;

namespace osu.Game.Tests.Online
{
    [TestFixture]
    public class TestMapperLinks
    {
        [Test]
        public void MapperWithAnIdIsCheckedWithTheServer()
        {
            var link = MapperLinks.For(new APIUser { Id = 502, Username = "susFries" }, 10_000_021);
            Assert.That(link!.Action, Is.EqualTo(LinkAction.OpenMapperProfile));
        }

        [Test]
        public void TheServerHasTheMapperOpensTheirProfile()
        {
            var target = new MapperLinkTarget(new APIUser { Id = 502, Username = "susFries" }, 10_000_021);
            var link = MapperLinks.Resolve(target, new APIUser { Id = 502, Username = "SusFries" });
            Assert.That(link!.Action, Is.EqualTo(LinkAction.OpenUserProfile));
        }

        [Test]
        public void RenamedMapperStillOpensTheirProfile()
        {
            var target = new MapperLinkTarget(new APIUser { Id = 502, Username = "oldname" }, 2_000_000);
            var link = MapperLinks.Resolve(target, new APIUser { Id = 502, Username = "newname", PreviousUsernames = new[] { "OldName" } });
            Assert.That(link!.Action, Is.EqualTo(LinkAction.OpenUserProfile));
        }

        [Test]
        public void OsuIdThatNobodyHasHereOpensTheirOsuProfile()
        {
            // An id from the local metadata cache (osu!'s), unknown to this server.
            var target = new MapperLinkTarget(new APIUser { Id = 1_234_567, Username = "BarkingMadDog" }, 446_027);
            var link = MapperLinks.Resolve(target, null);
            Assert.That(link!.Action, Is.EqualTo(LinkAction.External));
            Assert.That(link.Argument, Is.EqualTo("https://osu.ppy.sh/users/BarkingMadDog"));
        }

        [Test]
        public void OsuIdThatSomeoneElseHasHereIsNotTheirProfile()
        {
            var target = new MapperLinkTarget(new APIUser { Id = 3, Username = "BarkingMadDog" }, 446_027);
            var link = MapperLinks.Resolve(target, new APIUser { Id = 3, Username = "someone_else" });
            Assert.That(link!.Action, Is.EqualTo(LinkAction.External));
        }

        [Test]
        public void StaleIdOnOurOwnUploadIsNoLink()
        {
            var target = new MapperLinkTarget(new APIUser { Id = 2, Username = "DDMythical" }, 10_000_000);
            Assert.That(MapperLinks.Resolve(target, new APIUser { Id = 2, Username = "blueskychan_" }), Is.Null);
        }

        [Test]
        public void OsuMapperWithoutAnIdOpensTheirOsuProfile()
        {
            var link = MapperLinks.For(new APIUser { Id = 0, Username = "willy william" }, 2_353_052);
            Assert.That(link!.Action, Is.EqualTo(LinkAction.External));
            Assert.That(link.Argument, Is.EqualTo("https://osu.ppy.sh/users/willy%20william"));
        }

        [Test]
        public void MapperOfOurOwnUploadWithoutAnIdIsNoLink()
        {
            Assert.That(MapperLinks.For(new APIUser { Id = 0, Username = "DDMythical" }, 10_000_000), Is.Null);
        }
    }
}
