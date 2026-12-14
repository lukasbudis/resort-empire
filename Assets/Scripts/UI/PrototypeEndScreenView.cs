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

    // Hra načítaná po 8. vlne s už vyzdvihnutou odmenou: tok po vlne sa neopakuje,
    // preto sa koncová obrazovka ukáže hneď (SCRUM-181).
    private void Start()
    {
        if (runner != null &&
            runner.CurrentState == GameState.AllWavesCompleted &&
            !runner.HasUnclaimedWaveRewards &&
            content != null)
        {
            content.SetActive(true);
        }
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

        RestartFromZero();
    }

    // Nová hra od 1. vlny: zmaže uloženú hru, vynuluje statický stav a načíta scénu znova.
    // Volá ju New Game na konci hry a klávesová skratka dema (DemoControls).
    public static void RestartFromZero()
    {
        // Zmaže uloženú hru a vynuluje statický stav ešte pred načítaním scény (SCRUM-181).
        GameSaveStore.ResetForNewGame();

        int sceneIndex = SceneManager.GetActiveScene().buildIndex;

#if UNITY_EDITOR
        // V Editore môže scéna bežať aj mimo Build Settings (napríklad pri testoch).
        if (sceneIndex < 0)
        {
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                SceneManager.GetActiveScene().path, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif

        if (sceneIndex < 0)
        {
            Debug.LogError("Aktuálna scéna nie je zahrnutá v Build Settings.");
            return;
        }

        SceneManager.LoadScene(sceneIndex);
    }
}