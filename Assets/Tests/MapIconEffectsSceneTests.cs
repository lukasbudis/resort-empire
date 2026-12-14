using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ResortEmpire;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

// SCRUM-192 on the real IslandScene: buildings, construction sites, Workers and the marker of
// a missing Worker have a black outline, and a tap makes the building and what stands at it
// punch for a moment. The components are in Assembly-CSharp, which the Tests assembly cannot
// reference, so they are read by type name and reflection.
public class MapIconEffectsSceneTests
{
    private const string ScenePath = "Assets/Scenes/IslandScene.unity";
    private const string OutlineName = "Outline";

    private SimulationRunner runner;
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
        yield return null;
        runner = Object.FindObjectsByType<SimulationRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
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

    [UnityTest]
    public IEnumerator BuildingsWorkersAndMarkersHaveABlackOutlineAndScreensDoNot()
    {
        List<SpriteRenderer> buildings = WithComponent("BuildingTapTarget");
        List<SpriteRenderer> workers = WithComponent("WorkerActor");
        List<SpriteRenderer> markers = Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(renderer => renderer.name != OutlineName && HasParentNamed(renderer.transform, "WorkerMissing"))
            .ToList();
        Assert.AreEqual(5, buildings.Count, "Reception, Restaurant, Beach Bar, Pool and Bungalows.");
        Assert.GreaterOrEqual(workers.Count, 4);
        Assert.GreaterOrEqual(markers.Count, 5);

        // Objects that are hidden now (the Worker of an area that is not bought) get their
        // outline when they are shown, so only the visible ones are checked here.
        int outlined = 0;
        foreach (SpriteRenderer source in buildings.Concat(workers).Concat(markers))
        {
            Assert.IsNotNull(Outline(source.gameObject), $"{Path(source.transform)} has no outline.");
            if (!source.gameObject.activeInHierarchy)
                continue;

            AssertOutline(source);
            outlined++;
        }
        Assert.GreaterOrEqual(outlined, 5 + 2 + 2, "Five buildings, two Workers and one marker of two parts.");

        // Screens and menus are left as they are.
        foreach (MonoBehaviour outline in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                     .Where(component => component.GetType().Name == "SpriteOutline"))
        {
            Assert.IsNull(outline.GetComponentInParent<Canvas>(true), $"{Path(outline.transform)} is on a screen.");
        }

        yield return null;
    }

    [UnityTest]
    public IEnumerator OutlineFollowsTheSpriteAndTheWorkerOfABoughtArea()
    {
        SpriteRenderer pool = WithComponent("BuildingTapTarget").Single(renderer => renderer.name == "Pool");
        Sprite lockedSprite = pool.sprite;
        AssertOutline(pool);

        Assert.IsTrue(runner.UnlockAreaDebug("Pool"));
        ResourceValues.addCoins(UtilConfig.getBuildingUnlockCost("Pool"));
        Assert.IsTrue(runner.TryBuyArea("Pool"));
        yield return null;
        yield return null;

        Assert.AreNotSame(lockedSprite, pool.sprite, "The bought Pool still shows the construction site.");
        AssertOutline(pool);

        // The Worker that came with the Pool was hidden until now.
        string workerId = runner.GetWorkerId("Pool");
        SpriteRenderer worker = WithComponent("WorkerActor").Single(renderer =>
            renderer.gameObject.activeInHierarchy && HasParentNamed(renderer.transform, "PoolSlot"));
        Assert.IsNotNull(workerId);
        AssertOutline(worker);
    }

    [UnityTest]
    public IEnumerator TapMakesTheBuildingAndItsWorkerPunchAndReturn()
    {
        GameObject reception = WithComponent("BuildingTapTarget").Single(renderer => renderer.name == "Reception").gameObject;
        Transform slot = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(transform => transform.name == "ReceptionSlot");
        MonoBehaviour punch = reception.GetComponents<MonoBehaviour>().Single(component => component.GetType().Name == "TapPunch");
        Vector3 buildingScale = reception.transform.localScale;
        Vector3 slotScale = slot.localScale;

        Assert.IsTrue(ExecuteEvents.Execute(reception, new PointerEventData(EventSystem.current), ExecuteEvents.pointerDownHandler),
            "Nothing on the building takes the tap.");

        float largest = 1f;
        float largestSlot = 1f;
        float limit = Time.realtimeSinceStartup + 3f;
        while (IsPlaying(punch) && Time.realtimeSinceStartup < limit)
        {
            largest = Mathf.Max(largest, reception.transform.localScale.x / buildingScale.x);
            largestSlot = Mathf.Max(largestSlot, slot.localScale.x / slotScale.x);
            yield return null;
        }

        Assert.IsFalse(IsPlaying(punch), "The punch did not end.");
        Assert.Greater(largest, 1.03f, "The building did not move on the tap.");
        Assert.Greater(largestSlot, 1.03f, "The Worker at the building did not move with it.");
        Assert.AreEqual(buildingScale, reception.transform.localScale, "The building did not return to its size.");
        Assert.AreEqual(slotScale, slot.localScale);

        // Taps in a quick row do not add up.
        for (int tap = 0; tap < 3; tap++)
        {
            ExecuteEvents.Execute(reception, new PointerEventData(EventSystem.current), ExecuteEvents.pointerDownHandler);
            yield return null;
            yield return null;
        }
        limit = Time.realtimeSinceStartup + 3f;
        while (IsPlaying(punch) && Time.realtimeSinceStartup < limit)
            yield return null;

        Assert.AreEqual(buildingScale, reception.transform.localScale, "Quick taps changed the size of the building.");
        Assert.AreEqual(slotScale, slot.localScale);
    }

    private static void AssertOutline(SpriteRenderer source)
    {
        List<SpriteRenderer> copies = source.transform.Cast<Transform>()
            .Where(child => child.name == OutlineName)
            .Select(child => child.GetComponent<SpriteRenderer>())
            .ToList();
        Assert.AreEqual(8, copies.Count, $"{Path(source.transform)} should have eight outline copies.");

        foreach (SpriteRenderer copy in copies)
        {
            Assert.AreSame(source.sprite, copy.sprite, $"{Path(source.transform)}: the outline shows another sprite.");
            Assert.AreEqual(new Color(0f, 0f, 0f, source.color.a), copy.color, $"{Path(source.transform)}: the outline is not black.");
            Assert.AreEqual(source.sortingLayerID, copy.sortingLayerID);
            Assert.AreEqual(source.sortingOrder - 1, copy.sortingOrder, $"{Path(source.transform)}: the outline is not under the sprite.");
            Assert.AreEqual(source.enabled, copy.enabled);
            Assert.Greater(copy.transform.localPosition.magnitude, 0f, $"{Path(source.transform)}: the outline is not shifted.");
        }
    }

    private static List<SpriteRenderer> WithComponent(string typeName) =>
        Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(component => component.GetType().Name == typeName)
            .Select(component => component.GetComponent<SpriteRenderer>())
            .Where(renderer => renderer != null)
            .ToList();

    private static MonoBehaviour Outline(GameObject target) =>
        target.GetComponents<MonoBehaviour>().SingleOrDefault(component => component.GetType().Name == "SpriteOutline");

    private static bool IsPlaying(MonoBehaviour punch) =>
        (bool)punch.GetType().GetProperty("IsPlaying").GetValue(punch);

    private static bool HasParentNamed(Transform transform, string parentName)
    {
        for (Transform parent = transform.parent; parent != null; parent = parent.parent)
        {
            if (parent.name == parentName)
                return true;
        }
        return false;
    }

    private static string Path(Transform transform) =>
        transform.parent == null ? transform.name : Path(transform.parent) + "/" + transform.name;
}
