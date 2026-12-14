using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    // SCRUM-181 (FR-33 medzi vlnami, NFR-02): uloženie a načítanie hry na SimulationRunner
    // s config.json ako v hre. Každý test začína bez uloženej hry (SaveFileIsolationAttribute).
    // "Zabitie aplikácie" = statický stav sa zahodí a nový runner načíta len súbor.
    public class GameSaveTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int MaxStepsPerWave = 100000;

        private readonly List<GameObject> owners = new List<GameObject>();
        private int originalCoins;
        private int originalResortValue;
        private int originalEnergy;

        [SetUp]
        public void RememberState()
        {
            originalCoins = ResourceValues.getCoins();
            originalResortValue = ResourceValues.getResortValue();
            originalEnergy = ResourceValues.getEnergy();
            UtilConfig.setFastMode(false);
            HintProgress.Reset();
            GameSaveStore.LoadOutsidePlayMode = true;
        }

        [TearDown]
        public void RestoreState()
        {
            foreach (GameObject owner in owners)
                Object.DestroyImmediate(owner);
            owners.Clear();

            GameSaveStore.LoadOutsidePlayMode = false;
            UtilConfig.setFastMode(false);
            HintProgress.Reset();
            ResourceValues.loadFromConfig();
            ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
            ResourceValues.addResortValue(originalResortValue);
            ResourceValues.addEnergy(originalEnergy);
        }

        [Test]
        public void SaveGoesToTheTestDirectoryNotToTheRealOne()
        {
            string directory = System.Environment.GetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable);
            Assert.IsFalse(string.IsNullOrEmpty(directory), "The test run did not redirect the save.");
            Assert.AreEqual(Path.Combine(directory, GameSaveStore.FileName), GameSaveStore.SavePath);
            StringAssert.DoesNotStartWith(Application.persistentDataPath, GameSaveStore.SavePath);
        }

        [Test]
        public void RealisticSequenceRoundTripsIntoAFreshRunner()
        {
            SimulationRunner first = CreateRunner();
            ResourceValues.addCoins(100000);

            PlayWave(first);
            Assert.IsTrue(first.ClaimWaveRewards());
            Assert.IsTrue(first.TryUpgradeBuilding("Reception"), "Reception could not be upgraded.");

            PlayWave(first);
            PlayWave(first);
            Assert.AreEqual(AreaState.Unlocked, first.GetAreaState("Pool"), "Pool should be unlocked after wave 3.");
            Assert.IsTrue(first.ClaimWaveRewards());
            Assert.IsTrue(first.TryBuyArea("Pool"));

            string emptyBuilding = first.WorkerAssignments.Single(pair => pair.Value == null).Key;
            string movedFrom = first.WorkerAssignments.First(pair => pair.Value != null && pair.Key != "Pool").Key;
            string movedWorker = first.GetWorkerId(movedFrom);
            Assert.IsTrue(first.TryMoveWorker(movedFrom, emptyBuilding));

            UtilConfig.setFastMode(true);
            first.UpdateFastMode();
            HintProgress.MarkShown(HintProgress.FirstStart);

            string expected = JsonUtility.ToJson(first.CaptureSave());
            int coins = ResourceValues.getCoins();
            int resortValue = ResourceValues.getResortValue();
            int energy = ResourceValues.getEnergy();
            BuildingUpgradeSuggestion suggestion = first.GetUpgradeSuggestion();
            Assert.IsNotNull(suggestion, "Wave 3 should end with an upgrade suggestion for S5.");

            SimulationRunner second = KillAndReload();

            Assert.AreEqual(expected, JsonUtility.ToJson(second.CaptureSave()));
            BuildingUpgradeSuggestion reloadedSuggestion = second.GetUpgradeSuggestion();
            Assert.IsNotNull(reloadedSuggestion, "S5 has no suggestion after the reload.");
            Assert.AreEqual(suggestion.BuildingId, reloadedSuggestion.BuildingId);
            Assert.AreEqual(suggestion.TargetLevel, reloadedSuggestion.TargetLevel);
            Assert.AreEqual(coins, ResourceValues.getCoins());
            Assert.AreEqual(resortValue, ResourceValues.getResortValue());
            Assert.AreEqual(energy, ResourceValues.getEnergy());
            Assert.IsTrue(UtilConfig.getFastMode(), "Fast mode was not restored.");
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstStart));
            Assert.AreEqual(GameState.AwaitingWave, second.CurrentState);
            Assert.AreEqual(4, second.GetNextWaveForecast().WaveId);
            Assert.IsTrue(second.GetNextWaveForecast().Rows.Any(row => row.Need == NeedType.Relax),
                "The need of the bought Pool is missing in the forecast.");
            Assert.AreEqual(AreaState.Purchased, second.GetAreaState("Pool"));
            Assert.AreEqual("Pool", second.GetWorkerBuildingId("Worker3"));
            Assert.AreEqual(emptyBuilding, second.GetWorkerBuildingId(movedWorker));
            Assert.IsFalse(second.HasWorker(movedFrom));
            Assert.IsTrue(second.TryGetBuildingSeats("Reception", out int level, out _));
            Assert.AreEqual(2, level);
            Assert.IsFalse(second.HasUnclaimedWaveRewards);
            Assert.AreEqual(3, second.LastWaveResult.WaveId);

            // The same next wave plays the same way on both runners: capacities, Workers,
            // performance and fast mode service times are equal, not only the saved fields.
            PlayWave(second);
            WaveCompleteResult reloaded = second.LastWaveResult;
            PlayWave(first);
            WaveCompleteResult original = first.LastWaveResult;
            Assert.AreEqual(original.TotalUnits, reloaded.TotalUnits);
            Assert.AreEqual(original.ServedUnits, reloaded.ServedUnits);
            Assert.AreEqual(original.SatisfactionPercent, reloaded.SatisfactionPercent);
            Assert.AreEqual(original.CoinsReward, reloaded.CoinsReward);
        }

        [Test]
        public void MissingFileStartsANewGame()
        {
            Assert.IsFalse(GameSaveStore.Exists());

            SimulationRunner runner = CreateRunner();

            AssertNewGame(runner);
            Assert.IsFalse(GameSaveStore.Exists(), "Starting a new game alone should not write a save.");
        }

        // Domain reload is off when entering Play Mode, so statics survive between two starts.
        // A second start without a save has to reset them like a new game.
        [Test]
        public void SecondStartWithoutASaveResetsStatics()
        {
            SimulationRunner first = CreateRunner();
            PlayWave(first);
            Assert.IsTrue(first.ClaimWaveRewards());
            UtilConfig.setFastMode(true);
            first.UpdateFastMode();
            HintProgress.MarkShown(HintProgress.FirstStart);
            DestroyAll();
            GameSaveStore.Delete();

            SimulationRunner second = CreateRunner();

            AssertNewGame(second);
            Assert.AreEqual(System.Math.Max(0, UtilConfig.getInitialEnergy()), ResourceValues.getEnergy());
        }

        [TestCase("garbage")]
        [TestCase("truncated")]
        [TestCase("empty object")]
        [TestCase("wrong version")]
        [TestCase("wave out of range")]
        [TestCase("negative coins")]
        [TestCase("level out of range")]
        [TestCase("unknown building")]
        [TestCase("Worker in a building that is not bought")]
        [TestCase("unknown Worker")]
        [TestCase("result of another wave")]
        public void InvalidFileStartsANewGame(string damage)
        {
            string json = CreateSaveAfterWaveOne();
            File.WriteAllText(GameSaveStore.SavePath, Damage(json, damage));
            HintProgress.MarkShown(HintProgress.FirstBottleneck);

            SimulationRunner runner = CreateRunner();

            AssertNewGame(runner);
        }

        // Control for the test above: the same save without damage is restored.
        [Test]
        public void UndamagedFileIsRestored()
        {
            string json = CreateSaveAfterWaveOne();
            File.WriteAllText(GameSaveStore.SavePath, json);

            SimulationRunner runner = CreateRunner();

            Assert.AreEqual(1, LastWaveId(runner));
            Assert.AreEqual(2, runner.GetNextWaveForecast().WaveId);
        }

        // After a reload with an unclaimed reward S9 is offered only for the area that this very
        // wave unlocked, as in a game that was not interrupted.
        [Test]
        public void ReloadOffersOnlyTheAreaUnlockedByTheLastWave()
        {
            SimulationRunner first = CreateRunner();
            int unlockWave = UtilConfig.getBuildingUnlockWave("Pool");
            for (int wave = 1; wave <= unlockWave; wave++)
                PlayWave(first);
            Assert.AreEqual(AreaState.Unlocked, first.GetAreaState("Pool"));
            Assert.AreEqual(AreaOfferState.Open, first.GetAreaOfferState("Pool"));

            SimulationRunner second = KillAndReload();
            var offered = new List<string>();
            second.AreaUnlocked += offered.Add;
            typeof(SimulationRunner).GetMethod("Start", Members).Invoke(second, null);
            CollectionAssert.AreEqual(new[] { "Pool" }, offered, "The Pool offer is lost with the reload.");

            // The player leaves the offer unanswered and plays one more wave.
            PlayWave(second);
            Assert.AreEqual(AreaOfferState.Open, second.GetAreaOfferState("Pool"));

            SimulationRunner third = KillAndReload();
            var announced = new List<int>();
            var offeredAgain = new List<string>();
            third.WaveCompleted += announced.Add;
            third.AreaUnlocked += offeredAgain.Add;
            typeof(SimulationRunner).GetMethod("Start", Members).Invoke(third, null);

            CollectionAssert.AreEqual(new[] { unlockWave + 1 }, announced);
            CollectionAssert.IsEmpty(offeredAgain, "An area unlocked by an older wave is offered as new.");
            Assert.AreEqual(AreaState.Unlocked, third.GetAreaState("Pool"));
        }

        // A listener that changes saved state while the wave is being completed (the hint of the
        // first bottleneck does that) must not leave a file on the disk that the next start rejects.
        [Test]
        public void ChangeDuringWaveCompletionNeverWritesAnInvalidSave()
        {
            SimulationRunner runner = CreateRunner();
            MainConfig config = UtilConfig.getConfig();
            string[] startingBuildings = { "Reception", "Restaurant", "BeachBar" };
            var errors = new List<string>();
            int checks = 0;
            runner.GameStateChanged += state =>
            {
                if (state != GameState.AwaitingWave)
                    return;

                HintProgress.MarkShown(HintProgress.FirstBottleneck);
                GameSaveData onDisk = GameSaveStore.TryRead();
                checks++;
                if (onDisk == null)
                    errors.Add("no save");
                else if (!GameSaveValidator.TryValidate(onDisk, config, startingBuildings, out string error))
                    errors.Add(error);
            };

            PlayWave(runner);

            Assert.AreEqual(1, checks, "The wave did not end.");
            CollectionAssert.IsEmpty(errors, "The save on the disk was invalid in the middle of the wave completion.");

            SimulationRunner reloaded = KillAndReload();
            Assert.AreEqual(1, reloaded.LastWaveResult.WaveId);
            Assert.IsTrue(reloaded.HasUnclaimedWaveRewards);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstBottleneck), "The hint shown at the end of the wave is not saved.");
        }

        [Test]
        public void UnclaimedRewardSurvivesAReloadAndIsPaidExactlyOnce()
        {
            SimulationRunner first = CreateRunner();
            PlayWave(first);
            Assert.IsTrue(first.HasUnclaimedWaveRewards);
            WaveCompleteResult result = first.LastWaveResult;
            Assert.Greater(result.CoinsReward, 0);
            int coinsBeforeClaim = ResourceValues.getCoins();
            int energyBeforeClaim = ResourceValues.getEnergy();

            SimulationRunner second = KillAndReload();
            var announced = new List<int>();
            second.WaveCompleted += announced.Add;
            typeof(SimulationRunner).GetMethod("Start", Members).Invoke(second, null);

            CollectionAssert.AreEqual(new[] { 1 }, announced, "S4 is not opened again after the reload.");
            Assert.IsTrue(second.HasUnclaimedWaveRewards);
            Assert.AreEqual(result.WaveId, second.LastWaveResult.WaveId);
            Assert.AreEqual(result.SatisfactionPercent, second.LastWaveResult.SatisfactionPercent);
            Assert.AreEqual(result.Rating, second.LastWaveResult.Rating);
            Assert.AreEqual(result.CoinsReward, second.LastWaveResult.CoinsReward);
            Assert.AreEqual(result.EnergyReward, second.LastWaveResult.EnergyReward);
            Assert.AreEqual(result.Summary.NeedsImprovement, second.LastWaveResult.Summary.NeedsImprovement);
            CollectionAssert.AreEqual(result.Summary.WentWell, second.LastWaveResult.Summary.WentWell);
            Assert.AreEqual(coinsBeforeClaim, ResourceValues.getCoins());

            Assert.IsTrue(second.ClaimWaveRewards());
            Assert.IsFalse(second.ClaimWaveRewards(), "The reward was paid twice.");
            Assert.AreEqual(coinsBeforeClaim + result.CoinsReward, ResourceValues.getCoins());
            Assert.AreEqual(energyBeforeClaim + result.EnergyReward, ResourceValues.getEnergy());

            SimulationRunner third = KillAndReload();
            var announcedAgain = new List<int>();
            third.WaveCompleted += announcedAgain.Add;
            typeof(SimulationRunner).GetMethod("Start", Members).Invoke(third, null);

            CollectionAssert.IsEmpty(announcedAgain, "S4 opened again for a claimed reward.");
            Assert.IsFalse(third.HasUnclaimedWaveRewards);
            Assert.IsFalse(third.ClaimWaveRewards(), "A claimed reward was paid again after a reload.");
            Assert.AreEqual(coinsBeforeClaim + result.CoinsReward, ResourceValues.getCoins());
            third.StartNextWave();
            Assert.AreEqual(GameState.WaveInProgress, third.CurrentState);
            Assert.AreEqual(2, third.ActiveWaveId);
        }

        [Test]
        public void KillDuringAWaveReturnsToTheStateBeforeThatWave()
        {
            SimulationRunner first = CreateRunner();
            PlayWave(first);
            Assert.IsTrue(first.ClaimWaveRewards());
            string beforeWave = JsonUtility.ToJson(first.CaptureSave());
            int coinsBeforeWave = ResourceValues.getCoins();

            first.StartNextWave();
            Cycle(first).UpdateStep();
            Cycle(first).UpdateStep();
            ResourceValues.addCoins(777);
            first.PauseForBackground();
            Assert.AreEqual(GameState.WavePaused, first.CurrentState);
            // A hint shown during the wave reaches the disk without the wave itself.
            HintProgress.MarkShown(HintProgress.FirstBottleneck);

            SimulationRunner second = KillAndReload();

            Assert.AreEqual(GameState.AwaitingWave, second.CurrentState);
            Assert.AreEqual(2, second.GetNextWaveForecast().WaveId);
            Assert.AreEqual(coinsBeforeWave, ResourceValues.getCoins());
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstBottleneck));
            Assert.IsFalse(second.HasUnclaimedWaveRewards);
            Assert.AreEqual(1, second.LastWaveResult.WaveId);
            GameSaveData restored = second.CaptureSave();
            restored.shownHints.Clear();
            Assert.AreEqual(beforeWave, JsonUtility.ToJson(restored));
        }

        [Test]
        public void NewGameDeletesTheSaveAndResetsStatics()
        {
            SimulationRunner first = CreateRunner();
            PlayWave(first);
            Assert.IsTrue(first.ClaimWaveRewards());
            UtilConfig.setFastMode(true);
            first.UpdateFastMode();
            HintProgress.MarkShown(HintProgress.FirstStart);
            Assert.IsTrue(GameSaveStore.Exists());
            Assert.AreNotEqual(UtilConfig.getCoins(), ResourceValues.getCoins());

            GameSaveStore.ResetForNewGame();

            Assert.IsFalse(GameSaveStore.Exists());
            Assert.AreEqual(UtilConfig.getCoins(), ResourceValues.getCoins());
            Assert.AreEqual(0, ResourceValues.getResortValue());
            Assert.AreEqual(System.Math.Max(0, UtilConfig.getInitialEnergy()), ResourceValues.getEnergy());
            Assert.IsFalse(UtilConfig.getFastMode());
            CollectionAssert.IsEmpty(HintProgress.GetShown());

            // The old runner of the scene that is being replaced writes nothing more.
            ResourceValues.addCoins(5);
            Assert.IsFalse(GameSaveStore.Exists(), "The old runner wrote a save after New Game.");

            AssertNewGame(CreateRunner());
        }

        [Test]
        public void DemoSkipLeavesAConsistentSave()
        {
            SimulationRunner first = CreateRunner();
            Assert.IsTrue(first.SkipToEndOfWaveForDemo(3));
            Assert.IsTrue(first.HasUnclaimedWaveRewards);
            string expected = JsonUtility.ToJson(first.CaptureSave());

            SimulationRunner second = KillAndReload();

            Assert.AreEqual(expected, JsonUtility.ToJson(second.CaptureSave()));
            Assert.AreEqual(3, second.LastWaveResult.WaveId);
            Assert.IsTrue(second.HasUnclaimedWaveRewards);
            Assert.AreEqual(AreaState.Unlocked, second.GetAreaState("Pool"));
            Assert.AreEqual(AreaOfferState.Open, second.GetAreaOfferState("Pool"));
        }

        // A write interrupted on a platform without File.Replace leaves the newest complete state
        // only in the temporary file: the main file is missing (old fallback) or half written
        // (copy in progress). The game goes on from the temporary file instead of starting anew.
        [TestCase("missing")]
        [TestCase("truncated")]
        [TestCase("invalid")]
        public void InterruptedWriteIsRecoveredFromTheTemporaryFile(string mainFile)
        {
            string json = CreateSaveAfterWaveOne();
            File.WriteAllText(GameSaveStore.TemporaryPath, json);
            if (mainFile == "truncated")
                File.WriteAllText(GameSaveStore.SavePath, json.Substring(0, json.Length / 2));
            else if (mainFile == "invalid")
                File.WriteAllText(GameSaveStore.SavePath, Damage(json, "wrong version"));

            SimulationRunner runner = CreateRunner();

            Assert.AreEqual(1, LastWaveId(runner), "The game did not go on from the temporary file.");
            Assert.AreEqual(2, runner.GetNextWaveForecast().WaveId);

            // The recovered state is the main file again, so the next write, which starts by
            // overwriting the temporary file, cannot destroy the only valid copy.
            Assert.IsFalse(File.Exists(GameSaveStore.TemporaryPath), "The temporary file is still the only copy.");
            Assert.AreEqual(1, GameSaveStore.TryRead()?.completedWaves);
        }

        [Test]
        public void RecoveredTemporaryFileBecomesTheMainFile()
        {
            string json = CreateSaveAfterWaveOne();
            File.WriteAllText(GameSaveStore.TemporaryPath, json);
            File.WriteAllText(GameSaveStore.SavePath, json.Substring(0, json.Length / 2));

            Assert.IsTrue(GameSaveStore.PromoteInterruptedWrite());

            Assert.AreEqual(json, File.ReadAllText(GameSaveStore.SavePath));
            Assert.IsFalse(File.Exists(GameSaveStore.TemporaryPath));
        }

        // A leftover temporary file never replaces a valid save, and a damaged one starts a new game.
        [Test]
        public void LeftoverTemporaryFileDoesNotReplaceAValidSave()
        {
            string json = CreateSaveAfterWaveOne();
            File.WriteAllText(GameSaveStore.SavePath, json);
            File.WriteAllText(GameSaveStore.TemporaryPath, Damage(json, "garbage"));

            Assert.AreEqual(1, LastWaveId(CreateRunner()));

            DestroyAll();
            GameSaveStore.ResetForNewGame();
            File.WriteAllText(GameSaveStore.TemporaryPath, Damage(json, "truncated"));

            AssertNewGame(CreateRunner());
        }

        // The fallback for a platform without File.Replace writes the new state over the old file
        // and cleans up after itself.
        [Test]
        public void WriteWithoutFileReplaceStoresTheNewStateAndLeavesNoTemporaryFile()
        {
            GameSaveData data = JsonUtility.FromJson<GameSaveData>(CreateSaveAfterWaveOne());
            Assert.IsTrue(GameSaveStore.Write(data));
            data.coins += 123;

            GameSaveStore.SimulateMissingFileReplace = true;
            try
            {
                Assert.IsTrue(GameSaveStore.Write(data));
            }
            finally
            {
                GameSaveStore.SimulateMissingFileReplace = false;
            }

            Assert.AreEqual(data.coins, GameSaveStore.TryRead().coins);
            Assert.IsFalse(File.Exists(GameSaveStore.TemporaryPath), "The temporary file stayed after the write.");
        }

        // ---- helpers ----

        private string CreateSaveAfterWaveOne()
        {
            SimulationRunner runner = CreateRunner();
            PlayWave(runner);
            Assert.IsTrue(runner.ClaimWaveRewards());
            string json = File.ReadAllText(GameSaveStore.SavePath);
            DestroyAll();
            GameSaveStore.ResetForNewGame();
            return json;
        }

        private static string Damage(string json, string damage)
        {
            var data = JsonUtility.FromJson<GameSaveData>(json);
            switch (damage)
            {
                case "garbage": return "this is not a save {{{";
                case "truncated": return json.Substring(0, json.Length / 2);
                case "empty object": return "{}";
                case "wrong version": data.version = 99; break;
                case "wave out of range": data.completedWaves = 99; break;
                case "negative coins": data.coins = -5; break;
                case "level out of range": data.buildings[0].level = 7; break;
                case "unknown building": data.buildings[0].buildingId = "Casino"; break;
                case "Worker in a building that is not bought":
                    data.workers[0].buildingId = "Pool";
                    break;
                case "unknown Worker":
                    // Passes the validation, fails while the Workers are arranged.
                    data.workers.First(worker => !string.IsNullOrEmpty(worker.workerId)).workerId = "Worker9";
                    break;
                case "result of another wave": data.lastWaveResult.waveId = 5; break;
                default: Assert.Fail($"Unknown damage '{damage}'."); break;
            }
            return JsonUtility.ToJson(data);
        }

        private static void AssertNewGame(SimulationRunner runner)
        {
            Assert.AreEqual(GameState.AwaitingWave, runner.CurrentState);
            CollectionAssert.IsEmpty(HintProgress.GetShown(), "Hints of the previous game stayed shown.");
            Assert.IsFalse(UtilConfig.getFastMode(), "Fast mode of the previous game stayed on.");
            Assert.IsNull(runner.LastWaveResult);
            Assert.IsFalse(runner.HasUnclaimedWaveRewards);
            Assert.AreEqual(1, runner.GetNextWaveForecast().WaveId);
            Assert.AreEqual(UtilConfig.getCoins(), ResourceValues.getCoins());
            Assert.AreEqual(0, ResourceValues.getResortValue());
            Assert.AreEqual(AreaState.Locked, runner.GetAreaState("Pool"));
            Assert.AreEqual(AreaState.Locked, runner.GetAreaState("Bungalows"));
            foreach (WorkerInitialState worker in UtilConfig.getConfig().workers)
                Assert.AreEqual(worker.buildingId, runner.GetWorkerBuildingId(worker.id));
            Assert.IsTrue(runner.TryGetBuildingSeats("Reception", out int level, out _));
            Assert.AreEqual(1, level);
        }

        private static int LastWaveId(SimulationRunner runner) => runner.LastWaveResult?.WaveId ?? 0;

        // Simulates killing the app: the statics are lost, only the file stays.
        private SimulationRunner KillAndReload()
        {
            string json = File.ReadAllText(GameSaveStore.SavePath);
            GameSaveStore.ResetForNewGame();
            File.WriteAllText(GameSaveStore.SavePath, json);
            return CreateRunner();
        }

        private void DestroyAll()
        {
            foreach (GameObject owner in owners)
                Object.DestroyImmediate(owner);
            owners.Clear();
        }

        private SimulationRunner CreateRunner()
        {
            var owner = new GameObject("GameSaveTestsRunner");
            owners.Add(owner);
            var runner = owner.AddComponent<SimulationRunner>();
            if (runner.WorkerAssignments == null)
                typeof(SimulationRunner).GetMethod("Awake", Members).Invoke(runner, null);
            Assert.IsNotNull(runner.WorkerAssignments, "SimulationRunner did not start from config.json.");
            return runner;
        }

        private static GameCycle Cycle(SimulationRunner runner) =>
            (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(runner);

        // Plays the next wave to its end; the reward of the previous wave is claimed first.
        private static void PlayWave(SimulationRunner runner)
        {
            if (runner.HasUnclaimedWaveRewards)
                Assert.IsTrue(runner.ClaimWaveRewards());
            runner.StartNextWave();
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState, "The wave did not start.");

            GameCycle cycle = Cycle(runner);
            for (int step = 0; step < MaxStepsPerWave && runner.CurrentState == GameState.WaveInProgress; step++)
                cycle.UpdateStep();
            Assert.AreNotEqual(GameState.WaveInProgress, runner.CurrentState, "The wave did not end.");
        }
    }
}
