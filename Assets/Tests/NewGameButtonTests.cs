using System;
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
using Object = UnityEngine.Object;

// SCRUM-193: New Game in the HUD. The rule of the second tap is tested without the scene.
public class TwoTapConfirmTests
{
    [Test]
    public void SecondTapInsideTheWindowConfirms()
    {
        var confirm = new TwoTapConfirm(3f);

        Assert.IsFalse(confirm.IsArmed(10f));
        Assert.IsFalse(confirm.Tap(10f), "One tap must not confirm.");
        Assert.IsTrue(confirm.IsArmed(10f));
        Assert.IsTrue(confirm.IsArmed(13f), "The end of the window still counts.");
        Assert.IsTrue(confirm.Tap(13f));
        Assert.IsFalse(confirm.IsArmed(13f), "A confirmed action starts from the beginning.");
        Assert.IsFalse(confirm.Tap(13.1f), "The third tap is a first tap again.");
    }

    [Test]
    public void TapAfterTheWindowIsAFirstTapAgain()
    {
        var confirm = new TwoTapConfirm(3f);

        Assert.IsFalse(confirm.Tap(10f));
        Assert.IsFalse(confirm.IsArmed(13.01f));
        Assert.IsFalse(confirm.Tap(13.01f), "A late tap confirmed the old one.");
        Assert.IsTrue(confirm.Tap(14f));
    }

    [Test]
    public void CancelForgetsTheFirstTap()
    {
        var confirm = new TwoTapConfirm();

        Assert.IsFalse(confirm.Tap(1f));
        confirm.Cancel();

        Assert.IsFalse(confirm.IsArmed(1f));
        Assert.IsFalse(confirm.Tap(1.5f));
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    public void WindowHasToBePositive(float seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TwoTapConfirm(seconds));
    }
}

// SCRUM-193 on the real IslandScene. NewGameButton and HudController are in Assembly-CSharp,
// which the Tests assembly cannot reference, so they are read by type name and reflection.
public class NewGameButtonSceneTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";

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
    public IEnumerator OneTapAsksAndTheSecondTapStartsANewGame()
    {
        // Some progress to lose: three waves and the reward of the third one.
        Assert.IsTrue(runner.SkipToEndOfWaveForDemo(3));
        Assert.IsTrue(runner.ClaimWaveRewards());
        yield return null;
        Assert.AreEqual(4, runner.GetNextWaveForecast().WaveId);
        int coins = ResourceValues.getCoins();
        Assert.Greater(coins, UtilConfig.getCoins());

        Button newGame = NewGameButton();
        TMP_Text label = newGame.GetComponentInChildren<TMP_Text>(true);
        Assert.IsTrue(newGame.gameObject.activeInHierarchy, "New Game is not shown in the HUD.");
        Assert.AreEqual("NEW GAME", label.text);

        newGame.onClick.Invoke();
        yield return null;

        Assert.AreEqual("TAP AGAIN", label.text, "The first tap should ask for the second one.");
        Assert.IsTrue(runner != null, "One tap started a new game.");
        Assert.AreEqual(4, runner.GetNextWaveForecast().WaveId);
        Assert.AreEqual(coins, ResourceValues.getCoins());
        Assert.IsTrue(GameSaveStore.Exists());

        SimulationRunner oldRunner = runner;
        newGame.onClick.Invoke();
        float limit = Time.realtimeSinceStartup + 5f;
        while (oldRunner != null && Time.realtimeSinceStartup < limit)
            yield return null;
        Assert.IsTrue(oldRunner == null, "The second tap did not start a new game.");
        yield return null;
        runner = FindRunner();

        Assert.AreEqual(GameState.AwaitingWave, runner.CurrentState);
        Assert.AreEqual(1, runner.GetNextWaveForecast().WaveId);
        Assert.AreEqual(UtilConfig.getCoins(), ResourceValues.getCoins());
        Assert.IsNull(runner.LastWaveResult);
        Assert.AreEqual("NEW GAME", NewGameButton().GetComponentInChildren<TMP_Text>(true).text);
    }

    // The button is a copy of the fast mode button: it must not keep its job, and the fast
    // mode button must keep working.
    [UnityTest]
    public IEnumerator NewGameButtonDoesNotSwitchFastModeAndFastModeStillWorks()
    {
        Button newGame = NewGameButton();
        Button fastMode = newGame.transform.parent.Find("FastMode").GetComponent<Button>();
        Assert.AreEqual(0, newGame.onClick.GetPersistentEventCount(), "The copy kept the call of the fast mode button.");
        Assert.AreEqual(1, fastMode.onClick.GetPersistentEventCount());
        Assert.IsFalse(UtilConfig.getFastMode());

        newGame.onClick.Invoke();
        yield return null;
        Assert.IsFalse(UtilConfig.getFastMode(), "New Game switched fast mode on.");

        fastMode.onClick.Invoke();
        yield return null;
        Assert.IsTrue(UtilConfig.getFastMode(), "The fast mode button stopped working.");
        Assert.AreEqual("ON", fastMode.GetComponentInChildren<TMP_Text>(true).text);
        Assert.AreEqual("TAP AGAIN", newGame.GetComponentInChildren<TMP_Text>(true).text);

        // The two buttons do not lie over each other.
        var newGameRect = (RectTransform)newGame.transform;
        var fastModeRect = (RectTransform)fastMode.transform;
        float newGameBottom = newGameRect.anchoredPosition.y - newGameRect.sizeDelta.y * newGameRect.pivot.y;
        float fastModeTop = fastModeRect.anchoredPosition.y + fastModeRect.sizeDelta.y * (1f - fastModeRect.pivot.y);
        Assert.GreaterOrEqual(newGameBottom, fastModeTop, "New Game overlaps the fast mode button.");
    }

    private static Button NewGameButton() =>
        Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(component => component.GetType().Name == "NewGameButton")
            .GetComponent<Button>();

    private static SimulationRunner FindRunner() =>
        Object.FindObjectsByType<SimulationRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
}
