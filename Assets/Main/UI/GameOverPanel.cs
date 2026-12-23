using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Окно конца игры: «Победа» / «Поражение» и кнопка «В меню».
// UI лежит в сцене (Canvas → GameOverPanel). Создать его: Tools → RTS → Create Game Over Panel.
// Скрипт только включает окно, когда BattleManager объявляет конец игры, и пишет текст.
public class GameOverPanel : MonoBehaviour
{
    [Tooltip("Корневой объект окна (выключен до конца игры).")]
    [SerializeField] private GameObject panel;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private Button menuButton;
    [SerializeField] private string menuSceneName = "MainMenu";

    [SerializeField] private Color victoryColor = new Color(0.35f, 1f, 0.45f);
    [SerializeField] private Color defeatColor = new Color(1f, 0.35f, 0.3f);

    private void Awake()
    {
        if (panel != null) panel.SetActive(false);
        if (menuButton != null) menuButton.onClick.AddListener(GoToMenu);
    }

    private void OnEnable() => BattleManager.GameOver += Show;
    private void OnDisable() => BattleManager.GameOver -= Show;

    private void Show(int winnerId)
    {
        BattleManager bm = BattleManager.Instance;
        int local = bm != null ? bm.LocalPlayerId : 0;
        bool victory = winnerId == local;

        if (titleText != null)
        {
            titleText.text = winnerId < 0 ? "НИЧЬЯ" : victory ? "ПОБЕДА" : "ПОРАЖЕНИЕ";
            titleText.color = victory ? victoryColor : defeatColor;
        }

        if (subtitleText != null)
        {
            subtitleText.text = winnerId < 0 || bm == null
                ? "Ключевых зданий не осталось ни у кого."
                : $"Победитель: {bm.GetPlayerName(winnerId)}";
        }

        if (panel != null) panel.SetActive(true);
    }

    private void GoToMenu()
    {
        Time.timeScale = 1f;
        RTSNetManager.Instance?.LeaveSession();
        SceneManager.LoadScene(menuSceneName);
    }
}
