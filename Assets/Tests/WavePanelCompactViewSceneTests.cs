using System.Collections;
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

// The wave panel covers the right part of the island and the HUD while a wave runs. The arrow
// in the top right corner collapses it into a bar at the top: an icon and served/total for
// every need of the wave. A tap on a need in the bar opens S3 like a tap on its row.
// On the real IslandScene, read by type name as the other scene tests.
public class WavePanelCompactViewSceneTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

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
        runner = Object.FindObjectsByType<SimulationRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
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
    public IEnumerator ArrowCollapsesThePanelIntoABarWithEveryNeedAndTheChoiceStaysForTheNextWave()
    {
        MonoBehaviour view = Find("WavePanelCompactView");
        MonoBehaviour panel = Find("NeedsPanel");
        MonoBehaviour s3 = Find("WorkerAllocationScreen");
        var content = (GameObject)panel.GetType().GetField("content", Members).GetValue(panel);
        var handle = (Button)Get(view, "HandleButton");

        Assert.IsFalse((bool)Get(view, "IsHandleVisible"), "The arrow is shown before a wave.");
        Assert.IsFalse((bool)Get(view, "IsBarVisible"));

        // Fast mode, so the first guests are served within seconds.
        MonoBehaviour hud = Find("HudController");
        hud.GetType().GetMethod("FastModeButtonOnClick").Invoke(hud, null);
        Assert.IsTrue(UtilConfig.getFastMode());

        runner.StartNextWave();
        yield return null;
        yield return null;

        // A new game starts with the panel as it always was.
        Assert.IsTrue((bool)Get(view, "IsHandleVisible"), "The arrow is not shown during a wave.");
        Assert.IsFalse((bool)Get(view, "IsCollapsed"));
        Assert.IsFalse((bool)Get(view, "IsBarVisible"));
        Assert.IsFalse((bool)Get(panel, "IsHidden"));

        handle.onClick.Invoke();
        yield return null;

        var group = content.GetComponent<CanvasGroup>();
        Assert.IsTrue((bool)Get(panel, "IsHidden"));
        Assert.IsNotNull(group);
        Assert.AreEqual(0f, group.alpha, "The collapsed panel is still visible.");
        Assert.IsFalse(group.blocksRaycasts, "The collapsed panel still takes taps.");
        Assert.IsTrue(content.activeInHierarchy, "The collapsed panel must keep running.");
        Assert.IsTrue((bool)Get(view, "IsBarVisible"), "The bar did not replace the panel.");
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);

        // The bar shows the same needs and numbers as the panel would.
        NeedsPanelData data = runner.GetNeedsPanelData();
        Assert.AreEqual(3, data.Rows.Count);
        Assert.AreEqual(data.Rows.Count, (int)Get(view, "VisibleItemCount"));
        for (int index = 0; index < data.Rows.Count; index++)
        {
            Assert.AreEqual($"{data.Rows[index].Served}/{data.Rows[index].Total}", Call(view, "GetItemText", index));
            Assert.IsNotNull(Call(panel, "GetIcon", data.Rows[index].Need), $"{data.Rows[index].Need} has no icon.");
        }

        // The numbers follow the wave.
        float until = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < until && runner.GetNeedsPanelData().Rows.Sum(row => row.Served) == 0)
            yield return null;
        yield return null;
        data = runner.GetNeedsPanelData();
        Assert.Greater(data.Rows.Sum(row => row.Served), 0, "Nobody was served, the test cannot see the bar change.");
        for (int index = 0; index < data.Rows.Count; index++)
            Assert.AreEqual($"{data.Rows[index].Served}/{data.Rows[index].Total}", Call(view, "GetItemText", index));

        // A tap on Drinks in the bar opens S3 for the Beach Bar; the bar and the arrow step aside.
        int drinks = data.Rows.ToList().FindIndex(row => row.Need == NeedType.Drinks);
        ((Button)Call(view, "GetItemButton", drinks)).onClick.Invoke();
        yield return null;
        Assert.IsTrue((bool)Get(s3, "IsOpen"), "The tap on a need in the bar did not open S3.");
        Assert.IsFalse((bool)Get(view, "IsBarVisible"));
        Assert.IsFalse((bool)Get(view, "IsHandleVisible"));
        s3.GetType().GetMethod("Close").Invoke(s3, null);
        yield return null;
        Assert.IsTrue((bool)Get(view, "IsBarVisible"));

        // The choice stays for the next wave.
        Assert.IsTrue(runner.FinishWaveForDemo());
        yield return null;
        Assert.IsFalse((bool)Get(view, "IsHandleVisible"), "The arrow stayed after the wave.");
        Assert.IsFalse((bool)Get(view, "IsBarVisible"), "The bar stayed after the wave.");
        Assert.IsFalse((bool)Get(panel, "IsHidden"));

        Assert.IsTrue(runner.ClaimWaveRewards());
        runner.StartNextWave();
        yield return null;
        yield return null;
        Assert.IsTrue((bool)Get(view, "IsBarVisible"), "The second wave forgot that the panel was collapsed.");
        Assert.AreEqual(0f, group.alpha);

        // The arrow brings the panel back.
        handle.onClick.Invoke();
        yield return null;
        Assert.IsFalse((bool)Get(view, "IsBarVisible"));
        Assert.IsFalse((bool)Get(panel, "IsHidden"));
        Assert.AreEqual(1f, group.alpha);
        Assert.IsTrue(group.blocksRaycasts);
    }

    private static object Get(MonoBehaviour owner, string property) =>
        owner.GetType().GetProperty(property).GetValue(owner);

    private static object Call(MonoBehaviour owner, string method, object argument) =>
        owner.GetType().GetMethod(method).Invoke(owner, new[] { argument });

    private static MonoBehaviour Find(string typeName) =>
        Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(component => component.GetType().Name == typeName);
}
