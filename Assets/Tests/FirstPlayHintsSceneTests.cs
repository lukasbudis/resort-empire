using System;
using System.Collections;
using System.Collections.Generic;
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

// SCRUM-185 on the real IslandScene: the hint overlay creates itself, shows the first-play
// hints once and binds to the new scene after New Game. HintOverlay is in Assembly-CSharp,
// which the Tests assembly cannot reference, so it is read by type name and reflection.
public class FirstPlayHintsSceneTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    private List<string> savedProgress;
    private int originalCoins;
    private int originalResortValue;
    private int originalEnergy;

    [UnitySetUp]
    public IEnumerator OpenIsland()
    {
        savedProgress = HintProgress.GetShown();
        HintProgress.Reset();
        originalCoins = ResourceValues.getCoins();
        originalResortValue = ResourceValues.getResortValue();
        originalEnergy = ResourceValues.getEnergy();
        yield return new EnterPlayMode();
        var loading = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        // HintOverlay waits one frame after its Start before it shows the first hint.
        yield return null;
        yield return null;
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator CloseIsland()
    {
        Time.timeScale = 1f;
        yield return new ExitPlayMode();
        UtilConfig.setFastMode(false);
        ResourceValues.loadFromConfig();
        ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
        ResourceValues.addResortValue(originalResortValue);
        ResourceValues.addEnergy(originalEnergy);
        HintProgress.Restore(savedProgress);
    }

    [UnityTest]
    public IEnumerator FirstStartHintIsOnScreenAndDoesNotBlockInput()
    {
        MonoBehaviour overlay = SingleOverlay();

        Assert.AreEqual(FirstPlayHint.FirstStart, CurrentHint(overlay));
        Assert.AreEqual(FirstPlayHints.GetText(FirstPlayHint.FirstStart), CurrentText(overlay));
        Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstStart));

        var label = overlay.GetComponentsInChildren<TextMeshProUGUI>(true).Single();
        Assert.IsTrue(label.gameObject.activeInHierarchy, "The hint text is not visible.");
        Assert.IsNotNull(label.font);

        Canvas canvas = overlay.GetComponentInChildren<Canvas>(true);
        Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
        Assert.IsNull(canvas.GetComponent<GraphicRaycaster>(), "The hint canvas must not take input.");
        foreach (Graphic graphic in overlay.GetComponentsInChildren<Graphic>(true))
            Assert.IsFalse(graphic.raycastTarget, $"{graphic.name} is a raycast target.");
        Assert.IsEmpty(overlay.GetComponentsInChildren<Selectable>(true), "The hint must not contain a button.");

        // Above every screen of the game.
        foreach (Canvas other in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (other != canvas && other.isRootCanvas && other.renderMode == RenderMode.ScreenSpaceOverlay)
                Assert.Greater(canvas.sortingOrder, other.sortingOrder, other.name);
        }

        Runner().StartNextWave();
        yield return null;

        Assert.AreEqual(FirstPlayHint.None, CurrentHint(overlay), "The hint stayed after Start Wave.");
        Assert.IsFalse(label.gameObject.activeInHierarchy);
    }

    [UnityTest]
    public IEnumerator BottleneckHintAppearsOnceAfterTheDelay()
    {
        MonoBehaviour overlay = SingleOverlay();
        SimulationRunner runner = Runner();
        var shows = new List<FirstPlayHint>();
        var logic = (FirstPlayHints)overlay.GetType().GetField("hints", Members).GetValue(overlay);
        logic.CurrentChanged += hint => { if (hint != FirstPlayHint.None) shows.Add(hint); };

        Assert.IsTrue(runner.SkipToEndOfWaveForDemo(1));
        Assert.IsTrue(runner.ClaimWaveRewards());
        CloseUpgradeScreen();
        yield return null;

        // Wave 2: Beach Bar has no Worker, so Drinks reaches BOTTLENECK. The countdown runs
        // on real simulation steps; the wave is played faster in real time.
        bool bottleneck = false;
        runner.NeedStateChanged += (need, state) => bottleneck |= state == NeedState.Bottleneck;
        runner.StartNextWave();
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
        Time.timeScale = 20f;
        float limit = Time.realtimeSinceStartup + 30f;
        while (!bottleneck && Time.realtimeSinceStartup < limit)
            yield return null;
        Assert.IsTrue(bottleneck, "No need reached BOTTLENECK in wave 2.");
        Assert.AreEqual(FirstPlayHint.None, CurrentHint(overlay), "The hint must wait for the delay.");

        while (CurrentHint(overlay) != FirstPlayHint.FirstBottleneck && Time.realtimeSinceStartup < limit)
            yield return null;
        Time.timeScale = 1f;

        Assert.AreEqual(FirstPlayHint.FirstBottleneck, CurrentHint(overlay));
        Assert.AreEqual(FirstPlayHints.GetText(FirstPlayHint.FirstBottleneck), CurrentText(overlay));
        Assert.IsTrue(overlay.GetComponentsInChildren<TextMeshProUGUI>(true).Single().gameObject.activeInHierarchy);

        // The rest of wave 2 and all of wave 3 have more bottlenecks, but the hint does not return.
        Assert.IsTrue(runner.FinishWaveForDemo());
        yield return null;
        Assert.AreEqual(FirstPlayHint.None, CurrentHint(overlay), "The hint stayed after the wave.");
        Assert.IsTrue(runner.ClaimWaveRewards());
        CloseUpgradeScreen();
        yield return null;
        runner.StartNextWave();
        Assert.IsTrue(runner.FinishWaveForDemo());
        yield return null;

        CollectionAssert.AreEqual(new[] { FirstPlayHint.FirstBottleneck }, shows);
    }

    [UnityTest]
    public IEnumerator FirstStartHintReturnsAfterResetAndSceneReload()
    {
        MonoBehaviour first = SingleOverlay();
        Assert.AreEqual(FirstPlayHint.FirstStart, CurrentHint(first));

        // Reloading without New Game keeps the progress: no hint.
        yield return Reload();
        MonoBehaviour second = SingleOverlay();
        Assert.IsTrue(first == null, "The overlay of the old scene was not destroyed.");
        Assert.AreEqual(FirstPlayHint.None, CurrentHint(second));

        // New Game resets the progress and loads the scene again.
        HintProgress.Reset();
        yield return Reload();
        MonoBehaviour third = SingleOverlay();
        Assert.AreEqual(FirstPlayHint.FirstStart, CurrentHint(third));
        Assert.AreEqual(FirstPlayHints.GetText(FirstPlayHint.FirstStart), CurrentText(third));

        // Bound to the runner of the new scene: its Start Wave hides the hint.
        Runner().StartNextWave();
        yield return null;
        Assert.AreEqual(FirstPlayHint.None, CurrentHint(third));
    }

    private static IEnumerator Reload()
    {
        // New Game (PrototypeEndScreenView) reloads the scene by its build index in Single mode.
        // The test runner replaces the build scene list, so the test loads the same scene by path.
        var loading = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        yield return null;
        yield return null;
        yield return null;
    }

    private static SimulationRunner Runner() => Object.FindObjectsByType<SimulationRunner>(FindObjectsSortMode.None).Single();

    private static MonoBehaviour SingleOverlay()
    {
        MonoBehaviour[] overlays = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(component => component.GetType().Name == "HintOverlay")
            .ToArray();
        Assert.AreEqual(1, overlays.Length, "Expected exactly one hint overlay.");
        return overlays[0];
    }

    private static FirstPlayHint CurrentHint(MonoBehaviour overlay) =>
        (FirstPlayHint)overlay.GetType().GetProperty("CurrentHint").GetValue(overlay);

    private static string CurrentText(MonoBehaviour overlay) =>
        (string)overlay.GetType().GetProperty("CurrentText").GetValue(overlay);

    private static void CloseUpgradeScreen()
    {
        MonoBehaviour s5 = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(component => component.GetType().Name == "UpgradeSuggestionScreen");
        if ((bool)s5.GetType().GetProperty("IsOpen").GetValue(s5))
            s5.GetType().GetMethod("Close").Invoke(s5, null);
    }
}
