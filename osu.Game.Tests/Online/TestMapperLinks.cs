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
        public void MapperWithAnAccountHereOpensTheirProfile()
        {
            var link = MapperLinks.For(new APIUser { Id = 502, Username = "susFries" }, 10_000_021);
            Assert.That(link!.Action, Is.EqualTo(LinkAction.OpenUserProfile));
        }

        [Test]
        public void OsuMapperWithoutAnAccountOpensTheirOsuProfile()
        {
            var link = MapperLinks.For(new APIUser { Id = 0, Username = "willy william" }, 2_353_052);
            Assert.That(link!.Action, Is.EqualTo(LinkAction.External));
            Assert.That(link.Argument, Is.EqualTo("https://osu.ppy.sh/users/willy%20william"));
        }

        [Test]
        public void MapperOfOurOwnUploadWithoutAnAccountIsNoLink()
        {
            Assert.That(MapperLinks.For(new APIUser { Id = 0, Username = "DDMythical" }, 10_000_000), Is.Null);
        }
    }
}
