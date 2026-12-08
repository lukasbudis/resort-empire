using System.Collections;
using System.Linq;
using NUnit.Framework;
using ResortEmpire;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class NeedsPanelStaffingTests
{
    private SimulationRunner runner;
    private Transform panel;
    private Transform allocation;
    private Transform mapSlots;
    private int originalCoins;

    [UnitySetUp]
    public IEnumerator OpenIsland()
    {
        originalCoins = ResourceValues.getCoins();
        yield return new EnterPlayMode();
        const string path = "Assets/Scenes/IslandScene.unity";
        var loading = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        yield return null;
        var roots = SceneManager.GetSceneByPath(path).GetRootGameObjects();
        runner = roots.SelectMany(root => root.GetComponentsInChildren<SimulationRunner>()).Single();
        panel = roots.Single(root => root.name == "GameHUD").transform.Find("NeedsPanel");
        allocation = roots.Single(root => root.name == "WorkerAllocationScreen").transform.Find("Content");
        mapSlots = roots.Single(root => root.name == "WorkerSlots").transform;
    }

    [UnityTearDown]
    public IEnumerator CloseIsland()
    {
        yield return new ExitPlayMode();
        ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
    }

    private Transform Row(string title) => panel.GetComponentsInChildren<TMP_Text>()
        .Single(label => label.name == "Title" && label.text == title).transform.parent;

    private void AssertStaffing(string title, string expected)
    {
        var label = Row(title).Find("Staffing").GetComponent<TMP_Text>();
        Assert.IsTrue(label.isActiveAndEnabled);
        Assert.AreEqual(expected, label.text, title);
        Assert.IsFalse(label.raycastTarget, "The staffing label must not intercept taps on the row.");
    }

    [Test]
    public void S3MoveUpdatesBothRowsAndMapBeforeTheNextFrame()
    {
        runner.StartNextWave();
        runner.PauseSimulation();
        AssertStaffing("Rooms", "STAFFED");
        AssertStaffing("Drinks", "EMPTY");
        AssertStaffing("Food", "STAFFED");

        Row("Drinks").GetComponent<Button>().onClick.Invoke();
        Assert.IsTrue(allocation.gameObject.activeInHierarchy);
        var reception = allocation.GetComponentsInChildren<TMP_Text>()
            .Single(label => label.name == "NameText" && label.text == "Reception").transform.parent;
        reception.GetComponentInChildren<Button>().onClick.Invoke();

        Assert.IsFalse(allocation.gameObject.activeInHierarchy);
        AssertStaffing("Rooms", "EMPTY");
        AssertStaffing("Drinks", "STAFFED");
        AssertStaffing("Food", "STAFFED");
        Assert.IsTrue(mapSlots.Find("ReceptionSlot/WorkerMissing").gameObject.activeInHierarchy);
        Assert.IsFalse(mapSlots.Find("BeachBarSlot/WorkerMissing").gameObject.activeInHierarchy);

        Row("Drinks").GetComponent<Button>().onClick.Invoke();
        Assert.IsTrue(allocation.Find("Sheet/StaffedNotice").gameObject.activeInHierarchy);
    }

    [Test]
    public void BackgroundCallbackKeepsS2AndS3OpenAndRestoresWorkerSelection()
    {
        runner.StartNextWave();
        Row("Drinks").GetComponent<Button>().onClick.Invoke();
        var reception = allocation.GetComponentsInChildren<TMP_Text>()
            .Single(label => label.name == "NameText" && label.text == "Reception").transform.parent;
        var select = reception.GetComponentInChildren<Button>();
        Assert.IsTrue(select.interactable);
        runner.SendMessage("OnApplicationPause", true);
        Assert.AreEqual(GameState.WavePaused, runner.CurrentState);
        Assert.AreEqual(1, runner.GetNeedsPanelData().WaveId);
        AssertStaffing("Drinks", "EMPTY");
        Assert.IsTrue(allocation.gameObject.activeInHierarchy);
        Assert.IsFalse(select.interactable);
        Assert.IsFalse(runner.CanMoveWorker("Reception", "BeachBar"));
        Assert.IsFalse(runner.TryMoveWorker("Reception", "BeachBar"));
        select.onClick.Invoke(); // Even a queued click must not move or dismiss S3.
        Assert.IsTrue(allocation.gameObject.activeInHierarchy);
        Assert.IsTrue(runner.HasWorker("Reception"));

        runner.SendMessage("OnApplicationPause", false);
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
        Assert.IsTrue(allocation.gameObject.activeInHierarchy);
        Assert.IsTrue(select.isActiveAndEnabled && select.interactable);
        select.onClick.Invoke();
        Assert.IsFalse(allocation.gameObject.activeInHierarchy);
        AssertStaffing("Drinks", "STAFFED");
    }

    [UnityTest]
    public IEnumerator EditorToggleFreezesGuestMessageAndTicksUntilAfterResumeFrame()
    {
        runner.StartNextWave();
        var bubble = panel.GetComponentsInChildren<MonoBehaviour>()
            .Single(component => component.GetType().Name == "GuestMessageBubble");
        var feed = (GuestMessageFeed)bubble.GetType()
            .GetField("feed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(bubble);
        feed.OnNeedStateChanged(NeedType.Food, NeedState.Bottleneck);
        var message = feed.Current;
        float remaining = feed.RemainingSeconds;
        int ticks = 0;
        runner.Ticked += () => ticks++;
        runner.SendMessage("ToggleBackgroundPause");
        Assert.AreEqual(GameState.WavePaused, runner.CurrentState);
        yield return null;
        yield return null;
        Assert.AreEqual(message, feed.Current);
        Assert.AreEqual(remaining, feed.RemainingSeconds);
        Assert.AreEqual(0, ticks);
        runner.SendMessage("ToggleBackgroundPause");
        Assert.IsFalse(runner.CanAdvanceWaveTime);
        Assert.AreEqual(remaining, feed.RemainingSeconds);
        float deadline = Time.realtimeSinceStartup + 5f;
        while (ticks == 0 && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.Greater(ticks, 0);
        Assert.Less(feed.RemainingSeconds, remaining);
    }

    [Test]
    public void FirstRenderIncludesPurchasedBuildingsAndMovesMadeBeforeTheWave()
    {
        Assert.IsTrue(runner.UnlockAreaDebug("Pool"));
        Assert.IsTrue(runner.UnlockAreaDebug("Bungalows"));
        Assert.IsTrue(runner.TryAddPurchasedBuilding("Pool"));
        Assert.IsTrue(runner.TryAddPurchasedBuilding("Bungalows"));
        Assert.IsTrue(runner.TryMoveWorker("Reception", "BeachBar"));
        runner.StartNextWave();
        AssertStaffing("Rooms", "EMPTY");
        AssertStaffing("Drinks", "STAFFED");
        AssertStaffing("Food", "STAFFED");
        AssertStaffing("Relax", "STAFFED");
        AssertStaffing("Ocean View", "STAFFED");
    }

    [Test]
    public void ReopenedPanelReadsTheAssignmentChangedWhileDisabled()
    {
        runner.StartNextWave();
        panel.gameObject.SetActive(false);
        Assert.IsTrue(runner.TryMoveWorker("Restaurant", "BeachBar"));
        panel.gameObject.SetActive(true);
        AssertStaffing("Food", "EMPTY");
        AssertStaffing("Drinks", "STAFFED");
    }

    [UnityTest]
    public IEnumerator BottleneckWarningAndStaffingFitSideBySide()
    {
        // Use the real S2 render path with enough arrivals to queue at Reception on the first tick.
        var needs = UtilConfig.getConfig().wave_settings.waves[0].needs;
        int originalDemand = needs.rooms;
        try
        {
            needs.rooms = 30000;
            runner.StartNextWave();
        }
        finally
        {
            needs.rooms = originalDemand;
        }

        var row = Row("Rooms");
        var warning = row.Find("Warning/WarningText").GetComponent<TMP_Text>();
        var staffing = row.Find("Staffing").GetComponent<TMP_Text>();
        float deadline = Time.realtimeSinceStartup + 5f;
        while (warning.text.Length == 0 && Time.realtimeSinceStartup < deadline)
            yield return null;

        Assert.AreEqual("Reception Queue Growing", warning.text);
        Assert.AreEqual(1f, warning.GetComponentInParent<CanvasGroup>().alpha);
        AssertStaffing("Rooms", "STAFFED");
        Canvas.ForceUpdateCanvases();
        Assert.LessOrEqual(warning.preferredWidth, warning.rectTransform.rect.width);
        Assert.LessOrEqual(staffing.preferredWidth, staffing.rectTransform.rect.width);
        Vector3[] warningCorners = new Vector3[4];
        Vector3[] staffingCorners = new Vector3[4];
        warning.rectTransform.GetWorldCorners(warningCorners);
        staffing.rectTransform.GetWorldCorners(staffingCorners);
        Assert.Less(warningCorners[2].x, staffingCorners[0].x);
    }
}
