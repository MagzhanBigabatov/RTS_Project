using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Tools → RTS → Create Game Over Panel.
// Создаёт в открытой сцене обычный Canvas с окном конца игры (затемнение, надпись, кнопка «В меню»)
// и подключает к нему GameOverPanel. Сам открывает BattleScene, сохраняет её и убирает окно из других сцен.
public static class GameOverPanelSetup
{
    private const string BattleScenePath = "Assets/Scenes/BattleScene.unity";

    [MenuItem("Tools/RTS/Create Game Over Panel")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Сначала остановите игру (Play Mode).");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // Окно должно лежать именно в BattleScene: открываем её, если сейчас открыта другая сцена.
        Scene battle = EditorSceneManager.OpenScene(BattleScenePath, OpenSceneMode.Single);

        // Убираем окна, случайно сохранённые в других сценах (например, в MainMenu).
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path == BattleScenePath) continue;
            Scene other = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            bool removed = false;
            foreach (GameObject root in other.GetRootGameObjects())
            {
                if (root.GetComponentInChildren<GameOverPanel>(true) != null)
                {
                    Object.DestroyImmediate(root);
                    removed = true;
                }
            }
            if (removed)
            {
                EditorSceneManager.SaveScene(other);
                Debug.Log($"Убрал лишнее окно конца игры из {path}.");
            }
            EditorSceneManager.CloseScene(other, true);
        }

        foreach (GameObject root in battle.GetRootGameObjects())
        {
            GameOverPanel existing = root.GetComponentInChildren<GameOverPanel>(true);
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("GameOverPanel уже есть в BattleScene.", existing);
                return;
            }
        }

        // Canvas поверх всего HUD.
        var canvasGo = new GameObject("GameOverCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(canvasGo, "Create Game Over Panel");
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        // Затемнение на весь экран (блокирует клики по карте).
        GameObject panel = CreateUI("Panel", canvasGo.transform);
        Stretch(panel.GetComponent<RectTransform>());
        panel.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);

        // Рамка по центру.
        GameObject frame = CreateUI("Frame", panel.transform);
        var frameRt = frame.GetComponent<RectTransform>();
        frameRt.sizeDelta = new Vector2(640, 320);
        frame.AddComponent<Image>().color = new Color(0.06f, 0.09f, 0.07f, 0.95f);
        var outline = frame.AddComponent<Outline>();
        outline.effectColor = new Color(0.2f, 0.9f, 0.35f, 0.8f);
        outline.effectDistance = new Vector2(3, -3);

        TMP_Text title = CreateText("Title", frame.transform, "ПОБЕДА", 72, new Vector2(0, 70), new Vector2(600, 100));
        title.fontStyle = FontStyles.Bold;
        TMP_Text subtitle = CreateText("Subtitle", frame.transform, "Победитель: Player1", 28, new Vector2(0, -5), new Vector2(600, 50));
        subtitle.color = new Color(0.8f, 0.85f, 0.8f);

        // Кнопка «В меню».
        GameObject buttonGo = CreateUI("MenuButton", frame.transform);
        var buttonRt = buttonGo.GetComponent<RectTransform>();
        buttonRt.anchoredPosition = new Vector2(0, -95);
        buttonRt.sizeDelta = new Vector2(260, 64);
        var buttonImage = buttonGo.AddComponent<Image>();
        buttonImage.color = new Color(0.12f, 0.35f, 0.18f, 1f);
        var button = buttonGo.AddComponent<Button>();
        button.targetGraphic = buttonImage;
        TMP_Text buttonText = CreateText("Text", buttonGo.transform, "В МЕНЮ", 30, Vector2.zero, Vector2.zero);
        Stretch(buttonText.rectTransform);

        // Скрипт и ссылки.
        var gop = canvasGo.AddComponent<GameOverPanel>();
        var so = new SerializedObject(gop);
        so.FindProperty("panel").objectReferenceValue = panel;
        so.FindProperty("titleText").objectReferenceValue = title;
        so.FindProperty("subtitleText").objectReferenceValue = subtitle;
        so.FindProperty("menuButton").objectReferenceValue = button;
        so.ApplyModifiedPropertiesWithoutUndo();

        panel.SetActive(false);

        if (Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            Undo.RegisterCreatedObjectUndo(es, "Create EventSystem");
        }

        Selection.activeGameObject = canvasGo;
        EditorSceneManager.MarkSceneDirty(battle);
        EditorSceneManager.SaveScene(battle);
        Debug.Log("GameOverCanvas создан и сохранён в BattleScene. Окно (Panel) выключено до конца игры.", canvasGo);
    }

    private static GameObject CreateUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return go;
    }

    private static TMP_Text CreateText(string name, Transform parent, string text, float size, Vector2 pos, Vector2 sizeDelta)
    {
        GameObject go = CreateUI(name, parent);
        var rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
