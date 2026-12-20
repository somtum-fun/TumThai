// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Runtime;
using NUnit.Framework;
using osu.Game.Performance;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class HighPerformanceSessionManagerTest
    {
        [Test]
        public void GameplaySessionUsesSustainedLowLatencyAndRestoresOriginalMode()
        {
            GCLatencyMode initial = GCSettings.LatencyMode;

            try
            {
                GCSettings.LatencyMode = GCLatencyMode.Interactive;
                var manager = new HighPerformanceSessionManager();

                using (manager.BeginSession())
                {
                    Assert.That(manager.IsSessionActive, Is.True);
                    Assert.That(GCSettings.LatencyMode, Is.EqualTo(GCLatencyMode.SustainedLowLatency));

                    using (manager.BeginSession())
                    {
                        Assert.That(manager.IsSessionActive, Is.True);
                        Assert.That(GCSettings.LatencyMode, Is.EqualTo(GCLatencyMode.SustainedLowLatency));
                    }

                    Assert.That(manager.IsSessionActive, Is.True);
                    Assert.That(GCSettings.LatencyMode, Is.EqualTo(GCLatencyMode.SustainedLowLatency));
                }

                Assert.That(manager.IsSessionActive, Is.False);
                Assert.That(GCSettings.LatencyMode, Is.EqualTo(GCLatencyMode.Interactive));
            }
            finally
            {
                GCSettings.LatencyMode = initial;
            }
        }
    }
}
