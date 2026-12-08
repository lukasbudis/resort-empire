using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    // SCRUM-184: fixes of the wave flow found by the analysis of 7. 12. (develop 8714a7d),
    // on SimulationRunner with config.json and config_fast.json as in the game:
    // - fast mode rates a wave with its own patience limits (B1),
    // - the next wave waits until the S4 reward is claimed (B8),
    // - a purchase that cannot be completed returns the price and Resort Value (B7).
    public class WaveFlowFixesTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int MaxStepsPerWave = 100000;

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
            UtilConfig.setFastMode(false);

            foreach (GameObject owner in owners)
                Object.DestroyImmediate(owner);
            owners.Clear();

            // SimulationRunner.Awake reloads Coins, Resort Value and Energy from config.json.
            ResourceValues.loadFromConfig();
            ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
            ResourceValues.addResortValue(originalResortValue);
            ResourceValues.addEnergy(originalEnergy);
        }

        // B1: fast mode makes every wait ten times shorter. With the normal limits of 10 s
        // and 30 s almost every fast wave was Perfect; with 1 s and 3 s from config_fast.json
        // a fast wave is rated like the same wave at normal speed.
        [Test]
        public void FastModeRatesTheWaveLikeNormalSpeed()
        {
            int normal = SatisfactionOfSecondWave(fastMode: false);
            int fast = SatisfactionOfSecondWave(fastMode: true);

            Assert.Less(normal, 95, "Wave 2 with the starting Workers has to wait for this test.");
            Assert.That(fast, Is.InRange(normal - 3, normal + 3),
                $"Fast mode rated wave 2 at {fast} %, normal speed at {normal} %.");
        }

        // B8: StartNextWave under an unclaimed S4 would lose its Coins and Energy.
        [Test]
        public void NextWaveWaitsUntilTheS4RewardIsClaimed()
        {
            SimulationRunner runner = CreateRunner();
            PlayWave(runner);
            Assert.IsTrue(runner.HasUnclaimedWaveRewards);
            int coins = ResourceValues.getCoins();

            runner.StartNextWave();

            Assert.AreEqual(GameState.AwaitingWave, runner.CurrentState, "Wave 2 started over an unclaimed S4.");
            Assert.AreEqual(1, runner.LastWaveResult.WaveId);
            Assert.AreEqual(coins, ResourceValues.getCoins());

            Assert.IsTrue(runner.ClaimWaveRewards());
            Assert.IsFalse(runner.HasUnclaimedWaveRewards);
            Assert.AreEqual(coins + runner.LastWaveResult.CoinsReward, ResourceValues.getCoins());

            runner.StartNextWave();

            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
            Assert.AreEqual(2, runner.ActiveWaveId);
        }

        // B7: TryBuyArea pays first and then adds the building. If adding fails, the player
        // gets the price and the Resort Value gain back.
        [Test]
        public void PurchaseThatCannotBeCompletedReturnsPriceAndResortValue()
        {
            ResourceValues.addCoins(1000 - ResourceValues.getCoins());
            int resortValue = ResourceValues.getResortValue();

            Assert.IsFalse(ResourceValues.TryPurchase(600, 150, () => false));
            Assert.AreEqual(1000, ResourceValues.getCoins());
            Assert.AreEqual(resortValue, ResourceValues.getResortValue());

            bool tried = false;
            Assert.IsFalse(ResourceValues.TryPurchase(1001, 0, () => tried = true));
            Assert.IsFalse(tried, "A purchase the player cannot pay for must not be tried.");

            bool completed = false;
            Assert.IsTrue(ResourceValues.TryPurchase(600, 150, () => completed = true));
            Assert.IsTrue(completed);
            Assert.AreEqual(400, ResourceValues.getCoins());
            Assert.AreEqual(resortValue + 150, ResourceValues.getResortValue());
        }

        // B7 after review of PR #80: GameCycle adds the bought building and only then raises
        // BuildingCapacityChanged. An exception from a listener must not return the payment,
        // otherwise the player keeps Pool and its Worker for free.
        [Test]
        public void ListenerExceptionAfterPurchaseKeepsPaymentWithTheBuilding()
        {
            SimulationRunner runner = CreateRunner();
            Assert.IsTrue(runner.UnlockAreaDebug("Pool"));
            int cost = UtilConfig.getBuildingUnlockCost("Pool");
            int gain = UtilConfig.getBuildingUnlockResortValue("Pool");
            ResourceValues.addCoins(cost);
            int coins = ResourceValues.getCoins();
            int resortValue = ResourceValues.getResortValue();
            runner.BuildingCapacityChanged += (buildingId, capacity) =>
                throw new InvalidOperationException("A screen failed to redraw.");

            Assert.Throws<InvalidOperationException>(() => runner.TryBuyArea("Pool"));

            Assert.AreEqual(AreaState.Purchased, runner.GetAreaState("Pool"));
            Assert.IsTrue(runner.HasWorker("Pool"));
            Assert.AreEqual(coins - cost, ResourceValues.getCoins(), "Pool was bought, so its price stays paid.");
            Assert.AreEqual(resortValue + gain, ResourceValues.getResortValue());
        }

        private int SatisfactionOfSecondWave(bool fastMode)
        {
            SimulationRunner runner = CreateRunner();
            UtilConfig.setFastMode(fastMode);
            runner.UpdateFastMode();

            PlayWave(runner);
            Assert.IsTrue(runner.ClaimWaveRewards());
            PlayWave(runner);

            Assert.AreEqual(2, runner.LastWaveResult.WaveId);
            return runner.LastWaveResult.SatisfactionPercent;
        }

        private SimulationRunner CreateRunner()
        {
            var owner = new GameObject("WaveFlowFixesRunner");
            owners.Add(owner);
            var runner = owner.AddComponent<SimulationRunner>();
            if (runner.WorkerAssignments == null)
                typeof(SimulationRunner).GetMethod("Awake", Members).Invoke(runner, null);
            Assert.IsNotNull(runner.WorkerAssignments, "SimulationRunner did not start from config.json.");
            return runner;
        }

        // Plays the next wave to its end in steps of 0.1 s, as SimulationRunner.Update does.
        private static void PlayWave(SimulationRunner runner)
        {
            var cycle = (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(runner);
            runner.StartNextWave();
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState, "The wave did not start.");

            int steps = 0;
            while (runner.CurrentState == GameState.WaveInProgress)
            {
                if (steps++ >= MaxStepsPerWave)
                    Assert.Fail($"Wave {runner.ActiveWaveId} did not end.");
                cycle.UpdateStep();
            }
        }
    }
}
