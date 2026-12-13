using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    // SCRUM-190: demo shortcuts on SimulationRunner with config.json as in the game.
    // The shortcuts must leave the game in the same state as waves played by hand.
    public class DemoControlsTests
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
        public void FinishWaveGivesTheSameResultAsTheWavePlayedStepByStep()
        {
            SimulationRunner byHand = CreateRunner();
            byHand.StartNextWave();
            var cycle = (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(byHand);
            for (int step = 0; step < MaxStepsPerWave && byHand.CurrentState == GameState.WaveInProgress; step++)
                cycle.UpdateStep();

            SimulationRunner demo = CreateRunner();
            Assert.IsFalse(demo.FinishWaveForDemo(), "There is no wave to finish before Start Wave.");
            demo.StartNextWave();
            int completed = 0;
            demo.WaveCompleted += waveId => completed++;

            Assert.IsTrue(demo.FinishWaveForDemo());

            Assert.AreEqual(GameState.AwaitingWave, demo.CurrentState);
            Assert.AreEqual(1, completed);
            Assert.IsTrue(demo.HasUnclaimedWaveRewards, "The reward waits on S4 as after a normal wave.");
            Assert.AreEqual(byHand.LastWaveResult.WaveId, demo.LastWaveResult.WaveId);
            Assert.AreEqual(byHand.LastWaveResult.SatisfactionPercent, demo.LastWaveResult.SatisfactionPercent);
            Assert.AreEqual(byHand.LastWaveResult.ServedUnits, demo.LastWaveResult.ServedUnits);
            Assert.AreEqual(byHand.LastWaveResult.CoinsReward, demo.LastWaveResult.CoinsReward);
            Assert.IsFalse(demo.FinishWaveForDemo(), "The wave is already over.");
        }

        [Test]
        public void PausedWaveIsNotFinishedOrSkipped()
        {
            SimulationRunner runner = CreateRunner();
            runner.StartNextWave();
            runner.PauseForBackground();

            Assert.IsFalse(runner.FinishWaveForDemo());
            Assert.IsFalse(runner.SkipToEndOfWaveForDemo(3));

            Assert.AreEqual(GameState.WavePaused, runner.CurrentState);
            Assert.AreEqual(1, runner.ActiveWaveId);
            Assert.IsNull(runner.LastWaveResult);
        }

        // The jump of the demo: from the start, or from a running wave, to S4 of wave 3.
        [TestCase(false)]
        [TestCase(true)]
        public void SkipToEndOfWaveClaimsEarlierRewardsAndLeavesTheLastOneForS4(bool fromRunningWave)
        {
            SimulationRunner runner = CreateRunner();
            int coins = ResourceValues.getCoins();
            int energy = ResourceValues.getEnergy();
            var rewards = new List<WaveCompleteResult>();
            runner.WaveCompleted += waveId => rewards.Add(runner.LastWaveResult);
            if (fromRunningWave)
                runner.StartNextWave();

            Assert.IsTrue(runner.SkipToEndOfWaveForDemo(3));

            Assert.AreEqual(GameState.AwaitingWave, runner.CurrentState);
            Assert.AreEqual(3, rewards.Count);
            Assert.AreEqual(3, runner.LastWaveResult.WaveId);
            Assert.IsTrue(runner.HasUnclaimedWaveRewards, "The reward of wave 3 waits on S4.");
            Assert.AreEqual(coins + rewards[0].CoinsReward + rewards[1].CoinsReward, ResourceValues.getCoins());
            Assert.AreEqual(energy + rewards[0].EnergyReward + rewards[1].EnergyReward, ResourceValues.getEnergy());
            Assert.AreEqual(AreaState.Unlocked, runner.GetAreaState("Pool"), "Pool is offered after wave 3.");
            Debug.Log($"Demo jump: coins before the claim of wave 3 = {ResourceValues.getCoins()}, " +
                $"reward of wave 3 = {runner.LastWaveResult.CoinsReward}, " +
                $"Pool costs {UtilConfig.getBuildingUnlockCost("Pool")}.");

            Assert.IsFalse(runner.SkipToEndOfWaveForDemo(3), "Wave 3 is already over.");
            Assert.AreEqual(3, rewards.Count);
            Assert.IsTrue(runner.HasUnclaimedWaveRewards);

            Assert.IsTrue(runner.ClaimWaveRewards());
            runner.StartNextWave();
            Assert.AreEqual(4, runner.ActiveWaveId, "The game goes on with wave 4.");
            Assert.IsFalse(runner.SkipToEndOfWaveForDemo(3), "A later wave is not finished by the jump.");
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
        }

        private SimulationRunner CreateRunner()
        {
            var owner = new GameObject("DemoControlsRunner");
            owners.Add(owner);
            var runner = owner.AddComponent<SimulationRunner>();
            if (runner.WorkerAssignments == null)
                typeof(SimulationRunner).GetMethod("Awake", Members).Invoke(runner, null);
            Assert.IsNotNull(runner.WorkerAssignments, "SimulationRunner did not start from config.json.");
            return runner;
        }
    }
}
