// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Game.Online;

namespace osu.Game.Tests.Online
{
    [TestFixture]
    public class TestTumThaiGestureServices
    {
        [TearDown]
        public void TearDown()
        {
            TumThaiClient.GestureServices = null;
            TumThaiClient.ResetGestureCheck();
        }

        [Test]
        public void TestFirstCheckAsksThePlatform()
        {
            TumThaiClient.ResetGestureCheck();
            TumThaiClient.GestureServices = () => new[] { "AutoTap Pro", "Macro,Clicker\n" };
            Assert.That(TumThaiClient.CurrentGestureServices(), Is.EqualTo("AutoTap Pro,MacroClicker"));
        }

        [Test]
        public void TestNoAppsSendsNothing()
        {
            TumThaiClient.ResetGestureCheck();
            TumThaiClient.GestureServices = Array.Empty<string>;
            Assert.That(TumThaiClient.CurrentGestureServices(), Is.Null);
        }

        [Test]
        public void TestPlatformErrorSendsNothing()
        {
            TumThaiClient.ResetGestureCheck();
            TumThaiClient.GestureServices = () => throw new InvalidOperationException("no accessibility manager");
            Assert.That(TumThaiClient.CurrentGestureServices(), Is.Null);
        }
    }
}
