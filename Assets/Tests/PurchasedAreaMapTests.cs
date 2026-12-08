using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ResortEmpire;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// SCRUM-184 on the real IslandScene: the map and the forecast right after an area is bought.
// WorkerActor, WaveForecastPanel and WorkerAllocationScreen are in Assembly-CSharp, which
// the Tests assembly cannot reference, so they are read by type name and reflection.
public class PurchasedAreaMapTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int MaxStepsPerWave = 100000;

    private GameObject[] roots;
    private SimulationRunner runner;
    private Transform slots;
    private int originalCoins;
    private int originalResortValue;
    private int originalEnergy;

    [UnitySetUp]
    public IEnumerator OpenIsland()
    {
        originalCoins = ResourceValues.getCoins();
        originalResortValue = ResourceValues.getResortValue();
        originalEnergy = ResourceValues.getEnergy();
        yield return new EnterPlayMode();
        var loading = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        yield return null;
        roots = SceneManager.GetSceneByPath(ScenePath).GetRootGameObjects();
        runner = roots.SelectMany(root => root.GetComponentsInChildren<SimulationRunner>()).Single();
        slots = roots.Single(root => root.name == "WorkerSlots").transform;
    }

    [UnityTearDown]
    public IEnumerator CloseIsland()
    {
        yield return new ExitPlayMode();
        ResourceValues.loadFromConfig();
        ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
        ResourceValues.addResortValue(originalResortValue);
        ResourceValues.addEnergy(originalEnergy);
    }

    // B6: the first bought area gets Worker3, whichever area it is. Its actor starts under
    // PoolSlot, which stays hidden while Pool is not bought, so Worker3 was invisible at
    // Bungalows. B15: a bought area has its Worker, so its "no Worker" marker stays hidden.
    [UnityTest]
    public IEnumerator WorkersOfBoughtAreasAreShownInEitherOrder()
    {
        yield return Buy("Bungalows");
        Assert.AreEqual("Bungalows", runner.GetWorkerBuildingId("Worker3"));
        AssertWorkerShownAt("Worker3", "BungalowsSlot");

        yield return Buy("Pool");
        Assert.AreEqual("Pool", runner.GetWorkerBuildingId("Worker4"));
        AssertWorkerShownAt("Worker3", "BungalowsSlot");
        AssertWorkerShownAt("Worker4", "PoolSlot");
    }

    // B3: the forecast of the next wave shows the need of a bought area at once, not only
    // after the next change of the game state.
    [UnityTest]
    public IEnumerator ForecastShowsTheNeedOfABoughtAreaAtOnce()
    {
        var cycle = (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(runner);
        int unlockWave = UtilConfig.getBuildingUnlockWave("Pool");

        for (int wave = 1; wave <= unlockWave; wave++)
        {
            runner.StartNextWave();
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState, $"Wave {wave} did not start.");
            for (int step = 0; step < MaxStepsPerWave && runner.CurrentState == GameState.WaveInProgress; step++)
                cycle.UpdateStep();
            Assert.AreEqual(GameState.AwaitingWave, runner.CurrentState, $"Wave {wave} did not end.");
            Assert.IsTrue(runner.ClaimWaveRewards());
        }
        yield return null;

        TMP_Text rows = ForecastRows();
        Assert.IsTrue(rows.isActiveAndEnabled, "The forecast is not shown before the next wave.");
        StringAssert.DoesNotContain("Relax", rows.text, "Relax is in the forecast before Pool is bought.");

        yield return Buy("Pool", unlock: false);

        StringAssert.Contains("Relax", rows.text);
    }

    private IEnumerator Buy(string buildingId, bool unlock = true)
    {
        if (unlock)
            Assert.IsTrue(runner.UnlockAreaDebug(buildingId), $"{buildingId} could not be unlocked.");
        Assert.AreEqual(AreaState.Unlocked, runner.GetAreaState(buildingId));
        ResourceValues.addCoins(UtilConfig.getBuildingUnlockCost(buildingId));
        Assert.IsTrue(runner.TryBuyArea(buildingId), $"{buildingId} could not be bought.");
        yield return null;
    }

    private void AssertWorkerShownAt(string workerId, string slotName)
    {
        Transform slot = slots.Find(slotName);
        Component actor = roots
            .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
            .Single(component => component.GetType().Name == "WorkerActor" &&
                (string)component.GetType().GetField("workerId").GetValue(component) == workerId);

        Assert.IsTrue(slot.gameObject.activeInHierarchy, $"{slotName} is hidden after the purchase.");
        Assert.IsTrue(actor.gameObject.activeInHierarchy, $"{workerId} is not visible at {slotName}.");
        Assert.AreSame(slot, actor.transform.parent, $"{workerId} is not under {slotName}.");
        Assert.Less(Vector3.Distance(slot.position, actor.transform.position), 0.001f,
            $"{workerId} is not at {slotName}.");
        Assert.IsFalse(slot.Find("WorkerMissing").gameObject.activeSelf,
            $"{slotName} shows the \"no Worker\" marker although {workerId} works there.");
    }

    private TMP_Text ForecastRows()
    {
        MonoBehaviour panel = roots
            .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
            .Single(component => component.GetType().Name == "WaveForecastPanel");
        return (TMP_Text)panel.GetType().GetField("rowsText", Members).GetValue(panel);
    }
}
