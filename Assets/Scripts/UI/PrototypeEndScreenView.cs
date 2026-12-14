using ResortEmpire;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class PrototypeEndScreenView : MonoBehaviour
{
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private ScreenFlowController screenFlow;
    [SerializeField] private GameObject content;
    [SerializeField] private Button newGameButton;

    private void Awake()
    {
        if (content != null)
            content.SetActive(false);
    }

    private void OnEnable()
    {
        if (screenFlow != null)
            screenFlow.PostWaveFlowFinished += ShowIfGameEnded;

        if (newGameButton != null)
            newGameButton.onClick.AddListener(StartNewGame);
    }

    private void OnDisable()
    {
        if (screenFlow != null)
            screenFlow.PostWaveFlowFinished -= ShowIfGameEnded;

        if (newGameButton != null)
            newGameButton.onClick.RemoveListener(StartNewGame);
    }

    private void ShowIfGameEnded()
    {
        if (runner == null)
        {
            Debug.LogError("PrototypeEndScreenView nemá priradený SimulationRunner.", this);
            return;
        }

        if (runner.CurrentState != GameState.AllWavesCompleted)
            return;

        if (content != null)
            content.SetActive(true);
    }

    private void StartNewGame()
    {
        if (runner == null || runner.CurrentState != GameState.AllWavesCompleted)
            return;

        int sceneIndex = SceneManager.GetActiveScene().buildIndex;

        if (sceneIndex < 0)
        {
            Debug.LogError("Aktuálna scéna nie je zahrnutá v Build Settings.", this);
            return;
        }

        ContextualHintsController.ResetForNewGame();
        SceneManager.LoadScene(sceneIndex);
    }
}