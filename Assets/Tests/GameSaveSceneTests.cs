using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ResortEmpire;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

// SCRUM-181 on the real IslandScene: the scene starts from a prepared save. HudController.Start
// runs after SimulationRunner.Awake and used to switch fast mode off and put the Workers back
// to their config.json places. HudController, WorkerActor and the screens are in Assembly-CSharp,
// which the Tests assembly cannot reference, so they are read by type name and reflection.
public class GameSaveSceneTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PublicMembers = BindingFlags.Instance | BindingFlags.Public;
    private const int MaxStepsPerWave = 100000;

    private GameObject[] roots;
    private SimulationRunner runner;
    private int originalCoins;
    private int originalResortValue;
    private int originalEnergy;

    [UnitySetUp]
    public IEnumerator StartPlayMode()
    {
        originalCoins = ResourceValues.getCoins();
        originalResortValue = ResourceValues.getResortValue();
        originalEnergy = ResourceValues.getEnergy();
        yield return new EnterPlayMode();
    }

    [UnityTearDown]
    public IEnumerator StopPlayMode()
    {
        yield return new ExitPlayMode();
        GameSaveStore.ResetForNewGame();
        ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
        ResourceValues.addResortValue(originalResortValue);
        ResourceValues.addEnergy(originalEnergy);
    }

    [UnityTest]
    public IEnumerator SceneStartsWithTheSavedHudFastModeAndWorkers()
    {
        StringAssert.DoesNotStartWith(Application.persistentDataPath, GameSaveStore.SavePath,
            "Play Mode lost the redirect of the save directory.");

        // Saved game: waves 1-3 played and claimed, Pool bought, one Worker moved, fast mode on.
        GameSaveData save = PrepareSave(prepared =>
        {
            ResourceValues.addCoins(100000);
            for (int wave = 0; wave < 3; wave++)
                PlayWave(prepared);
            Assert.IsTrue(prepared.ClaimWaveRewards());
            Assert.IsTrue(prepared.TryBuyArea("Pool"));
            string empty = prepared.WorkerAssignments.Single(pair => pair.Value == null).Key;
            string from = prepared.WorkerAssignments.First(pair => pair.Value != null && pair.Key != "Pool").Key;
            Assert.IsTrue(prepared.TryMoveWorker(from, empty));
            UtilConfig.setFastMode(true);
            prepared.UpdateFastMode();
        });

        yield return LoadIsland();

        Assert.IsTrue(UtilConfig.getFastMode(), "Fast mode was switched off after the load.");
        MonoBehaviour hud = Find("HudController");
        Assert.AreEqual(save.coins.ToString(), HudText(hud, "coinsText"));
        Assert.AreEqual(save.energy.ToString(), HudText(hud, "energyText"));
        Assert.AreEqual(save.resortValue.ToString(), HudText(hud, "resortValueText"));
        var fastModeButton = (GameObject)hud.GetType().GetField("fastModeButton", PublicMembers).GetValue(hud);
        Assert.AreEqual("ON", fastModeButton.GetComponentInChildren<TMP_Text>().text);

        foreach (WorkerAssignmentSave assignment in save.workers.Where(item => !string.IsNullOrEmpty(item.workerId)))
        {
            Assert.AreEqual(assignment.buildingId, runner.GetWorkerBuildingId(assignment.workerId));
            AssertWorkerShownAt(assignment.workerId, assignment.buildingId);
        }

        Assert.AreEqual(AreaState.Purchased, runner.GetAreaState("Pool"));
        Assert.AreEqual(4, runner.GetNextWaveForecast().WaveId);
        Assert.IsFalse(S4Content().activeSelf, "S4 opened for a claimed reward.");
    }

    [UnityTest]
    public IEnumerator UnclaimedRewardOpensS4AgainAfterTheLoad()
    {
        GameSaveData save = PrepareSave(prepared => PlayWave(prepared));
        Assert.IsTrue(save.hasLastWaveResult && !save.waveRewardClaimed);

        yield return LoadIsland();
        yield return null;

        Assert.IsTrue(runner.HasUnclaimedWaveRewards);
        Assert.IsTrue(S4Content().activeSelf, "S4 is not shown for the unclaimed reward.");
        int coins = ResourceValues.getCoins();
        Assert.IsTrue(runner.ClaimWaveRewards());
        Assert.AreEqual(coins + save.lastWaveResult.coinsReward, ResourceValues.getCoins());
    }

    // Plays on a temporary runner, then keeps only the file, as if the app had been killed.
    private static GameSaveData PrepareSave(System.Action<SimulationRunner> play)
    {
        var owner = new GameObject("GameSaveScenePreparation");
        var prepared = owner.AddComponent<SimulationRunner>();
        Assert.IsNotNull(prepared.WorkerAssignments, "The preparation runner did not start.");
        play(prepared);
        Object.DestroyImmediate(owner);

        string json = File.ReadAllText(GameSaveStore.SavePath);
        GameSaveStore.ResetForNewGame();
        File.WriteAllText(GameSaveStore.SavePath, json);
        return JsonUtility.FromJson<GameSaveData>(json);
    }

    private IEnumerator LoadIsland()
    {
        var loading = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        yield return null;
        roots = SceneManager.GetSceneByPath(ScenePath).GetRootGameObjects();
        runner = roots.SelectMany(root => root.GetComponentsInChildren<SimulationRunner>()).Single();
    }

    private MonoBehaviour Find(string typeName) => roots
        .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
        .Single(component => component.GetType().Name == typeName);

    private static string HudText(MonoBehaviour hud, string field) =>
        ((GameObject)hud.GetType().GetField(field, PublicMembers).GetValue(hud)).GetComponent<TMP_Text>().text;

    private GameObject S4Content()
    {
        MonoBehaviour screen = Find("WaveCompleteScreenView");
        return (GameObject)screen.GetType().GetField("content", Members).GetValue(screen);
    }

    private void AssertWorkerShownAt(string workerId, string buildingId)
    {
        MonoBehaviour point = roots
            .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
            .Single(component => component.GetType().Name == "BuildingWorkerPoint" &&
                (string)component.GetType().GetField("buildingId").GetValue(component) == buildingId);
        var slot = (Transform)point.GetType().GetField("workerPoint").GetValue(point);
        MonoBehaviour actor = roots
            .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
            .Single(component => component.GetType().Name == "WorkerActor" &&
                (string)component.GetType().GetField("workerId").GetValue(component) == workerId);

        Assert.IsTrue(actor.gameObject.activeInHierarchy, $"{workerId} is not visible at {buildingId}.");
        Assert.AreSame(slot, actor.transform.parent, $"{workerId} is not at {buildingId}.");
        Assert.Less(Vector3.Distance(slot.position, actor.transform.position), 0.001f,
            $"{workerId} is not at {buildingId}.");
    }

    private static void PlayWave(SimulationRunner prepared)
    {
        if (prepared.HasUnclaimedWaveRewards)
            Assert.IsTrue(prepared.ClaimWaveRewards());
        prepared.StartNextWave();
        Assert.AreEqual(GameState.WaveInProgress, prepared.CurrentState, "The wave did not start.");
        var cycle = (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(prepared);
        for (int step = 0; step < MaxStepsPerWave && prepared.CurrentState == GameState.WaveInProgress; step++)
            cycle.UpdateStep();
        Assert.AreNotEqual(GameState.WaveInProgress, prepared.CurrentState, "The wave did not end.");
    }
}
