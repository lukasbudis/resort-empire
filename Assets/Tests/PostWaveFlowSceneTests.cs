using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ResortEmpire;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// SCRUM-189 on the real IslandScene, with the screens the player sees after a wave:
// - S4, then S5 with the upgrade of the building that had the bottleneck; Upgrade Now adds
//   the seats at once and the game goes on (FR-23 to FR-25),
// - after the last wave the end screen offers New Game and the new game keeps nothing of the
//   old one (FR-05): Coins, Energy, Resort Value, the bought Pool and its Worker, the upgraded
//   building, the moved Worker and fast mode are all back at their start.
// - progress made between waves survives a restart of the game: the scene is loaded again
//   from the saved game and nothing differs, on the map either (FR-33),
// - New Game also deletes the saved game, so a restart after it is still a new game.
// The screens are in Assembly-CSharp, which the Tests assembly cannot reference, so they are
// read by type name and reflection.
public class PostWaveFlowSceneTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly string[] BuildingIds = { "Reception", "Restaurant", "BeachBar", "Pool", "Bungalows" };

    private SimulationRunner runner;
    private int originalCoins;
    private int originalResortValue;
    private int originalEnergy;
    private bool originalFastMode;

    [UnitySetUp]
    public IEnumerator OpenIsland()
    {
        originalCoins = ResourceValues.getCoins();
        originalResortValue = ResourceValues.getResortValue();
        originalEnergy = ResourceValues.getEnergy();
        originalFastMode = UtilConfig.getFastMode();
        yield return new EnterPlayMode();
        var loading = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        yield return null;
        runner = FindRunner();
    }

    [UnityTearDown]
    public IEnumerator CloseIsland()
    {
        yield return new ExitPlayMode();
        UtilConfig.setFastMode(originalFastMode);
        ResourceValues.loadFromConfig();
        ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
        ResourceValues.addResortValue(originalResortValue);
        ResourceValues.addEnergy(originalEnergy);
    }

    [UnityTest]
    public IEnumerator UpgradeNowOnS5AfterAWaveWithABottleneckAddsSeatsAndTheGameGoesOn()
    {
        Assert.IsTrue(runner.SkipToEndOfWaveForDemo(2));
        yield return null;
        MonoBehaviour s4 = Screen("WaveCompleteScreenView");
        MonoBehaviour s5 = Screen("UpgradeSuggestionScreen");
        Assert.IsTrue(Field<GameObject>(s4, "content").activeInHierarchy, "S4 is not shown after wave 2.");
        Assert.IsFalse(IsOpen(s5), "S5 must wait for Claim on S4.");

        Click(s4, "claimButton");
        yield return null;

        Assert.IsFalse(Field<GameObject>(s4, "content").activeInHierarchy);
        Assert.IsTrue(IsOpen(s5), "S5 did not open after wave 2, which has a bottleneck.");
        Assert.IsTrue(Field<GameObject>(s5, "content").activeInHierarchy);
        BuildingUpgradeSuggestion suggestion = runner.GetUpgradeSuggestion();
        Assert.IsNotNull(suggestion);
        Assert.IsTrue(runner.TryGetUpgradePrice(suggestion.BuildingId, out int cost, out int resortValueGain));
        ResourceValues.addCoins(cost - ResourceValues.getCoins());
        int resortValue = ResourceValues.getResortValue();
        yield return null;
        Assert.IsTrue(Field<Button>(s5, "upgradeNowButton").interactable, "Upgrade Now is off with enough Coins.");

        Click(s5, "upgradeNowButton");
        yield return null;

        Assert.IsTrue(runner.TryGetBuildingSeats(suggestion.BuildingId, out int level, out int seats));
        Assert.AreEqual(suggestion.TargetLevel, level);
        Assert.AreEqual(suggestion.TargetCapacity, seats);
        Assert.AreEqual(0, ResourceValues.getCoins(), "The upgrade costs exactly its price.");
        Assert.AreEqual(resortValue + resortValueGain, ResourceValues.getResortValue());
        Assert.IsFalse(IsOpen(s5), "S5 stayed open after the upgrade.");
        Assert.IsFalse(IsOpen(Screen("AreaPurchaseScreenView")), "No area is offered after wave 2.");

        runner.StartNextWave();
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
        Assert.AreEqual(3, runner.ActiveWaveId);
    }

    [UnityTest]
    public IEnumerator ProgressBetweenWavesSurvivesARestart()
    {
        string fresh = Describe();
        yield return PlayThreeWavesBuyPoolUpgradeMoveAWorkerAndSwitchFastModeOn();
        string played = Describe();
        Assert.AreNotEqual(fresh, played);
        StringAssert.Contains("next wave 4", played);
        StringAssert.Contains("Pool: Purchased", played);

        yield return Restart();

        Assert.AreEqual(played, Describe());
        Assert.IsFalse(runner.HasUnclaimedWaveRewards, "The reward of wave 3 was claimed before the restart.");
        Assert.IsFalse(Field<GameObject>(Screen("WaveCompleteScreenView"), "content").activeInHierarchy);
        Assert.IsTrue(runner.GetNextWaveForecast().Rows.Any(row => row.Need == NeedType.Relax),
            "The forecast of wave 4 has no Relax although the Pool is bought.");

        runner.StartNextWave();
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
        Assert.AreEqual(4, runner.ActiveWaveId);
    }

    [UnityTest]
    public IEnumerator NewGameAfterTheLastWaveStartsFromZero()
    {
        string fresh = Describe();
        MonoBehaviour endScreen = Screen("PrototypeEndScreenView");
        Assert.IsFalse(Field<GameObject>(endScreen, "content").activeInHierarchy);

        yield return PlayThreeWavesBuyPoolUpgradeMoveAWorkerAndSwitchFastModeOn();
        MonoBehaviour s9 = Screen("AreaPurchaseScreenView");

        Assert.IsTrue(runner.SkipToEndOfWaveForDemo(8));
        yield return null;
        Assert.AreEqual(GameState.AllWavesCompleted, runner.CurrentState);
        Assert.AreEqual(8, runner.LastWaveResult.WaveId);
        Assert.IsFalse(Field<GameObject>(endScreen, "content").activeInHierarchy,
            "The end screen is shown before the reward of the last wave is claimed.");

        Click(Screen("WaveCompleteScreenView"), "claimButton");
        yield return null;
        yield return CloseUpgradeSuggestion();
        if (IsOpen(s9))
        {
            Click(s9, "laterButton");
            yield return null;
        }

        Assert.IsTrue(Field<GameObject>(endScreen, "content").activeInHierarchy, "The end screen did not open.");
        Assert.AreNotEqual(fresh, Describe(), "The played game should differ from a fresh one.");

        SimulationRunner oldRunner = runner;
        Click(endScreen, "newGameButton");
        for (int frame = 0; frame < 120 && oldRunner != null; frame++)
            yield return null;
        Assert.IsTrue(oldRunner == null, "New Game did not reload the scene.");
        yield return null;
        runner = FindRunner();

        Assert.AreEqual(fresh, Describe());
        Assert.IsNull(runner.LastWaveResult);
        Assert.IsFalse(runner.HasUnclaimedWaveRewards);
        Assert.IsFalse(Field<GameObject>(Screen("PrototypeEndScreenView"), "content").activeInHierarchy);
        Assert.IsFalse(Field<GameObject>(Screen("WaveCompleteScreenView"), "content").activeInHierarchy);
        Assert.IsFalse(IsOpen(Screen("AreaPurchaseScreenView")));
        Assert.IsFalse(IsOpen(Screen("UpgradeSuggestionScreen")));

        // The saved game went with it: a restart does not bring the old progress back.
        yield return Restart();
        Assert.AreEqual(fresh, Describe());

        runner.StartNextWave();
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
        Assert.AreEqual(1, runner.ActiveWaveId);
    }

    // Every kind of progress the game has between waves.
    private IEnumerator PlayThreeWavesBuyPoolUpgradeMoveAWorkerAndSwitchFastModeOn()
    {
        // Three waves, then the Pool is bought on S9 as the player would do it.
        Assert.IsTrue(runner.SkipToEndOfWaveForDemo(3));
        yield return null;
        Click(Screen("WaveCompleteScreenView"), "claimButton");
        yield return null;
        yield return CloseUpgradeSuggestion();
        MonoBehaviour s9 = Screen("AreaPurchaseScreenView");
        Assert.IsTrue(IsOpen(s9), "The Pool offer did not open after wave 3.");
        Click(s9, "unlockButton");
        yield return null;
        Assert.AreEqual(AreaState.Purchased, runner.GetAreaState("Pool"));

        string reception = runner.GetBuildingIdForNeed(NeedType.Rooms);
        string beachBar = runner.GetBuildingIdForNeed(NeedType.Drinks);
        ResourceValues.addCoins(100000);
        Assert.IsTrue(runner.TryUpgradeBuilding(reception));
        Assert.IsTrue(runner.TryMoveWorker(reception, beachBar));
        MonoBehaviour hud = Screen("HudController");
        hud.GetType().GetMethod("FastModeButtonOnClick").Invoke(hud, null);
        Assert.IsTrue(UtilConfig.getFastMode(), "Fast mode did not switch on.");
        yield return null;
    }

    // The game is closed and started again: the scene is loaded anew and reads the saved game.
    private IEnumerator Restart()
    {
        SimulationRunner oldRunner = runner;
        EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        for (int frame = 0; frame < 120 && oldRunner != null; frame++)
            yield return null;
        Assert.IsTrue(oldRunner == null, "The scene was not loaded again.");
        yield return null;
        runner = FindRunner();
    }

    // The whole state a new game has to give back, as one comparable text.
    private string Describe()
    {
        var parts = new List<string>
        {
            $"state {runner.CurrentState}",
            $"next wave {runner.GetNextWaveForecast()?.WaveId}",
            $"coins {ResourceValues.getCoins()}",
            $"resort value {ResourceValues.getResortValue()}",
            $"energy {ResourceValues.getEnergy()}",
            $"fast mode {UtilConfig.getFastMode()}"
        };

        foreach (string buildingId in BuildingIds)
        {
            bool known = runner.TryGetBuildingSeats(buildingId, out int level, out int seats);
            parts.Add($"{buildingId}: {runner.GetAreaState(buildingId)}, " +
                (known ? $"level {level}, seats {seats}" : "no seats") +
                $", worker {(runner.HasWorker(buildingId) ? runner.GetWorkerId(buildingId) : "-")}");
        }

        // Workers shown on the map and the building each of them stands at.
        IEnumerable<string> actors = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(component => component.GetType().Name == "WorkerActor")
            .Select(actor => $"{actor.name}@{(actor.transform.parent != null ? actor.transform.parent.name : "-")}")
            .OrderBy(text => text, StringComparer.Ordinal);
        parts.Add("map: " + string.Join(",", actors));
        return string.Join("\n", parts);
    }

    private IEnumerator CloseUpgradeSuggestion()
    {
        MonoBehaviour s5 = Screen("UpgradeSuggestionScreen");
        if (IsOpen(s5))
        {
            Click(s5, "laterButton");
            yield return null;
        }
    }

    private static SimulationRunner FindRunner() =>
        Object.FindObjectsByType<SimulationRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();

    private static MonoBehaviour Screen(string typeName) =>
        Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(component => component.GetType().Name == typeName);

    private static bool IsOpen(MonoBehaviour screen) =>
        (bool)screen.GetType().GetProperty("IsOpen").GetValue(screen);

    private static void Click(MonoBehaviour owner, string buttonField) =>
        Field<Button>(owner, buttonField).onClick.Invoke();

    private static T Field<T>(MonoBehaviour owner, string name) where T : class
    {
        FieldInfo field = owner.GetType().GetField(name, Members);
        if (field == null)
            throw new InvalidOperationException($"{owner.GetType().Name} has no field {name}.");
        return (T)field.GetValue(owner);
    }
}
