using ResortEmpire;
using TMPro;
using UnityEngine;

// FR-27: number of seats shown next to a building on the map.
// Updates right after an upgrade or purchase (SimulationRunner.BuildingCapacityChanged).
// A locked building has no seats, so `content` stays hidden until it is purchased.
// This component sits on an always active object; only `content` is shown or hidden,
// so the label keeps listening to the runner while hidden.
public class BuildingSeatsLabel : MonoBehaviour
{
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private string buildingId;
    [SerializeField] private GameObject content;

    // TMP_Text covers both TextMeshPro (world space) and TextMeshProUGUI (canvas).
    [SerializeField] private TMP_Text seatsText;

    // NFR-06: texts in English. {0} = number of seats.
    [SerializeField] private string format = "{0}";

    private void OnEnable()
    {
        if (runner == null)
        {
            Debug.LogError($"BuildingSeatsLabel ({buildingId}) nemá priradený SimulationRunner.", this);
            return;
        }

        runner.BuildingCapacityChanged += OnBuildingCapacityChanged;
        Refresh();
    }

    private void Start()
    {
        // OnEnable can run before SimulationRunner.Awake() creates the simulation.
        Refresh();
    }

    private void OnDisable()
    {
        if (runner != null)
            runner.BuildingCapacityChanged -= OnBuildingCapacityChanged;
    }

    private void OnBuildingCapacityChanged(string changedBuildingId, int capacity)
    {
        if (changedBuildingId == buildingId)
            Show(capacity);
    }

    private void Refresh()
    {
        if (runner == null)
            return;

        if (runner.TryGetBuildingSeats(buildingId, out _, out int capacity))
            Show(capacity);
        else
            Hide();
    }

    private void Show(int capacity)
    {
        if (seatsText != null)
            seatsText.text = string.Format(format, capacity);

        if (content != null)
            content.SetActive(true);
    }

    private void Hide()
    {
        if (content != null)
            content.SetActive(false);
    }

    [ContextMenu("Test: vylepšiť budovu")]
    private void TestUpgrade()
    {
        if (runner == null)
            return;

        if (!runner.TryIncreaseBuildingCapacity(buildingId))
            Debug.Log($"Budovu {buildingId} sa nepodarilo vylepšiť (max level, beží vlna alebo je zamknutá).", this);
    }

    // Len simulačná časť kúpy (bez ceny); UI kúpy rieši SCRUM-160.
    // Kúpa vyžaduje sprístupnenú oblasť, preto ju najprv sprístupní (ak ešte nie je).
    [ContextMenu("Test: kúpiť budovu")]
    private void TestPurchase()
    {
        if (runner == null)
            return;

        runner.UnlockAreaDebug(buildingId);
        if (!runner.TryAddPurchasedBuilding(buildingId))
            Debug.Log($"Budovu {buildingId} sa nepodarilo kúpiť (už je kúpená, beží vlna alebo oblasť nie je dostupná).", this);
    }
}
