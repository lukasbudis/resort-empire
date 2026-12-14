using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    // Chapter 4 without graphics (SCRUM-189), on SimulationRunner with config.json as in the game:
    // - Speed Up costs its price in Energy, works once per need and wave, and shortens the wave
    //   (FR-38 to FR-41),
    // - the first wave reaches five stars with no Energy at all and pays Energy for it,
    // - a paused wave does not move, refuses every action and ends exactly as an unpaused one (FR-32).
    public class Chapter4ScenarioTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int MaxStepsPerWave = 100000;

        // Beach Bar starts without a Worker, so Drinks is the first need with a bottleneck.
        private const NeedType BottleneckNeed = NeedType.Drinks;

        private readonly List<GameObject> owners = new List<GameObject>();
        private int originalCoins;
        private int originalResortValue;
        private int originalEnergy;

        [SetUp]
        public void RememberResources()
        {
            originalCoins = ResourceValues.getCoins();
            originalResortValue = ResourceValues.getResortValue();
            originalEnergy = ResourceValues.getEnergy();
        }

        [TearDown]
        public void Restore()
        {
            foreach (GameObject owner in owners)
                Object.DestroyImmediate(owner);
            owners.Clear();

            // SimulationRunner.Awake reloads Coins, Resort Value and Energy from config.json.
            ResourceValues.loadFromConfig();
            ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
            ResourceValues.addResortValue(originalResortValue);
            ResourceValues.addEnergy(originalEnergy);
        }

        [Test]
        public void SpeedUpCostsItsPriceOncePerNeedAndWaveAndIsOfferedAgainInTheNextWave()
        {
            SimulationRunner runner = CreateRunner();
            int cost = UtilConfig.getSpeedUpCost();
            Assert.Greater(cost, 0, "config.json has no price of Speed Up.");

            PlayWave(runner);
            Assert.IsTrue(runner.ClaimWaveRewards());
            runner.StartNextWave();

            // Before the bottleneck there is nothing to speed up.
            SetEnergy(cost);
            Assert.AreEqual(BoostResult.Unavailable, runner.TryStartBoost(BottleneckNeed));
            Assert.AreEqual(cost, ResourceValues.getEnergy());

            StepUntilBottleneck(runner, BottleneckNeed);

            // One Energy short: nothing is spent and the boost stays available.
            SetEnergy(cost - 1);
            Assert.AreEqual(BoostResult.NotEnoughEnergy, runner.TryStartBoost(BottleneckNeed));
            Assert.AreEqual(cost - 1, ResourceValues.getEnergy());
            Assert.IsFalse(runner.IsBoostUsed(BottleneckNeed));

            SetEnergy(cost);
            Assert.AreEqual(BoostResult.Started, runner.TryStartBoost(BottleneckNeed));
            Assert.AreEqual(0, ResourceValues.getEnergy(), "Speed Up costs exactly its price.");
            Assert.IsTrue(runner.IsBoostUsed(BottleneckNeed));
            Assert.AreEqual(UtilConfig.getBoostDuration(), runner.GetBoostRemainingSeconds(BottleneckNeed), 0.001f);

            // A second Speed Up on the same need is refused while the first one runs ...
            SetEnergy(cost);
            Assert.AreEqual(BoostResult.AlreadyUsed, runner.TryStartBoost(BottleneckNeed));
            Assert.AreEqual(cost, ResourceValues.getEnergy());

            // ... and also after it has run out, for the rest of the wave.
            GameCycle cycle = Cycle(runner);
            int steps = 0;
            while (runner.GetBoostRemainingSeconds(BottleneckNeed) > 0f)
            {
                Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState, "The wave ended before the boost did.");
                if (steps++ >= MaxStepsPerWave)
                    Assert.Fail("The boost did not end.");
                cycle.UpdateStep();
            }
            Assert.AreEqual(BoostResult.AlreadyUsed, runner.TryStartBoost(BottleneckNeed));
            Assert.AreEqual(cost, ResourceValues.getEnergy());

            FinishWave(runner);
            Assert.IsTrue(runner.ClaimWaveRewards());
            runner.StartNextWave();

            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
            Assert.IsFalse(runner.IsBoostUsed(BottleneckNeed), "A new wave offers Speed Up again.");
        }

        [Test]
        public void SpeedUpShortensTheWaveWithTheBottleneck()
        {
            SimulationRunner plain = CreateRunner();
            PlayWave(plain);
            int stepsWithoutBoost = PlayWave(plain);
            int satisfactionWithoutBoost = plain.LastWaveResult.SatisfactionPercent;

            SimulationRunner boosted = CreateRunner();
            PlayWave(boosted);
            Assert.IsTrue(boosted.ClaimWaveRewards());
            boosted.StartNextWave();
            int steps = StepUntilBottleneck(boosted, BottleneckNeed);
            SetEnergy(UtilConfig.getSpeedUpCost());
            Assert.AreEqual(BoostResult.Started, boosted.TryStartBoost(BottleneckNeed));
            steps += FinishWave(boosted);

            Assert.Less(steps, stepsWithoutBoost, "Speed Up on the bottleneck should shorten wave 2.");
            Assert.GreaterOrEqual(boosted.LastWaveResult.SatisfactionPercent, satisfactionWithoutBoost);
        }

        // Energy is a help, not a condition: the first wave is played with no Energy at all.
        // Waves 1 to 8 without Speed Up are covered by WaveBalanceRulesTests (WR8).
        [Test]
        public void FirstWaveReachesFiveStarsWithoutEnergyAndPaysEnergyForIt()
        {
            SimulationRunner runner = CreateRunner();
            SetEnergy(0);

            PlayWave(runner);

            WaveCompleteResult result = runner.LastWaveResult;
            Assert.GreaterOrEqual(result.Rating, 5, $"Wave 1 ended with {result.SatisfactionPercent} %.");
            Assert.AreEqual(UtilConfig.getEnergyRewardByRating(result.Rating), result.EnergyReward);
            Assert.Greater(result.EnergyReward, 0, "Five stars should pay Energy.");
            Assert.AreEqual(0, ResourceValues.getEnergy(), "Energy is paid on S4, not before.");

            Assert.IsTrue(runner.ClaimWaveRewards());
            Assert.AreEqual(result.EnergyReward, ResourceValues.getEnergy());
            Assert.IsFalse(runner.ClaimWaveRewards(), "The reward is paid once.");
            Assert.AreEqual(result.EnergyReward, ResourceValues.getEnergy());
        }

        [Test]
        public void PausedWaveDoesNotMoveRefusesActionsAndEndsAsAnUnpausedOne()
        {
            SimulationRunner plain = CreateRunner();
            PlayWave(plain);
            int stepsWithoutPause = PlayWave(plain);
            WaveCompleteResult expected = plain.LastWaveResult;

            SimulationRunner runner = CreateRunner();
            PlayWave(runner);
            Assert.IsTrue(runner.ClaimWaveRewards());
            runner.StartNextWave();
            GameCycle cycle = Cycle(runner);

            // First pause while guests are still arriving, with the bottleneck already there.
            int steps = StepUntilBottleneck(runner, BottleneckNeed);
            AssertPauseFreezesTheWave(runner, cycle);

            // Second pause near the end, while the last guests are being served.
            for (int step = 0; step < stepsWithoutPause - steps - 50; step++)
                cycle.UpdateStep();
            steps = stepsWithoutPause - 50;
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
            AssertPauseFreezesTheWave(runner, cycle);

            steps += FinishWave(runner);

            Assert.AreEqual(stepsWithoutPause, steps, "A pause must not add or remove simulation steps.");
            WaveCompleteResult result = runner.LastWaveResult;
            Assert.AreEqual(expected.WaveId, result.WaveId);
            Assert.AreEqual(expected.SatisfactionPercent, result.SatisfactionPercent);
            Assert.AreEqual(expected.Rating, result.Rating);
            Assert.AreEqual(expected.ServedUnits, result.ServedUnits);
            Assert.AreEqual(expected.CoinsReward, result.CoinsReward);
            Assert.AreEqual(expected.EnergyReward, result.EnergyReward);
        }

        private static void AssertPauseFreezesTheWave(SimulationRunner runner, GameCycle cycle)
        {
            string before = Snapshot(runner);
            int coins = ResourceValues.getCoins();
            int energy = ResourceValues.getEnergy();
            ResourceValues.addEnergy(UtilConfig.getSpeedUpCost());

            runner.PauseForBackground();

            Assert.AreEqual(GameState.WavePaused, runner.CurrentState);
            Assert.IsFalse(runner.CanAdvanceWaveTime);
            for (int step = 0; step < 200; step++)
                cycle.UpdateStep();
            Assert.AreEqual(before, Snapshot(runner), "The wave moved while it was paused.");

            // Nothing of the game can be done behind the pause.
            Assert.AreEqual(BoostResult.Unavailable, runner.TryStartBoost(BottleneckNeed));
            string from = runner.GetBuildingIdForNeed(NeedType.Rooms);
            string to = runner.GetBuildingIdForNeed(BottleneckNeed);
            Assert.IsFalse(runner.TryMoveWorker(from, to), "A Worker was moved during the pause.");
            Assert.IsFalse(runner.TryUpgradeBuilding(to));
            Assert.IsFalse(runner.TryBuyArea("Pool"));
            runner.StartNextWave();
            Assert.AreEqual(GameState.WavePaused, runner.CurrentState);
            Assert.AreEqual(before, Snapshot(runner));
            Assert.AreEqual(coins, ResourceValues.getCoins());
            Assert.AreEqual(energy + UtilConfig.getSpeedUpCost(), ResourceValues.getEnergy());

            runner.ResumeFromBackground();

            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
            Assert.AreEqual(before, Snapshot(runner), "Resuming must not move the wave by itself.");
            ResourceValues.subtractsEnergy(UtilConfig.getSpeedUpCost());
        }

        // Everything S2 shows about the running wave, as one comparable text.
        private static string Snapshot(SimulationRunner runner)
        {
            NeedsPanelData data = runner.GetNeedsPanelData();
            var parts = new List<string> { $"wave {data.WaveId}" };
            foreach (NeedRowData row in data.Rows)
            {
                parts.Add($"{row.Need}:{row.Status}:{row.Served}/{row.Total}:" +
                    $"{runner.GetWaitingTimesThisWave(row.Need).Count}");
            }
            parts.Add(string.Join(",", runner.WorkerAssignments));
            return string.Join(" | ", parts);
        }

        private SimulationRunner CreateRunner()
        {
            var owner = new GameObject("Chapter4ScenarioRunner");
            owners.Add(owner);
            var runner = owner.AddComponent<SimulationRunner>();
            if (runner.WorkerAssignments == null)
                typeof(SimulationRunner).GetMethod("Awake", Members).Invoke(runner, null);
            Assert.IsNotNull(runner.WorkerAssignments, "SimulationRunner did not start from config.json.");
            return runner;
        }

        private static GameCycle Cycle(SimulationRunner runner) =>
            (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(runner);

        private static void SetEnergy(int energy)
        {
            ResourceValues.subtractsEnergy(ResourceValues.getEnergy());
            ResourceValues.addEnergy(energy);
            Assert.AreEqual(energy, ResourceValues.getEnergy());
        }

        // Plays the next wave to its end in steps of 0.1 s, as SimulationRunner.Update does.
        // As on S4, the reward of the previous wave is claimed first.
        private static int PlayWave(SimulationRunner runner)
        {
            if (runner.HasUnclaimedWaveRewards)
                Assert.IsTrue(runner.ClaimWaveRewards());
            runner.StartNextWave();
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState, "The wave did not start.");
            return FinishWave(runner);
        }

        private static int FinishWave(SimulationRunner runner)
        {
            GameCycle cycle = Cycle(runner);
            int steps = 0;
            while (runner.CurrentState == GameState.WaveInProgress)
            {
                if (steps++ >= MaxStepsPerWave)
                    Assert.Fail($"Wave {runner.ActiveWaveId} did not end.");
                cycle.UpdateStep();
            }
            return steps;
        }

        private static int StepUntilBottleneck(SimulationRunner runner, NeedType need)
        {
            GameCycle cycle = Cycle(runner);
            NeedState state = NeedState.Ok;
            void Track(NeedType changed, NeedState newState)
            {
                if (changed == need)
                    state = newState;
            }

            runner.NeedStateChanged += Track;
            int steps = 0;
            try
            {
                while (state != NeedState.Bottleneck)
                {
                    Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState,
                        $"Wave {runner.ActiveWaveId} ended without a bottleneck of {need}.");
                    if (steps++ >= MaxStepsPerWave)
                        Assert.Fail($"{need} did not reach a bottleneck.");
                    cycle.UpdateStep();
                }
            }
            finally
            {
                runner.NeedStateChanged -= Track;
            }
            return steps;
        }
    }
}
