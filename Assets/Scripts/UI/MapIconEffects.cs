using UnityEngine;
using UnityEngine.SceneManagement;

// Obrys a odozva na ťuknutie pre objekty na mape (SCRUM-192). Pripája ich za behu po
// načítaní scény (aj po New Game, ktorá scénu načíta znova), takže scéna ani prefaby sa
// nemenia:
// - budovy a staveniská (BuildingTapTarget): obrys a odozva na ťuknutie,
// - Worker-i (WorkerActor) a značka chýbajúceho Worker-a: obrys; pohnú sa spolu s budovou,
//   pri ktorej stoja, lebo ich miesto sa volá ako budova s príponou „Slot“.
// Obrazoviek a menu (Canvas) sa to netýka.
public static class MapIconEffects
{
    // Názov objektu so značkou chýbajúceho Worker-a v prefabe WorkerSlots.
    public const string MissingWorkerMarkerName = "WorkerMissing";
    public const string SlotSuffix = "Slot";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply(scene);

    public static void Apply(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return;

        GameObject[] roots = scene.GetRootGameObjects();

        foreach (GameObject root in roots)
        {
            foreach (BuildingTapTarget building in root.GetComponentsInChildren<BuildingTapTarget>(true))
            {
                AddOutline(building.gameObject);

                TapPunch punch = building.GetComponent<TapPunch>();
                if (punch == null)
                    punch = building.gameObject.AddComponent<TapPunch>();
                punch.SetCompanion(FindInScene(roots, building.name + SlotSuffix));
            }

            foreach (WorkerActor worker in root.GetComponentsInChildren<WorkerActor>(true))
                AddOutline(worker.gameObject);

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name != MissingWorkerMarkerName)
                    continue;

                foreach (SpriteRenderer part in child.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    // Kópie obrysu sú tiež SpriteRenderer-y pod značkou; tie obrys nedostanú.
                    if (part.name != SpriteOutline.CopyName)
                        AddOutline(part.gameObject);
                }
            }
        }
    }

    private static void AddOutline(GameObject target)
    {
        if (target.GetComponent<SpriteRenderer>() != null && target.GetComponent<SpriteOutline>() == null)
            target.AddComponent<SpriteOutline>();
    }

    private static Transform FindInScene(GameObject[] roots, string objectName)
    {
        foreach (GameObject root in roots)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == objectName)
                    return child;
            }
        }

        return null;
    }
}
