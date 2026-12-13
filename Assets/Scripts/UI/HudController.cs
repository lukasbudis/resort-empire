using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ResortEmpire;

public class HudController : MonoBehaviour
{
    public GameObject coinsText;
    public GameObject energyText;
    public GameObject resortValueText;
    public GameObject fastModeButton;
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private WorkerPlacement workerPlacement;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        MainConfig config = UtilConfig.getConfig();
        if (config == null || config.resourceConfig == null)
        {
            Debug.LogError("Konfigurácia nebola načítaná; HUD ani worker-i nebudú inicializovaní.");
            return;
        }

         if (workerPlacement == null)
        {
            Debug.LogError("WorkerPlacement nie je priradený v Inspectore.");
            return;
        }
        // SimulationRunner.Awake už obnovil uloženú hru (SCRUM-181): fast mode aj rozmiestnenie
        // Worker-ov sa berú z neho, nie z počiatočnej konfigurácie.
        SetFastMode(UtilConfig.getFastMode());
    workerPlacement.Apply(config);
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    private void OnEnable()
    {
        ResourceValues.OnCoinsChanged += UpdateCoinsDisplay;
        ResourceValues.OnResortValueChanged += UpdateResortValueDisplay;
        ResourceValues.OnEnergyChanged += UpdateEnergyDisplay;
        UpdateCoinsDisplay(ResourceValues.getCoins());
        UpdateResortValueDisplay(ResourceValues.getResortValue());
        UpdateEnergyDisplay(ResourceValues.getEnergy());
    }

    private void OnDisable()
    {
        ResourceValues.OnCoinsChanged -= UpdateCoinsDisplay;
        ResourceValues.OnResortValueChanged -= UpdateResortValueDisplay;
        ResourceValues.OnEnergyChanged -= UpdateEnergyDisplay;
    }

    public void FastModeButtonOnClick()
    {
        if (runner.CurrentState == GameState.AwaitingWave)
        {
            bool fastMode = UtilConfig.getFastMode();
            SetFastMode(!fastMode);    
        }
    }

    private void SetFastMode(bool mode)
    {
        UtilConfig.setFastMode(mode);
        runner.UpdateFastMode();
        if (mode)
        {
            Debug.Log("Fast mode ON.");
            fastModeButton.GetComponentInChildren<TMP_Text>().SetText("ON");
            var color = fastModeButton.GetComponent<Button>().colors;
            color.normalColor = Color.green;
            color.pressedColor = Color.green;
            color.selectedColor = Color.green;
            fastModeButton.GetComponent<Button>().colors = color;
        } else
        {
            Debug.Log("Fast mode OFF.");
            fastModeButton.GetComponentInChildren<TMP_Text>().SetText("OFF");
            var color = fastModeButton.GetComponent<Button>().colors;
            color.normalColor = Color.red;
            color.pressedColor = Color.red;
            color.selectedColor = Color.red;
            fastModeButton.GetComponent<Button>().colors = color;
        }    
    }

    private void UpdateCoinsDisplay(int newCoinsAmount)
    {
        coinsText.GetComponent<TMP_Text>().SetText(newCoinsAmount.ToString());
    }
    private void UpdateEnergyDisplay(int newEnergy)
    {
        if (energyText != null)
        {
            energyText.GetComponent<TMP_Text>().SetText(newEnergy.ToString());
        }
    }
    private void UpdateResortValueDisplay(int newResortValue)
    {
        if (resortValueText != null)
        {
            resortValueText.GetComponent<TMP_Text>().SetText(newResortValue.ToString());
        }
    }
}
