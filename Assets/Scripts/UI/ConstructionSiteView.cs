using System;
using ResortEmpire;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

[RequireComponent(typeof(Collider2D))]
public class ConstructionSiteView : MonoBehaviour, IPointerClickHandler
{
    [Header("Identification")]
    [SerializeField] private string buildingId;
    [SerializeField] private SimulationRunner runner;

    [Header("S9 Trigger")]
    [SerializeField] private GameObject s9ScreenObject;
    [SerializeField] private UnityEvent<string> onSiteTapped;

    [Header("Sprites (Assets/Art/Buildings)")]
    [SerializeField] private Sprite lockedSiteSprite;
    [SerializeField] private Sprite unlockedSiteSprite;
    [SerializeField] private Sprite builtBuildingSprite;

    [Header("Purchased State")]
    [SerializeField] private GameObject workerSlotRoot;

    public event Action<string> SiteTapped;

    private SpriteRenderer buildingRenderer;
    private BuildingTapTarget buildingTapTarget;

    private void Awake()
    {
        buildingRenderer = GetComponent<SpriteRenderer>();
        buildingTapTarget = GetComponent<BuildingTapTarget>();
    }

    private void OnEnable()
    {
        if (runner != null)
        {
            runner.AreaUnlocked += OnAreaStateChanged;
            runner.BuildingPurchased += OnAreaStateChanged;
        }
        RefreshVisuals();
    }

    private void OnDisable()
    {
        if (runner != null)
        {
            runner.AreaUnlocked -= OnAreaStateChanged;
            runner.BuildingPurchased -= OnAreaStateChanged;
        }
    }

    private void Start()
    {
        RefreshVisuals();
    }

    private void OnAreaStateChanged(string changedBuildingId)
    {
        if (changedBuildingId == buildingId)
        {
            RefreshVisuals();
        }
    }

    public void RefreshVisuals()
    {
        AreaState state = runner != null ? runner.GetAreaState(buildingId) : AreaState.Locked;

        bool isPurchased = state == AreaState.Purchased;
        bool isUnlocked = state == AreaState.Unlocked;

        if (buildingRenderer != null)
        {
            if (isPurchased)
                buildingRenderer.sprite = builtBuildingSprite;
            else if (isUnlocked)
                buildingRenderer.sprite = unlockedSiteSprite;
            else
                buildingRenderer.sprite = lockedSiteSprite;
        }

        if (buildingTapTarget != null)
        {
            buildingTapTarget.enabled = isPurchased;
        }

        if (workerSlotRoot != null)
        {
            workerSlotRoot.SetActive(isPurchased);
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (runner == null || runner.CurrentState != GameState.AwaitingWave)
            return;

        if (runner.GetAreaState(buildingId) != AreaState.Unlocked)
            return;

        runner.OpenAreaOffer(buildingId);

        if (s9ScreenObject != null)
        {
            s9ScreenObject.SetActive(true);
        }

        SiteTapped?.Invoke(buildingId);
        onSiteTapped?.Invoke(buildingId);
    }
}