using System;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    // S5 on the real prefab (SCRUM-165). UpgradeSuggestionScreen is in Assembly-CSharp, which test
    // assemblies cannot reference, so it is reached by reflection. Edit Mode does not call Awake,
    // OnEnable and OnDisable, so the tests call them.
    public class UpgradeSuggestionScreenTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const string PrefabPath = "Assets/Prefabs/UI/UpgradeSuggestionScreen.prefab";

        private GameObject runnerOwner;
        private SimulationRunner runner;
        private GameObject screenObject;
        private Component screen;
        private Type screenType;
        private int originalCoins;
        private int originalResortValue;
        private int originalEnergy;
        private int closedCount;

        [SetUp]
        public void PrepareS5AfterWaveWithBottleneck()
        {
            originalCoins = ResourceValues.getCoins();
            originalResortValue = ResourceValues.getResortValue();
            originalEnergy = ResourceValues.getEnergy();

            runnerOwner = new GameObject("S5TestRunner");
            runner = runnerOwner.AddComponent<SimulationRunner>();
            if (runner.WorkerAssignments == null)
                typeof(SimulationRunner).GetMethod("Awake", Members).Invoke(runner, null);

            // Waves 1 and 2 from config.json; wave 2 ends with a Drinks bottleneck, so S5 has a suggestion.
            var cycle = (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(runner);
            for (int wave = 0; wave < 2; wave++)
            {
                runner.StartNextWave();
                for (int step = 0; step < 100000 && cycle.CurrentState == GameState.WaveInProgress; step++)
                    cycle.UpdateStep();
                // S4 comes before S5: its reward is claimed, as in the game (SCRUM-184).
                Assert.IsTrue(runner.ClaimWaveRewards());
            }
            Assert.AreEqual(GameState.AwaitingWave, runner.CurrentState);
            Assert.IsNotNull(runner.GetUpgradeSuggestion(), "Wave 2 should leave a building to upgrade.");

            screenType = Type.GetType("UpgradeSuggestionScreen, Assembly-CSharp", throwOnError: true);
            screenObject = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            screen = screenObject.GetComponent(screenType);
            screenType.GetField("runner", Members).SetValue(screen, runner);
            Call("Awake");
            Call("OnEnable");
            closedCount = 0;
            screenType.GetEvent("Closed").AddEventHandler(screen, (Action)(() => closedCount++));
        }

        [TearDown]
        public void Restore()
        {
            // OnDisable unsubscribes the static ResourceValues.OnCoinsChanged.
            if (screen != null)
                Call("OnDisable");
            Object.DestroyImmediate(screenObject);
            Object.DestroyImmediate(runnerOwner);
            ResourceValues.loadFromConfig();
            ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
            ResourceValues.addResortValue(originalResortValue);
            ResourceValues.addEnergy(originalEnergy);
        }

        [Test]
        public void S5StaysHiddenUntilShownAndUpgradeNowFollowsCoins()
        {
            Assert.IsFalse(Content.activeSelf, "S5 is hidden until the screen flow shows it.");
            BuildingUpgradeSuggestion suggestion = runner.GetUpgradeSuggestion();
            Assert.IsTrue(runner.TryGetUpgradePrice(suggestion.BuildingId, out int cost, out int gain));
            ResourceValues.addCoins(cost - 1 - ResourceValues.getCoins());

            Assert.IsTrue(TryShow());

            Assert.IsTrue(Content.activeSelf);
            Assert.IsFalse(UpgradeNow.interactable, "One Coin short.");
            Assert.AreEqual(cost.ToString(), Text("costText"));
            Assert.AreEqual($"+{gain} Resort Value", Text("resortValueText"));
            StringAssert.Contains($">{suggestion.CurrentCapacity}<", Text("capacityValueText"));
            StringAssert.Contains($">{suggestion.TargetCapacity}<", Text("capacityValueText"));

            ResourceValues.addCoins(1);
            Assert.IsTrue(UpgradeNow.interactable, "Coins changed while S5 is open.");
        }

        [Test]
        public void UpgradeNowUpgradesOnceAndClosesS5()
        {
            ResourceValues.addCoins(10000);
            string buildingId = runner.GetUpgradeSuggestion().BuildingId;
            Assert.IsTrue(runner.TryGetBuildingSeats(buildingId, out int level, out int seats));
            Assert.IsTrue(runner.TryGetUpgradePrice(buildingId, out int cost, out _));
            int coins = ResourceValues.getCoins();
            Assert.IsTrue(TryShow());

            UpgradeNow.onClick.Invoke();
            UpgradeNow.onClick.Invoke();

            Assert.IsTrue(runner.TryGetBuildingSeats(buildingId, out int levelAfter, out int seatsAfter));
            Assert.AreEqual(level + 1, levelAfter);
            Assert.Greater(seatsAfter, seats);
            Assert.AreEqual(coins - cost, ResourceValues.getCoins(), "The price is paid once.");
            Assert.IsFalse(IsOpen);
            Assert.IsFalse(Content.activeSelf);
            Assert.AreEqual(1, closedCount);
        }

        [Test]
        public void LaterClosesS5WithoutUpgrade()
        {
            ResourceValues.addCoins(10000);
            string buildingId = runner.GetUpgradeSuggestion().BuildingId;
            Assert.IsTrue(runner.TryGetBuildingSeats(buildingId, out int level, out _));
            int coins = ResourceValues.getCoins();
            Assert.IsTrue(TryShow());

            Later.onClick.Invoke();
            Later.onClick.Invoke();

            Assert.IsTrue(runner.TryGetBuildingSeats(buildingId, out int levelAfter, out _));
            Assert.AreEqual(level, levelAfter);
            Assert.AreEqual(coins, ResourceValues.getCoins());
            Assert.IsFalse(Content.activeSelf);
            Assert.AreEqual(1, closedCount);
        }

        [Test]
        public void StartingTheWaveClosesS5()
        {
            ResourceValues.addCoins(10000);
            Assert.IsTrue(TryShow());

            runner.StartNextWave();

            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
            Assert.IsFalse(IsOpen);
            Assert.IsFalse(Content.activeSelf);
            Assert.AreEqual(1, closedCount);
        }

        [Test]
        public void SeatsAndPriceStayOnTheSameLevel()
        {
            ResourceValues.addCoins(10000);
            Assert.IsTrue(TryShow());
            string buildingId = runner.GetUpgradeSuggestion().BuildingId;

            // The building is upgraded elsewhere while S5 is open (e.g. from the map, SCRUM-167).
            Assert.IsTrue(runner.TryUpgradeBuilding(buildingId));

            BuildingUpgradeSuggestion next = runner.GetUpgradeSuggestion();
            Assert.IsTrue(runner.TryGetUpgradePrice(buildingId, out int cost, out _));
            StringAssert.Contains($">{next.CurrentCapacity}<", Text("capacityValueText"));
            StringAssert.Contains($">{next.TargetCapacity}<", Text("capacityValueText"));
            Assert.AreEqual(cost.ToString(), Text("costText"));
        }

        private void Call(string method) => screenType.GetMethod(method, Members).Invoke(screen, null);

        private bool TryShow() => (bool)screenType.GetMethod("TryShow", Members).Invoke(screen, null);

        private bool IsOpen => (bool)screenType.GetProperty("IsOpen", Members).GetValue(screen);

        private T Field<T>(string name) => (T)screenType.GetField(name, Members).GetValue(screen);

        private string Text(string field) => Field<TMP_Text>(field).text;

        private GameObject Content => Field<GameObject>("content");

        private Button UpgradeNow => Field<Button>("upgradeNowButton");

        private Button Later => Field<Button>("laterButton");
    }
}
