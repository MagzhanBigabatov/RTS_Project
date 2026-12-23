using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class NecronHUD : MonoBehaviour
{
    [Header("Данные юнитов и зданий (опционально — подхватятся из Monolith/Scarabs)")]
    [SerializeField] private UnitData scarabsData;
    [SerializeField] private UnitData warriorsData;
    [SerializeField] private UnitData lordData;
    [SerializeField] private BuildingData plasmaGeneratorData;

    [Header("Шрифт (если пусто — берётся стандартный TMP)")]
    [SerializeField] private TMP_FontAsset fontAsset;

    [Header("Скрыть старые черновые панели на Canvas")]
    [SerializeField] private bool hideLegacyHudPanels = true;

    private Sprite spPanel;
    private Sprite spSocket;
    private Sprite spSocketActive;
    private Sprite spButton;
    private Sprite spMinimap;
    private Sprite spEmblem;
    private Sprite spEnergy;

    private Sprite spScarabs;
    private Sprite spWarriors;
    private Sprite spLord;
    private Sprite spMonolith;
    private Sprite spGenerator;

    private Sprite spCmdAttack;
    private Sprite spCmdMove;
    private Sprite spCmdStop;
    private Sprite spCmdReinforce;
    private Sprite spCmdBuild;
    private Sprite spCmdCancel;

    private TMP_Text energyValueText;
    private TMP_Text energyIncomeText;
    private TMP_Text playerTagText;

    private GameObject modeBannerGo;
    private Image modeBannerBg;
    private TMP_Text modeBannerText;
    private GameObject audioSettingsPopup;

    private Image portraitImage;
    private GameObject emptyEmblemGo;
    private Image emptyEmblemImg;
    private TMP_Text portraitBadgeText;
    private readonly List<Image> themedPanels = new();
    private readonly List<Image> factionAccents = new();
    private FactionData lastThemedFaction;
    private bool hasAppliedTheme;
    private TMP_Text titleText;
    private TMP_Text subtitleText;
    private GameObject hpBarRoot;
    private Image hpFill;
    private TMP_Text hpText;
    private TMP_Text statsText;
    private GameObject progressRoot;
    private Image progressFill;
    private TMP_Text progressText;

    // Очередь производства как в DoW: иконка текущего юнита, % и время, дальше иконки очереди.
    private GameObject queueRoot;
    private Image queueCurrentIcon;
    private RectTransform queueCurrentShade;
    private TMP_Text queuePercentText;
    private RectTransform queueBarFill;
    private readonly List<Image> queueSmallIcons = new();
    private TMP_Text centerQueueText;
    private GameObject focusTagRoot;
    private TMP_Text focusTagText;

    private readonly List<MultiSquadSlot> multiSlots = new();
    private TMP_Text rightBayStatusText;

    private readonly CommandSlot[] orderSlots = new CommandSlot[4];
    private readonly CommandSlot[] actionSlots = new CommandSlot[6];
    private readonly CommandSlot[] readySlots = new CommandSlot[4]; // готовые к призыву отряды, над панелью
    private GameObject tooltipRoot;
    private TMP_Text tooltipText;
    private string hoveredTooltip;

    private RectTransform minimapRect;
    private RectTransform minimapMarkersRoot;
    private RawImage minimapFogOverlay;
    private MinimapFrustumGraphic minimapFrustum;
    private readonly List<Image> markerPool = new();

    private static readonly Color ColParchment = new Color(0.93f, 0.90f, 0.82f, 1f);
    private static readonly Color ColMuted = new Color(0.66f, 0.68f, 0.63f, 1f);
    private static readonly Color ColGold = new Color(0.84f, 0.70f, 0.36f, 1f);
    private static readonly Color ColEmerald = new Color(0.24f, 0.80f, 0.42f, 1f);
    private static readonly Color ColHpGreen = new Color(0.20f, 0.74f, 0.36f, 1f);
    private static readonly Color ColCrimson = new Color(0.88f, 0.26f, 0.20f, 1f);
    private static readonly Color ColRequisition = new Color(0.56f, 0.78f, 1f, 1f);
    private TMP_Text requisitionText;
    private static readonly Color ColDivider = new Color(0.36f, 0.35f, 0.28f, 0.65f);

    private class CommandSlot
    {
        public GameObject contentRoot;
        public Button button;
        public Image icon;
        public Image activeOutline;
        public GameObject hotkeyBg;
        public TMP_Text hotkeyText;
        public GameObject costBg;
        public TMP_Text costText;
        public Action onClick;
        public string tooltip;
    }

    private class MultiSquadSlot
    {
        public GameObject root;
        public Image icon;
        public Image border;
        public TMP_Text countText;
        public Squad boundSquad;
    }

    private void Awake()
    {
        LoadSprites();
        if (fontAsset == null)
        {
            fontAsset = TMP_Settings.defaultFontAsset;
        }

        if (hideLegacyHudPanels)
        {
            HideLegacyHUD();
        }

        BuildHUD();
    }

    private void LoadSprites()
    {
        spPanel = Resources.Load<Sprite>("NecronHUD/gothic_panel");
        spSocket = Resources.Load<Sprite>("NecronHUD/gothic_socket");
        spSocketActive = Resources.Load<Sprite>("NecronHUD/gothic_socket_active");
        spButton = Resources.Load<Sprite>("NecronHUD/gothic_btn");
        spMinimap = Resources.Load<Sprite>("FataMorgana/FataMorgana_Minimap");
        spEmblem = Resources.Load<Sprite>("MainMenu/necron_emblem");
        spEnergy = Resources.Load<Sprite>("NecronHUD/icon_energy");

        spScarabs = Resources.Load<Sprite>("NecronHUD/icon_scarabs");
        spWarriors = Resources.Load<Sprite>("NecronHUD/icon_necron_warriors");
        spLord = Resources.Load<Sprite>("NecronHUD/icon_necron_lord");
        spMonolith = Resources.Load<Sprite>("NecronHUD/icon_monolith");
        spGenerator = Resources.Load<Sprite>("NecronHUD/icon_plasma_generator");

        spCmdAttack = Resources.Load<Sprite>("NecronHUD/icon_cmd_attack");
        spCmdMove = Resources.Load<Sprite>("NecronHUD/icon_cmd_move");
        spCmdStop = Resources.Load<Sprite>("NecronHUD/icon_cmd_stop");
        spCmdReinforce = Resources.Load<Sprite>("NecronHUD/icon_cmd_reinforce");
        spCmdBuild = Resources.Load<Sprite>("NecronHUD/icon_cmd_build");
        spCmdCancel = Resources.Load<Sprite>("NecronHUD/icon_cmd_cancel");
    }

    private void HideLegacyHUD()
    {
        GameHUD legacy = FindFirstObjectByType<GameHUD>();
        if (legacy != null)
        {
            legacy.enabled = false;
        }

        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (c.name == "Canvas")
            {
                c.gameObject.SetActive(false);
            }
        }
    }

    private void BuildHUD()
    {
        GameObject canvasGo = new GameObject("NecronHUDCanvas");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGo.AddComponent<GraphicRaycaster>();

        BuildTopResourcePlaque(canvasGo.transform);
        BuildTopMenuPlaque(canvasGo.transform);
        BuildModeBanner(canvasGo.transform);
        BuildBottomConsole(canvasGo.transform);
    }

    private void BuildTopResourcePlaque(Transform root)
    {
        RectTransform bar = CreateSlicedPanel("TopResourceBar", root, spPanel, Color.white);
        themedPanels.Add(bar.GetComponent<Image>());
        AddFactionAccentLine(bar, true);
        bar.anchorMin = new Vector2(0f, 1f);
        bar.anchorMax = new Vector2(0f, 1f);
        bar.pivot = new Vector2(0f, 1f);
        bar.anchoredPosition = new Vector2(14f, -12f);
        bar.sizeDelta = new Vector2(770f, 52f);

        Image eIcon = CreateImage("EnergyIcon", bar, spEnergy, Color.white);
        eIcon.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        eIcon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        eIcon.rectTransform.pivot = new Vector2(0f, 0.5f);
        eIcon.rectTransform.anchoredPosition = new Vector2(16f, -1f);
        eIcon.rectTransform.sizeDelta = new Vector2(30f, 30f);

        energyValueText = CreateText("EnergyValue", bar, "300", 22, FontStyles.Bold, ColEmerald, TextAlignmentOptions.Left);
        energyValueText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        energyValueText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        energyValueText.rectTransform.pivot = new Vector2(0f, 0.5f);
        energyValueText.rectTransform.anchoredPosition = new Vector2(54f, -1f);
        energyValueText.rectTransform.sizeDelta = new Vector2(88f, 32f);

        energyIncomeText = CreateText("EnergyIncome", bar, "+10 / мин", 15, FontStyles.Normal, ColGold, TextAlignmentOptions.Left);
        energyIncomeText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        energyIncomeText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        energyIncomeText.rectTransform.pivot = new Vector2(0f, 0.5f);
        energyIncomeText.rectTransform.anchoredPosition = new Vector2(138f, -1f);
        energyIncomeText.rectTransform.sizeDelta = new Vector2(104f, 26f);

        RectTransform div = CreateSolidBox("Div", bar, ColDivider);
        div.anchorMin = new Vector2(0f, 0.5f);
        div.anchorMax = new Vector2(0f, 0.5f);
        div.pivot = new Vector2(0.5f, 0.5f);
        div.anchoredPosition = new Vector2(248f, -1f);
        div.sizeDelta = new Vector2(2f, 24f);

        requisitionText = CreateText("Requisition", bar, "", 16, FontStyles.Bold, ColRequisition, TextAlignmentOptions.Left);
        requisitionText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        requisitionText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        requisitionText.rectTransform.pivot = new Vector2(0f, 0.5f);
        requisitionText.rectTransform.anchoredPosition = new Vector2(262f, -1f);
        requisitionText.rectTransform.sizeDelta = new Vector2(252f, 28f);

        playerTagText = CreateText("PlayerTag", bar, "Player1  [F1/F2]", 15, FontStyles.Bold, ColParchment, TextAlignmentOptions.Right);
        playerTagText.rectTransform.anchorMin = new Vector2(1f, 0.5f);
        playerTagText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        playerTagText.rectTransform.pivot = new Vector2(1f, 0.5f);
        playerTagText.rectTransform.anchoredPosition = new Vector2(-18f, -1f);
        playerTagText.rectTransform.sizeDelta = new Vector2(240f, 28f);
    }

    private void BuildTopMenuPlaque(Transform root)
    {
        RectTransform bar = CreateSlicedPanel("TopMenuBar", root, spPanel, Color.white);
        themedPanels.Add(bar.GetComponent<Image>());
        AddFactionAccentLine(bar, true);
        bar.anchorMin = new Vector2(1f, 1f);
        bar.anchorMax = new Vector2(1f, 1f);
        bar.pivot = new Vector2(1f, 1f);
        bar.anchoredPosition = new Vector2(-14f, -12f);
        bar.sizeDelta = new Vector2(406f, 48f);

        TMP_Text mapTag = CreateText("MapTag", bar, "FATA MORGANA", 14, FontStyles.Bold, ColMuted, TextAlignmentOptions.Left);
        mapTag.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        mapTag.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        mapTag.rectTransform.pivot = new Vector2(0f, 0.5f);
        mapTag.rectTransform.anchoredPosition = new Vector2(18f, -1f);
        mapTag.rectTransform.sizeDelta = new Vector2(150f, 26f);

        CreateTopPlaqueButton(bar, "ЗВУК", -126f, 92f, () =>
        {
            RTSAudioManager.PlayUiClick();
            if (audioSettingsPopup != null)
            {
                audioSettingsPopup.SetActive(!audioSettingsPopup.activeSelf);
            }
        });

        CreateTopPlaqueButton(bar, "МЕНЮ", -12f, 106f, () =>
        {
            RTSAudioManager.PlayUiClick();
            Time.timeScale = 1f;
            RTSNetManager.Instance?.LeaveSession();
            SceneManager.LoadScene("MainMenu");
        });

        BuildInGameAudioPopup(root);
    }

    private void CreateTopPlaqueButton(Transform parent, string label, float rightOffset, float width, Action onClick)
    {
        RectTransform btnRt = CreateSlicedPanel($"Btn_{label}", parent, spButton, Color.white);
        btnRt.anchorMin = new Vector2(1f, 0.5f);
        btnRt.anchorMax = new Vector2(1f, 0.5f);
        btnRt.pivot = new Vector2(1f, 0.5f);
        btnRt.anchoredPosition = new Vector2(rightOffset, -1f);
        btnRt.sizeDelta = new Vector2(width, 30f);

        Button btn = btnRt.gameObject.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.18f, 1.20f, 1.12f, 1f);
        cb.pressedColor = new Color(0.80f, 0.82f, 0.78f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(() => onClick?.Invoke());

        TMP_Text txt = CreateText("Txt", btnRt, label, 14, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        StretchFill(txt.rectTransform, 0f, 0f);
    }

    private void BuildInGameAudioPopup(Transform root)
    {
        RectTransform pop = CreateSlicedPanel("AudioSettingsPopup", root, spPanel, Color.white);
        pop.anchorMin = new Vector2(1f, 1f);
        pop.anchorMax = new Vector2(1f, 1f);
        pop.pivot = new Vector2(1f, 1f);
        pop.anchoredPosition = new Vector2(-14f, -68f);
        pop.sizeDelta = new Vector2(364f, 336f);
        audioSettingsPopup = pop.gameObject;

        TMP_Text hdr = CreateText("AudioHdr", pop, "НАСТРОЙКИ ЗВУКА", 16, FontStyles.Bold, ColGold, TextAlignmentOptions.Left);
        hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        hdr.rectTransform.pivot = new Vector2(0f, 1f);
        hdr.rectTransform.anchoredPosition = new Vector2(18f, -14f);
        hdr.rectTransform.sizeDelta = new Vector2(-36f, 24f);

        float y = -50f;
        const float step = 54f;
        CreateHudAudioRow(pop, y - step * 0f, "Общая", () => RTSAudioManager.MasterVolume, RTSAudioManager.SetMasterVolume);
        CreateHudAudioRow(pop, y - step * 1f, "Музыка", () => RTSAudioManager.MusicVolume, RTSAudioManager.SetMusicVolume);
        CreateHudAudioRow(pop, y - step * 2f, "Звуки боя", () => RTSAudioManager.SfxVolume, RTSAudioManager.SetSfxVolume);
        CreateHudAudioRow(pop, y - step * 3f, "Атмосфера", () => RTSAudioManager.AmbientVolume, RTSAudioManager.SetAmbientVolume);
        CreateHudAudioRow(pop, y - step * 4f, "Интерфейс", () => RTSAudioManager.UiVolume, RTSAudioManager.SetUiVolume);

        audioSettingsPopup.SetActive(false);
    }

    private void CreateHudAudioRow(Transform parent, float yPos, string label, Func<float> getter, Action<float> setter)
    {
        TMP_Text lbl = CreateText($"RowLbl_{label}", parent, "", 13, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        lbl.rectTransform.anchorMin = new Vector2(0f, 1f);
        lbl.rectTransform.anchorMax = new Vector2(1f, 1f);
        lbl.rectTransform.pivot = new Vector2(0f, 1f);
        lbl.rectTransform.anchoredPosition = new Vector2(18f, yPos);
        lbl.rectTransform.sizeDelta = new Vector2(-36f, 18f);

        RectTransform barBg = CreateSolidBox($"BarBg_{label}", parent, new Color(0.05f, 0.06f, 0.05f, 0.96f));
        barBg.anchorMin = new Vector2(0f, 1f);
        barBg.anchorMax = new Vector2(0f, 1f);
        barBg.pivot = new Vector2(0f, 1f);
        barBg.anchoredPosition = new Vector2(56f, yPos - 22f);
        barBg.sizeDelta = new Vector2(250f, 18f);

        Image fill = CreateImage($"BarFill_{label}", barBg, null, ColEmerald);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(getter(), 1f);
        fill.rectTransform.offsetMin = new Vector2(2f, 2f);
        fill.rectTransform.offsetMax = new Vector2(-2f, -2f);

        void Refresh()
        {
            float v = getter();
            lbl.text = $"{label}: {Mathf.RoundToInt(v * 100f)}%";
            fill.rectTransform.anchorMax = new Vector2(v, 1f);
        }

        CreateTinyAdjustBtn(parent, "-", 18f, yPos - 20f, () => { setter(getter() - 0.1f); Refresh(); RTSAudioManager.PlayUiClick(); });
        CreateTinyAdjustBtn(parent, "+", 314f, yPos - 20f, () => { setter(getter() + 0.1f); Refresh(); RTSAudioManager.PlayUiClick(); });
        Refresh();
    }

    private void CreateTinyAdjustBtn(Transform parent, string sign, float x, float y, Action onClick)
    {
        RectTransform rt = CreateSlicedPanel($"Adj_{sign}", parent, spButton, Color.white);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(32f, 22f);

        Button b = rt.gameObject.AddComponent<Button>();
        b.onClick.AddListener(() => onClick?.Invoke());

        TMP_Text t = CreateText("Sign", rt, sign, 14, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        StretchFill(t.rectTransform, 0f, 0f);
    }

    private void BuildModeBanner(Transform root)
    {
        RectTransform banner = CreateSlicedPanel("ModeBanner", root, spSocketActive, Color.white);
        banner.anchorMin = new Vector2(0.5f, 1f);
        banner.anchorMax = new Vector2(0.5f, 1f);
        banner.pivot = new Vector2(0.5f, 1f);
        banner.anchoredPosition = new Vector2(0f, -72f); // ниже плашки ресурсов
        banner.sizeDelta = new Vector2(670f, 44f);

        modeBannerGo = banner.gameObject;
        modeBannerBg = banner.GetComponent<Image>();
        modeBannerText = CreateText("BannerText", banner, "", 17, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        StretchFill(modeBannerText.rectTransform, 14f, 4f);
        modeBannerGo.SetActive(false);
    }

    private void BuildBottomConsole(Transform root)
    {
        RectTransform mmFrame = CreateSlicedPanel("MinimapPanel", root, spPanel, Color.white);
        mmFrame.anchorMin = new Vector2(0f, 0f);
        mmFrame.anchorMax = new Vector2(0f, 0f);
        mmFrame.pivot = new Vector2(0f, 0f);
        mmFrame.anchoredPosition = new Vector2(14f, 10f);
        mmFrame.sizeDelta = new Vector2(246f, 256f);
        themedPanels.Add(mmFrame.GetComponent<Image>());
        AddFactionAccentLine(mmFrame, true);

        TMP_Text mmTitle = CreateText("MinimapTitle", mmFrame, "FATA MORGANA · 1v1", 12, FontStyles.Bold, ColMuted, TextAlignmentOptions.Center);
        mmTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
        mmTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
        mmTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
        mmTitle.rectTransform.anchoredPosition = new Vector2(0f, -10f);
        mmTitle.rectTransform.sizeDelta = new Vector2(-24f, 18f);

        RectTransform mmInset = CreateSolidBox("MinimapInset", mmFrame, new Color(0.04f, 0.05f, 0.04f, 1f));
        mmInset.anchorMin = new Vector2(0.5f, 0f);
        mmInset.anchorMax = new Vector2(0.5f, 0f);
        mmInset.pivot = new Vector2(0.5f, 0f);
        mmInset.anchoredPosition = new Vector2(0f, 14f);
        mmInset.sizeDelta = new Vector2(216f, 212f);

        Image mmImg = CreateImage("MinimapImage", mmInset, spMinimap, Color.white);
        StretchFill(mmImg.rectTransform, 3f, 3f);
        minimapRect = mmImg.rectTransform;
        mmImg.gameObject.AddComponent<RectMask2D>();

        GameObject fogUiGo = new GameObject("MinimapFog", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        RectTransform fogRt = fogUiGo.GetComponent<RectTransform>();
        fogRt.SetParent(minimapRect, false);
        StretchFill(fogRt, 0f, 0f);
        minimapFogOverlay = fogUiGo.GetComponent<RawImage>();
        minimapFogOverlay.raycastTarget = false;
        minimapFogOverlay.color = Color.white;
        fogUiGo.SetActive(false);

        GameObject markersGo = new GameObject("MinimapMarkers", typeof(RectTransform));
        minimapMarkersRoot = markersGo.GetComponent<RectTransform>();
        minimapMarkersRoot.SetParent(minimapRect, false);
        StretchFill(minimapMarkersRoot, 0f, 0f);

        GameObject frustumGo = new GameObject("CameraFrustum", typeof(RectTransform), typeof(CanvasRenderer), typeof(MinimapFrustumGraphic));
        RectTransform fRt = frustumGo.GetComponent<RectTransform>();
        fRt.SetParent(minimapRect, false);
        StretchFill(fRt, 0f, 0f);
        minimapFrustum = frustumGo.GetComponent<MinimapFrustumGraphic>();
        minimapFrustum.raycastTarget = false;
        minimapFrustum.color = new Color(0.95f, 0.96f, 0.88f, 0.92f);

        MinimapClickHandler mmHandler = mmImg.gameObject.AddComponent<MinimapClickHandler>();
        mmHandler.OnMinimapNavigate = NavigateCameraFromMinimap;

        RectTransform infoPanel = CreateSlicedPanel("SelectionConsole", root, spPanel, Color.white);
        themedPanels.Add(infoPanel.GetComponent<Image>());
        AddFactionAccentLine(infoPanel, true);
        infoPanel.anchorMin = new Vector2(0.5f, 0f);
        infoPanel.anchorMax = new Vector2(0.5f, 0f);
        infoPanel.pivot = new Vector2(0.5f, 0f);
        infoPanel.anchoredPosition = new Vector2(-108f, 10f);
        infoPanel.sizeDelta = new Vector2(920f, 212f);

        // Готовые к призыву отряды (Flayed Ones) — ряд иконок над левым краем панели.
        RectTransform readyBar = new GameObject("ReadySquads", typeof(RectTransform)).GetComponent<RectTransform>();
        readyBar.SetParent(root, false);
        readyBar.anchorMin = new Vector2(0.5f, 0f);
        readyBar.anchorMax = new Vector2(0.5f, 0f);
        readyBar.pivot = new Vector2(0f, 0f);
        readyBar.anchoredPosition = new Vector2(-568f, 230f);
        readyBar.sizeDelta = new Vector2(360f, 82f);
        for (int i = 0; i < readySlots.Length; i++)
        {
            readySlots[i] = BuildSocketSlot($"Ready_{i}", readyBar, i * 90f, 0f, 82f);
            readySlots[i].contentRoot.transform.parent.gameObject.SetActive(false);
        }

        RectTransform portSocket = CreateSlicedPanel("PortraitSocket", infoPanel, spSocket, Color.white);
        portSocket.anchorMin = new Vector2(0f, 1f);
        portSocket.anchorMax = new Vector2(0f, 1f);
        portSocket.pivot = new Vector2(0f, 1f);
        portSocket.anchoredPosition = new Vector2(18f, -18f);
        portSocket.sizeDelta = new Vector2(142f, 142f);

        emptyEmblemImg = CreateImage("EmptyEmblem", portSocket, spEmblem, new Color(0.30f, 0.42f, 0.32f, 0.25f));
        StretchFill(emptyEmblemImg.rectTransform, 16f, 16f);
        emptyEmblemImg.preserveAspect = true;
        emptyEmblemGo = emptyEmblemImg.gameObject;

        portraitImage = CreateImage("PortraitIcon", portSocket, null, Color.white);
        StretchFill(portraitImage.rectTransform, 7f, 7f);
        portraitImage.preserveAspect = true;
        portraitImage.enabled = false;

        portraitBadgeText = CreateText("PortraitBadge", infoPanel, "", 14, FontStyles.Bold, ColMuted, TextAlignmentOptions.Center);
        portraitBadgeText.rectTransform.anchorMin = new Vector2(0f, 0f);
        portraitBadgeText.rectTransform.anchorMax = new Vector2(0f, 0f);
        portraitBadgeText.rectTransform.pivot = new Vector2(0f, 0f);
        portraitBadgeText.rectTransform.anchoredPosition = new Vector2(18f, 16f);
        portraitBadgeText.rectTransform.sizeDelta = new Vector2(142f, 28f);

        const float textLeft = 178f;
        const float textWidth = 532f;

        titleText = CreateText("TitleText", infoPanel, "Не выбрано", 24, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        titleText.rectTransform.anchorMin = new Vector2(0f, 1f);
        titleText.rectTransform.anchorMax = new Vector2(0f, 1f);
        titleText.rectTransform.pivot = new Vector2(0f, 1f);
        titleText.rectTransform.anchoredPosition = new Vector2(textLeft, -18f);
        titleText.rectTransform.sizeDelta = new Vector2(textWidth, 32f);

        subtitleText = CreateText("SubtitleText", infoPanel, "ЛКМ — выбрать юнит или здание · ПКМ — приказ", 14, FontStyles.Normal, ColGold, TextAlignmentOptions.Left);
        subtitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
        subtitleText.rectTransform.anchorMax = new Vector2(0f, 1f);
        subtitleText.rectTransform.pivot = new Vector2(0f, 1f);
        subtitleText.rectTransform.anchoredPosition = new Vector2(textLeft, -50f);
        subtitleText.rectTransform.sizeDelta = new Vector2(textWidth, 22f);

        RectTransform hpBg = CreateSolidBox("HPBarBg", infoPanel, new Color(0.05f, 0.06f, 0.05f, 0.96f));
        hpBg.anchorMin = new Vector2(0f, 1f);
        hpBg.anchorMax = new Vector2(0f, 1f);
        hpBg.pivot = new Vector2(0f, 1f);
        hpBg.anchoredPosition = new Vector2(textLeft, -78f);
        hpBg.sizeDelta = new Vector2(textWidth, 26f);
        Outline hpOutline = hpBg.gameObject.AddComponent<Outline>();
        hpOutline.effectColor = new Color(0.36f, 0.36f, 0.30f, 0.85f);
        hpOutline.effectDistance = new Vector2(1f, -1f);
        hpBarRoot = hpBg.gameObject;

        hpFill = CreateImage("HPFill", hpBg, null, ColHpGreen);
        hpFill.rectTransform.anchorMin = new Vector2(0f, 0f);
        hpFill.rectTransform.anchorMax = new Vector2(1f, 1f);
        hpFill.rectTransform.offsetMin = new Vector2(2f, 2f);
        hpFill.rectTransform.offsetMax = new Vector2(-2f, -2f);

        hpText = CreateText("HPText", hpBg, "", 14, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchFill(hpText.rectTransform, 4f, 0f);

        statsText = CreateText("StatsText", infoPanel, "", 15, FontStyles.Normal, ColMuted, TextAlignmentOptions.Left);
        statsText.rectTransform.anchorMin = new Vector2(0f, 1f);
        statsText.rectTransform.anchorMax = new Vector2(0f, 1f);
        statsText.rectTransform.pivot = new Vector2(0f, 1f);
        statsText.rectTransform.anchoredPosition = new Vector2(textLeft, -110f);
        statsText.rectTransform.sizeDelta = new Vector2(textWidth, 44f);

        RectTransform progBg = CreateSolidBox("ProgressBarBg", infoPanel, new Color(0.05f, 0.07f, 0.06f, 0.96f));
        progBg.anchorMin = new Vector2(0f, 0f);
        progBg.anchorMax = new Vector2(0f, 0f);
        progBg.pivot = new Vector2(0f, 0f);
        progBg.anchoredPosition = new Vector2(textLeft, 18f);
        progBg.sizeDelta = new Vector2(textWidth, 28f);
        progressRoot = progBg.gameObject;

        progressFill = CreateImage("ProgressFill", progBg, null, new Color(0.22f, 0.62f, 0.34f, 0.92f));
        progressFill.rectTransform.anchorMin = new Vector2(0f, 0f);
        progressFill.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        progressFill.rectTransform.offsetMin = new Vector2(2f, 2f);
        progressFill.rectTransform.offsetMax = new Vector2(-2f, -2f);

        progressText = CreateText("ProgressText", progBg, "", 14, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        StretchFill(progressText.rectTransform, 6f, 0f);
        progressRoot.SetActive(false); HideQueueWidget();


        RectTransform focusBg = CreateSolidBox("FocusBanner", infoPanel, new Color(0.32f, 0.08f, 0.07f, 0.96f));
        focusBg.anchorMin = new Vector2(0f, 0f);
        focusBg.anchorMax = new Vector2(0f, 0f);
        focusBg.pivot = new Vector2(0f, 0f);
        focusBg.anchoredPosition = new Vector2(textLeft, 18f);
        focusBg.sizeDelta = new Vector2(textWidth, 28f);
        focusTagRoot = focusBg.gameObject;

        focusTagText = CreateText("FocusText", focusBg, "", 14, FontStyles.Bold, new Color(1f, 0.82f, 0.78f, 1f), TextAlignmentOptions.Center);
        StretchFill(focusTagText.rectTransform, 6f, 0f);
        focusTagRoot.SetActive(false);

        RectTransform vDiv = CreateSolidBox("CenterDiv", infoPanel, ColDivider);
        vDiv.anchorMin = new Vector2(1f, 0.5f);
        vDiv.anchorMax = new Vector2(1f, 0.5f);
        vDiv.pivot = new Vector2(0.5f, 0.5f);
        vDiv.anchoredPosition = new Vector2(-194f, 0f);
        vDiv.sizeDelta = new Vector2(2f, 168f);

        RectTransform rightBay = CreateSolidBox("RightBay", infoPanel, new Color(0f, 0f, 0f, 0f));
        rightBay.anchorMin = new Vector2(1f, 0.5f);
        rightBay.anchorMax = new Vector2(1f, 0.5f);
        rightBay.pivot = new Vector2(1f, 0.5f);
        rightBay.anchoredPosition = new Vector2(-16f, 0f);
        rightBay.sizeDelta = new Vector2(168f, 176f);

        rightBayStatusText = CreateText("RightBayStatus", rightBay, "", 13, FontStyles.Bold, ColMuted, TextAlignmentOptions.Center);
        StretchFill(rightBayStatusText.rectTransform, 6f, 6f);

        BuildQueueWidget(rightBay, infoPanel, textLeft);

        for (int i = 0; i < 6; i++)
        {
            int c = i % 3;
            int r = i / 3;
            RectTransform ms = CreateSlicedPanel($"MultiSquad_{i}", rightBay, spSocket, Color.white);
            ms.anchorMin = new Vector2(0f, 1f);
            ms.anchorMax = new Vector2(0f, 1f);
            ms.pivot = new Vector2(0f, 1f);
            ms.anchoredPosition = new Vector2(4f + c * 54f, -(24f + r * 62f));
            ms.sizeDelta = new Vector2(50f, 54f);

            Button btn = ms.gameObject.AddComponent<Button>();
            Image ico = CreateImage("Icon", ms, null, Color.white);
            StretchFill(ico.rectTransform, 4f, 4f);
            ico.preserveAspect = true;

            TMP_Text cnt = CreateText("Count", ms, "", 12, FontStyles.Bold, ColParchment, TextAlignmentOptions.BottomRight);
            StretchFill(cnt.rectTransform, 3f, 2f);

            var slot = new MultiSquadSlot
            {
                root = ms.gameObject,
                icon = ico,
                border = ms.GetComponent<Image>(),
                countText = cnt,
            };
            btn.onClick.AddListener(() =>
            {
                if (slot.boundSquad != null && PlayerController.Instance != null)
                {
                    PlayerController.Instance.SelectSquadOnly(slot.boundSquad);
                }
            });
            ms.gameObject.SetActive(false);
            multiSlots.Add(slot);
        }

        RectTransform cmdPanel = CreateSlicedPanel("CommandConsole", root, spPanel, Color.white);
        themedPanels.Add(cmdPanel.GetComponent<Image>());
        AddFactionAccentLine(cmdPanel, true);
        cmdPanel.anchorMin = new Vector2(1f, 0f);
        cmdPanel.anchorMax = new Vector2(1f, 0f);
        cmdPanel.pivot = new Vector2(1f, 0f);
        cmdPanel.anchoredPosition = new Vector2(-14f, 10f);
        cmdPanel.sizeDelta = new Vector2(510f, 212f);

        RectTransform tipBg = CreateSlicedPanel("TooltipBox", cmdPanel, spPanel, new Color(0.95f, 0.95f, 0.95f, 0.97f));
        tipBg.anchorMin = new Vector2(0f, 1f);
        tipBg.anchorMax = new Vector2(1f, 1f);
        tipBg.pivot = new Vector2(0.5f, 0f);
        tipBg.anchoredPosition = new Vector2(0f, 8f);
        tipBg.sizeDelta = new Vector2(0f, 56f);
        tooltipRoot = tipBg.gameObject;
        tooltipText = CreateText("TooltipText", tipBg, "", 14, FontStyles.Normal, ColParchment, TextAlignmentOptions.Left);
        StretchFill(tooltipText.rectTransform, 14f, 8f);
        tooltipRoot.SetActive(false);

        const float slotSize = 84f;
        const float gap = 8f;
        const float topPad = 18f;

        for (int i = 0; i < 4; i++)
        {
            int c = i % 2;
            int r = i / 2;
            orderSlots[i] = BuildSocketSlot($"Order_{i}", cmdPanel, 18f + c * (slotSize + gap), topPad + r * (slotSize + gap), slotSize);
        }

        RectTransform cmdDiv = CreateSolidBox("CmdDiv", cmdPanel, ColDivider);
        cmdDiv.anchorMin = new Vector2(0f, 0.5f);
        cmdDiv.anchorMax = new Vector2(0f, 0.5f);
        cmdDiv.pivot = new Vector2(0.5f, 0.5f);
        cmdDiv.anchoredPosition = new Vector2(207f, 0f);
        cmdDiv.sizeDelta = new Vector2(2f, 168f);

        for (int i = 0; i < 6; i++)
        {
            int c = i % 3;
            int r = i / 3;
            actionSlots[i] = BuildSocketSlot($"Action_{i}", cmdPanel, 222f + c * (slotSize + gap), topPad + r * (slotSize + gap), slotSize);
        }
    }

    private CommandSlot BuildSocketSlot(string name, Transform parent, float x, float yTop, float size)
    {
        RectTransform socketRt = CreateSlicedPanel(name, parent, spSocket, Color.white);
        socketRt.anchorMin = new Vector2(0f, 1f);
        socketRt.anchorMax = new Vector2(0f, 1f);
        socketRt.pivot = new Vector2(0f, 1f);
        socketRt.anchoredPosition = new Vector2(x, -yTop);
        socketRt.sizeDelta = new Vector2(size, size);

        GameObject contentGo = new GameObject("Content", typeof(RectTransform), typeof(Button));
        RectTransform cRt = contentGo.GetComponent<RectTransform>();
        cRt.SetParent(socketRt, false);
        StretchFill(cRt, 4f, 4f);

        Image ico = CreateImage("Icon", cRt, null, Color.white);
        StretchFill(ico.rectTransform, 0f, 0f);
        ico.preserveAspect = true;

        Button btn = contentGo.GetComponent<Button>();
        btn.targetGraphic = ico;
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.16f, 1.18f, 1.12f, 1f);
        cb.pressedColor = new Color(0.76f, 0.78f, 0.75f, 1f);
        cb.disabledColor = new Color(0.42f, 0.42f, 0.42f, 0.78f);
        btn.colors = cb;

        Image activeOutline = CreateImage("ActiveOutline", cRt, spSocketActive, Color.white);
        activeOutline.type = Image.Type.Sliced;
        StretchFill(activeOutline.rectTransform, -4f, -4f);
        activeOutline.raycastTarget = false;
        activeOutline.gameObject.SetActive(false);

        RectTransform hkBg = CreateSolidBox("HotkeyBg", cRt, new Color(0.05f, 0.06f, 0.05f, 0.84f));
        hkBg.anchorMin = new Vector2(0f, 1f);
        hkBg.anchorMax = new Vector2(0f, 1f);
        hkBg.pivot = new Vector2(0f, 1f);
        hkBg.anchoredPosition = new Vector2(2f, -2f);
        hkBg.sizeDelta = new Vector2(21f, 19f);
        hkBg.GetComponent<Image>().raycastTarget = false;

        TMP_Text hkTxt = CreateText("Hotkey", hkBg, "", 13, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        StretchFill(hkTxt.rectTransform, 0f, 0f);
        hkTxt.raycastTarget = false;

        RectTransform costBg = CreateSolidBox("CostBg", cRt, new Color(0.05f, 0.06f, 0.05f, 0.84f));
        costBg.anchorMin = new Vector2(1f, 0f);
        costBg.anchorMax = new Vector2(1f, 0f);
        costBg.pivot = new Vector2(1f, 0f);
        costBg.anchoredPosition = new Vector2(-2f, 2f);
        costBg.sizeDelta = new Vector2(32f, 19f);
        costBg.GetComponent<Image>().raycastTarget = false;

        TMP_Text costTxt = CreateText("Cost", costBg, "", 12, FontStyles.Bold, ColGold, TextAlignmentOptions.Center);
        StretchFill(costTxt.rectTransform, 0f, 0f);
        costTxt.raycastTarget = false;

        var slot = new CommandSlot
        {
            contentRoot = contentGo,
            button = btn,
            icon = ico,
            activeOutline = activeOutline,
            hotkeyBg = hkBg.gameObject,
            hotkeyText = hkTxt,
            costBg = costBg.gameObject,
            costText = costTxt,
        };

        btn.onClick.AddListener(() =>
        {
            RTSAudioManager.PlayUiClick();
            slot.onClick?.Invoke();
        });

        SlotHoverRelay hover = contentGo.AddComponent<SlotHoverRelay>();
        hover.OnEnter = () => hoveredTooltip = slot.tooltip;
        hover.OnExit = () =>
        {
            if (hoveredTooltip == slot.tooltip) hoveredTooltip = null;
        };

        contentGo.SetActive(false);
        return slot;
    }

    private void Update()
    {
        UpdateResources();
        UpdateModeBanner();
        UpdateSelectionAndCommands();
        UpdateReadySquads();
        UpdateTooltip();
        UpdateMinimapMarkers();
        UpdateMinimapCameraFrustum();
    }

    private void UpdateResources()
    {
        BattleManager bm = BattleManager.Instance;
        if (bm == null) return;

        int id = bm.LocalPlayerId;
        UpdateFactionTheme(bm.GetFaction(id));

        int energy = bm.GetEnergy(id);
        int income = bm.GetIncome(id);

        energyValueText.text = energy.ToString();
        energyIncomeText.text = $"{(income >= 0 ? "+" : "")}{income} / мин";
        if (bm.UsesRequisition(id))
        {
            requisitionText.text = $"Рекв.: {bm.GetRequisition(id)}  <size=80%><color=#D6B35C>+{bm.GetRequisitionIncome(id)} / мин</color></size>";
        }
        else
        {
            float bonus = (1f - bm.GetTimeMultiplier(id)) * 100f;
            requisitionText.text = bonus > 0.5f ? $"Посты: время работ −{bonus:0}%" : "Нет Listening Post";
        }

        if (RTSBattleNetSync.IsActive)
        {
            int ping = RTSNetManager.Instance != null ? RTSNetManager.Instance.CurrentPingMs : 0;
            string pingSuffix = ping > 0 ? $"  ·  {ping} ms" : "";
            playerTagText.text = $"{bm.GetPlayerName(id)}{pingSuffix}";
        }
        else
        {
            playerTagText.text = $"{bm.GetPlayerName(id)}  [F1/F2]";
        }
    }

    private void AddFactionAccentLine(RectTransform panel, bool top)
    {
        RectTransform line = CreateSolidBox("FactionAccent", panel, ColEmerald);
        line.anchorMin = new Vector2(0f, top ? 1f : 0f);
        line.anchorMax = new Vector2(1f, top ? 1f : 0f);
        line.pivot = new Vector2(0.5f, top ? 1f : 0f);
        line.offsetMin = new Vector2(10f, top ? -4f : 2f);
        line.offsetMax = new Vector2(-10f, top ? -2f : 4f);
        Image img = line.GetComponent<Image>();
        img.raycastTarget = false;
        factionAccents.Add(img);
    }

    private void UpdateFactionTheme(FactionData faction)
    {
        if (hasAppliedTheme && faction == lastThemedFaction) return;
        hasAppliedTheme = true;
        lastThemedFaction = faction;

        bool isSpaceMarines = faction != null && faction.usesRequisition;
        Color panelTint = isSpaceMarines ? new Color(0.84f, 0.90f, 1.00f, 1f) : Color.white;
        Color accentCol = isSpaceMarines ? new Color(0.32f, 0.62f, 0.96f, 0.88f) : new Color(ColEmerald.r, ColEmerald.g, ColEmerald.b, 0.72f);

        foreach (Image p in themedPanels)
        {
            if (p != null) p.color = panelTint;
        }

        foreach (Image a in factionAccents)
        {
            if (a != null) a.color = accentCol;
        }

        if (emptyEmblemImg != null)
        {
            if (isSpaceMarines)
            {
                Sprite smSprite = faction.mainBuilding != null && faction.mainBuilding.icon != null
                    ? faction.mainBuilding.icon
                    : (faction.startingUnit != null ? faction.startingUnit.icon : spEmblem);
                emptyEmblemImg.sprite = smSprite != null ? smSprite : spEmblem;
                emptyEmblemImg.color = new Color(0.68f, 0.82f, 1f, 0.55f);
            }
            else
            {
                emptyEmblemImg.sprite = spEmblem;
                emptyEmblemImg.color = new Color(0.30f, 0.42f, 0.32f, 0.25f);
            }
        }
    }

    private void UpdateModeBanner()
    {
        PlayerController pc = PlayerController.Instance;
        if (pc == null)
        {
            modeBannerGo.SetActive(false);
            return;
        }

        if (pc.IsFocusAttackMode)
        {
            modeBannerGo.SetActive(true);
            modeBannerBg.color = Color.white;
            modeBannerText.text = "[A] ВЫБОР ЦЕЛИ СТРЕЛЬБЫ — Кликните ЛКМ по врагу (ПКМ / Esc — отмена)";
        }
        else if (pc.IsMoveMode)
        {
            modeBannerGo.SetActive(true);
            modeBannerBg.color = new Color(0.45f, 0.95f, 0.58f, 1f);
            modeBannerText.text = "[M] ДВИЖЕНИЕ — Кликните ЛКМ по точке на карте (ПКМ / Esc — отмена)";
        }
        else if (pc.IsDeployMode)
        {
            modeBannerGo.SetActive(true);
            modeBannerBg.color = new Color(0.45f, 0.95f, 0.58f, 1f);
            modeBannerText.text = $"ПРИЗЫВ: {pc.DeployUnit.unitName} — ЛКМ по видимой точке (ПКМ / Esc — отмена)";
        }
        else if (pc.IsJumpMode)
        {
            modeBannerGo.SetActive(true);
            modeBannerBg.color = new Color(0.55f, 0.75f, 1f, 1f);
            modeBannerText.text = "ПРЫЖОК — Кликните ПКМ, куда приземлиться (ЛКМ / Esc — отмена)";
        }
        else if (pc.IsPlacingBuilding && pc.PlacingBuilding != null)
        {
            modeBannerGo.SetActive(true);
            modeBannerBg.color = new Color(0.55f, 0.95f, 0.70f, 1f);
            modeBannerText.text = $"ПОСТРОЙКА: {pc.PlacingBuilding.buildingName} — ЛКМ поставить (ПКМ / Esc — отмена)";
        }
        else
        {
            modeBannerGo.SetActive(false);
        }
    }

    private readonly List<UnitData> readyKinds = new();

    // Одинаковые отряды — одна иконка с числом. Клик — выбрать точку на карте.
    private void UpdateReadySquads()
    {
        PlayerController pc = PlayerController.Instance;
        BattleManager bm = BattleManager.Instance;
        readyKinds.Clear();
        IReadOnlyList<UnitData> ready = bm != null ? bm.GetReadySquads(bm.LocalPlayerId) : null;
        if (ready != null)
        {
            foreach (UnitData u in ready) if (!readyKinds.Contains(u)) readyKinds.Add(u);
        }

        for (int i = 0; i < readySlots.Length; i++)
        {
            CommandSlot slot = readySlots[i];
            GameObject socket = slot.contentRoot.transform.parent.gameObject;
            bool show = i < readyKinds.Count;
            if (socket.activeSelf != show)
            {
                socket.SetActive(show);
                if (!show && hoveredTooltip == slot.tooltip) hoveredTooltip = null;
            }
            if (!show) continue;

            UnitData unit = readyKinds[i];
            int count = 0;
            foreach (UnitData u in ready) if (u == unit) count++;

            SetSlot(slot, ResolveUnitIcon(unit), "", $"x{count}", true,
                    pc != null && pc.IsDeployMode && pc.DeployUnit == unit,
                    $"{unit.unitName} готовы — нажмите и выберите любую видимую точку карты",
                    () => pc?.BeginDeployMode(unit));
        }
    }

    private void UpdateSelectionAndCommands()
    {
        PlayerController pc = PlayerController.Instance;
        Building building = pc != null ? pc.SelectedBuilding : null;
        Squad squad = pc != null ? pc.PrimarySquad : null;

        HideAllCommandSlots();
        HideMultiSquadStrip();

        if (building != null && building.Data != null)
        {
            BindBuildingView(building, false);
            return;
        }

        if (squad != null && squad.Data != null)
        {
            BindSquadView(squad, pc.SelectedSquads, false);
            return;
        }

        Building enemyBuilding = pc != null ? pc.InspectedEnemyBuilding : null;
        if (enemyBuilding != null && enemyBuilding.Data != null)
        {
            BindBuildingView(enemyBuilding, true);
            return;
        }

        Squad enemySquad = pc != null ? pc.InspectedEnemySquad : null;
        if (enemySquad != null && enemySquad.Data != null)
        {
            BindSquadView(enemySquad, null, true);
            return;
        }

        BindEmptyView();
    }

    private void BindEmptyView()
    {
        portraitImage.enabled = false;
        emptyEmblemGo.SetActive(true);
        portraitBadgeText.text = LocalFactionName();
        titleText.color = ColParchment;
        titleText.text = "Выберите юнит или здание";
        subtitleText.color = ColGold;
        subtitleText.text = "ЛКМ — выбор (или просмотр врага) · Рамка — отряды · ПКМ — приказ";
        hpBarRoot.SetActive(false);
        if (RTSBattleNetSync.IsActive && BattleManager.Instance != null)
        {
            int enemyId = BattleManager.Instance.LocalPlayerId == 0 ? 1 : 0;
            string enemyName = BattleManager.Instance.GetPlayerName(enemyId);
            statsText.text = $"Кнопка [A] — выбор цели стрельбы (фокус без отвлечения)\nСетевой бой 1 на 1  ·  Соперник: {enemyName}";
        }
        else
        {
            statsText.text = "Кнопка [A] — выбор цели стрельбы (фокус без отвлечения)\nF1 / F2 — переключение управления между Player1 и Player2";
        }
        progressRoot.SetActive(false); HideQueueWidget();
        focusTagRoot.SetActive(false);
        rightBayStatusText.color = ColMuted;
        rightBayStatusText.text = "Fata Morgana\n1v1";
    }

    private void BindBuildingView(Building b, bool isEnemy)
    {
        BuildingData d = b.Data;
        Sprite ico = ResolveBuildingIcon(d);
        portraitImage.sprite = ico;
        portraitImage.enabled = ico != null;
        emptyEmblemGo.SetActive(ico == null);

        float cur = b.Health != null ? b.Health.Current : 0f;
        float max = b.Health != null ? Mathf.Max(1f, b.Health.Max) : 1f;
        portraitBadgeText.text = $"{cur:0} / {max:0}";

        string ownerName = BattleManager.Instance != null ? BattleManager.Instance.GetPlayerName(b.PlayerId) : $"P{b.PlayerId + 1}";
        titleText.color = isEnemy ? new Color(1f, 0.72f, 0.68f, 1f) : ColParchment;
        titleText.text = isEnemy ? $"{d.buildingName}  [ВРАГ]" : d.buildingName;
        subtitleText.color = isEnemy ? ColCrimson : ColGold;
        subtitleText.text = isEnemy ? $"{GetBuildingRoleLabel(d, b.PlayerId)} · {ownerName}" : GetBuildingRoleLabel(d, b.PlayerId);

        hpBarRoot.SetActive(true);
        hpFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(cur / max), 1f);
        hpFill.color = isEnemy ? ColCrimson : (cur / max > 0.35f ? ColHpGreen : ColCrimson);
        hpText.text = $"Прочность: {cur:0} / {max:0}";

        string stats = $"Броня: {d.armorType}   ·   Тир: {(BattleManager.Instance != null ? BattleManager.Instance.GetTier(b.PlayerId) : 1)}";
        if (d.energyIncome > 0) stats += $"   ·   Доход энергии: +{d.energyIncome} / мин";
        if (d.requisitionIncome > 0) stats += $"   ·   Реквизиция: +{d.requisitionIncome} / мин";
        if (d.timeReductionPercent > 0f) stats += $"\nНайм, стройка и исследования: время −{d.timeReductionPercent:0}%";
        if (d.weapon.CanShoot) stats += $"\nОборона: урон {d.weapon.damage:0}   ·   дальность {d.weapon.range:0}";
        statsText.text = stats;

        focusTagRoot.SetActive(false);

        if (isEnemy)
        {
            progressRoot.SetActive(false); HideQueueWidget();
            rightBayStatusText.color = ColCrimson;
            rightBayStatusText.text = $"ВРАГ\n{ownerName}";
            return;
        }

        rightBayStatusText.color = ColMuted;
        if (!b.IsConstructed)
        {
            // Недострой: полоска прогресса стройки.
            HideQueueWidget();
            progressRoot.SetActive(true);
            progressFill.rectTransform.anchorMax = new Vector2(b.ConstructionProgress, 1f);
            progressText.text = $"Стройка: {Mathf.FloorToInt(b.ConstructionProgress * 100f)}% — осталось {b.ConstructionRemaining:0} с";
            rightBayStatusText.text = "Строится";
        }
        else if (b.CurrentItem != null)
        {
            progressRoot.SetActive(false);
            ShowQueue(b);
        }
        else
        {
            progressRoot.SetActive(false); HideQueueWidget();
            rightBayStatusText.text = d.buildingType == BuildingType.Production ? "Производство\nготово"
                : d.energyIncome > 0 ? $"Энергия\n+{d.energyIncome}/мин"
                : d.requisitionIncome > 0 ? $"Реквизиция\n+{d.requisitionIncome}/мин"
                : "Построено";
        }

        List<UnitData> units = GetProducibleUnits(d);
        string[] keys = { "Q", "W", "E", "R", "T" };

        for (int i = 0; i < units.Count && i < 5; i++)
        {
            UnitData u = units[i];
            if (u == null) continue;

            bool canOrder = b.CanOrder(u, out string reason);
            string hk = i < keys.Length ? keys[i] : "";
            string costStr = u.Price.ToShortString();
            string tip = $"Заказать: {u.unitName} [{hk}] — Цена: {u.Price} · Время: {u.buildTime / BattleManager.WorkSpeed(b.PlayerId):0} с" +
                         (canOrder ? "" : $" ({reason})");

            SetSlot(actionSlots[i], ResolveUnitIcon(u), hk, costStr, canOrder, false, tip, () => b.Order(u));
        }

        // Исследования здания (Тир, улучшения) — в левой части панели приказов.
        List<UpgradeData> ups = d.researchableUpgrades;
        string[] rKeys = { "Z", "C", "V", "N" };
        BattleManager bmR = BattleManager.Instance;
        for (int i = 0; ups != null && i < ups.Count && i < orderSlots.Length; i++)
        {
            UpgradeData up = ups[i];
            if (up == null) continue;

            bool done = bmR != null && bmR.HasUpgrade(b.PlayerId, up);
            bool can = b.CanResearch(up, out string why);
            string hk = rKeys[i];
            string tipR = $"{up.upgradeName} [{hk}] — Цена: {up.Price} · Время: {up.ResearchDuration / BattleManager.WorkSpeed(b.PlayerId):0} с" +
                          (string.IsNullOrEmpty(up.description) ? "" : " — " + up.description) +
                          (can ? "" : $" ({why})");

            SetSlot(orderSlots[i], up.icon != null ? up.icon : spCmdBuild, hk, done ? "OK" : up.Price.ToShortString(),
                    can, done, tipR, () => b.Research(up));
        }

        if (b.QueueCount > 0)
        {
            SetSlot(
                actionSlots[5],
                spCmdCancel,
                "X",
                "",
                true,
                false,
                "Отмена [X] — Отменить последний заказ в очереди и вернуть ресурсы",
                () => b.CancelLastOrder());
        }
    }

    private void BindSquadView(Squad squad, IReadOnlyList<Squad> allSelected, bool isEnemy)
    {
        UnitData d = squad.Data;
        Sprite ico = ResolveUnitIcon(d);
        portraitImage.sprite = ico;
        portraitImage.enabled = ico != null;
        emptyEmblemGo.SetActive(ico == null);

        float curHp = 0f;
        float maxHp = Mathf.Max(1f, d.maxHealth * Mathf.Max(1, squad.Count));
        foreach (RTSUnit m in squad.Members)
        {
            if (m != null && m.Health != null) curHp += m.Health.Current;
        }

        float ratio = Mathf.Clamp01(curHp / maxHp);
        portraitBadgeText.text = $"Отряд {squad.Count} / {squad.MaxSquadSize}";

        string ownerName = BattleManager.Instance != null ? BattleManager.Instance.GetPlayerName(squad.PlayerId) : $"P{squad.PlayerId + 1}";
        titleText.color = isEnemy ? new Color(1f, 0.72f, 0.68f, 1f) : ColParchment;
        titleText.text = isEnemy ? $"{d.unitName}  [ВРАГ]" : d.unitName;
        subtitleText.color = isEnemy ? ColCrimson : ColGold;
        subtitleText.text = isEnemy ? $"{GetUnitRoleLabel(d, squad.PlayerId)} · {ownerName}" : GetUnitRoleLabel(d, squad.PlayerId);

        hpBarRoot.SetActive(true);
        hpFill.rectTransform.anchorMax = new Vector2(ratio, 1f);
        hpFill.color = isEnemy ? ColCrimson : (ratio > 0.35f ? ColHpGreen : ColCrimson);
        hpText.text = $"ХП отряда: {curHp:0} / {maxHp:0}";

        string stats = $"Броня: {d.armorType}   ·   Скорость: {d.moveSpeed:0.0}";
        if (d.weapon.CanShoot) stats += $"\nОружие: урон {d.weapon.damage * squad.Bonuses.RangedMul:0}   ·   дальность {squad.WeaponRange:0}";
        else if (squad.HasMelee) stats += $"\nБлижний бой: урон {d.melee.damage * squad.Bonuses.MeleeMul:0}";
        statsText.text = stats;

        if (isEnemy)
        {
            progressRoot.SetActive(false); HideQueueWidget();
            focusTagRoot.SetActive(false);
            rightBayStatusText.color = ColCrimson;
            rightBayStatusText.text = $"ВРАГ\n{ownerName}\n{squad.Count} / {squad.MaxSquadSize}";
            return;
        }

        rightBayStatusText.color = ColMuted;

        if (squad.IsWaking)
        {
            HideQueueWidget();
            focusTagRoot.SetActive(false);
            progressRoot.SetActive(true);
            progressFill.rectTransform.anchorMax = new Vector2(1f - Mathf.Clamp01(squad.WakeRemaining / Mathf.Max(0.1f, d.wakeUpTime)), 1f);
            progressText.text = $"Пробуждение: {squad.WakeRemaining:0} с — неуязвимы";
        }
        else if (squad.IsInPulse && d.weapon.CanShoot)
        {
            HideQueueWidget();
            progressRoot.SetActive(false);
            focusTagRoot.SetActive(true);
            focusTagText.text = squad.HasMelee
                ? "SOLAR PULSE — в круге стрелять нельзя, только ближний бой"
                : "SOLAR PULSE — в круге стрелять нельзя, уводите отряд";
        }
        else if (squad.IsTiedUp && d.weapon.CanShoot)
        {
            HideQueueWidget();
            progressRoot.SetActive(false);
            focusTagRoot.SetActive(true);
            focusTagText.text = squad.HasMelee
                ? "СВЯЗАНЫ БОЕМ — стрелять нельзя, отряд отбивается врукопашную"
                : "СВЯЗАНЫ БОЕМ — стрелять нельзя, уводите отряд";
        }
        else if (squad.Builder != null && squad.Builder.IsBuilding && squad.Builder.CurrentBuilding != null)
        {
            HideQueueWidget();
            float p = Mathf.Clamp01(squad.Builder.Progress / Mathf.Max(0.1f, squad.Builder.Duration));
            progressRoot.SetActive(true);
            focusTagRoot.SetActive(false);
            progressFill.rectTransform.anchorMax = new Vector2(p, 1f);
            progressText.text = $"Строит: {squad.Builder.CurrentBuilding.buildingName} — {squad.Builder.Progress:0}/{squad.Builder.Duration:0} с";
        }
        else if (squad.ReinforceQueue > 0)
        {
            // Пополнение показывается так же, как производство юнитов в здании.
            progressRoot.SetActive(false);
            focusTagRoot.SetActive(false);
            Sprite icon = ResolveUnitIcon(d);
            ShowQueueWidget(icon, squad.ReinforceProgress, squad.ReinforceRemaining, null, squad.ReinforceQueue - 1, icon,
                            $"Пополнение в очереди: {squad.ReinforceQueue}   ·   бойцов {squad.Count} / {squad.MaxSquadSize}");
        }
        else if (squad.CaptureTarget != null)
        {
            StrategicPoint sp = squad.CaptureTarget;
            bool lowering = sp.FlagPlayerId >= 0 && sp.FlagPlayerId != squad.PlayerId;
            HideQueueWidget();
            focusTagRoot.SetActive(false);
            progressRoot.SetActive(true);
            progressFill.rectTransform.anchorMax = new Vector2(sp.FlagProgress, 1f);
            progressText.text = !squad.IsCapturing ? "Идёт захватывать точку"
                : lowering ? $"Опускает чужой флаг: {sp.FlagProgress * 100f:0}%"
                : $"Захват точки: {sp.FlagProgress * 100f:0}%";
        }
        else if (squad.HasFocusTarget)
        {
            progressRoot.SetActive(false); HideQueueWidget();
            focusTagRoot.SetActive(true);
            focusTagText.text = $"[A] ФОКУС ЦЕЛИ: {squad.FocusTarget.name} — отряд не отвлекается";
        }
        else
        {
            progressRoot.SetActive(false); HideQueueWidget();
            focusTagRoot.SetActive(false);
        }

        if (allSelected != null && allSelected.Count > 1)
        {
            HideQueueWidget();
            rightBayStatusText.text = "";
            for (int i = 0; i < multiSlots.Count && i < allSelected.Count; i++)
            {
                Squad s = allSelected[i];
                if (s == null || s.Data == null) continue;
                MultiSquadSlot ms = multiSlots[i];
                ms.boundSquad = s;
                ms.icon.sprite = ResolveUnitIcon(s.Data);
                ms.countText.text = $"{s.Count}";
                ms.border.sprite = s == squad ? spSocketActive : spSocket;
                ms.root.SetActive(true);
            }
        }
        else
        {
            if (squad.ReinforceQueue == 0) rightBayStatusText.text = squad.HasFocusTarget
                ? "ФОКУС\nАКТИВЕН"
                : $"Бойцов\n{squad.Count} / {squad.MaxSquadSize}";
        }

        if (squad.IsWaking) return; // приказов ещё не слушаются

        PlayerController pc = PlayerController.Instance;

        SetSlot(
            orderSlots[0],
            spCmdMove,
            "M",
            "",
            true,
            pc != null && pc.IsMoveMode,
            "Движение [M] — Отправить выделенные отряды в точку (или ПКМ по земле)",
            () => pc?.BeginMoveMode());

        SetSlot(
            orderSlots[1],
            spCmdStop,
            "S",
            "",
            true,
            false,
            "Стоп [S] — Немедленно остановить отряд и сбросить фокус цели",
            () => pc?.IssueStopCommand());

        bool canFocus = squad.CanFight;
        if (!canFocus && allSelected != null)
        {
            foreach (Squad s in allSelected)
            {
                if (s != null && s.Data != null && s.CanFight) { canFocus = true; break; }
            }
        }

        if (canFocus)
        {
            SetSlot(
                orderSlots[2],
                spCmdAttack,
                "A",
                "",
                true,
                pc != null && pc.IsFocusAttackMode,
                "Выбор цели [A] — Сосредоточить атаку на одном враге (не отвлекаться на других)",
                () => pc?.BeginFocusAttackMode());
        }

        // Переключатель режима боя (только у отрядов, у которых есть и стрельба, и мили).
        if (squad.CanToggleMode)
        {
            bool melee = squad.Mode == CombatMode.Melee;
            SetSlot(
                actionSlots[0],
                spCmdAttack,
                "F",
                melee ? "МИЛИ" : "ДАЛЬН",
                true,
                melee,
                $"Режим боя [F] — сейчас: {(melee ? "ближний (бежит в рукопашную)" : "дальний (стреляет с дистанции)")}. Нажмите, чтобы переключить",
                () => { foreach (Squad s in pc.SelectedSquads) if (s != null) s.ToggleCombatMode(); });
        }

        SkillData jump = squad.JumpSkill;
        if (jump != null)
        {
            bool ready = squad.CanJump(out string jReason);
            SetSlot(
                actionSlots[squad.CanToggleMode ? 1 : 0],
                jump.icon,
                jump.hotkey.ToString(),
                squad.JumpCooldownLeft > 0f ? $"{Mathf.CeilToInt(squad.JumpCooldownLeft)}" : jump.Price.ToShortString(),
                ready,
                (pc != null && pc.IsJumpMode) || squad.IsWalkingToJump,
                $"{jump.skillName} [{jump.hotkey}] — {jump.description} Радиус {squad.JumpRange:0} м, перезарядка {jump.cooldown:0} с" +
                (ready ? "" : $" ({jReason})"),
                () => pc?.BeginJumpMode());
        }

        SkillData pulse = squad.PulseSkill;
        if (pulse != null)
        {
            bool ready = squad.CanPulse(out string pReason);
            SetSlot(
                actionSlots[(squad.CanToggleMode ? 1 : 0) + (jump != null ? 1 : 0)],
                pulse.icon,
                pulse.hotkey.ToString(),
                squad.PulseCooldownLeft > 0f ? $"{Mathf.CeilToInt(squad.PulseCooldownLeft)}" : pulse.Price.ToShortString(),
                ready,
                squad.IsCasting,
                $"{pulse.skillName} [{pulse.hotkey}] — {pulse.description} Радиус {squad.PulseRadius:0} м, держится {pulse.effectDuration:0} с, " +
                $"перезарядка {pulse.cooldown:0} с" + (ready ? "" : $" ({pReason})"),
                () => pc?.PulseSelected());
        }

        if (squad.CanEverReinforce)
        {
            bool canReinf = squad.CanReinforce(out string rReason);
            string costTxt = d.ReinforcePrice.ToShortString();
            string tip = $"Пополнить отряд [R] — Добавить бойца ({squad.Count}/{squad.MaxSquadSize}), цена: {d.ReinforcePrice}" +
                         (canReinf ? "" : $" ({rReason})");
            SetSlot(orderSlots[3], spCmdReinforce, "R", costTxt, canReinf, false, tip, () => squad.RequestReinforce());
        }

        if (squad.Builder != null)
        {
            List<BuildingData> buildings = GetBuildableBuildings(d);
            BattleManager bm = BattleManager.Instance;
            string[] bKeys = { "B", "G", "H", "J" };

            for (int i = 0; i < buildings.Count && i < 6; i++)
            {
                BuildingData bd = buildings[i];
                if (bd == null) continue;

                int pid = bm != null ? bm.LocalPlayerId : squad.PlayerId;
                ResourceCost price = bd.GetPrice(pid);
                bool okLimit = SquadBuilder.CanAffordAndLimit(bd, pid, out string why);
                bool canBuild = !squad.Builder.IsBuilding && okLimit;
                bool placingThis = pc != null && pc.IsPlacingBuilding && pc.PlacingBuilding == bd;
                string hk = i < bKeys.Length ? bKeys[i] : "";
                string tip = $"Построить: {bd.buildingName} [{hk}] — Цена: {price} · {bd.ConstructionDuration / BattleManager.WorkSpeed(pid):0} с" +
                             (bd.energyIncome > 0 ? $" · +{bd.energyIncome} эн./мин" : "") +
                             (bd.requisitionIncome > 0 ? $" · +{bd.requisitionIncome} рекв./мин" : "") +
                             (bd.timeReductionPercent > 0f ? $" · время работ −{bd.timeReductionPercent:0}%" : "") +
                             (bd.RequiresStrategicPoint ? " · только на захваченной точке" : "") +
                             (squad.Builder.IsBuilding ? " (строители заняты)" : "") +
                             (!okLimit ? $" ({why})" : "");

                SetSlot(
                    actionSlots[i],
                    ResolveBuildingIcon(bd) ?? spCmdBuild,
                    hk,
                    price.ToShortString(),
                    canBuild,
                    placingThis,
                    tip,
                    () => pc?.BeginBuildPlacement(squad.Builder, bd));
            }
        }
    }

    private void HideAllCommandSlots()
    {
        for (int i = 0; i < orderSlots.Length; i++) HideSlot(orderSlots[i]);
        for (int i = 0; i < actionSlots.Length; i++) HideSlot(actionSlots[i]);
    }

    private static void HideSlot(CommandSlot s)
    {
        if (s == null) return;
        s.onClick = null;
        s.tooltip = null;
        if (s.contentRoot.activeSelf) s.contentRoot.SetActive(false);
    }

    private static void SetSlot(CommandSlot s, Sprite icon, string hotkey, string cost, bool interactable, bool activeHighlight, string tooltip, Action onClick)
    {
        if (s == null) return;
        if (!s.contentRoot.activeSelf) s.contentRoot.SetActive(true);

        s.onClick = onClick;
        s.tooltip = tooltip;
        s.button.interactable = interactable;
        s.icon.sprite = icon;
        s.icon.enabled = icon != null;
        s.icon.color = interactable ? Color.white : new Color(0.45f, 0.45f, 0.45f, 0.8f);

        s.activeOutline.gameObject.SetActive(activeHighlight);

        bool hasHk = !string.IsNullOrEmpty(hotkey);
        s.hotkeyBg.SetActive(hasHk);
        if (hasHk) s.hotkeyText.text = hotkey;

        bool hasCost = !string.IsNullOrEmpty(cost);
        s.costBg.SetActive(hasCost);
        if (hasCost) s.costText.text = cost;
    }

    private void HideMultiSquadStrip()
    {
        foreach (MultiSquadSlot ms in multiSlots)
        {
            ms.boundSquad = null;
            if (ms.root.activeSelf) ms.root.SetActive(false);
        }
    }

    private void UpdateTooltip()
    {
        bool show = !string.IsNullOrEmpty(hoveredTooltip);
        if (tooltipRoot.activeSelf != show) tooltipRoot.SetActive(show);
        if (show) tooltipText.text = hoveredTooltip;
    }

    private void NavigateCameraFromMinimap(Vector2 normalizedUv)
    {
        RTSCameraController cam = FindFirstObjectByType<RTSCameraController>();
        if (cam == null) return;

        Vector2 min = FataMorganaTerrain.Instance != null ? FataMorganaTerrain.Instance.BoundsMin : new Vector2(-128f, -128f);
        Vector2 max = FataMorganaTerrain.Instance != null ? FataMorganaTerrain.Instance.BoundsMax : new Vector2(128f, 128f);

        float wx = Mathf.Lerp(min.x, max.x, Mathf.Clamp01(normalizedUv.x));
        float wz = Mathf.Lerp(min.y, max.y, Mathf.Clamp01(normalizedUv.y));
        float wy = 4f;
        if (Physics.Raycast(new Vector3(wx, 150f, wz), Vector3.down, out RaycastHit hit, 300f))
        {
            wy = hit.point.y;
        }

        cam.FocusOn(new Vector3(wx, wy, wz));
    }

    private void UpdateMinimapMarkers()
    {
        if (minimapMarkersRoot == null) return;

        FogOfWarManager fow = FogOfWarManager.Instance;
        if (minimapFogOverlay != null)
        {
            bool showFog = fow != null && fow.FogEnabled && fow.FogTexture != null;
            if (minimapFogOverlay.gameObject.activeSelf != showFog) minimapFogOverlay.gameObject.SetActive(showFog);
            if (showFog && minimapFogOverlay.texture != fow.FogTexture) minimapFogOverlay.texture = fow.FogTexture;
        }

        Vector2 min = FataMorganaTerrain.Instance != null ? FataMorganaTerrain.Instance.BoundsMin : new Vector2(-128f, -128f);
        Vector2 max = FataMorganaTerrain.Instance != null ? FataMorganaTerrain.Instance.BoundsMax : new Vector2(128f, 128f);
        int localId = BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : 0;

        int used = 0;

        // Точки цветом владельца: ничья — золотая, своя — зелёная, вражеская — красная.
        foreach (StrategicPoint sp in StrategicPoint.All)
        {
            if (sp == null) continue;
            Color c = sp.OwnerId < 0 ? ColGold : sp.OwnerId == localId ? ColEmerald : ColCrimson;
            PlaceMinimapDot(ref used, sp.transform.position, min, max, c, 7f);
        }

        if (StrategicPoint.All.Count == 0 && FataMorganaTerrain.Instance != null && FataMorganaTerrain.Instance.Data != null)
        {
            var pts = FataMorganaTerrain.Instance.Data.strategicPoints;
            if (pts != null)
            {
                for (int i = 0; i < pts.Length; i++)
                {
                    PlaceMinimapDot(ref used, pts[i].ToVector3(), min, max, ColGold, 5f);
                }
            }
        }

        foreach (Building b in Building.All)
        {
            if (b == null) continue;
            if (b.PlayerId != localId && fow != null && !fow.IsPositionVisible(b.transform.position)) continue;
            Color col = b.PlayerId == localId ? ColEmerald : ColCrimson;
            PlaceMinimapDot(ref used, b.transform.position, min, max, col, 9f);
        }

        foreach (Squad s in Squad.All)
        {
            if (s == null || s.Count == 0) continue;
            if (s.PlayerId != localId && fow != null && !fow.IsPositionVisible(s.Center)) continue;
            Color col = s.PlayerId == localId ? new Color(0.45f, 0.96f, 0.62f, 1f) : new Color(1f, 0.35f, 0.28f, 1f);
            PlaceMinimapDot(ref used, s.Center, min, max, col, 6f);
        }

        for (int i = used; i < markerPool.Count; i++)
        {
            if (markerPool[i].gameObject.activeSelf) markerPool[i].gameObject.SetActive(false);
        }
    }

    private void UpdateMinimapCameraFrustum()
    {
        if (minimapFrustum == null) return;
        Camera cam = Camera.main;
        if (cam == null) return;

        Vector2 min = FataMorganaTerrain.Instance != null ? FataMorganaTerrain.Instance.BoundsMin : new Vector2(-128f, -128f);
        Vector2 max = FataMorganaTerrain.Instance != null ? FataMorganaTerrain.Instance.BoundsMax : new Vector2(128f, 128f);

        float planeY = 4f;
        Ray centerRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (Physics.Raycast(centerRay, out RaycastHit hit, 300f))
        {
            planeY = hit.point.y;
        }

        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));

        Vector2 uvBL = ViewportToMinimapUv(cam, 0f, 0f, groundPlane, min, max);
        Vector2 uvBR = ViewportToMinimapUv(cam, 1f, 0f, groundPlane, min, max);
        Vector2 uvTR = ViewportToMinimapUv(cam, 1f, 1f, groundPlane, min, max);
        Vector2 uvTL = ViewportToMinimapUv(cam, 0f, 1f, groundPlane, min, max);

        minimapFrustum.SetCorners(uvBL, uvBR, uvTR, uvTL);
    }

    private static Vector2 ViewportToMinimapUv(Camera cam, float vx, float vy, Plane plane, Vector2 min, Vector2 max)
    {
        Ray ray = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
        Vector3 worldPoint;
        if (plane.Raycast(ray, out float enter) && enter > 0f && enter < 500f)
        {
            worldPoint = ray.GetPoint(enter);
        }
        else
        {
            worldPoint = ray.origin + ray.direction * 120f;
        }

        float u = (worldPoint.x - min.x) / Mathf.Max(1f, max.x - min.x);
        float v = (worldPoint.z - min.y) / Mathf.Max(1f, max.y - min.y);
        return new Vector2(u, v);
    }

    private void PlaceMinimapDot(ref int used, Vector3 worldPos, Vector2 min, Vector2 max, Color color, float size)
    {
        if (used >= markerPool.Count)
        {
            Image dot = CreateImage($"Dot_{used}", minimapMarkersRoot, null, color);
            dot.raycastTarget = false;
            markerPool.Add(dot);
        }

        Image img = markerPool[used++];
        if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
        img.color = color;

        float u = Mathf.InverseLerp(min.x, max.x, worldPos.x);
        float v = Mathf.InverseLerp(min.y, max.y, worldPos.z);

        RectTransform rt = img.rectTransform;
        rt.anchorMin = new Vector2(u, v);
        rt.anchorMax = new Vector2(u, v);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(size, size);
    }

    private List<UnitData> GetProducibleUnits(BuildingData d)
    {
        if (d.producibleUnits != null && d.producibleUnits.Count > 0)
        {
            return d.producibleUnits;
        }

        // Запасной список — только для главного здания. Пустой список у других (Summoning Core) значит «никого не нанимает».
        var fallback = new List<UnitData>();
        if (d.buildingType == BuildingType.Production && d.keepsPlayerAlive)
        {
            if (scarabsData != null) fallback.Add(scarabsData);
            if (warriorsData != null) fallback.Add(warriorsData);
            if (lordData != null) fallback.Add(lordData);
        }

        return fallback;
    }

    private List<BuildingData> GetBuildableBuildings(UnitData d)
    {
        if (d.buildableBuildings != null && d.buildableBuildings.Count > 0)
        {
            return d.buildableBuildings;
        }

        var fallback = new List<BuildingData>();
        if (plasmaGeneratorData != null) fallback.Add(plasmaGeneratorData);
        return fallback;
    }

    // Как в DoW: справа — иконка того, что сейчас строится (юнит или пополнение), «77%», время и полоска,
    // ниже — иконки очереди. В центре панели — надпись «В очереди N / M».
    private void BuildQueueWidget(RectTransform rightBay, RectTransform infoPanel, float centerLeft)
    {
        RectTransform w = new GameObject("ProductionQueue", typeof(RectTransform)).GetComponent<RectTransform>();
        w.SetParent(rightBay, false);
        w.anchorMin = w.anchorMax = w.pivot = new Vector2(0f, 1f);
        w.anchoredPosition = new Vector2(4f, -4f);
        w.sizeDelta = new Vector2(160f, 168f);
        queueRoot = w.gameObject;

        RectTransform frame = CreateSolidBox("CurrentFrame", w, new Color(0.05f, 0.07f, 0.06f, 0.96f));
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0f, 1f);
        frame.anchoredPosition = new Vector2(2f, -2f);
        frame.sizeDelta = new Vector2(58f, 58f);

        queueCurrentIcon = CreateImage("CurrentIcon", frame, null, Color.white);
        StretchFill(queueCurrentIcon.rectTransform, 3f, 3f);
        queueCurrentIcon.preserveAspect = true;

        // Тёмная шторка сверху уходит вверх по мере постройки.
        Image shade = CreateImage("BuildShade", frame, null, new Color(0f, 0f, 0f, 0.6f));
        queueCurrentShade = shade.rectTransform;
        queueCurrentShade.anchorMin = new Vector2(0f, 0f);
        queueCurrentShade.anchorMax = new Vector2(1f, 1f);
        queueCurrentShade.offsetMin = new Vector2(3f, 3f);
        queueCurrentShade.offsetMax = new Vector2(-3f, -3f);

        queuePercentText = CreateText("Percent", w, "", 18, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        RectTransform pr = queuePercentText.rectTransform;
        pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0f, 1f);
        pr.anchoredPosition = new Vector2(66f, -2f);
        pr.sizeDelta = new Vector2(92f, 58f);

        RectTransform barBg = CreateSolidBox("Bar", w, new Color(0.05f, 0.07f, 0.06f, 0.96f));
        barBg.anchorMin = barBg.anchorMax = barBg.pivot = new Vector2(0f, 1f);
        barBg.anchoredPosition = new Vector2(2f, -64f);
        barBg.sizeDelta = new Vector2(156f, 8f);
        Image barFill = CreateImage("Fill", barBg, null, new Color(1f, 0.72f, 0.18f, 1f));
        queueBarFill = barFill.rectTransform;
        queueBarFill.anchorMin = new Vector2(0f, 0f);
        queueBarFill.anchorMax = new Vector2(0.5f, 1f);
        queueBarFill.offsetMin = new Vector2(1f, 1f);
        queueBarFill.offsetMax = new Vector2(-1f, -1f);

        // Очередь: до 8 иконок в два ряда по 4.
        for (int i = 0; i < 8; i++)
        {
            RectTransform slot = CreateSolidBox($"Queued{i}", w, new Color(0.05f, 0.07f, 0.06f, 0.96f));
            slot.anchorMin = slot.anchorMax = slot.pivot = new Vector2(0f, 1f);
            slot.anchoredPosition = new Vector2(2f + (i % 4) * 39f, -78f - (i / 4) * 40f);
            slot.sizeDelta = new Vector2(36f, 36f);

            Image ic = CreateImage("Icon", slot, null, Color.white);
            StretchFill(ic.rectTransform, 2f, 2f);
            ic.preserveAspect = true;
            queueSmallIcons.Add(ic);
        }

        queueRoot.SetActive(false);

        centerQueueText = CreateText("QueueInfo", infoPanel, "", 15, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        RectTransform ct = centerQueueText.rectTransform;
        ct.anchorMin = ct.anchorMax = ct.pivot = new Vector2(0f, 0f);
        ct.anchoredPosition = new Vector2(centerLeft, 18f);
        ct.sizeDelta = new Vector2(532f, 28f);
        centerQueueText.gameObject.SetActive(false);
    }

    // Показать виджет очереди. queuedCount — сколько ждёт после текущего.
    private void ShowQueueWidget(Sprite current, float progress, float remaining,
                                 IReadOnlyList<Sprite> queuedIcons, int queuedCount, Sprite queuedSprite, string centerText)
    {
        if (queueRoot == null) return;

        queueRoot.SetActive(true);
        rightBayStatusText.text = "";

        float p = Mathf.Clamp01(progress);
        queueCurrentIcon.sprite = current;
        queueCurrentShade.anchorMin = new Vector2(0f, p);
        queuePercentText.text = $"{Mathf.FloorToInt(p * 100f)}%\n<size=14>{remaining:0.0} с</size>";
        queueBarFill.anchorMax = new Vector2(p, 1f);

        for (int i = 0; i < queueSmallIcons.Count; i++)
        {
            bool has = i < queuedCount;
            queueSmallIcons[i].transform.parent.gameObject.SetActive(has);
            if (!has) continue;
            queueSmallIcons[i].sprite = queuedIcons != null && i < queuedIcons.Count
                ? queuedIcons[i]
                : queuedSprite;
        }

        centerQueueText.gameObject.SetActive(true);
        centerQueueText.text = centerText;
    }

    private void HideQueueWidget()
    {
        if (queueRoot != null) queueRoot.SetActive(false);
        if (centerQueueText != null) centerQueueText.gameObject.SetActive(false);
    }

    private void ShowQueue(Building b)
    {
        if (b.CurrentItem == null)
        {
            HideQueueWidget();
            return;
        }

        var icons = new List<Sprite>();
        for (int i = 1; i < b.QueueCount; i++) icons.Add(ResolveItemIcon(b.Queue[i]));

        string what = b.CurrentItem.upgrade != null ? $"Исследование: {b.CurrentItem.Name}   ·   " : "";
        ShowQueueWidget(ResolveItemIcon(b.CurrentItem), b.ProductionProgress, b.RemainingTime,
                        icons, b.QueueCount - 1, null, $"{what}В очереди: {b.QueueCount} / {b.Data.maxQueue}");
    }

    private Sprite ResolveItemIcon(Building.QueueItem item)
    {
        if (item == null) return null;
        if (item.unit != null) return ResolveUnitIcon(item.unit);
        return item.upgrade != null && item.upgrade.icon != null ? item.upgrade.icon : spCmdBuild;
    }

    private Sprite ResolveUnitIcon(UnitData d)
    {
        if (d == null) return null;
        if (d.icon != null) return d.icon;

        string n = d.unitName.ToLowerInvariant();
        if (n.Contains("scarab")) return spScarabs;
        if (n.Contains("warrior")) return spWarriors;
        if (n.Contains("lord")) return spLord;
        return spWarriors;
    }

    private Sprite ResolveBuildingIcon(BuildingData d)
    {
        if (d == null) return null;
        if (d.icon != null) return d.icon;

        string n = d.buildingName.ToLowerInvariant();
        if (n.Contains("monolith")) return spMonolith;
        if (n.Contains("plasma") || n.Contains("generator") || n.Contains("energy")) return spGenerator;
        return spMonolith;
    }

    private static string LocalFactionName()
    {
        BattleManager bm = BattleManager.Instance;
        FactionData f = bm != null ? bm.GetFaction(bm.LocalPlayerId) : null;
        return f != null ? f.DisplayName.ToUpperInvariant() : "";
    }

    // «Некронов», «Космодесанта» — из FactionData.
    private static string FactionGenitive(int playerId)
    {
        FactionData f = BattleManager.Instance != null ? BattleManager.Instance.GetFaction(playerId) : null;
        return f != null ? f.NameGenitive : "";
    }

    private static string GetUnitRoleLabel(UnitData d, int playerId)
    {
        string of = FactionGenitive(playerId);
        if (d.armorType == ArmorType.Commander || d.armorType == ArmorType.Lord) return $"Командир {of}";
        return d.unitType switch
        {
            UnitType.Builder => $"Строители {of}",
            UnitType.Infantry => $"Пехота {of}",
            UnitType.HeavyInfantry => $"Элита {of}",
            UnitType.Vehicle => $"Техника {of}",
            UnitType.HeavyVehicle => $"Тяжёлая техника {of}",
            _ => $"Юнит {of}",
        };
    }

    private static string GetBuildingRoleLabel(BuildingData d, int playerId)
    {
        return d.buildingType switch
        {
            BuildingType.Production => d.producibleUnits != null && d.producibleUnits.Count > 0 ? "Производство отрядов" : "Производство",
            BuildingType.EnergyCore => "Энергетическая постройка",
            BuildingType.Defense => "Оборонительная турель",
            BuildingType.ObservationPost => "Пост на стратегической точке",
            _ => $"Здание {FactionGenitive(playerId)}",
        };
    }

    private RectTransform CreateSlicedPanel(string name, Transform parent, Sprite sprite, Color color)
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

    private class SlotHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action OnEnter;
        public Action OnExit;
        public void OnPointerEnter(PointerEventData eventData) => OnEnter?.Invoke();
        public void OnPointerExit(PointerEventData eventData) => OnExit?.Invoke();
    }

    private class MinimapClickHandler : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public Action<Vector2> OnMinimapNavigate;
        private RectTransform rt;

        private void Awake() => rt = GetComponent<RectTransform>();

        public void OnPointerDown(PointerEventData eventData) => Forward(eventData);
        public void OnDrag(PointerEventData eventData) => Forward(eventData);

        private void Forward(PointerEventData eventData)
        {
            if (rt == null || OnMinimapNavigate == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                Rect rect = rt.rect;
                float u = (local.x - rect.x) / Mathf.Max(1f, rect.width);
                float v = (local.y - rect.y) / Mathf.Max(1f, rect.height);
                OnMinimapNavigate.Invoke(new Vector2(u, v));
            }
        }
    }

    private class MinimapFrustumGraphic : MaskableGraphic
    {
        private readonly Vector2[] uvCorners = new Vector2[4];
        private bool hasCorners;
        private const float LineThickness = 1.8f;

        public void SetCorners(Vector2 bl, Vector2 br, Vector2 tr, Vector2 tl)
        {
            uvCorners[0] = bl;
            uvCorners[1] = br;
            uvCorners[2] = tr;
            uvCorners[3] = tl;
            hasCorners = true;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!hasCorners) return;

            Rect r = rectTransform.rect;
            Vector2 p0 = new Vector2(r.xMin + uvCorners[0].x * r.width, r.yMin + uvCorners[0].y * r.height);
            Vector2 p1 = new Vector2(r.xMin + uvCorners[1].x * r.width, r.yMin + uvCorners[1].y * r.height);
            Vector2 p2 = new Vector2(r.xMin + uvCorners[2].x * r.width, r.yMin + uvCorners[2].y * r.height);
            Vector2 p3 = new Vector2(r.xMin + uvCorners[3].x * r.width, r.yMin + uvCorners[3].y * r.height);

            AddEdge(vh, p0, p1);
            AddEdge(vh, p1, p2);
            AddEdge(vh, p2, p3);
            AddEdge(vh, p3, p0);
        }

        private void AddEdge(VertexHelper vh, Vector2 a, Vector2 b)
        {
            Vector2 dir = b - a;
            float len = dir.magnitude;
            if (len < 0.01f) return;

            Vector2 perp = new Vector2(-dir.y, dir.x) / len * (LineThickness * 0.5f);
            Color32 col = color;
            int idx = vh.currentVertCount;

            vh.AddVert(a - perp, col, Vector2.zero);
            vh.AddVert(a + perp, col, Vector2.zero);
            vh.AddVert(b + perp, col, Vector2.zero);
            vh.AddVert(b - perp, col, Vector2.zero);

            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }
    }
}
