// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime;
using NUnit.Framework;
using osu.Game.Performance;

namespace osu.Game.Tests.Performance
{
    [TestFixture]
    [NonParallelizable]
    public class HighPerformanceSessionManagerTest
    {
        private const string budget_variable = "DOTNET_GCgen0size";

        private GCLatencyMode originalMode;
        private string? originalBudget;

        [SetUp]
        public void SetUp()
        {
            originalMode = GCSettings.LatencyMode;
            originalBudget = Environment.GetEnvironmentVariable(budget_variable);
            GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable(budget_variable, originalBudget);
            GCSettings.LatencyMode = originalMode;
        }

        [TestCase(null, GCLatencyMode.LowLatency)]
        [TestCase("0x10000000", GCLatencyMode.SustainedLowLatency)]
        public void TestLatencyModeDuringSession(string? budget, GCLatencyMode expected)
        {
            Environment.SetEnvironmentVariable(budget_variable, budget);

            int collections = GC.CollectionCount(0);

            using (new HighPerformanceSessionManager().BeginSession())
            {
                Assert.That(GCSettings.LatencyMode, Is.EqualTo(expected));
                Assert.That(GC.CollectionCount(0), Is.GreaterThan(collections));
            }

            Assert.That(GCSettings.LatencyMode, Is.EqualTo(GCLatencyMode.SustainedLowLatency));
        }
    }
}
