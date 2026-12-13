using System;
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
using UnityEngine.UI;
using Object = UnityEngine.Object;

// SCRUM-190 on the real IslandScene: the demo shortcuts with the screens of the game.
// DemoControls and the screens are in Assembly-CSharp, which the Tests assembly cannot
// reference, so they are read by type name and reflection.
public class DemoControlsSceneTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    private GameObject[] roots;
    private SimulationRunner runner;
    private MonoBehaviour demo;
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
        demo = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(component => component.GetType().Name == "DemoControls");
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

    // J: the jump lands on S4 of wave 3 and the player goes on by hand:
    // Claim, the upgrade suggestion on S5 if there is one, and the Pool offer on S9.
    [UnityTest]
    public IEnumerator JumpOpensS4OfWaveThreeAndTheFlowGoesOnToThePoolOffer()
    {
        Assert.IsTrue(Call<bool>("JumpToPoolOffer"));
        yield return null;

        MonoBehaviour s4 = Screen("WaveCompleteScreenView");
        Assert.IsTrue(Field<GameObject>(s4, "content").activeInHierarchy, "S4 is not shown after the jump.");
        StringAssert.Contains("WAVE 3", Field<TMP_Text>(s4, "titleText").text);
        Assert.AreEqual(GameState.AwaitingWave, runner.CurrentState);

        Field<Button>(s4, "claimButton").onClick.Invoke();
        yield return null;

        Assert.IsFalse(Field<GameObject>(s4, "content").activeInHierarchy, "S4 stayed open after Claim.");
        Assert.IsFalse(runner.HasUnclaimedWaveRewards);

        MonoBehaviour s5 = Screen("UpgradeSuggestionScreen");
        if ((bool)s5.GetType().GetProperty("IsOpen").GetValue(s5))
        {
            Field<Button>(s5, "laterButton").onClick.Invoke();
            yield return null;
        }

        MonoBehaviour s9 = Screen("AreaPurchaseScreenView");
        Assert.IsTrue((bool)s9.GetType().GetProperty("IsOpen").GetValue(s9), "The Pool offer did not open.");
        Assert.IsTrue(Field<GameObject>(s9, "content").activeInHierarchy);
        StringAssert.Contains("Pool", Field<TMP_Text>(s9, "titleText").text);
    }

    // P pauses and resumes the running wave; K plays it to its end and S4 opens.
    [UnityTest]
    public IEnumerator PauseStopsTheWaveAndFinishWaveOpensS4()
    {
        runner.StartNextWave();
        yield return null;

        demo.GetType().GetMethod("TogglePause").Invoke(demo, null);
        Assert.AreEqual(GameState.WavePaused, runner.CurrentState);
        Assert.IsTrue((bool)demo.GetType().GetProperty("IsPaused").GetValue(demo));
        Assert.IsFalse(Call<bool>("FinishWave"), "A paused wave must not be finished.");

        demo.GetType().GetMethod("TogglePause").Invoke(demo, null);
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);

        Assert.IsTrue(Call<bool>("FinishWave"));
        yield return null;

        MonoBehaviour s4 = Screen("WaveCompleteScreenView");
        Assert.IsTrue(Field<GameObject>(s4, "content").activeInHierarchy, "S4 is not shown after the wave.");
        StringAssert.Contains("WAVE 1", Field<TMP_Text>(s4, "titleText").text);
    }

    private T Call<T>(string method) => (T)demo.GetType().GetMethod(method).Invoke(demo, null);

    private MonoBehaviour Screen(string typeName) => roots
        .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
        .Single(component => component.GetType().Name == typeName);

    private static T Field<T>(MonoBehaviour owner, string name) where T : class
    {
        FieldInfo field = owner.GetType().GetField(name, Members);
        if (field == null)
            throw new InvalidOperationException($"{owner.GetType().Name} has no field {name}.");
        return (T)field.GetValue(owner);
    }
}
