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

// SCRUM-183 on the real IslandScene. The views are in Assembly-CSharp, which the Tests
// assembly cannot reference, so they are read by type name and reflection.
public class UiFixesSceneTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int MaxStepsPerWave = 100000;

    private GameObject[] roots;
    private SimulationRunner runner;
    private GameCycle cycle;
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
        cycle = (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(runner);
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

    // Item 1 (FR-29): the locked Bungalows site has its own sprite, not the Pool one.
    [UnityTest]
    public IEnumerator LockedBungalowsSiteShowsTheBungalowsSprite()
    {
        yield return null;
        Component site = View("ConstructionSiteView", c => (string)Field(c, "buildingId") == "Bungalows");
        Assert.AreEqual("Bungalows_Locked", ((Sprite)Field(site, "lockedSiteSprite"))?.name);
        Assert.AreEqual(AreaState.Locked, runner.GetAreaState("Bungalows"));
        Assert.AreEqual("Bungalows_Locked", site.GetComponent<SpriteRenderer>().sprite?.name);

        Component pool = View("ConstructionSiteView", c => (string)Field(c, "buildingId") == "Pool");
        Assert.AreEqual("Pool_Locked", ((Sprite)Field(pool, "lockedSiteSprite"))?.name);
    }

    // Item 2: every S3 card has an icon; Pool and Bungalows use the S2 need icons.
    [UnityTest]
    public IEnumerator WorkerAllocationScreenHasAnIconForEveryBuilding()
    {
        yield return null;
        Component s3 = View("WorkerAllocationScreen");
        var visuals = ((IEnumerable)Field(s3, "visuals")).Cast<object>().ToArray();
        Assert.AreEqual(5, visuals.Length);

        foreach (object visual in visuals)
        {
            string id = (string)visual.GetType().GetField("buildingId").GetValue(visual);
            Sprite icon = (Sprite)visual.GetType().GetField("icon").GetValue(visual);
            Assert.IsNotNull(icon, $"S3 has no icon for {id}.");
            if (id == "Pool")
                Assert.AreEqual("Relax_tree-palm", icon.name);
            if (id == "Bungalows")
                Assert.AreEqual("OceanView_waves", icon.name);
        }
    }

    // Items 3 and 5: S9 shows the missing Coins at once, recomputes them and closes when a wave starts.
    [UnityTest]
    public IEnumerator AreaPurchaseScreenShowsMissingCoinsAndClosesWhenAWaveStarts()
    {
        Component s9 = View("AreaPurchaseScreenView");
        Component menu = View("BuildingActionMenu");
        var unlock = (Button)Field(s9, "unlockButton");
        var message = (TMP_Text)Field(s9, "messageText");
        int cost = UtilConfig.getBuildingUnlockCost("Pool");

        Assert.IsFalse((bool)Prop(menu, "IsAnyScreenOpen"), "A screen is open before anything was opened.");

        Assert.IsTrue(runner.UnlockAreaDebug("Pool"));
        ResourceValues.subtractsCoins(ResourceValues.getCoins());
        ResourceValues.addCoins(cost - 300);
        s9.GetType().GetMethod("Open").Invoke(s9, new object[] { "Pool" });
        yield return null;

        Assert.IsTrue((bool)Prop(s9, "IsOpen"));
        Assert.IsFalse(unlock.interactable, "Unlock is enabled without enough Coins.");
        Assert.AreEqual("Missing: 300 Coins", message.text);
        Assert.IsTrue((bool)Prop(menu, "IsAnyScreenOpen"), "An open S9 does not block taps on the map.");

        ResourceValues.addCoins(200);
        Assert.AreEqual("Missing: 100 Coins", message.text);

        ResourceValues.addCoins(100);
        Assert.IsTrue(unlock.interactable);
        Assert.AreEqual(string.Empty, message.text);

        runner.StartNextWave();
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
        Assert.IsFalse((bool)Prop(s9, "IsOpen"), "S9 stays open after the wave started.");
        Assert.IsFalse(((GameObject)Field(s9, "content")).activeSelf);
    }

    // Items 4, 5 and 6 after wave 2 (3 stars): S4 blocks the map and keeps the unreached
    // stars as empty ones; S5 then shows the missing Coins.
    [UnityTest]
    public IEnumerator WaveCompleteKeepsEmptyStarsAndUpgradeShowsMissingCoins()
    {
        Component menu = View("BuildingActionMenu");
        Component s4 = View("WaveCompleteScreenView");
        PlayWave();
        Assert.IsTrue(runner.ClaimWaveRewards());
        PlayWave();
        yield return null;

        WaveCompleteResult result = runner.LastWaveResult;
        Assert.AreEqual(2, result.WaveId);
        Assert.Less(result.Rating, 5, "Wave 2 should not reach 5 stars with the starting setup.");
        Assert.IsTrue((bool)Prop(menu, "IsAnyScreenOpen"), "An open S4 does not block taps on the map.");

        Component stars = (Component)Field(s4, "ratingStarsView");
        var images = (Image[])Field(stars, "stars");
        var empty = (Sprite)Field(stars, "inactiveSprite");
        var full = (Sprite)Field(stars, "activeSprite");
        for (int i = 0; i < images.Length; i++)
        {
            Assert.IsTrue(images[i].gameObject.activeInHierarchy, $"Star {i + 1} is hidden.");
            Assert.AreSame(i < result.Rating ? full : empty, images[i].sprite, $"Star {i + 1} has a wrong sprite.");
        }
        Assert.IsNull(s4.transform.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "NoBottleNeckRow"));

        Assert.IsTrue(runner.ClaimWaveRewards());
        Assert.IsFalse((bool)Prop(menu, "IsAnyScreenOpen"));

        Component s5 = View("UpgradeSuggestionScreen");
        Assert.IsTrue((bool)s5.GetType().GetMethod("TryShow").Invoke(s5, null));
        Assert.IsTrue(runner.TryGetUpgradePrice(runner.GetUpgradeSuggestion().BuildingId, out int cost, out _));
        var description = (TMP_Text)Field(s5, "descriptionText");
        string defaultText = description.text;

        ResourceValues.subtractsCoins(ResourceValues.getCoins());
        ResourceValues.addCoins(cost - 120);
        Assert.AreEqual("Missing: 120 Coins", description.text);
        Assert.IsFalse(((Button)Field(s5, "upgradeNowButton")).interactable);

        ResourceValues.addCoins(120);
        Assert.AreNotEqual("Missing: 120 Coins", description.text);
        StringAssert.DoesNotContain("Missing", description.text);
        Assert.IsTrue(((Button)Field(s5, "upgradeNowButton")).interactable);
        Assert.IsFalse(string.IsNullOrEmpty(description.text), $"The description '{defaultText}' was not restored.");
    }

    // Item 7: once the arrival ends, the S2 header announces that all guests arrived.
    [UnityTest]
    public IEnumerator NeedsPanelAnnouncesThatAllGuestsArrived()
    {
        Component panel = View("NeedsPanel");
        var header = (TMP_Text)Field(panel, "headerText");

        runner.StartNextWave();
        yield return null;
        yield return null;
        Assert.IsFalse(runner.AllGuestsArrived);
        Assert.AreEqual("WAVE 1 IN PROGRESS", header.text);

        for (int step = 0; step < MaxStepsPerWave && !runner.AllGuestsArrived; step++)
            cycle.UpdateStep();
        Assert.IsTrue(runner.AllGuestsArrived, "The arrival of wave 1 did not end.");
        Assume.That(runner.CurrentState, Is.EqualTo(GameState.WaveInProgress));

        // The panel redraws on the runner's real tick.
        float limit = Time.realtimeSinceStartup + 3f;
        while (header.text != "WAVE 1: ALL GUESTS ARRIVED" && Time.realtimeSinceStartup < limit)
            yield return null;
        Assert.AreEqual("WAVE 1: ALL GUESTS ARRIVED", header.text);
    }

    // Item 8: the Speed Up button catches taps a little around itself (raycast padding),
    // but not as far as the next row.
    [UnityTest]
    public IEnumerator SpeedUpButtonHasALargerTapArea()
    {
        PlayWave();
        yield return null;
        // Claim through S4, so S4 and its dimmed background are hidden as in the game.
        ((Button)Field(View("WaveCompleteScreenView"), "claimButton")).onClick.Invoke();
        Assert.IsFalse(runner.HasUnclaimedWaveRewards);
        yield return null;
        runner.StartNextWave();
        for (int step = 0; step < MaxStepsPerWave && runner.CurrentState == GameState.WaveInProgress &&
             runner.GetNeedsPanelData().Rows.Single(r => r.Need == NeedType.Drinks).Status != NeedRowStatus.Bottleneck; step++)
            cycle.UpdateStep();
        Assert.AreEqual(NeedRowStatus.Bottleneck, runner.GetNeedsPanelData().Rows.Single(r => r.Need == NeedType.Drinks).Status);
        runner.PauseSimulation();

        Component panel = View("NeedsPanel");
        panel.GetType().GetMethod("Render", Members).Invoke(panel, null);
        yield return null;

        Component drinks = ((IEnumerable)Field(panel, "slots")).Cast<Component>()
            .Single(s => s != null && s.gameObject.activeInHierarchy && (NeedType)Field(s, "need") == NeedType.Drinks);
        var button = (Button)Field(drinks, "speedUpButton");
        Assert.IsTrue(button.gameObject.activeInHierarchy, "Speed Up is not offered in BOTTLENECK.");
        var rect = (RectTransform)button.transform;
        Rect r = rect.rect;

        Assert.AreSame(button.gameObject, HitAt(rect, r.center), "A tap on Speed Up misses it.");
        Assert.AreSame(button.gameObject, HitAt(rect, new Vector2(r.center.x, r.yMax + 15f)), "A tap just above Speed Up misses it.");
        Assert.AreSame(button.gameObject, HitAt(rect, new Vector2(r.xMin - 5f, r.center.y)), "A tap just left of Speed Up misses it.");
        Assert.AreSame(button.gameObject, HitAt(rect, new Vector2(r.center.x, r.yMin - 5f)), "A tap just below Speed Up misses it.");
        Assert.AreNotSame(button.gameObject, HitAt(rect, new Vector2(r.center.x, r.yMin - 12f)), "Speed Up reaches below its row.");
        Assert.AreNotSame(button.gameObject, HitAt(rect, new Vector2(r.center.x, r.yMax + 26f)), "Speed Up covers the counter.");
    }

    private static GameObject HitAt(RectTransform rect, Vector2 localPoint)
    {
        Canvas canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(localPoint));
        var results = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
        var data = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { position = screen };
        UnityEngine.EventSystems.EventSystem.current.RaycastAll(data, results);
        return results.Count > 0 ? results[0].gameObject : null;
    }

    private void PlayWave()
    {
        runner.StartNextWave();
        Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState, "The wave did not start.");
        for (int step = 0; step < MaxStepsPerWave && runner.CurrentState == GameState.WaveInProgress; step++)
            cycle.UpdateStep();
        Assert.AreNotEqual(GameState.WaveInProgress, runner.CurrentState, "The wave did not end.");
    }

    private Component View(string typeName, Func<Component, bool> filter = null) =>
        roots.SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
            .Single(c => c.GetType().Name == typeName && (filter == null || filter(c)));

    private static object Field(object target, string name) =>
        target.GetType().GetField(name, Members).GetValue(target);

    private static object Prop(object target, string name) =>
        target.GetType().GetProperty(name, Members).GetValue(target);
}
