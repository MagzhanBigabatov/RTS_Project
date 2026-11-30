using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Главное меню проекта RTS-GAME в стиле Некронов (Dawn of War).
// Запускает BattleScene (карта Fata Morgana 1v1), показывает брифинг карты,
// памятку управления и базовые настройки графики/звука.
public class MainMenuController : MonoBehaviour
{
    [Header("Сцены")]
    [SerializeField] private string battleSceneName = "BattleScene";

    [Header("Шрифт (если пусто — берётся стандартный TMP)")]
    [SerializeField] private TMP_FontAsset fontAsset;

    private Sprite spBg;
    private Sprite spEmblem;
    private Sprite spBtnNormal;
    private Sprite spBtnHover;
    private Sprite spPanelBg;
    private Sprite spMinimap;
    private Sprite spEmber;

    private RectTransform bgRect;
    private Image fadeOverlay;
    private TMP_Text loadingText;
    private bool isLoading;

    private GameObject panelSkirmish;
    private GameObject panelControls;
    private GameObject panelSettings;

    private TMP_Text volumeLabel;
    private TMP_Text qualityLabel;
    private TMP_Text fullscreenLabel;

    private readonly List<EmberParticle> embers = new();

    private static readonly Color ColNecronGreen = new Color(0.20f, 0.96f, 0.48f, 1f);
    private static readonly Color ColTextMain = new Color(0.90f, 0.98f, 0.92f, 1f);
    private static readonly Color ColTextMuted = new Color(0.58f, 0.76f, 0.64f, 1f);

    private class EmberParticle
    {
        public RectTransform rt;
        public Image img;
        public float speedY;
        public float driftAmp;
        public float driftFreq;
        public float phase;
        public float baseX;
        public float alpha;
    }

    private void Awake()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (fontAsset == null)
        {
            fontAsset = TMP_Settings.defaultFontAsset;
        }

        LoadSprites();
        BuildMenuUI();
        StartCoroutine(FadeFromBlack());
    }

    private void LoadSprites()
    {
        spBg = Resources.Load<Sprite>("MainMenu/menu_bg");
        spEmblem = Resources.Load<Sprite>("MainMenu/necron_emblem");
        spBtnNormal = Resources.Load<Sprite>("MainMenu/menu_btn_bg");
        spBtnHover = Resources.Load<Sprite>("MainMenu/menu_btn_hover");
        spPanelBg = Resources.Load<Sprite>("NecronHUD/necron_panel_bg");
        spMinimap = Resources.Load<Sprite>("FataMorgana/FataMorgana_Minimap");
        spEmber = Resources.Load<Sprite>("GaussVFX/gauss_flash");
    }

    private void BuildMenuUI()
    {
        GameObject canvasGo = new GameObject("MainMenuCanvas");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGo.AddComponent<GraphicRaycaster>();

        // 1) Полноэкранный фон с Некронами
        Image bgImg = CreateImage("Background", canvasGo.transform, spBg, Color.white);
        bgRect = bgImg.rectTransform;
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = new Vector2(-40f, -24f);
        bgRect.offsetMax = new Vector2(40f, 24f);
        bgImg.preserveAspect = false;

        // 2) Плавающие зелёные искры энергии Некронов
        BuildEmbers(canvasGo.transform);

        // 3) Левая колонка: логотип, заголовок и основные кнопки
        BuildLeftColumn(canvasGo.transform);

        // 4) Правые информационные карточки (Карта 1v1, Управление, Настройки)
        panelSkirmish = BuildSkirmishPanel(canvasGo.transform);
        panelControls = BuildControlsPanel(canvasGo.transform);
        panelSettings = BuildSettingsPanel(canvasGo.transform);

        // По умолчанию показываем краткую карточку карты Fata Morgana
        ShowSubPanel(panelSkirmish);

        // 5) Нижняя строка проекта
        TMP_Text footer = CreateText(
            "Footer",
            canvasGo.transform,
            "RTS-GAME  ·  FATA MORGANA 1v1 (DoW DE)  ·  UNITY 6 URP",
            15,
            FontStyles.Normal,
            new Color(0.55f, 0.72f, 0.60f, 0.80f),
            TextAlignmentOptions.Left);
        footer.rectTransform.anchorMin = new Vector2(0f, 0f);
        footer.rectTransform.anchorMax = new Vector2(0f, 0f);
        footer.rectTransform.pivot = new Vector2(0f, 0f);
        footer.rectTransform.anchoredPosition = new Vector2(88f, 28f);
        footer.rectTransform.sizeDelta = new Vector2(700f, 28f);

        // 6) Затемнение переходов (fade in / fade out)
        fadeOverlay = CreateImage("FadeOverlay", canvasGo.transform, null, Color.black);
        StretchFill(fadeOverlay.rectTransform, 0f, 0f);
        fadeOverlay.raycastTarget = false;

        loadingText = CreateText("LoadingText", fadeOverlay.transform, "ЗАГРУЗКА КАРТЫ FATA MORGANA...", 26, FontStyles.Bold, ColNecronGreen, TextAlignmentOptions.Center);
        StretchFill(loadingText.rectTransform, 0f, 0f);
        loadingText.gameObject.SetActive(false);
    }

    private void BuildEmbers(Transform root)
    {
        GameObject layer = new GameObject("EmbersLayer", typeof(RectTransform));
        RectTransform lrt = layer.GetComponent<RectTransform>();
        lrt.SetParent(root, false);
        StretchFill(lrt, 0f, 0f);

        for (int i = 0; i < 26; i++)
        {
            float size = Random.Range(10f, 28f);
            float alpha = Random.Range(0.18f, 0.52f);
            Image img = CreateImage($"Ember_{i}", lrt, spEmber, new Color(0.24f, 1f, 0.50f, alpha));
            img.raycastTarget = false;

            RectTransform rt = img.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);

            float bx = Random.Range(-940f, 940f);
            float by = Random.Range(-560f, 560f);
            rt.anchoredPosition = new Vector2(bx, by);

            embers.Add(new EmberParticle
            {
                rt = rt,
                img = img,
                baseX = bx,
                speedY = Random.Range(18f, 52f),
                driftAmp = Random.Range(12f, 42f),
                driftFreq = Random.Range(0.4f, 1.3f),
                phase = Random.Range(0f, Mathf.PI * 2f),
                alpha = alpha,
            });
        }
    }

    private void BuildLeftColumn(Transform root)
    {
        GameObject colGo = new GameObject("LeftMenuColumn", typeof(RectTransform));
        RectTransform col = colGo.GetComponent<RectTransform>();
        col.SetParent(root, false);
        col.anchorMin = new Vector2(0f, 0.5f);
        col.anchorMax = new Vector2(0f, 0.5f);
        col.pivot = new Vector2(0f, 0.5f);
        col.anchoredPosition = new Vector2(88f, 15f);
        col.sizeDelta = new Vector2(540f, 760f);

        // Эмблема Некронов + Заголовок
        Image emblem = CreateImage("NecronEmblem", col, spEmblem, Color.white);
        emblem.rectTransform.anchorMin = new Vector2(0f, 1f);
        emblem.rectTransform.anchorMax = new Vector2(0f, 1f);
        emblem.rectTransform.pivot = new Vector2(0f, 1f);
        emblem.rectTransform.anchoredPosition = new Vector2(0f, 0f);
        emblem.rectTransform.sizeDelta = new Vector2(104f, 104f);

        TMP_Text title = CreateText("GameTitle", col, "RTS-GAME", 64, FontStyles.Bold, ColTextMain, TextAlignmentOptions.Left);
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot = new Vector2(0f, 1f);
        title.rectTransform.anchoredPosition = new Vector2(124f, -4f);
        title.rectTransform.sizeDelta = new Vector2(-124f, 70f);

        TMP_Text sub = CreateText("GameSubtitle", col, "NECRONS  ·  TACTICAL SKIRMISH", 20, FontStyles.Bold, ColNecronGreen, TextAlignmentOptions.Left);
        sub.rectTransform.anchorMin = new Vector2(0f, 1f);
        sub.rectTransform.anchorMax = new Vector2(1f, 1f);
        sub.rectTransform.pivot = new Vector2(0f, 1f);
        sub.rectTransform.anchoredPosition = new Vector2(126f, -72f);
        sub.rectTransform.sizeDelta = new Vector2(-126f, 30f);

        // Светящаяся разделительная полоса
        RectTransform divider = CreateSolidBox("Divider", col, new Color(0.20f, 0.94f, 0.48f, 0.65f));
        divider.anchorMin = new Vector2(0f, 1f);
        divider.anchorMax = new Vector2(0f, 1f);
        divider.pivot = new Vector2(0f, 1f);
        divider.anchoredPosition = new Vector2(0f, -124f);
        divider.sizeDelta = new Vector2(450f, 3f);

        // Кнопки главного меню
        float startY = -172f;
        float stepY = 92f;

        CreateMenuButton(col, "ИГРАТЬ", "Запустить бой 1v1 на Fata Morgana", startY, true, OnPlayClicked);
        CreateMenuButton(col, "КАРТА И РЕЖИМ", "Брифинг карты Fata Morgana", startY - stepY * 1f, false, () => ShowSubPanel(panelSkirmish));
        CreateMenuButton(col, "УПРАВЛЕНИЕ", "Горячие клавиши и фокус цели [A]", startY - stepY * 2f, false, () => ShowSubPanel(panelControls));
        CreateMenuButton(col, "НАСТРОЙКИ", "Звук, экран и качество графики", startY - stepY * 3f, false, () => ShowSubPanel(panelSettings));
        CreateMenuButton(col, "ВЫХОД", "Закрыть игру", startY - stepY * 4f, false, OnQuitClicked);
    }

    private void CreateMenuButton(Transform parent, string label, string hint, float yPos, bool primary, System.Action onClick)
    {
        GameObject go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(0f, yPos);
        rt.sizeDelta = new Vector2(450f, 76f);

        Image bg = go.GetComponent<Image>();
        bg.sprite = primary ? spBtnHover : spBtnNormal;
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;

        Button btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() =>
        {
            RTSAudioManager.PlayUiClick();
            onClick?.Invoke();
        });

        TMP_Text mainTxt = CreateText("Label", rt, label, 25, FontStyles.Bold, primary ? Color.white : ColTextMain, TextAlignmentOptions.Left);
        mainTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        mainTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
        mainTxt.rectTransform.offsetMin = new Vector2(28f, -2f);
        mainTxt.rectTransform.offsetMax = new Vector2(-18f, -6f);
        mainTxt.raycastTarget = false;

        TMP_Text subTxt = CreateText("Hint", rt, hint, 14, FontStyles.Normal, primary ? ColNecronGreen : ColTextMuted, TextAlignmentOptions.Left);
        subTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
        subTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        subTxt.rectTransform.offsetMin = new Vector2(28f, 6f);
        subTxt.rectTransform.offsetMax = new Vector2(-18f, 2f);
        subTxt.raycastTarget = false;

        MenuButtonVisual fx = go.AddComponent<MenuButtonVisual>();
        fx.Init(rt, bg, mainTxt, primary ? spBtnHover : spBtnNormal, spBtnHover, primary);
    }

    // ---------- правые информационные карточки ----------

    private GameObject BuildSkirmishPanel(Transform root)
    {
        RectTransform p = CreateRightCard("SkirmishCard", root, 440f, 540f);

        TMP_Text hdr = CreateText("Header", p, "СХВАТКА 1 НА 1", 22, FontStyles.Bold, ColNecronGreen, TextAlignmentOptions.Left);
        hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        hdr.rectTransform.pivot = new Vector2(0f, 1f);
        hdr.rectTransform.anchoredPosition = new Vector2(24f, -20f);
        hdr.rectTransform.sizeDelta = new Vector2(-48f, 32f);

        // Превью миникарты Fata Morgana
        RectTransform mmBox = CreatePanel("MapPreviewFrame", p, spPanelBg, Color.white);
        mmBox.anchorMin = new Vector2(0.5f, 1f);
        mmBox.anchorMax = new Vector2(0.5f, 1f);
        mmBox.pivot = new Vector2(0.5f, 1f);
        mmBox.anchoredPosition = new Vector2(0f, -62f);
        mmBox.sizeDelta = new Vector2(236f, 236f);

        Image mmImg = CreateImage("MinimapPreview", mmBox, spMinimap, Color.white);
        StretchFill(mmImg.rectTransform, 10f, 10f);

        TMP_Text mapName = CreateText("MapName", p, "FATA MORGANA", 26, FontStyles.Bold, ColTextMain, TextAlignmentOptions.Center);
        mapName.rectTransform.anchorMin = new Vector2(0f, 1f);
        mapName.rectTransform.anchorMax = new Vector2(1f, 1f);
        mapName.rectTransform.pivot = new Vector2(0.5f, 1f);
        mapName.rectTransform.anchoredPosition = new Vector2(0f, -310f);
        mapName.rectTransform.sizeDelta = new Vector2(-36f, 34f);

        TMP_Text desc = CreateText(
            "MapDetails",
            p,
            "Источник: Dawn of War DE (2p_fata_morgana)\n" +
            "Размер: 256 × 256 м  ·  2 стартовых плато\n" +
            "Точки: 8 страт. точек · 2 реликта · 3 центра\n" +
            "Стороны: Player 1 (Necrons) vs Player 2 (Necrons)",
            15,
            FontStyles.Normal,
            ColTextMuted,
            TextAlignmentOptions.Center);
        desc.rectTransform.anchorMin = new Vector2(0f, 1f);
        desc.rectTransform.anchorMax = new Vector2(1f, 1f);
        desc.rectTransform.pivot = new Vector2(0.5f, 1f);
        desc.rectTransform.anchoredPosition = new Vector2(0f, -352f);
        desc.rectTransform.sizeDelta = new Vector2(-36f, 96f);

        // Кнопка быстрого старта прямо с карточки
        GameObject go = new GameObject("BtnQuickStart", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(p, false);
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 24f);
        rt.sizeDelta = new Vector2(360f, 58f);

        Image img = go.GetComponent<Image>();
        img.sprite = spBtnHover;
        img.type = Image.Type.Sliced;

        Button btn = go.GetComponent<Button>();
        btn.onClick.AddListener(OnPlayClicked);

        TMP_Text bTxt = CreateText("Txt", rt, "В БОЙ  →", 22, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchFill(bTxt.rectTransform, 0f, 0f);

        return p.gameObject;
    }

    private GameObject BuildControlsPanel(Transform root)
    {
        RectTransform p = CreateRightCard("ControlsCard", root, 480f, 540f);

        TMP_Text hdr = CreateText("Header", p, "УПРАВЛЕНИЕ", 22, FontStyles.Bold, ColNecronGreen, TextAlignmentOptions.Left);
        hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        hdr.rectTransform.pivot = new Vector2(0f, 1f);
        hdr.rectTransform.anchoredPosition = new Vector2(24f, -20f);
        hdr.rectTransform.sizeDelta = new Vector2(-48f, 32f);

        string body =
            "<b>ЛКМ / Рамка</b> — выделить отряд или здание\n" +
            "<b>ПКМ по земле</b> — приказ движения\n" +
            "<b>ПКМ по врагу</b> — атака цели\n\n" +
            "<color=#35F57A><b>[A] Выбор цели (Фокус)</b></color> — ЛКМ по врагу:\n" +
            "   юниты стреляют строго по одной цели и не отвлекаются\n" +
            "<b>[M]</b> — движение   ·   <b>[S]</b> — стоп\n" +
            "<b>[R]</b> — пополнить отряд\n" +
            "<b>[B]</b> — построить генератор (Скарабеи)\n" +
            "<b>[Q / W / E]</b> — заказ юнитов в Монолите\n" +
            "<b>[X]</b> — отменить заказ в очереди\n\n" +
            "<b>Стрелки / СКМ (тянуть)</b> — перемещение камеры по карте\n" +
            "<b>Колесо / Alt + СКМ</b> — зум и поворот камеры\n" +
            "<b>F1 / F2</b> — переключение Player1 / Player2\n" +
            "<b>F3</b> — вкл / выкл тумана войны";

        TMP_Text txt = CreateText("ControlsBody", p, body, 16, FontStyles.Normal, ColTextMain, TextAlignmentOptions.TopLeft);
        txt.rectTransform.anchorMin = new Vector2(0f, 0f);
        txt.rectTransform.anchorMax = new Vector2(1f, 1f);
        txt.rectTransform.offsetMin = new Vector2(24f, 22f);
        txt.rectTransform.offsetMax = new Vector2(-24f, -66f);

        return p.gameObject;
    }

    private GameObject BuildSettingsPanel(Transform root)
    {
        RectTransform p = CreateRightCard("SettingsCard", root, 490f, 595f);

        TMP_Text hdr = CreateText("Header", p, "НАСТРОЙКИ ЗВУКА И ГРАФИКИ", 20, FontStyles.Bold, ColNecronGreen, TextAlignmentOptions.Left);
        hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        hdr.rectTransform.pivot = new Vector2(0f, 1f);
        hdr.rectTransform.anchoredPosition = new Vector2(24f, -18f);
        hdr.rectTransform.sizeDelta = new Vector2(-48f, 30f);

        // 5 независимых каналов звука (сохраняются автоматически)
        float y = -64f;
        const float step = 72f;
        CreateAudioChannelRow(p, y - step * 0f, "Общая громкость", () => RTSAudioManager.MasterVolume, RTSAudioManager.SetMasterVolume);
        CreateAudioChannelRow(p, y - step * 1f, "Музыка", () => RTSAudioManager.MusicVolume, RTSAudioManager.SetMusicVolume);
        CreateAudioChannelRow(p, y - step * 2f, "Звуки боя и выстрелы", () => RTSAudioManager.SfxVolume, RTSAudioManager.SetSfxVolume);
        CreateAudioChannelRow(p, y - step * 3f, "Атмосфера (ветер)", () => RTSAudioManager.AmbientVolume, RTSAudioManager.SetAmbientVolume);
        CreateAudioChannelRow(p, y - step * 4f, "Интерфейс (UI)", () => RTSAudioManager.UiVolume, RTSAudioManager.SetUiVolume);

        // Разделитель перед графикой
        RectTransform div = CreateSolidBox("SetDiv", p, new Color(0.28f, 0.44f, 0.34f, 0.55f));
        div.anchorMin = new Vector2(0f, 1f);
        div.anchorMax = new Vector2(1f, 1f);
        div.pivot = new Vector2(0.5f, 1f);
        div.anchoredPosition = new Vector2(0f, -430f);
        div.sizeDelta = new Vector2(-48f, 2f);

        // Полный экран и качество графики
        fullscreenLabel = CreateText("FsLbl", p, $"Экран: {(Screen.fullScreen ? "Полный" : "Оконный")}", 16, FontStyles.Bold, ColTextMain, TextAlignmentOptions.Left);
        fullscreenLabel.rectTransform.anchorMin = new Vector2(0f, 1f);
        fullscreenLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
        fullscreenLabel.rectTransform.pivot = new Vector2(0f, 1f);
        fullscreenLabel.rectTransform.anchoredPosition = new Vector2(24f, -448f);
        fullscreenLabel.rectTransform.sizeDelta = new Vector2(215f, 26f);

        string qName = QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : "Default";
        qualityLabel = CreateText("QualLbl", p, $"Графика: {qName}", 16, FontStyles.Bold, ColTextMain, TextAlignmentOptions.Left);
        qualityLabel.rectTransform.anchorMin = new Vector2(0f, 1f);
        qualityLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
        qualityLabel.rectTransform.pivot = new Vector2(0f, 1f);
        qualityLabel.rectTransform.anchoredPosition = new Vector2(252f, -448f);
        qualityLabel.rectTransform.sizeDelta = new Vector2(215f, 26f);

        CreateSmallButton(p, "Переключить", 24f, -482f, 212f, 44f, () => { RTSAudioManager.PlayUiClick(); ToggleFullscreen(); });
        CreateSmallButton(p, "Сменить", 252f, -482f, 212f, 44f, () => { RTSAudioManager.PlayUiClick(); CycleQuality(); });

        return p.gameObject;
    }

    private void CreateAudioChannelRow(Transform parent, float yPos, string title, System.Func<float> getter, System.Action<float> setter)
    {
        TMP_Text lbl = CreateText($"Lbl_{title}", parent, "", 16, FontStyles.Bold, ColTextMain, TextAlignmentOptions.Left);
        lbl.rectTransform.anchorMin = new Vector2(0f, 1f);
        lbl.rectTransform.anchorMax = new Vector2(1f, 1f);
        lbl.rectTransform.pivot = new Vector2(0f, 1f);
        lbl.rectTransform.anchoredPosition = new Vector2(24f, yPos);
        lbl.rectTransform.sizeDelta = new Vector2(-48f, 24f);

        // Полоса уровня громкости
        RectTransform barBg = CreateSolidBox($"BarBg_{title}", parent, new Color(0.05f, 0.08f, 0.06f, 0.95f));
        barBg.anchorMin = new Vector2(0f, 1f);
        barBg.anchorMax = new Vector2(0f, 1f);
        barBg.pivot = new Vector2(0f, 1f);
        barBg.anchoredPosition = new Vector2(74f, yPos - 30f);
        barBg.sizeDelta = new Vector2(342f, 22f);

        Image fill = CreateImage($"BarFill_{title}", barBg, null, ColNecronGreen);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(getter(), 1f);
        fill.rectTransform.offsetMin = new Vector2(2f, 2f);
        fill.rectTransform.offsetMax = new Vector2(-2f, -2f);

        void Refresh()
        {
            float v = getter();
            lbl.text = $"{title}: {Mathf.RoundToInt(v * 100f)}%";
            fill.rectTransform.anchorMax = new Vector2(v, 1f);
        }

        CreateSmallButton(parent, "-", 24f, yPos - 26f, 42f, 30f, () =>
        {
            setter(getter() - 0.1f);
            Refresh();
            RTSAudioManager.PlayUiClick();
        });

        CreateSmallButton(parent, "+", 424f, yPos - 26f, 42f, 30f, () =>
        {
            setter(getter() + 0.1f);
            Refresh();
            RTSAudioManager.PlayUiClick();
        });

        Refresh();
    }

    private void CreateSimpleActionRow(Transform parent, float yPos, string leftText, System.Action leftAction, string rightText, System.Action rightAction)
    {
        float w = rightAction != null ? 186f : 390f;
        CreateSmallButton(parent, leftText, 24f, yPos, w, 44f, leftAction);
        if (rightAction != null && !string.IsNullOrEmpty(rightText))
        {
            CreateSmallButton(parent, rightText, 228f, yPos, 186f, 44f, rightAction);
        }
    }

    private void CreateSmallButton(Transform parent, string label, float x, float y, float w, float h, System.Action onClick)
    {
        GameObject go = new GameObject($"SmallBtn_{label}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);

        Image img = go.GetComponent<Image>();
        img.sprite = spBtnNormal;
        img.type = Image.Type.Sliced;

        Button btn = go.GetComponent<Button>();
        btn.onClick.AddListener(() => onClick?.Invoke());

        TMP_Text t = CreateText("Lbl", rt, label, 16, FontStyles.Bold, ColTextMain, TextAlignmentOptions.Center);
        StretchFill(t.rectTransform, 6f, 0f);
    }

    private RectTransform CreateRightCard(string name, Transform root, float w, float h)
    {
        RectTransform rt = CreatePanel(name, root, spPanelBg, new Color(1f, 1f, 1f, 0.94f));
        rt.anchorMin = new Vector2(1f, 0.5f);
        rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-84f, -30f);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    private void ShowSubPanel(GameObject target)
    {
        if (panelSkirmish != null) panelSkirmish.SetActive(target == panelSkirmish);
        if (panelControls != null) panelControls.SetActive(target == panelControls);
        if (panelSettings != null) panelSettings.SetActive(target == panelSettings);
    }

    // ---------- действия кнопок ----------

    private void OnPlayClicked()
    {
        if (isLoading) return;
        isLoading = true;
        StartCoroutine(LoadBattleSceneRoutine());
    }

    private void OnQuitClicked()
    {
        Debug.Log("Выход из игры.");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ChangeVolume(float delta)
    {
        AudioListener.volume = Mathf.Clamp01(AudioListener.volume + delta);
        if (volumeLabel != null)
        {
            volumeLabel.text = $"Громкость: {Mathf.RoundToInt(AudioListener.volume * 100f)}%";
        }
    }

    private void ToggleFullscreen()
    {
        Screen.fullScreen = !Screen.fullScreen;
        if (fullscreenLabel != null)
        {
            fullscreenLabel.text = $"Экран: {(Screen.fullScreen ? "Полный" : "Оконный")}";
        }
    }

    private void CycleQuality()
    {
        int count = QualitySettings.names.Length;
        if (count == 0) return;

        int next = (QualitySettings.GetQualityLevel() + 1) % count;
        QualitySettings.SetQualityLevel(next, true);
        if (qualityLabel != null)
        {
            qualityLabel.text = $"Графика: {QualitySettings.names[next]}";
        }
    }

    // ---------- анимация фона и переходов ----------

    private void Update()
    {
        float t = Time.unscaledTime;

        // Плавное "дыхание" фона (эффект живого арта)
        if (bgRect != null)
        {
            float scale = 1.02f + Mathf.Sin(t * 0.22f) * 0.02f;
            bgRect.localScale = new Vector3(scale, scale, 1f);
            bgRect.anchoredPosition = new Vector2(Mathf.Sin(t * 0.16f) * 14f, Mathf.Cos(t * 0.13f) * 8f);
        }

        // Движение зелёных искр вверх
        for (int i = 0; i < embers.Count; i++)
        {
            EmberParticle e = embers[i];
            Vector2 p = e.rt.anchoredPosition;
            p.y += e.speedY * Time.unscaledDeltaTime;
            if (p.y > 580f)
            {
                p.y = -580f;
                e.baseX = Random.Range(-940f, 940f);
            }

            p.x = e.baseX + Mathf.Sin(t * e.driftFreq + e.phase) * e.driftAmp;
            e.rt.anchoredPosition = p;

            Color c = e.img.color;
            c.a = e.alpha * (0.6f + 0.4f * Mathf.Sin(t * 2.1f + e.phase));
            e.img.color = c;
        }
    }

    private IEnumerator FadeFromBlack()
    {
        float dur = 0.45f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            fadeOverlay.color = new Color(0f, 0f, 0f, 1f - Mathf.Clamp01(t / dur));
            yield return null;
        }

        fadeOverlay.color = new Color(0f, 0f, 0f, 0f);
    }

    private IEnumerator LoadBattleSceneRoutine()
    {
        fadeOverlay.raycastTarget = true;
        float dur = 0.35f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            fadeOverlay.color = new Color(0f, 0f, 0f, Mathf.Clamp01(t / dur));
            yield return null;
        }

        fadeOverlay.color = Color.black;
        if (loadingText != null) loadingText.gameObject.SetActive(true);
        yield return null;

        AsyncOperation op = SceneManager.LoadSceneAsync(battleSceneName);
        if (op == null)
        {
            Debug.LogError($"MainMenuController: не удалось загрузить сцену '{battleSceneName}'. Проверьте Build Settings.");
            isLoading = false;
            yield break;
        }

        while (!op.isDone)
        {
            yield return null;
        }
    }

    // ---------- UI-фабрики ----------

    private RectTransform CreatePanel(string name, Transform parent, Sprite sprite, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        img.color = color;
        return rt;
    }

    private RectTransform CreateSolidBox(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        return rt;
    }

    private Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        return img;
    }

    private TMP_Text CreateText(string name, Transform parent, string text, float size, FontStyles style, Color color, TextAlignmentOptions align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (fontAsset != null) tmp.font = fontAsset;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        return tmp;
    }

    private static void StretchFill(RectTransform rt, float padX, float padY)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padX, padY);
        rt.offsetMax = new Vector2(-padX, -padY);
    }

    // Плавный сдвиг и подсветка кнопок главного меню при наведении мыши
    private class MenuButtonVisual : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private RectTransform rt;
        private Image bg;
        private TMP_Text label;
        private Sprite normalSprite;
        private Sprite hoverSprite;
        private bool isPrimary;
        private bool hovered;
        private float baseX;

        public void Init(RectTransform rect, Image image, TMP_Text lbl, Sprite norm, Sprite hov, bool primary)
        {
            rt = rect;
            bg = image;
            label = lbl;
            normalSprite = norm;
            hoverSprite = hov;
            isPrimary = primary;
            baseX = rect.anchoredPosition.x;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            if (bg != null && hoverSprite != null) bg.sprite = hoverSprite;
            if (label != null) label.color = Color.white;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            if (bg != null && normalSprite != null) bg.sprite = normalSprite;
            if (label != null && !isPrimary) label.color = ColTextMain;
        }

        private void Update()
        {
            if (rt == null) return;
            float targetX = hovered ? baseX + 14f : baseX;
            Vector2 p = rt.anchoredPosition;
            p.x = Mathf.Lerp(p.x, targetX, Time.unscaledDeltaTime * 14f);
            rt.anchoredPosition = p;
        }
    }
}
