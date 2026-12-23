using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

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
    private Sprite spPanel;
    private Sprite spSocket;
    private Sprite spSocketActive;
    private Sprite spGothicBtn;
    private Sprite spMinimap;
    private Sprite spEmber;

    private RectTransform bgRect;
    private Image dimBackdrop;
    private Image fadeOverlay;
    private TMP_Text loadingText;
    private bool isLoading;

    private GameObject rootMain;
    private GameObject rootSingleplayer;
    private GameObject rootOnline;
    private GameObject rootOnlineLobby;
    private GameObject panelMapSelect;

    private GameObject panelSkirmish;
    private GameObject panelControls;
    private GameObject panelSettings;

    private TMP_Text qualityLabel;
    private TMP_Text fullscreenLabel;

    private TMP_Text spMapNameHeader;
    private TMP_Text spMaxPlayersText;
    private TMP_Text spMapSizeText;
    private Image spMinimapImage;
    private TMP_Text spMapTitleText;
    private TMP_Text spMapDescText;
    private TMP_Text spRaceStatusText;
    private TMP_Text spPlayer1RaceText;
    private TMP_Text spPlayer2RaceText;

    private Image mapModalPreviewImage;
    private TMP_Text mapModalTitleText;
    private TMP_Text mapModalMetaText;
    private TMP_Text mapModalDescText;
    private readonly List<MapRowVisual> mapRows = new();
    private int selectedMapIndex;
    private int pendingMapIndex;

    private int player1RaceIndex;
    private int player2RaceIndex;

    private TMP_InputField onlineNickInput;
    private TMP_InputField onlineIpInput;
    private TMP_Text onlineRaceLabel;
    private RectTransform onlineTableBody;
    private TMP_Text onlineEmptyListText;
    private readonly List<ServerRowVisual> serverRows = new();
    private string selectedRoomId = "";
    private Button onlineJoinButton;
    private Image onlineJoinBg;
    private TMP_Text onlineJoinLabel;
    private TMP_Text onlineMapBadgeText;
    private TMP_Text onlineMaxPlayersText;
    private TMP_Text onlineMapSizeText;
    private Image onlineMinimapImage;
    private GameObject onlineMinimapMarkers;
    private TMP_Text onlineDescText;
    private TMP_Text onlineMetaLeftText;
    private TMP_Text onlineMetaRightText;
    private TMP_Text onlineBrowserLogText;
    private readonly List<string> onlineBrowserLines = new();

    private TMP_Text lobbyRoleBadgeText;
    private TMP_Text lobbyHostNameText;
    private TMP_Text lobbyHostSubText;
    private TMP_Text lobbyHostRaceText;
    private Button lobbyHostRaceBtn;
    private TMP_Text lobbyClientNameText;
    private TMP_Text lobbyClientSubText;
    private TMP_Text lobbyClientRaceText;
    private Button lobbyClientRaceBtn;
    private TMP_Text lobbyChatLogText;
    private TMP_InputField lobbyChatInput;
    private TMP_Text lobbyIpHintText;
    private Button lobbyStartBtn;
    private Image lobbyStartBg;
    private TMP_Text lobbyStartLabel;
    private readonly List<string> lobbyChatLines = new();

    private readonly List<EmberParticle> embers = new();

    private static readonly Color ColParchment = new Color(0.93f, 0.90f, 0.82f, 1f);
    private static readonly Color ColGold = new Color(0.84f, 0.70f, 0.36f, 1f);
    private static readonly Color ColEmerald = new Color(0.24f, 0.84f, 0.44f, 1f);
    private static readonly Color ColCrimson = new Color(0.86f, 0.28f, 0.22f, 1f);
    private static readonly Color ColMuted = new Color(0.66f, 0.68f, 0.63f, 1f);
    private static readonly Color ColDisabledText = new Color(0.42f, 0.44f, 0.42f, 1f);
    private static readonly Color ColDivider = new Color(0.42f, 0.38f, 0.26f, 0.68f);
    private static readonly Color ColInsetDark = new Color(0.045f, 0.055f, 0.050f, 0.92f);
    private static readonly Color ColInsetMid = new Color(0.085f, 0.095f, 0.088f, 0.95f);

    private RaceEntry[] availableRaces;
    private MapEntry[] availableMaps;

    private class RaceEntry
    {
        public string name;
        public string tagline;
        public FactionData faction;
    }

    private class MapEntry
    {
        public string id;
        public string displayName;
        public string sceneName;
        public int maxPlayers;
        public string mapSize;
        public string description;
        public string details;
        public Sprite minimap;
    }

    private class MapRowVisual
    {
        public int index;
        public Image bg;
        public Image accentBar;
        public TMP_Text title;
        public TMP_Text sub;
    }

    private class ServerRowVisual
    {
        public string roomId;
        public GameObject root;
        public Image bg;
        public Image accentBar;
        public TMP_Text nameText;
        public TMP_Text mapText;
        public TMP_Text ipText;
        public TMP_Text playersText;
    }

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
        Application.runInBackground = true;

        if (fontAsset == null)
        {
            fontAsset = TMP_Settings.defaultFontAsset;
        }

        RTSNetManager net = RTSNetManager.EnsureInstance();
        net.LeaveSession();

        LoadSprites();
        InitCatalogData();
        BuildMenuUI();
        BindNetworkEvents(true);
        ShowRootScreen(rootMain);
        StartCoroutine(FadeFromBlack());
    }

    private void OnDestroy()
    {
        BindNetworkEvents(false);
        if (RTSNetManager.Instance != null)
        {
            RTSNetManager.Instance.StopDiscovery();
        }
    }

    private void BindNetworkEvents(bool subscribe)
    {
        RTSNetManager net = RTSNetManager.Instance;
        if (net == null) return;

        if (subscribe)
        {
            net.RoomsUpdated += OnRoomsUpdated;
            net.LobbyUpdated += OnLobbyUpdated;
            net.ChatReceived += OnLobbyChatReceived;
            net.StatusNotice += OnNetworkStatusNotice;
            net.Disconnected += OnNetworkDisconnected;
        }
        else
        {
            net.RoomsUpdated -= OnRoomsUpdated;
            net.LobbyUpdated -= OnLobbyUpdated;
            net.ChatReceived -= OnLobbyChatReceived;
            net.StatusNotice -= OnNetworkStatusNotice;
            net.Disconnected -= OnNetworkDisconnected;
        }
    }

    private void LoadSprites()
    {
        spBg = Resources.Load<Sprite>("MainMenu/menu_bg");
        spEmblem = Resources.Load<Sprite>("MainMenu/necron_emblem");
        spBtnNormal = Resources.Load<Sprite>("MainMenu/menu_btn_bg");
        spBtnHover = Resources.Load<Sprite>("MainMenu/menu_btn_hover");
        spPanel = Resources.Load<Sprite>("NecronHUD/gothic_panel");
        spSocket = Resources.Load<Sprite>("NecronHUD/gothic_socket");
        spSocketActive = Resources.Load<Sprite>("NecronHUD/gothic_socket_active");
        spGothicBtn = Resources.Load<Sprite>("NecronHUD/gothic_btn");
        spMinimap = Resources.Load<Sprite>("FataMorgana/FataMorgana_Minimap");
        spEmber = Resources.Load<Sprite>("GaussVFX/gauss_flash");

        if (spPanel == null) spPanel = Resources.Load<Sprite>("NecronHUD/necron_panel_bg");
        if (spSocket == null) spSocket = Resources.Load<Sprite>("NecronHUD/necron_slot_bg");
        if (spSocketActive == null) spSocketActive = Resources.Load<Sprite>("NecronHUD/necron_slot_active");
        if (spGothicBtn == null) spGothicBtn = spBtnNormal;
    }

    private void InitRaces()
    {
        var races = new List<RaceEntry>();
        if (GameContent.Instance != null)
        {
            foreach (FactionData f in GameContent.Instance.factions)
            {
                if (f != null) races.Add(new RaceEntry { name = f.DisplayName, tagline = f.tagline, faction = f });
            }
        }

        if (races.Count == 0)
        {
            races.Add(new RaceEntry { name = "Некроны", tagline = "" });
        }

        availableRaces = races.ToArray();
        player1RaceIndex = 0;
        player2RaceIndex = availableRaces.Length > 1 ? 1 : 0;
    }

    private void InitCatalogData()
    {
        InitRaces();

        availableMaps = new[]
        {
            new MapEntry
            {
                id = "2p_fata_morgana",
                displayName = "Fata Morgana (2)",
                sceneName = battleSceneName,
                maxPlayers = 2,
                mapSize = "256×256 м",
                description = "Пустынный каньон с двумя ударными кратерами и центральным каменным мостом. Две возвышенные стартовые базы расположены по диагонали.",
                details = "Режим: Схватка 1 на 1  ·  Стратегические точки: 8  ·  Реликты: 2  ·  Основа: DoW DE",
                minimap = spMinimap,
            },
        };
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

        Image bgImg = CreateImage("Background", canvasGo.transform, spBg, Color.white);
        bgRect = bgImg.rectTransform;
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = new Vector2(-40f, -24f);
        bgRect.offsetMax = new Vector2(40f, 24f);
        bgImg.preserveAspect = false;

        BuildEmbers(canvasGo.transform);

        dimBackdrop = CreateImage("DimBackdrop", canvasGo.transform, null, new Color(0.02f, 0.025f, 0.022f, 0.65f));
        StretchFill(dimBackdrop.rectTransform, 0f, 0f);
        dimBackdrop.raycastTarget = false;
        dimBackdrop.gameObject.SetActive(false);

        rootMain = BuildMainScreen(canvasGo.transform);
        rootSingleplayer = BuildSingleplayerScreen(canvasGo.transform);
        rootOnline = BuildOnlineScreen(canvasGo.transform);
        rootOnlineLobby = BuildOnlineLobbyScreen(canvasGo.transform);
        panelMapSelect = BuildMapSelectModal(canvasGo.transform);

        TMP_Text footer = CreateText(
            "Footer",
            canvasGo.transform,
            "RTS-GAME  ·  FATA MORGANA 1v1  ·  LAN MULTIPLAYER  ·  UNITY 6 URP",
            14,
            FontStyles.Normal,
            new Color(0.68f, 0.67f, 0.58f, 0.78f),
            TextAlignmentOptions.Left);
        footer.rectTransform.anchorMin = new Vector2(0f, 0f);
        footer.rectTransform.anchorMax = new Vector2(0f, 0f);
        footer.rectTransform.pivot = new Vector2(0f, 0f);
        footer.rectTransform.anchoredPosition = new Vector2(88f, 22f);
        footer.rectTransform.sizeDelta = new Vector2(780f, 24f);

        fadeOverlay = CreateImage("FadeOverlay", canvasGo.transform, null, Color.black);
        StretchFill(fadeOverlay.rectTransform, 0f, 0f);
        fadeOverlay.raycastTarget = false;

        loadingText = CreateText("LoadingText", fadeOverlay.transform, "ЗАГРУЗКА КАРТЫ FATA MORGANA...", 26, FontStyles.Bold, ColGold, TextAlignmentOptions.Center);
        StretchFill(loadingText.rectTransform, 0f, 0f);
        loadingText.gameObject.SetActive(false);
    }

    private GameObject BuildMainScreen(Transform canvasRoot)
    {
        GameObject root = new GameObject("RootMain", typeof(RectTransform));
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.SetParent(canvasRoot, false);
        StretchFill(rt, 0f, 0f);

        BuildLeftColumn(rt);

        panelSkirmish = BuildSkirmishPanel(rt);
        panelControls = BuildControlsPanel(rt);
        panelSettings = BuildSettingsPanel(rt);

        ShowSubPanel(panelSkirmish);
        return root;
    }

    private void BuildEmbers(Transform root)
    {
        GameObject layer = new GameObject("EmbersLayer", typeof(RectTransform));
        RectTransform lrt = layer.GetComponent<RectTransform>();
        lrt.SetParent(root, false);
        StretchFill(lrt, 0f, 0f);

        for (int i = 0; i < 24; i++)
        {
            float size = UnityEngine.Random.Range(10f, 26f);
            float alpha = UnityEngine.Random.Range(0.14f, 0.42f);
            Image img = CreateImage($"Ember_{i}", lrt, spEmber, new Color(0.24f, 0.88f, 0.46f, alpha));
            img.raycastTarget = false;

            RectTransform rt = img.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);

            float bx = UnityEngine.Random.Range(-940f, 940f);
            float by = UnityEngine.Random.Range(-560f, 560f);
            rt.anchoredPosition = new Vector2(bx, by);

            embers.Add(new EmberParticle
            {
                rt = rt,
                img = img,
                baseX = bx,
                speedY = UnityEngine.Random.Range(16f, 46f),
                driftAmp = UnityEngine.Random.Range(12f, 38f),
                driftFreq = UnityEngine.Random.Range(0.4f, 1.2f),
                phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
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
        col.anchoredPosition = new Vector2(88f, 12f);
        col.sizeDelta = new Vector2(540f, 760f);

        Image emblem = CreateImage("NecronEmblem", col, spEmblem, Color.white);
        emblem.rectTransform.anchorMin = new Vector2(0f, 1f);
        emblem.rectTransform.anchorMax = new Vector2(0f, 1f);
        emblem.rectTransform.pivot = new Vector2(0f, 1f);
        emblem.rectTransform.anchoredPosition = new Vector2(0f, 0f);
        emblem.rectTransform.sizeDelta = new Vector2(104f, 104f);

        TMP_Text title = CreateText("GameTitle", col, "RTS-GAME", 64, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot = new Vector2(0f, 1f);
        title.rectTransform.anchoredPosition = new Vector2(124f, -4f);
        title.rectTransform.sizeDelta = new Vector2(-124f, 70f);

        TMP_Text sub = CreateText("GameSubtitle", col, "NECRONS  ·  SPACE MARINES  ·  1v1", 18, FontStyles.Bold, ColGold, TextAlignmentOptions.Left);
        sub.rectTransform.anchorMin = new Vector2(0f, 1f);
        sub.rectTransform.anchorMax = new Vector2(1f, 1f);
        sub.rectTransform.pivot = new Vector2(0f, 1f);
        sub.rectTransform.anchoredPosition = new Vector2(126f, -72f);
        sub.rectTransform.sizeDelta = new Vector2(-126f, 30f);

        RectTransform divider = CreateSolidBox("Divider", col, ColDivider);
        divider.anchorMin = new Vector2(0f, 1f);
        divider.anchorMax = new Vector2(0f, 1f);
        divider.pivot = new Vector2(0f, 1f);
        divider.anchoredPosition = new Vector2(0f, -124f);
        divider.sizeDelta = new Vector2(460f, 2f);

        RectTransform accentStrip = CreateSolidBox("DividerAccent", col, new Color(ColEmerald.r, ColEmerald.g, ColEmerald.b, 0.78f));
        accentStrip.anchorMin = new Vector2(0f, 1f);
        accentStrip.anchorMax = new Vector2(0f, 1f);
        accentStrip.pivot = new Vector2(0f, 1f);
        accentStrip.anchoredPosition = new Vector2(0f, -124f);
        accentStrip.sizeDelta = new Vector2(124f, 2f);

        float startY = -168f;
        float stepY = 92f;

        CreateMenuButton(col, "ОДИН ИГРОК", "Выбор расы, карты и запуск боя 1 на 1", startY, true, OpenSingleplayer);
        CreateMenuButton(col, "РЕЖИМ ОНЛАЙН", "Локальная сеть (LAN / IP), ники и лобби", startY - stepY * 1f, false, OpenOnline);
        CreateMenuButton(col, "УПРАВЛЕНИЕ", "Горячие клавиши, скиллы и фокус цели [A]", startY - stepY * 2f, false, () => ShowSubPanel(panelControls));
        CreateMenuButton(col, "НАСТРОЙКИ", "Звук, экран и качество графики", startY - stepY * 3f, false, () => ShowSubPanel(panelSettings));
        CreateMenuButton(col, "ВЫХОД", "Закрыть игру", startY - stepY * 4f, false, OnQuitClicked);
    }

    private void CreateMenuButton(Transform parent, string label, string hint, float yPos, bool primary, Action onClick)
    {
        GameObject go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(0f, yPos);
        rt.sizeDelta = new Vector2(460f, 76f);

        Image bg = go.GetComponent<Image>();
        bg.sprite = primary ? spBtnHover : spBtnNormal;
        bg.type = Image.Type.Sliced;
        bg.color = primary ? new Color(1f, 0.98f, 0.92f, 1f) : new Color(0.92f, 0.92f, 0.90f, 0.96f);

        RectTransform leftBar = CreateSolidBox("AccentStrip", rt, primary ? ColEmerald : new Color(ColGold.r, ColGold.g, ColGold.b, 0.55f));
        leftBar.anchorMin = new Vector2(0f, 0f);
        leftBar.anchorMax = new Vector2(0f, 1f);
        leftBar.pivot = new Vector2(0f, 0.5f);
        leftBar.offsetMin = new Vector2(6f, 10f);
        leftBar.offsetMax = new Vector2(10f, -10f);

        Button btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() =>
        {
            RTSAudioManager.PlayUiClick();
            onClick?.Invoke();
        });

        TMP_Text mainTxt = CreateText("Label", rt, label, 24, FontStyles.Bold, primary ? Color.white : ColParchment, TextAlignmentOptions.Left);
        mainTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        mainTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
        mainTxt.rectTransform.offsetMin = new Vector2(26f, -2f);
        mainTxt.rectTransform.offsetMax = new Vector2(-18f, -6f);
        mainTxt.raycastTarget = false;

        TMP_Text subTxt = CreateText("Hint", rt, hint, 13.5f, FontStyles.Normal, primary ? ColGold : ColMuted, TextAlignmentOptions.Left);
        subTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
        subTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        subTxt.rectTransform.offsetMin = new Vector2(26f, 6f);
        subTxt.rectTransform.offsetMax = new Vector2(-18f, 2f);
        subTxt.raycastTarget = false;

        MenuButtonVisual fx = go.AddComponent<MenuButtonVisual>();
        fx.Init(rt, bg, mainTxt, leftBar.GetComponent<Image>(), primary ? spBtnHover : spBtnNormal, spBtnHover, primary);
    }

    private GameObject BuildSkirmishPanel(Transform root)
    {
        RectTransform p = CreateRightCard("SkirmishCard", root, 460f, 560f);

        TMP_Text hdr = CreateText("Header", p, "СВОДКА СХВАТКИ", 21, FontStyles.Bold, ColGold, TextAlignmentOptions.Left);
        hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        hdr.rectTransform.pivot = new Vector2(0f, 1f);
        hdr.rectTransform.anchoredPosition = new Vector2(26f, -20f);
        hdr.rectTransform.sizeDelta = new Vector2(-52f, 30f);

        RectTransform div = CreateSolidBox("HdrDiv", p, ColDivider);
        div.anchorMin = new Vector2(0f, 1f);
        div.anchorMax = new Vector2(1f, 1f);
        div.pivot = new Vector2(0.5f, 1f);
        div.anchoredPosition = new Vector2(0f, -54f);
        div.sizeDelta = new Vector2(-52f, 2f);

        RectTransform mmBox = CreatePanel("MapPreviewFrame", p, spSocket, Color.white);
        mmBox.anchorMin = new Vector2(0.5f, 1f);
        mmBox.anchorMax = new Vector2(0.5f, 1f);
        mmBox.pivot = new Vector2(0.5f, 1f);
        mmBox.anchoredPosition = new Vector2(0f, -70f);
        mmBox.sizeDelta = new Vector2(236f, 236f);

        Image mmImg = CreateImage("MinimapPreview", mmBox, spMinimap, Color.white);
        StretchFill(mmImg.rectTransform, 10f, 10f);
        AddMinimapSpawnBadges(mmImg.rectTransform);

        TMP_Text mapName = CreateText("MapName", p, "FATA MORGANA (2)", 24, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        mapName.rectTransform.anchorMin = new Vector2(0f, 1f);
        mapName.rectTransform.anchorMax = new Vector2(1f, 1f);
        mapName.rectTransform.pivot = new Vector2(0.5f, 1f);
        mapName.rectTransform.anchoredPosition = new Vector2(0f, -318f);
        mapName.rectTransform.sizeDelta = new Vector2(-40f, 32f);

        string raceList = availableRaces.Length > 1 ? "Некроны, Космодесант" : availableRaces[0].name;
        TMP_Text desc = CreateText(
            "MapDetails",
            p,
            "Формат: 1 на 1  ·  Размер: 256 × 256 м\n" +
            "8 стратегических точек  ·  Listening Posts\n" +
            $"Фракции: {raceList}\n" +
            "Доступна одиночная игра и бой по локальной сети",
            15,
            FontStyles.Normal,
            ColMuted,
            TextAlignmentOptions.Center);
        desc.rectTransform.anchorMin = new Vector2(0f, 1f);
        desc.rectTransform.anchorMax = new Vector2(1f, 1f);
        desc.rectTransform.pivot = new Vector2(0.5f, 1f);
        desc.rectTransform.anchoredPosition = new Vector2(0f, -358f);
        desc.rectTransform.sizeDelta = new Vector2(-44f, 102f);

        CreateGothicActionButton(p, "НАСТРОИТЬ БОЙ  →", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(380f, 54f), true, OpenSingleplayer);

        return p.gameObject;
    }

    private GameObject BuildControlsPanel(Transform root)
    {
        RectTransform p = CreateRightCard("ControlsCard", root, 496f, 576f);

        TMP_Text hdr = CreateText("Header", p, "УПРАВЛЕНИЕ", 21, FontStyles.Bold, ColGold, TextAlignmentOptions.Left);
        hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        hdr.rectTransform.pivot = new Vector2(0f, 1f);
        hdr.rectTransform.anchoredPosition = new Vector2(26f, -20f);
        hdr.rectTransform.sizeDelta = new Vector2(-52f, 30f);

        RectTransform div = CreateSolidBox("HdrDiv", p, ColDivider);
        div.anchorMin = new Vector2(0f, 1f);
        div.anchorMax = new Vector2(1f, 1f);
        div.pivot = new Vector2(0.5f, 1f);
        div.anchoredPosition = new Vector2(0f, -54f);
        div.sizeDelta = new Vector2(-52f, 2f);

        string body =
            "<b>ЛКМ / Рамка</b> — выделить отряд или здание\n" +
            "<b>ПКМ по земле / точке</b> — движение / захват точки\n" +
            "<b>ПКМ по врагу</b> — атака цели\n\n" +
            "<color=#3ED66E><b>[A] Фокус цели</b></color> — ЛКМ по врагу (стрельба строго по цели)\n" +
            "<b>[M]</b> — движение   ·   <b>[S]</b> — стоп   ·   <b>[F]</b> — ближний/дальний бой\n" +
            "<b>[R]</b> — пополнить отряд   ·   <b>[Q]</b> — скилл отряда (Jump / Solar Pulse)\n" +
            "<b>[B / G / H / J]</b> — постройки строителей (в т.ч. Listening Post)\n" +
            "<b>[Q / W / E / R / T]</b> — заказ юнитов в зданиях\n" +
            "<b>[Z / C / V / N]</b> — исследования и Тир 2   ·   <b>[X]</b> — отмена\n\n" +
            "<b>Стрелки / СКМ (тянуть)</b> — перемещение камеры\n" +
            "<b>Колесо / Alt + СКМ</b> — зум и поворот камеры\n" +
            "<b>F1 / F2 / F3</b> — смена игрока и туман (только в одиночной)";

        TMP_Text txt = CreateText("ControlsBody", p, body, 15f, FontStyles.Normal, ColParchment, TextAlignmentOptions.TopLeft);
        txt.rectTransform.anchorMin = new Vector2(0f, 0f);
        txt.rectTransform.anchorMax = new Vector2(1f, 1f);
        txt.rectTransform.offsetMin = new Vector2(26f, 20f);
        txt.rectTransform.offsetMax = new Vector2(-26f, -68f);

        return p.gameObject;
    }

    private GameObject BuildSettingsPanel(Transform root)
    {
        RectTransform p = CreateRightCard("SettingsCard", root, 496f, 600f);

        TMP_Text hdr = CreateText("Header", p, "НАСТРОЙКИ ЗВУКА И ГРАФИКИ", 20, FontStyles.Bold, ColGold, TextAlignmentOptions.Left);
        hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        hdr.rectTransform.pivot = new Vector2(0f, 1f);
        hdr.rectTransform.anchoredPosition = new Vector2(26f, -18f);
        hdr.rectTransform.sizeDelta = new Vector2(-52f, 30f);

        RectTransform topDiv = CreateSolidBox("TopDiv", p, ColDivider);
        topDiv.anchorMin = new Vector2(0f, 1f);
        topDiv.anchorMax = new Vector2(1f, 1f);
        topDiv.pivot = new Vector2(0.5f, 1f);
        topDiv.anchoredPosition = new Vector2(0f, -52f);
        topDiv.sizeDelta = new Vector2(-52f, 2f);

        float y = -66f;
        const float step = 72f;
        CreateAudioChannelRow(p, y - step * 0f, "Общая громкость", () => RTSAudioManager.MasterVolume, RTSAudioManager.SetMasterVolume);
        CreateAudioChannelRow(p, y - step * 1f, "Музыка", () => RTSAudioManager.MusicVolume, RTSAudioManager.SetMusicVolume);
        CreateAudioChannelRow(p, y - step * 2f, "Звуки боя и выстрелы", () => RTSAudioManager.SfxVolume, RTSAudioManager.SetSfxVolume);
        CreateAudioChannelRow(p, y - step * 3f, "Атмосфера (ветер)", () => RTSAudioManager.AmbientVolume, RTSAudioManager.SetAmbientVolume);
        CreateAudioChannelRow(p, y - step * 4f, "Интерфейс (UI)", () => RTSAudioManager.UiVolume, RTSAudioManager.SetUiVolume);

        RectTransform div = CreateSolidBox("SetDiv", p, ColDivider);
        div.anchorMin = new Vector2(0f, 1f);
        div.anchorMax = new Vector2(1f, 1f);
        div.pivot = new Vector2(0.5f, 1f);
        div.anchoredPosition = new Vector2(0f, -434f);
        div.sizeDelta = new Vector2(-52f, 2f);

        fullscreenLabel = CreateText("FsLbl", p, $"Экран: {(Screen.fullScreen ? "Полный" : "Оконный")}", 16, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        fullscreenLabel.rectTransform.anchorMin = new Vector2(0f, 1f);
        fullscreenLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
        fullscreenLabel.rectTransform.pivot = new Vector2(0f, 1f);
        fullscreenLabel.rectTransform.anchoredPosition = new Vector2(26f, -452f);
        fullscreenLabel.rectTransform.sizeDelta = new Vector2(215f, 26f);

        string qName = QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : "Default";
        qualityLabel = CreateText("QualLbl", p, $"Графика: {qName}", 16, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        qualityLabel.rectTransform.anchorMin = new Vector2(0f, 1f);
        qualityLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
        qualityLabel.rectTransform.pivot = new Vector2(0f, 1f);
        qualityLabel.rectTransform.anchoredPosition = new Vector2(256f, -452f);
        qualityLabel.rectTransform.sizeDelta = new Vector2(215f, 26f);

        CreateSmallButton(p, "Переключить", 26f, -486f, 214f, 44f, () => { RTSAudioManager.PlayUiClick(); ToggleFullscreen(); });
        CreateSmallButton(p, "Сменить", 256f, -486f, 214f, 44f, () => { RTSAudioManager.PlayUiClick(); CycleQuality(); });

        return p.gameObject;
    }

    private GameObject BuildSingleplayerScreen(Transform canvasRoot)
    {
        GameObject root = new GameObject("RootSingleplayer", typeof(RectTransform));
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.SetParent(canvasRoot, false);
        StretchFill(rt, 0f, 0f);

        RectTransform shell = CreatePanel("SingleplayerShell", rt, spPanel, new Color(1f, 1f, 1f, 0.98f));
        shell.anchorMin = new Vector2(0.5f, 0.5f);
        shell.anchorMax = new Vector2(0.5f, 0.5f);
        shell.pivot = new Vector2(0.5f, 0.5f);
        shell.anchoredPosition = new Vector2(0f, 8f);
        shell.sizeDelta = new Vector2(1620f, 870f);

        BuildTopLobbyHeader(shell, "ОДИН ИГРОК  ·  НАСТРОЙКА БОЯ", out spMapNameHeader, ColGold);

        RectTransform leftCol = CreatePanel("PlayersColumn", shell, spSocket, new Color(0.95f, 0.95f, 0.95f, 0.96f));
        leftCol.anchorMin = new Vector2(0f, 0f);
        leftCol.anchorMax = new Vector2(0f, 1f);
        leftCol.pivot = new Vector2(0f, 1f);
        leftCol.offsetMin = new Vector2(26f, 108f);
        leftCol.offsetMax = new Vector2(856f, -86f);

        BuildSectionTab(leftCol, "СПИСОК ИГРОКОВ", 240f);

        TMP_Text slotColHdr = CreateText("SlotColHdr", leftCol, "Игрок / Слот                                                                     Раса                                    Команда", 14, FontStyles.Bold, ColMuted, TextAlignmentOptions.Left);
        slotColHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        slotColHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        slotColHdr.rectTransform.pivot = new Vector2(0f, 1f);
        slotColHdr.rectTransform.anchoredPosition = new Vector2(24f, -54f);
        slotColHdr.rectTransform.sizeDelta = new Vector2(-48f, 24f);

        BuildActivePlayerSlot(
            leftCol,
            -84f,
            "Player 1",
            "Вы  ·  Командир",
            "1",
            ColEmerald,
            out _,
            out _,
            out spPlayer1RaceText,
            out _,
            () => CycleRace(0));

        BuildActivePlayerSlot(
            leftCol,
            -186f,
            "Player 2",
            "Противник  ·  Локальный",
            "2",
            ColCrimson,
            out _,
            out _,
            out spPlayer2RaceText,
            out _,
            () => CycleRace(1));

        for (int i = 0; i < 4; i++)
        {
            BuildClosedPlayerSlot(leftCol, -290f - i * 74f, i + 3);
        }

        RectTransform raceNoteBox = CreateSolidBox("RaceNoteBox", leftCol, ColInsetDark);
        raceNoteBox.anchorMin = new Vector2(0f, 0f);
        raceNoteBox.anchorMax = new Vector2(1f, 0f);
        raceNoteBox.pivot = new Vector2(0.5f, 0f);
        raceNoteBox.offsetMin = new Vector2(18f, 18f);
        raceNoteBox.offsetMax = new Vector2(-18f, 64f);

        spRaceStatusText = CreateText("RaceStatus", raceNoteBox, "", 14.5f, FontStyles.Normal, ColMuted, TextAlignmentOptions.MidlineLeft);
        StretchFill(spRaceStatusText.rectTransform, 16f, 4f);

        RectTransform rightCol = CreatePanel("MapInfoColumn", shell, spSocket, new Color(0.95f, 0.95f, 0.95f, 0.96f));
        rightCol.anchorMin = new Vector2(0f, 0f);
        rightCol.anchorMax = new Vector2(1f, 1f);
        rightCol.pivot = new Vector2(1f, 1f);
        rightCol.offsetMin = new Vector2(878f, 108f);
        rightCol.offsetMax = new Vector2(-26f, -86f);

        BuildSectionTab(rightCol, "КАРТА И БРИФИНГ", 250f);

        spMaxPlayersText = BuildStatChip(rightCol, "МАКС. ИГРОКОВ:", "2", 22f, -58f, 316f);
        spMapSizeText = BuildStatChip(rightCol, "РАЗМЕР КАРТЫ:", "256×256 м", 354f, -58f, 340f);

        RectTransform minimapFrame = CreatePanel("SpMinimapFrame", rightCol, spPanel, Color.white);
        minimapFrame.anchorMin = new Vector2(0.5f, 1f);
        minimapFrame.anchorMax = new Vector2(0.5f, 1f);
        minimapFrame.pivot = new Vector2(0.5f, 1f);
        minimapFrame.anchoredPosition = new Vector2(0f, -116f);
        minimapFrame.sizeDelta = new Vector2(316f, 316f);

        spMinimapImage = CreateImage("SpMinimapImg", minimapFrame, spMinimap, Color.white);
        StretchFill(spMinimapImage.rectTransform, 12f, 12f);
        AddMinimapSpawnBadges(spMinimapImage.rectTransform);

        RectTransform descBox = CreateSolidBox("SpDescBox", rightCol, ColInsetDark);
        descBox.anchorMin = new Vector2(0f, 0f);
        descBox.anchorMax = new Vector2(1f, 1f);
        descBox.offsetMin = new Vector2(22f, 22f);
        descBox.offsetMax = new Vector2(-22f, -450f);

        spMapTitleText = CreateText("SpMapTitle", descBox, "", 22, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        spMapTitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
        spMapTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
        spMapTitleText.rectTransform.pivot = new Vector2(0f, 1f);
        spMapTitleText.rectTransform.anchoredPosition = new Vector2(20f, -16f);
        spMapTitleText.rectTransform.sizeDelta = new Vector2(-40f, 30f);

        RectTransform descDiv = CreateSolidBox("SpDescDiv", descBox, ColDivider);
        descDiv.anchorMin = new Vector2(0f, 1f);
        descDiv.anchorMax = new Vector2(1f, 1f);
        descDiv.pivot = new Vector2(0.5f, 1f);
        descDiv.anchoredPosition = new Vector2(0f, -52f);
        descDiv.sizeDelta = new Vector2(-40f, 2f);

        spMapDescText = CreateText("SpMapDesc", descBox, "", 15.5f, FontStyles.Normal, ColMuted, TextAlignmentOptions.TopLeft);
        spMapDescText.rectTransform.anchorMin = new Vector2(0f, 0f);
        spMapDescText.rectTransform.anchorMax = new Vector2(1f, 1f);
        spMapDescText.rectTransform.offsetMin = new Vector2(20f, 16f);
        spMapDescText.rectTransform.offsetMax = new Vector2(-20f, -64f);

        RectTransform bottomBar = CreateSolidBox("SpBottomBar", shell, ColInsetMid);
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 0f);
        bottomBar.offsetMin = new Vector2(26f, 22f);
        bottomBar.offsetMax = new Vector2(-26f, 94f);

        RectTransform barTopLine = CreateSolidBox("BarTopLine", bottomBar, ColDivider);
        barTopLine.anchorMin = new Vector2(0f, 1f);
        barTopLine.anchorMax = new Vector2(1f, 1f);
        barTopLine.pivot = new Vector2(0.5f, 1f);
        barTopLine.sizeDelta = new Vector2(0f, 2f);

        CreateGothicActionButton(bottomBar, "←  НАЗАД", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(230f, 52f), false, () => ShowRootScreen(rootMain));
        CreateGothicActionButton(bottomBar, "ВЫБОР КАРТЫ", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(280f, 52f), false, OpenMapSelectModal);
        CreateGothicActionButton(bottomBar, "НАЧАТЬ ИГРУ", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(290f, 52f), true, OnPlayClicked);

        RefreshSingleplayerUI();
        return root;
    }

    private void BuildActivePlayerSlot(
        Transform parent,
        float yPos,
        string playerName,
        string roleText,
        string teamNum,
        Color teamColor,
        out TMP_Text nameTextOut,
        out TMP_Text roleTextOut,
        out TMP_Text raceLabelOut,
        out Button raceBtnOut,
        Action onRaceClick)
    {
        RectTransform row = CreatePanel($"Slot_{playerName}", parent, spGothicBtn, new Color(0.95f, 0.95f, 0.94f, 0.98f));
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.anchoredPosition = new Vector2(0f, yPos);
        row.sizeDelta = new Vector2(-36f, 88f);

        RectTransform stripe = CreateSolidBox("TeamStripe", row, teamColor);
        stripe.anchorMin = new Vector2(0f, 0f);
        stripe.anchorMax = new Vector2(0f, 1f);
        stripe.pivot = new Vector2(0f, 0.5f);
        stripe.offsetMin = new Vector2(7f, 10f);
        stripe.offsetMax = new Vector2(13f, -10f);

        nameTextOut = CreateText("PlayerName", row, playerName, 21, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        nameTextOut.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        nameTextOut.rectTransform.anchorMax = new Vector2(0f, 1f);
        nameTextOut.rectTransform.pivot = new Vector2(0f, 0.5f);
        nameTextOut.rectTransform.offsetMin = new Vector2(28f, -2f);
        nameTextOut.rectTransform.offsetMax = new Vector2(320f, -8f);

        roleTextOut = CreateText("RoleText", row, roleText, 14, FontStyles.Normal, ColMuted, TextAlignmentOptions.Left);
        roleTextOut.rectTransform.anchorMin = new Vector2(0f, 0f);
        roleTextOut.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        roleTextOut.rectTransform.pivot = new Vector2(0f, 0.5f);
        roleTextOut.rectTransform.offsetMin = new Vector2(28f, 8f);
        roleTextOut.rectTransform.offsetMax = new Vector2(320f, 2f);

        GameObject raceBtnGo = new GameObject($"BtnRace_{playerName}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        RectTransform rrt = raceBtnGo.GetComponent<RectTransform>();
        rrt.SetParent(row, false);
        rrt.anchorMin = new Vector2(1f, 0.5f);
        rrt.anchorMax = new Vector2(1f, 0.5f);
        rrt.pivot = new Vector2(1f, 0.5f);
        rrt.anchoredPosition = new Vector2(-126f, 0f);
        rrt.sizeDelta = new Vector2(316f, 54f);

        Image rBg = raceBtnGo.GetComponent<Image>();
        rBg.sprite = spSocket;
        rBg.type = Image.Type.Sliced;
        rBg.color = new Color(1f, 1f, 1f, 0.98f);

        raceBtnOut = raceBtnGo.GetComponent<Button>();
        raceBtnOut.onClick.AddListener(() =>
        {
            RTSAudioManager.PlayUiClick();
            onRaceClick?.Invoke();
        });

        Image rIcon = CreateImage("RaceEmblem", rrt, spEmblem, Color.white);
        rIcon.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        rIcon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        rIcon.rectTransform.pivot = new Vector2(0f, 0.5f);
        rIcon.rectTransform.anchoredPosition = new Vector2(10f, 0f);
        rIcon.rectTransform.sizeDelta = new Vector2(34f, 34f);
        rIcon.raycastTarget = false;

        raceLabelOut = CreateText("RaceText", rrt, "Раса: Некроны", 16.5f, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        raceLabelOut.rectTransform.anchorMin = new Vector2(0f, 0f);
        raceLabelOut.rectTransform.anchorMax = new Vector2(1f, 1f);
        raceLabelOut.rectTransform.offsetMin = new Vector2(52f, 4f);
        raceLabelOut.rectTransform.offsetMax = new Vector2(-34f, -4f);
        raceLabelOut.raycastTarget = false;

        TMP_Text chevron = CreateText("Chevron", rrt, "▾", 18, FontStyles.Bold, ColGold, TextAlignmentOptions.Center);
        chevron.rectTransform.anchorMin = new Vector2(1f, 0f);
        chevron.rectTransform.anchorMax = new Vector2(1f, 1f);
        chevron.rectTransform.pivot = new Vector2(1f, 0.5f);
        chevron.rectTransform.offsetMin = new Vector2(-34f, 0f);
        chevron.rectTransform.offsetMax = new Vector2(-6f, 0f);
        chevron.raycastTarget = false;

        RectTransform teamBox = CreatePanel("TeamBadge", row, spSocket, Color.white);
        teamBox.anchorMin = new Vector2(1f, 0.5f);
        teamBox.anchorMax = new Vector2(1f, 0.5f);
        teamBox.pivot = new Vector2(1f, 0.5f);
        teamBox.anchoredPosition = new Vector2(-18f, 0f);
        teamBox.sizeDelta = new Vector2(92f, 54f);

        RectTransform swatch = CreateSolidBox("ColorSwatch", teamBox, teamColor);
        swatch.anchorMin = new Vector2(0f, 0.5f);
        swatch.anchorMax = new Vector2(0f, 0.5f);
        swatch.pivot = new Vector2(0f, 0.5f);
        swatch.anchoredPosition = new Vector2(12f, 0f);
        swatch.sizeDelta = new Vector2(22f, 22f);

        TMP_Text teamTxt = CreateText("TeamNum", teamBox, $"#{teamNum}", 18, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        teamTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
        teamTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
        teamTxt.rectTransform.offsetMin = new Vector2(36f, 0f);
        teamTxt.rectTransform.offsetMax = new Vector2(-8f, 0f);
    }

    private void BuildClosedPlayerSlot(Transform parent, float yPos, int slotNumber)
    {
        RectTransform row = CreateSolidBox($"ClosedSlot_{slotNumber}", parent, new Color(0.055f, 0.060f, 0.058f, 0.85f));
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.anchoredPosition = new Vector2(0f, yPos);
        row.sizeDelta = new Vector2(-36f, 62f);

        RectTransform borderLine = CreateSolidBox("ClosedLine", row, new Color(0.24f, 0.24f, 0.22f, 0.45f));
        borderLine.anchorMin = new Vector2(0f, 0f);
        borderLine.anchorMax = new Vector2(1f, 0f);
        borderLine.pivot = new Vector2(0.5f, 0f);
        borderLine.sizeDelta = new Vector2(0f, 1f);

        TMP_Text leftTxt = CreateText("ClosedLabel", row, $"Слот {slotNumber}  ·  Закрыто", 16, FontStyles.Bold, ColDisabledText, TextAlignmentOptions.MidlineLeft);
        leftTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
        leftTxt.rectTransform.anchorMax = new Vector2(0.55f, 1f);
        leftTxt.rectTransform.offsetMin = new Vector2(22f, 0f);
        leftTxt.rectTransform.offsetMax = new Vector2(0f, 0f);

        TMP_Text rightTxt = CreateText("ClosedReason", row, "Карта рассчитана на 2 игроков", 14, FontStyles.Normal, new Color(0.36f, 0.38f, 0.36f, 0.9f), TextAlignmentOptions.MidlineRight);
        rightTxt.rectTransform.anchorMin = new Vector2(0.5f, 0f);
        rightTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
        rightTxt.rectTransform.offsetMin = new Vector2(0f, 0f);
        rightTxt.rectTransform.offsetMax = new Vector2(-22f, 0f);
    }

    private GameObject BuildMapSelectModal(Transform canvasRoot)
    {
        GameObject overlay = new GameObject("MapSelectOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform ort = overlay.GetComponent<RectTransform>();
        ort.SetParent(canvasRoot, false);
        StretchFill(ort, 0f, 0f);
        overlay.GetComponent<Image>().color = new Color(0.01f, 0.015f, 0.012f, 0.78f);

        RectTransform modal = CreatePanel("MapSelectModal", ort, spPanel, new Color(1f, 1f, 1f, 0.99f));
        modal.anchorMin = new Vector2(0.5f, 0.5f);
        modal.anchorMax = new Vector2(0.5f, 0.5f);
        modal.pivot = new Vector2(0.5f, 0.5f);
        modal.sizeDelta = new Vector2(1180f, 690f);

        BuildTopLobbyHeader(modal, "ВЫБОР КАРТЫ", out TMP_Text countBadge, ColGold);
        countBadge.text = $"ДОСТУПНО КАРТ: {availableMaps.Length}";

        RectTransform listBox = CreatePanel("MapListPanel", modal, spSocket, new Color(0.95f, 0.95f, 0.95f, 0.96f));
        listBox.anchorMin = new Vector2(0f, 0f);
        listBox.anchorMax = new Vector2(0f, 1f);
        listBox.pivot = new Vector2(0f, 1f);
        listBox.offsetMin = new Vector2(26f, 104f);
        listBox.offsetMax = new Vector2(510f, -84f);

        BuildSectionTab(listBox, "ДОСТУПНЫЕ КАРТЫ", 240f);

        mapRows.Clear();
        for (int i = 0; i < availableMaps.Length; i++)
        {
            MapEntry m = availableMaps[i];
            int idx = i;

            GameObject rowGo = new GameObject($"MapRow_{m.id}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            RectTransform rrt = rowGo.GetComponent<RectTransform>();
            rrt.SetParent(listBox, false);
            rrt.anchorMin = new Vector2(0f, 1f);
            rrt.anchorMax = new Vector2(1f, 1f);
            rrt.pivot = new Vector2(0.5f, 1f);
            rrt.anchoredPosition = new Vector2(0f, -56f - i * 84f);
            rrt.sizeDelta = new Vector2(-30f, 74f);

            Image rowBg = rowGo.GetComponent<Image>();
            rowBg.sprite = spGothicBtn;
            rowBg.type = Image.Type.Sliced;

            RectTransform rowAccent = CreateSolidBox("Accent", rrt, ColEmerald);
            rowAccent.anchorMin = new Vector2(0f, 0f);
            rowAccent.anchorMax = new Vector2(0f, 1f);
            rowAccent.pivot = new Vector2(0f, 0.5f);
            rowAccent.offsetMin = new Vector2(6f, 8f);
            rowAccent.offsetMax = new Vector2(11f, -8f);

            TMP_Text tTitle = CreateText("MapRowTitle", rrt, m.displayName, 19, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
            tTitle.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            tTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            tTitle.rectTransform.offsetMin = new Vector2(24f, -2f);
            tTitle.rectTransform.offsetMax = new Vector2(-16f, -6f);
            tTitle.raycastTarget = false;

            TMP_Text tSub = CreateText("MapRowSub", rrt, $"{m.maxPlayers} игрока  ·  {m.mapSize}  ·  1 на 1", 14, FontStyles.Normal, ColMuted, TextAlignmentOptions.Left);
            tSub.rectTransform.anchorMin = new Vector2(0f, 0f);
            tSub.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            tSub.rectTransform.offsetMin = new Vector2(24f, 6f);
            tSub.rectTransform.offsetMax = new Vector2(-16f, 2f);
            tSub.raycastTarget = false;

            Button rowBtn = rowGo.GetComponent<Button>();
            rowBtn.onClick.AddListener(() =>
            {
                RTSAudioManager.PlayUiClick();
                pendingMapIndex = idx;
                RefreshMapSelectModal();
            });

            mapRows.Add(new MapRowVisual
            {
                index = idx,
                bg = rowBg,
                accentBar = rowAccent.GetComponent<Image>(),
                title = tTitle,
                sub = tSub,
            });
        }

        RectTransform emptyNote = CreateSolidBox("MoreMapsNote", listBox, ColInsetDark);
        emptyNote.anchorMin = new Vector2(0f, 0f);
        emptyNote.anchorMax = new Vector2(1f, 0f);
        emptyNote.pivot = new Vector2(0.5f, 0f);
        emptyNote.offsetMin = new Vector2(16f, 16f);
        emptyNote.offsetMax = new Vector2(-16f, 62f);

        TMP_Text moreTxt = CreateText("MoreMapsTxt", emptyNote, "В проекте пока доступна одна карта 1 на 1.", 14, FontStyles.Normal, ColMuted, TextAlignmentOptions.Center);
        StretchFill(moreTxt.rectTransform, 10f, 4f);

        RectTransform previewBox = CreatePanel("MapPreviewPanel", modal, spSocket, new Color(0.95f, 0.95f, 0.95f, 0.96f));
        previewBox.anchorMin = new Vector2(0f, 0f);
        previewBox.anchorMax = new Vector2(1f, 1f);
        previewBox.offsetMin = new Vector2(530f, 104f);
        previewBox.offsetMax = new Vector2(-26f, -84f);

        BuildSectionTab(previewBox, "ПРЕДПРОСМОТР", 220f);

        RectTransform mmFrame = CreatePanel("ModalMinimapFrame", previewBox, spPanel, Color.white);
        mmFrame.anchorMin = new Vector2(0.5f, 1f);
        mmFrame.anchorMax = new Vector2(0.5f, 1f);
        mmFrame.pivot = new Vector2(0.5f, 1f);
        mmFrame.anchoredPosition = new Vector2(0f, -58f);
        mmFrame.sizeDelta = new Vector2(262f, 262f);

        mapModalPreviewImage = CreateImage("ModalMinimapImg", mmFrame, spMinimap, Color.white);
        StretchFill(mapModalPreviewImage.rectTransform, 10f, 10f);
        AddMinimapSpawnBadges(mapModalPreviewImage.rectTransform);

        mapModalTitleText = CreateText("ModalMapTitle", previewBox, "", 22, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        mapModalTitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
        mapModalTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
        mapModalTitleText.rectTransform.pivot = new Vector2(0.5f, 1f);
        mapModalTitleText.rectTransform.anchoredPosition = new Vector2(0f, -330f);
        mapModalTitleText.rectTransform.sizeDelta = new Vector2(-36f, 30f);

        mapModalMetaText = CreateText("ModalMapMeta", previewBox, "", 15, FontStyles.Bold, ColGold, TextAlignmentOptions.Center);
        mapModalMetaText.rectTransform.anchorMin = new Vector2(0f, 1f);
        mapModalMetaText.rectTransform.anchorMax = new Vector2(1f, 1f);
        mapModalMetaText.rectTransform.pivot = new Vector2(0.5f, 1f);
        mapModalMetaText.rectTransform.anchoredPosition = new Vector2(0f, -362f);
        mapModalMetaText.rectTransform.sizeDelta = new Vector2(-36f, 24f);

        mapModalDescText = CreateText("ModalMapDesc", previewBox, "", 15, FontStyles.Normal, ColMuted, TextAlignmentOptions.TopLeft);
        mapModalDescText.rectTransform.anchorMin = new Vector2(0f, 0f);
        mapModalDescText.rectTransform.anchorMax = new Vector2(1f, 1f);
        mapModalDescText.rectTransform.offsetMin = new Vector2(26f, 18f);
        mapModalDescText.rectTransform.offsetMax = new Vector2(-26f, -396f);

        RectTransform bottomBar = CreateSolidBox("ModalBottomBar", modal, ColInsetMid);
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 0f);
        bottomBar.offsetMin = new Vector2(26f, 22f);
        bottomBar.offsetMax = new Vector2(-26f, 92f);

        CreateGothicActionButton(bottomBar, "НАЗАД", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(220f, 50f), false, CloseMapSelectModal);
        CreateGothicActionButton(bottomBar, "ВЫБРАТЬ КАРТУ", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(260f, 50f), true, ConfirmMapSelection);

        overlay.SetActive(false);
        return overlay;
    }

    private GameObject BuildOnlineScreen(Transform canvasRoot)
    {
        GameObject root = new GameObject("RootOnline", typeof(RectTransform));
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.SetParent(canvasRoot, false);
        StretchFill(rt, 0f, 0f);

        RectTransform shell = CreatePanel("OnlineShell", rt, spPanel, new Color(1f, 1f, 1f, 0.98f));
        shell.anchorMin = new Vector2(0.5f, 0.5f);
        shell.anchorMax = new Vector2(0.5f, 0.5f);
        shell.pivot = new Vector2(0.5f, 0.5f);
        shell.anchoredPosition = new Vector2(0f, 8f);
        shell.sizeDelta = new Vector2(1620f, 870f);

        BuildTopLobbyHeader(shell, "РЕЖИМ ОНЛАЙН  ·  СПИСОК СЕРВЕРОВ (LAN)", out onlineMapBadgeText, ColGold);

        RectTransform leftCol = CreatePanel("ServerListColumn", shell, spSocket, new Color(0.95f, 0.95f, 0.95f, 0.96f));
        leftCol.anchorMin = new Vector2(0f, 0f);
        leftCol.anchorMax = new Vector2(0f, 1f);
        leftCol.pivot = new Vector2(0f, 1f);
        leftCol.offsetMin = new Vector2(26f, 108f);
        leftCol.offsetMax = new Vector2(910f, -86f);

        BuildSectionTab(leftCol, "СПИСОК ИГР", 210f);

        RectTransform profileBar = CreateSolidBox("ProfileAndIpBar", leftCol, ColInsetMid);
        profileBar.anchorMin = new Vector2(0f, 1f);
        profileBar.anchorMax = new Vector2(1f, 1f);
        profileBar.pivot = new Vector2(0.5f, 1f);
        profileBar.anchoredPosition = new Vector2(0f, -52f);
        profileBar.sizeDelta = new Vector2(-30f, 50f);

        TMP_Text nickLbl = CreateText("NickLbl", profileBar, "НИК:", 14.5f, FontStyles.Bold, ColGold, TextAlignmentOptions.MidlineLeft);
        nickLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
        nickLbl.rectTransform.anchorMax = new Vector2(0f, 1f);
        nickLbl.rectTransform.pivot = new Vector2(0f, 0.5f);
        nickLbl.rectTransform.offsetMin = new Vector2(14f, 0f);
        nickLbl.rectTransform.offsetMax = new Vector2(62f, 0f);

        onlineNickInput = CreateInputField(profileBar, "NickInput", RTSNetManager.SavedNickname, "Введите ник...", 18, 66f, 236f, 36f);
        onlineNickInput.onEndEdit.AddListener(v =>
        {
            string clean = RTSNetManager.SanitizeNickname(v);
            RTSNetManager.SavedNickname = clean;
            onlineNickInput.SetTextWithoutNotify(clean);
        });

        TMP_Text ipLbl = CreateText("IpLbl", profileBar, "ПРЯМОЙ IP:", 14f, FontStyles.Bold, ColMuted, TextAlignmentOptions.MidlineLeft);
        ipLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
        ipLbl.rectTransform.anchorMax = new Vector2(0f, 1f);
        ipLbl.rectTransform.pivot = new Vector2(0f, 0.5f);
        ipLbl.rectTransform.offsetMin = new Vector2(326f, 0f);
        ipLbl.rectTransform.offsetMax = new Vector2(436f, 0f);

        onlineIpInput = CreateInputField(profileBar, "IpInput", RTSNetManager.SavedLastIp, "127.0.0.1", 40, 438f, 234f, 36f);

        CreateGothicActionButton(profileBar, "ПОДКЛ. ПО IP", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(160f, 36f), false, OnDirectIpConnectClicked);

        RectTransform headerRow = CreateSolidBox("TableHeader", leftCol, new Color(0.11f, 0.12f, 0.11f, 0.98f));
        headerRow.anchorMin = new Vector2(0f, 1f);
        headerRow.anchorMax = new Vector2(1f, 1f);
        headerRow.pivot = new Vector2(0.5f, 1f);
        headerRow.anchoredPosition = new Vector2(0f, -110f);
        headerRow.sizeDelta = new Vector2(-30f, 36f);

        CreateTableCell(headerRow, "Название игры", 18f, 310f, FontStyles.Bold, ColGold, TextAlignmentOptions.MidlineLeft);
        CreateTableCell(headerRow, "Карта", 334f, 214f, FontStyles.Bold, ColGold, TextAlignmentOptions.MidlineLeft);
        CreateTableCell(headerRow, "Адрес (LAN)", 554f, 174f, FontStyles.Bold, ColGold, TextAlignmentOptions.Center);
        CreateTableCell(headerRow, "Игроки", 734f, 100f, FontStyles.Bold, ColGold, TextAlignmentOptions.Center);

        onlineTableBody = CreateSolidBox("ServerTableBody", leftCol, ColInsetDark);
        onlineTableBody.anchorMin = new Vector2(0f, 0f);
        onlineTableBody.anchorMax = new Vector2(1f, 1f);
        onlineTableBody.offsetMin = new Vector2(15f, 68f);
        onlineTableBody.offsetMax = new Vector2(-15f, -150f);

        onlineEmptyListText = CreateText(
            "EmptyServerList",
            onlineTableBody,
            "Поиск серверов в локальной сети...\n\nНажмите «Создать игру» на одном ПК или введите IP сервера сверху (127.0.0.1 для двух окон на одном ПК).",
            15.5f,
            FontStyles.Normal,
            ColMuted,
            TextAlignmentOptions.Center);
        StretchFill(onlineEmptyListText.rectTransform, 44f, 36f);

        RectTransform lanHintBar = CreateSolidBox("LanHintBar", leftCol, new Color(0.06f, 0.11f, 0.08f, 0.90f));
        lanHintBar.anchorMin = new Vector2(0f, 0f);
        lanHintBar.anchorMax = new Vector2(1f, 0f);
        lanHintBar.pivot = new Vector2(0.5f, 0f);
        lanHintBar.offsetMin = new Vector2(15f, 16f);
        lanHintBar.offsetMax = new Vector2(-15f, 58f);

        TMP_Text lanHintTxt = CreateText(
            "LanHintTxt",
            lanHintBar,
            $"ВАШ ЛОКАЛЬНЫЙ IP: {RTSNetManager.GetLocalIPv4()}  ·  СОВПАДАЮЩИЕ НИКИ АВТОМАТИЧЕСКИ ПОЛУЧАЮТ (1) И (2)",
            13.5f,
            FontStyles.Bold,
            ColEmerald,
            TextAlignmentOptions.Center);
        StretchFill(lanHintTxt.rectTransform, 12f, 4f);

        RectTransform rightCol = CreatePanel("ServerDetailColumn", shell, spSocket, new Color(0.95f, 0.95f, 0.95f, 0.96f));
        rightCol.anchorMin = new Vector2(0f, 0f);
        rightCol.anchorMax = new Vector2(1f, 1f);
        rightCol.offsetMin = new Vector2(930f, 108f);
        rightCol.offsetMax = new Vector2(-26f, -86f);

        BuildSectionTab(rightCol, "ИНФОРМАЦИЯ О СЕРВЕРЕ", 280f);

        onlineMaxPlayersText = BuildStatChip(rightCol, "МАКС. ИГРОКОВ:", "—", 20f, -54f, 206f);
        onlineMapSizeText = BuildStatChip(rightCol, "РАЗМЕР:", "—", 236f, -54f, 212f);

        RectTransform descBox = CreateSolidBox("OnlineDescBox", rightCol, ColInsetDark);
        descBox.anchorMin = new Vector2(0f, 1f);
        descBox.anchorMax = new Vector2(0f, 1f);
        descBox.pivot = new Vector2(0f, 1f);
        descBox.anchoredPosition = new Vector2(20f, -104f);
        descBox.sizeDelta = new Vector2(428f, 134f);

        onlineDescText = CreateText("OnlineDescText", descBox, "", 14.5f, FontStyles.Normal, ColMuted, TextAlignmentOptions.TopLeft);
        StretchFill(onlineDescText.rectTransform, 14f, 12f);

        RectTransform mmFrame = CreatePanel("OnlineMinimapFrame", rightCol, spPanel, Color.white);
        mmFrame.anchorMin = new Vector2(1f, 1f);
        mmFrame.anchorMax = new Vector2(1f, 1f);
        mmFrame.pivot = new Vector2(1f, 1f);
        mmFrame.anchoredPosition = new Vector2(-20f, -54f);
        mmFrame.sizeDelta = new Vector2(184f, 184f);

        onlineMinimapImage = CreateImage("OnlineMinimapImg", mmFrame, spMinimap, Color.white);
        StretchFill(onlineMinimapImage.rectTransform, 8f, 8f);
        onlineMinimapMarkers = AddMinimapSpawnBadges(onlineMinimapImage.rectTransform);

        RectTransform rulesBox = CreateSolidBox("OnlineRulesBox", rightCol, ColInsetDark);
        rulesBox.anchorMin = new Vector2(0f, 1f);
        rulesBox.anchorMax = new Vector2(1f, 1f);
        rulesBox.pivot = new Vector2(0.5f, 1f);
        rulesBox.anchoredPosition = new Vector2(0f, -252f);
        rulesBox.sizeDelta = new Vector2(-40f, 132f);

        onlineMetaLeftText = CreateText("OnlineMetaLeft", rulesBox, "", 14.5f, FontStyles.Normal, ColParchment, TextAlignmentOptions.TopLeft);
        onlineMetaLeftText.rectTransform.anchorMin = new Vector2(0f, 0f);
        onlineMetaLeftText.rectTransform.anchorMax = new Vector2(0.48f, 1f);
        onlineMetaLeftText.rectTransform.offsetMin = new Vector2(16f, 12f);
        onlineMetaLeftText.rectTransform.offsetMax = new Vector2(-8f, -12f);

        onlineMetaRightText = CreateText("OnlineMetaRight", rulesBox, "", 14.5f, FontStyles.Normal, ColGold, TextAlignmentOptions.TopLeft);
        onlineMetaRightText.rectTransform.anchorMin = new Vector2(0.48f, 0f);
        onlineMetaRightText.rectTransform.anchorMax = new Vector2(1f, 1f);
        onlineMetaRightText.rectTransform.offsetMin = new Vector2(8f, 12f);
        onlineMetaRightText.rectTransform.offsetMax = new Vector2(-16f, -12f);

        RectTransform logBox = CreateSolidBox("BrowserLogBox", rightCol, ColInsetDark);
        logBox.anchorMin = new Vector2(0f, 0f);
        logBox.anchorMax = new Vector2(1f, 1f);
        logBox.offsetMin = new Vector2(20f, 18f);
        logBox.offsetMax = new Vector2(-20f, -398f);

        TMP_Text logHdr = CreateText("BrowserLogHeader", logBox, "ЖУРНАЛ ПОДКЛЮЧЕНИЯ", 13.5f, FontStyles.Bold, ColGold, TextAlignmentOptions.Left);
        logHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        logHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        logHdr.rectTransform.pivot = new Vector2(0f, 1f);
        logHdr.rectTransform.anchoredPosition = new Vector2(14f, -8f);
        logHdr.rectTransform.sizeDelta = new Vector2(-28f, 22f);

        RectTransform logDiv = CreateSolidBox("BrowserLogDiv", logBox, ColDivider);
        logDiv.anchorMin = new Vector2(0f, 1f);
        logDiv.anchorMax = new Vector2(1f, 1f);
        logDiv.pivot = new Vector2(0.5f, 1f);
        logDiv.anchoredPosition = new Vector2(0f, -34f);
        logDiv.sizeDelta = new Vector2(-24f, 1f);

        onlineBrowserLogText = CreateText("BrowserLog", logBox, "", 14, FontStyles.Normal, ColMuted, TextAlignmentOptions.TopLeft);
        onlineBrowserLogText.rectTransform.anchorMin = new Vector2(0f, 0f);
        onlineBrowserLogText.rectTransform.anchorMax = new Vector2(1f, 1f);
        onlineBrowserLogText.rectTransform.offsetMin = new Vector2(14f, 10f);
        onlineBrowserLogText.rectTransform.offsetMax = new Vector2(-14f, -42f);

        RectTransform bottomBar = CreateSolidBox("OnlineBottomBar", shell, ColInsetMid);
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 0f);
        bottomBar.offsetMin = new Vector2(26f, 22f);
        bottomBar.offsetMax = new Vector2(-26f, 94f);

        RectTransform barTopLine = CreateSolidBox("OnlineBarTopLine", bottomBar, ColDivider);
        barTopLine.anchorMin = new Vector2(0f, 1f);
        barTopLine.anchorMax = new Vector2(1f, 1f);
        barTopLine.pivot = new Vector2(0.5f, 1f);
        barTopLine.sizeDelta = new Vector2(0f, 2f);

        CreateGothicActionButton(bottomBar, "ОБНОВИТЬ", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(184f, 52f), false, OnOnlineRefreshClicked);
        CreateGothicActionButton(bottomBar, "←  НАЗАД", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(214f, 0f), new Vector2(174f, 52f), false, CloseOnlineToMain);

        Button raceButton = CreateGothicActionButton(bottomBar, "РАСА", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(400f, 0f), new Vector2(360f, 52f), false, () => CycleRace(0));
        onlineRaceLabel = raceButton.GetComponentInChildren<TMP_Text>();
        onlineRaceLabel.text = $"РАСА: {availableRaces[player1RaceIndex].name.ToUpperInvariant()}";

        CreateGothicActionButton(bottomBar, "СОЗДАТЬ ИГРУ", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-334f, 0f), new Vector2(256f, 52f), false, OnOnlineCreateClicked);

        onlineJoinButton = CreateGothicActionButton(bottomBar, "ПОДКЛЮЧИТЬСЯ К ИГРЕ", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(302f, 52f), true, OnOnlineJoinClicked);
        onlineJoinBg = onlineJoinButton.GetComponent<Image>();
        onlineJoinLabel = onlineJoinButton.GetComponentInChildren<TMP_Text>();

        ResetOnlineBrowserLog();
        SelectRoom("");
        return root;
    }

    private GameObject BuildOnlineLobbyScreen(Transform canvasRoot)
    {
        GameObject root = new GameObject("RootOnlineLobby", typeof(RectTransform));
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.SetParent(canvasRoot, false);
        StretchFill(rt, 0f, 0f);

        RectTransform shell = CreatePanel("OnlineLobbyShell", rt, spPanel, new Color(1f, 1f, 1f, 0.98f));
        shell.anchorMin = new Vector2(0.5f, 0.5f);
        shell.anchorMax = new Vector2(0.5f, 0.5f);
        shell.pivot = new Vector2(0.5f, 0.5f);
        shell.anchoredPosition = new Vector2(0f, 8f);
        shell.sizeDelta = new Vector2(1620f, 870f);

        BuildTopLobbyHeader(shell, "СЕТЕВОЕ ЛОББИ  ·  СХВАТКА 1 НА 1", out lobbyRoleBadgeText, ColGold);

        RectTransform leftCol = CreatePanel("LobbyPlayersAndChat", shell, spSocket, new Color(0.95f, 0.95f, 0.95f, 0.96f));
        leftCol.anchorMin = new Vector2(0f, 0f);
        leftCol.anchorMax = new Vector2(0f, 1f);
        leftCol.pivot = new Vector2(0f, 1f);
        leftCol.offsetMin = new Vector2(26f, 108f);
        leftCol.offsetMax = new Vector2(886f, -86f);

        BuildSectionTab(leftCol, "ИГРОКИ В ЛОББИ", 240f);

        BuildActivePlayerSlot(
            leftCol,
            -60f,
            "Host",
            "Игрок 1  ·  Хост",
            "1",
            ColEmerald,
            out lobbyHostNameText,
            out lobbyHostSubText,
            out lobbyHostRaceText,
            out lobbyHostRaceBtn,
            OnLobbyHostRaceClicked);

        BuildActivePlayerSlot(
            leftCol,
            -160f,
            "Ожидание игрока...",
            "Игрок 2  ·  Свободный слот",
            "2",
            ColCrimson,
            out lobbyClientNameText,
            out lobbyClientSubText,
            out lobbyClientRaceText,
            out lobbyClientRaceBtn,
            OnLobbyClientRaceClicked);

        RectTransform chatBox = CreateSolidBox("OnlineLobbyChat", leftCol, ColInsetDark);
        chatBox.anchorMin = new Vector2(0f, 0f);
        chatBox.anchorMax = new Vector2(1f, 1f);
        chatBox.offsetMin = new Vector2(18f, 68f);
        chatBox.offsetMax = new Vector2(-18f, -264f);

        TMP_Text chatHdr = CreateText("LobbyChatHdr", chatBox, "ЧАТ ЛОББИ", 14, FontStyles.Bold, ColGold, TextAlignmentOptions.Left);
        chatHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
        chatHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
        chatHdr.rectTransform.pivot = new Vector2(0f, 1f);
        chatHdr.rectTransform.anchoredPosition = new Vector2(16f, -10f);
        chatHdr.rectTransform.sizeDelta = new Vector2(-32f, 22f);

        RectTransform chatDiv = CreateSolidBox("LobbyChatDiv", chatBox, ColDivider);
        chatDiv.anchorMin = new Vector2(0f, 1f);
        chatDiv.anchorMax = new Vector2(1f, 1f);
        chatDiv.pivot = new Vector2(0.5f, 1f);
        chatDiv.anchoredPosition = new Vector2(0f, -38f);
        chatDiv.sizeDelta = new Vector2(-28f, 1f);

        lobbyChatLogText = CreateText("LobbyChatLog", chatBox, "", 15, FontStyles.Normal, ColParchment, TextAlignmentOptions.TopLeft);
        lobbyChatLogText.rectTransform.anchorMin = new Vector2(0f, 0f);
        lobbyChatLogText.rectTransform.anchorMax = new Vector2(1f, 1f);
        lobbyChatLogText.rectTransform.offsetMin = new Vector2(16f, 12f);
        lobbyChatLogText.rectTransform.offsetMax = new Vector2(-16f, -48f);

        lobbyChatInput = CreateInputField(leftCol, "LobbyChatInput", "", "Напишите сообщение и нажмите Enter...", 180, 18f, 676f, 40f, anchorBottom: true, bottomY: 18f);
        lobbyChatInput.onSubmit.AddListener(_ => SendLobbyChatFromInput());

        CreateGothicActionButton(leftCol, "ОТПРАВИТЬ", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 18f), new Vector2(142f, 40f), false, SendLobbyChatFromInput);

        RectTransform rightCol = CreatePanel("LobbyMapCol", shell, spSocket, new Color(0.95f, 0.95f, 0.95f, 0.96f));
        rightCol.anchorMin = new Vector2(0f, 0f);
        rightCol.anchorMax = new Vector2(1f, 1f);
        rightCol.offsetMin = new Vector2(906f, 108f);
        rightCol.offsetMax = new Vector2(-26f, -86f);

        BuildSectionTab(rightCol, "КАРТА И ПОДКЛЮЧЕНИЕ", 270f);

        BuildStatChip(rightCol, "МАКС. ИГРОКОВ:", "2", 22f, -56f, 304f);
        BuildStatChip(rightCol, "РАЗМЕР КАРТЫ:", "256×256 м", 342f, -56f, 324f);

        RectTransform mmFrame = CreatePanel("LobbyMinimapFrame", rightCol, spPanel, Color.white);
        mmFrame.anchorMin = new Vector2(0.5f, 1f);
        mmFrame.anchorMax = new Vector2(0.5f, 1f);
        mmFrame.pivot = new Vector2(0.5f, 1f);
        mmFrame.anchoredPosition = new Vector2(0f, -112f);
        mmFrame.sizeDelta = new Vector2(296f, 296f);

        Image mmImg = CreateImage("LobbyMinimapImg", mmFrame, spMinimap, Color.white);
        StretchFill(mmImg.rectTransform, 10f, 10f);
        AddMinimapSpawnBadges(mmImg.rectTransform);

        RectTransform infoBox = CreateSolidBox("LobbyIpBox", rightCol, ColInsetDark);
        infoBox.anchorMin = new Vector2(0f, 0f);
        infoBox.anchorMax = new Vector2(1f, 1f);
        infoBox.offsetMin = new Vector2(22f, 22f);
        infoBox.offsetMax = new Vector2(-22f, -426f);

        lobbyIpHintText = CreateText("LobbyIpHint", infoBox, "", 15.5f, FontStyles.Normal, ColMuted, TextAlignmentOptions.TopLeft);
        StretchFill(lobbyIpHintText.rectTransform, 18f, 16f);

        RectTransform bottomBar = CreateSolidBox("LobbyBottomBar", shell, ColInsetMid);
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 0f);
        bottomBar.offsetMin = new Vector2(26f, 22f);
        bottomBar.offsetMax = new Vector2(-26f, 94f);

        RectTransform barTopLine = CreateSolidBox("LobbyBarLine", bottomBar, ColDivider);
        barTopLine.anchorMin = new Vector2(0f, 1f);
        barTopLine.anchorMax = new Vector2(1f, 1f);
        barTopLine.pivot = new Vector2(0.5f, 1f);
        barTopLine.sizeDelta = new Vector2(0f, 2f);

        CreateGothicActionButton(bottomBar, "←  ВЫЙТИ ИЗ ЛОББИ", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(260f, 52f), false, LeaveOnlineLobby);

        lobbyStartBtn = CreateGothicActionButton(bottomBar, "НАЧАТЬ ИГРУ", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(340f, 52f), true, OnLobbyStartMatchClicked);
        lobbyStartBg = lobbyStartBtn.GetComponent<Image>();
        lobbyStartLabel = lobbyStartBtn.GetComponentInChildren<TMP_Text>();

        return root;
    }

    private TMP_InputField CreateInputField(
        Transform parent,
        string name,
        string initialValue,
        string placeholder,
        int charLimit,
        float x,
        float width,
        float height,
        bool anchorBottom = false,
        float bottomY = 0f)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(TMP_InputField));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        if (anchorBottom)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(x, bottomY);
        }
        else
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0f);
        }
        rt.sizeDelta = new Vector2(width, height);

        Image bg = go.GetComponent<Image>();
        bg.sprite = spSocket;
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.85f, 0.88f, 0.86f, 0.98f);

        GameObject viewportGo = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
        RectTransform vpRt = viewportGo.GetComponent<RectTransform>();
        vpRt.SetParent(rt, false);
        StretchFill(vpRt, 12f, 4f);

        TMP_Text ph = CreateText("Placeholder", vpRt, placeholder, 15, FontStyles.Italic, ColDisabledText, TextAlignmentOptions.MidlineLeft);
        StretchFill(ph.rectTransform, 0f, 0f);
        ph.raycastTarget = false;

        TMP_Text txt = CreateText("Text", vpRt, "", 15.5f, FontStyles.Bold, ColParchment, TextAlignmentOptions.MidlineLeft);
        StretchFill(txt.rectTransform, 0f, 0f);
        txt.raycastTarget = false;

        TMP_InputField input = go.GetComponent<TMP_InputField>();
        input.textViewport = vpRt;
        input.textComponent = txt;
        input.placeholder = ph;
        if (fontAsset != null) input.fontAsset = fontAsset;
        input.characterLimit = charLimit;
        input.caretColor = ColEmerald;
        input.selectionColor = new Color(ColEmerald.r, ColEmerald.g, ColEmerald.b, 0.35f);
        input.text = initialValue ?? "";
        return input;
    }

    private void BuildTopLobbyHeader(Transform shell, string title, out TMP_Text rightBadgeText, Color titleColor)
    {
        RectTransform hdrBar = CreateSolidBox("TopHeaderBar", shell, ColInsetMid);
        hdrBar.anchorMin = new Vector2(0f, 1f);
        hdrBar.anchorMax = new Vector2(1f, 1f);
        hdrBar.pivot = new Vector2(0.5f, 1f);
        hdrBar.offsetMin = new Vector2(16f, -72f);
        hdrBar.offsetMax = new Vector2(-16f, -14f);

        RectTransform bottomLine = CreateSolidBox("HdrLine", hdrBar, ColDivider);
        bottomLine.anchorMin = new Vector2(0f, 0f);
        bottomLine.anchorMax = new Vector2(1f, 0f);
        bottomLine.pivot = new Vector2(0.5f, 0f);
        bottomLine.sizeDelta = new Vector2(0f, 2f);

        Image emblem = CreateImage("HdrEmblem", hdrBar, spEmblem, Color.white);
        emblem.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        emblem.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        emblem.rectTransform.pivot = new Vector2(0f, 0.5f);
        emblem.rectTransform.anchoredPosition = new Vector2(16f, 0f);
        emblem.rectTransform.sizeDelta = new Vector2(40f, 40f);

        TMP_Text titleTxt = CreateText("LobbyTitle", hdrBar, title, 23, FontStyles.Bold, titleColor, TextAlignmentOptions.Left);
        titleTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
        titleTxt.rectTransform.anchorMax = new Vector2(0.68f, 1f);
        titleTxt.rectTransform.offsetMin = new Vector2(68f, 0f);
        titleTxt.rectTransform.offsetMax = new Vector2(0f, 0f);

        RectTransform badge = CreatePanel("RightNameplate", hdrBar, spSocket, Color.white);
        badge.anchorMin = new Vector2(1f, 0.5f);
        badge.anchorMax = new Vector2(1f, 0.5f);
        badge.pivot = new Vector2(1f, 0.5f);
        badge.anchoredPosition = new Vector2(-14f, 0f);
        badge.sizeDelta = new Vector2(360f, 38f);

        rightBadgeText = CreateText("RightBadgeTxt", badge, "", 15f, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        StretchFill(rightBadgeText.rectTransform, 10f, 2f);
    }

    private void BuildSectionTab(Transform parent, string label, float width)
    {
        RectTransform tab = CreateSolidBox($"Tab_{label}", parent, new Color(0.11f, 0.12f, 0.105f, 0.98f));
        tab.anchorMin = new Vector2(0f, 1f);
        tab.anchorMax = new Vector2(0f, 1f);
        tab.pivot = new Vector2(0f, 1f);
        tab.anchoredPosition = new Vector2(18f, -12f);
        tab.sizeDelta = new Vector2(width, 32f);

        RectTransform topAccent = CreateSolidBox("TabAccent", tab, ColGold);
        topAccent.anchorMin = new Vector2(0f, 1f);
        topAccent.anchorMax = new Vector2(1f, 1f);
        topAccent.pivot = new Vector2(0.5f, 1f);
        topAccent.sizeDelta = new Vector2(0f, 2f);

        TMP_Text t = CreateText("TabLbl", tab, label, 14.5f, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        StretchFill(t.rectTransform, 8f, 2f);
    }

    private TMP_Text BuildStatChip(Transform parent, string label, string value, float x, float y, float width)
    {
        RectTransform chip = CreateSolidBox($"Chip_{label}", parent, ColInsetDark);
        chip.anchorMin = new Vector2(0f, 1f);
        chip.anchorMax = new Vector2(0f, 1f);
        chip.pivot = new Vector2(0f, 1f);
        chip.anchoredPosition = new Vector2(x, y);
        chip.sizeDelta = new Vector2(width, 38f);

        TMP_Text keyTxt = CreateText("Key", chip, label, 13.5f, FontStyles.Bold, ColMuted, TextAlignmentOptions.MidlineLeft);
        keyTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
        keyTxt.rectTransform.anchorMax = new Vector2(0.62f, 1f);
        keyTxt.rectTransform.offsetMin = new Vector2(12f, 0f);
        keyTxt.rectTransform.offsetMax = new Vector2(0f, 0f);

        TMP_Text valTxt = CreateText("Val", chip, value, 15, FontStyles.Bold, ColGold, TextAlignmentOptions.MidlineRight);
        valTxt.rectTransform.anchorMin = new Vector2(0.52f, 0f);
        valTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
        valTxt.rectTransform.offsetMin = new Vector2(0f, 0f);
        valTxt.rectTransform.offsetMax = new Vector2(-12f, 0f);
        return valTxt;
    }

    private GameObject AddMinimapSpawnBadges(Transform minimapRoot)
    {
        GameObject holder = new GameObject("SpawnBadges", typeof(RectTransform));
        RectTransform hrt = holder.GetComponent<RectTransform>();
        hrt.SetParent(minimapRoot, false);
        StretchFill(hrt, 0f, 0f);

        CreateSpawnPin(hrt, "1", new Vector2(0.18f, 0.84f), ColEmerald);
        CreateSpawnPin(hrt, "2", new Vector2(0.80f, 0.16f), ColCrimson);
        return holder;
    }

    private void CreateSpawnPin(Transform parent, string num, Vector2 anchor, Color badgeColor)
    {
        RectTransform pin = CreateSolidBox($"SpawnPin_{num}", parent, new Color(0.05f, 0.06f, 0.05f, 0.92f));
        pin.anchorMin = anchor;
        pin.anchorMax = anchor;
        pin.pivot = new Vector2(0.5f, 0.5f);
        pin.sizeDelta = new Vector2(24f, 24f);

        RectTransform inner = CreateSolidBox("Inner", pin, new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.35f));
        StretchFill(inner, 2f, 2f);

        TMP_Text t = CreateText("Num", pin, num, 14, FontStyles.Bold, badgeColor, TextAlignmentOptions.Center);
        StretchFill(t.rectTransform, 0f, 0f);
        t.raycastTarget = false;
    }

    private TMP_Text CreateTableCell(Transform parent, string text, float x, float w, FontStyles style, Color color, TextAlignmentOptions align)
    {
        TMP_Text t = CreateText($"Cell_{text}", parent, text, 15.5f, style, color, align);
        t.rectTransform.anchorMin = new Vector2(0f, 0f);
        t.rectTransform.anchorMax = new Vector2(0f, 1f);
        t.rectTransform.pivot = new Vector2(0f, 0.5f);
        t.rectTransform.offsetMin = new Vector2(x, 0f);
        t.rectTransform.offsetMax = new Vector2(x + w, 0f);
        return t;
    }

    private Button CreateGothicActionButton(
        Transform parent,
        string label,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPos,
        Vector2 size,
        bool primary,
        Action onClick)
    {
        GameObject go = new GameObject($"ActionBtn_{label}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        img.sprite = primary ? spBtnHover : spGothicBtn;
        img.type = Image.Type.Sliced;
        img.color = primary ? new Color(1f, 0.98f, 0.92f, 1f) : new Color(0.92f, 0.92f, 0.90f, 1f);

        Button btn = go.GetComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.12f, 1.12f, 1.08f, 1f);
        cb.pressedColor = new Color(0.82f, 0.82f, 0.80f, 1f);
        cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.65f);
        btn.colors = cb;

        if (onClick != null)
        {
            btn.onClick.AddListener(() =>
            {
                RTSAudioManager.PlayUiClick();
                onClick.Invoke();
            });
        }

        TMP_Text t = CreateText("Label", rt, label, 17f, FontStyles.Bold, primary ? Color.white : ColParchment, TextAlignmentOptions.Center);
        StretchFill(t.rectTransform, 10f, 2f);
        t.raycastTarget = false;

        return btn;
    }

    private void OpenSingleplayer()
    {
        RTSNetManager.Instance?.StopDiscovery();
        RTSNetManager.Instance?.LeaveSession();
        RefreshSingleplayerUI();
        ShowRootScreen(rootSingleplayer);
    }

    private void OpenOnline()
    {
        RTSNetManager net = RTSNetManager.EnsureInstance();
        net.LeaveSession();
        net.StartDiscovery();
        SelectRoom("");
        RebuildServerRows();
        ShowRootScreen(rootOnline);
    }

    private void CloseOnlineToMain()
    {
        RTSNetManager.Instance?.StopDiscovery();
        RTSNetManager.Instance?.LeaveSession();
        ShowRootScreen(rootMain);
    }

    private void OpenMapSelectModal()
    {
        pendingMapIndex = selectedMapIndex;
        RefreshMapSelectModal();
        if (panelMapSelect != null) panelMapSelect.SetActive(true);
    }

    private void CloseMapSelectModal()
    {
        if (panelMapSelect != null) panelMapSelect.SetActive(false);
    }

    private void ConfirmMapSelection()
    {
        selectedMapIndex = Mathf.Clamp(pendingMapIndex, 0, availableMaps.Length - 1);
        RefreshSingleplayerUI();
        CloseMapSelectModal();
    }

    private void CycleRace(int slotIndex)
    {
        if (availableRaces.Length <= 1)
        {
            if (spRaceStatusText != null)
            {
                spRaceStatusText.text = $"Доступна раса: <color=#E0C068>{availableRaces[0].name}</color>.";
            }
            return;
        }

        if (slotIndex == 0)
        {
            player1RaceIndex = (player1RaceIndex + 1) % availableRaces.Length;
        }
        else
        {
            player2RaceIndex = (player2RaceIndex + 1) % availableRaces.Length;
        }

        RefreshSingleplayerUI();
    }

    private void RefreshSingleplayerUI()
    {
        MapEntry map = availableMaps[Mathf.Clamp(selectedMapIndex, 0, availableMaps.Length - 1)];
        RaceEntry r1 = availableRaces[Mathf.Clamp(player1RaceIndex, 0, availableRaces.Length - 1)];
        RaceEntry r2 = availableRaces[Mathf.Clamp(player2RaceIndex, 0, availableRaces.Length - 1)];

        if (spMapNameHeader != null) spMapNameHeader.text = map.displayName.ToUpperInvariant();
        if (spMaxPlayersText != null) spMaxPlayersText.text = map.maxPlayers.ToString();
        if (spMapSizeText != null) spMapSizeText.text = map.mapSize;
        if (spMinimapImage != null) spMinimapImage.sprite = map.minimap;
        if (spMapTitleText != null) spMapTitleText.text = map.displayName;
        if (spMapDescText != null) spMapDescText.text = $"{map.description}\n\n<color=#D6B35C>{map.details}</color>";

        if (spPlayer1RaceText != null) spPlayer1RaceText.text = $"Раса: {r1.name}";
        if (onlineRaceLabel != null) onlineRaceLabel.text = $"РАСА: {r1.name.ToUpperInvariant()}";
        if (spPlayer2RaceText != null) spPlayer2RaceText.text = $"Раса: {r2.name}";
        if (spRaceStatusText != null)
        {
            spRaceStatusText.text = availableRaces.Length > 1
                ? $"<color=#3ED66E>{r1.name}</color>: {r1.tagline}"
                : $"Состав боя: <color=#3ED66E>Player 1 ({r1.name})</color>  против  <color=#DC4838>Player 2 ({r2.name})</color>";
        }
    }

    private void RefreshMapSelectModal()
    {
        MapEntry m = availableMaps[Mathf.Clamp(pendingMapIndex, 0, availableMaps.Length - 1)];
        if (mapModalPreviewImage != null) mapModalPreviewImage.sprite = m.minimap;
        if (mapModalTitleText != null) mapModalTitleText.text = m.displayName;
        if (mapModalMetaText != null) mapModalMetaText.text = $"Макс. игроков: {m.maxPlayers}  ·  Размер: {m.mapSize}";
        if (mapModalDescText != null) mapModalDescText.text = $"{m.description}\n\n{m.details}";

        for (int i = 0; i < mapRows.Count; i++)
        {
            MapRowVisual row = mapRows[i];
            bool active = row.index == pendingMapIndex;
            row.bg.sprite = active ? spSocketActive : spGothicBtn;
            row.bg.color = active ? new Color(1f, 0.98f, 0.94f, 1f) : new Color(0.84f, 0.85f, 0.84f, 0.92f);
            row.accentBar.color = active ? ColEmerald : ColDivider;
            row.title.color = active ? Color.white : ColParchment;
        }
    }

    private void OnRoomsUpdated()
    {
        if (rootOnline != null && rootOnline.activeSelf)
        {
            RebuildServerRows();
        }
    }

    private void RebuildServerRows()
    {
        if (onlineTableBody == null) return;

        for (int i = 0; i < serverRows.Count; i++)
        {
            if (serverRows[i].root != null) Destroy(serverRows[i].root);
        }
        serverRows.Clear();

        IReadOnlyList<RTSNetManager.DiscoveredRoom> rooms = RTSNetManager.Instance != null
            ? RTSNetManager.Instance.DiscoveredRooms
            : Array.Empty<RTSNetManager.DiscoveredRoom>();

        if (onlineEmptyListText != null)
        {
            onlineEmptyListText.gameObject.SetActive(rooms.Count == 0);
        }

        bool stillExists = false;
        for (int i = 0; i < rooms.Count && i < 8; i++)
        {
            RTSNetManager.DiscoveredRoom room = rooms[i];
            string rId = room.roomId;
            if (rId == selectedRoomId) stillExists = true;

            GameObject rowGo = new GameObject($"ServerRow_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            RectTransform rrt = rowGo.GetComponent<RectTransform>();
            rrt.SetParent(onlineTableBody, false);
            rrt.anchorMin = new Vector2(0f, 1f);
            rrt.anchorMax = new Vector2(1f, 1f);
            rrt.pivot = new Vector2(0.5f, 1f);
            rrt.anchoredPosition = new Vector2(0f, -8f - i * 54f);
            rrt.sizeDelta = new Vector2(-16f, 48f);

            Image rowBg = rowGo.GetComponent<Image>();
            rowBg.sprite = spGothicBtn;
            rowBg.type = Image.Type.Sliced;
            rowBg.color = new Color(0.84f, 0.85f, 0.84f, 0.92f);

            RectTransform rowAccent = CreateSolidBox("SelAccent", rrt, ColEmerald);
            rowAccent.anchorMin = new Vector2(0f, 0f);
            rowAccent.anchorMax = new Vector2(0f, 1f);
            rowAccent.pivot = new Vector2(0f, 0.5f);
            rowAccent.offsetMin = new Vector2(5f, 6f);
            rowAccent.offsetMax = new Vector2(9f, -6f);
            rowAccent.gameObject.SetActive(false);

            TMP_Text tName = CreateTableCell(rrt, room.gameName, 18f, 306f, FontStyles.Bold, ColParchment, TextAlignmentOptions.MidlineLeft);
            TMP_Text tMap = CreateTableCell(rrt, room.mapName, 330f, 214f, FontStyles.Normal, ColMuted, TextAlignmentOptions.MidlineLeft);
            TMP_Text tIp = CreateTableCell(rrt, $"{room.hostIp}:{room.tcpPort}", 550f, 174f, FontStyles.Normal, ColMuted, TextAlignmentOptions.Center);
            TMP_Text tPlayers = CreateTableCell(rrt, $"{room.currentPlayers}/{room.maxPlayers}", 730f, 100f, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);

            tName.raycastTarget = false;
            tMap.raycastTarget = false;
            tIp.raycastTarget = false;
            tPlayers.raycastTarget = false;

            Button rowBtn = rowGo.GetComponent<Button>();
            rowBtn.onClick.AddListener(() =>
            {
                RTSAudioManager.PlayUiClick();
                SelectRoom(selectedRoomId == rId ? "" : rId);
            });

            serverRows.Add(new ServerRowVisual
            {
                roomId = rId,
                root = rowGo,
                bg = rowBg,
                accentBar = rowAccent.GetComponent<Image>(),
                nameText = tName,
                mapText = tMap,
                ipText = tIp,
                playersText = tPlayers,
            });
        }

        if (!stillExists && !string.IsNullOrEmpty(selectedRoomId))
        {
            selectedRoomId = "";
        }

        SelectRoom(selectedRoomId);
    }

    private RTSNetManager.DiscoveredRoom FindRoomById(string roomId)
    {
        if (string.IsNullOrEmpty(roomId) || RTSNetManager.Instance == null) return null;
        foreach (RTSNetManager.DiscoveredRoom r in RTSNetManager.Instance.DiscoveredRooms)
        {
            if (r.roomId == roomId) return r;
        }
        return null;
    }

    private void SelectRoom(string roomId)
    {
        selectedRoomId = roomId ?? "";
        RTSNetManager.DiscoveredRoom selected = FindRoomById(selectedRoomId);
        if (selected == null) selectedRoomId = "";

        for (int i = 0; i < serverRows.Count; i++)
        {
            ServerRowVisual row = serverRows[i];
            bool isSel = !string.IsNullOrEmpty(selectedRoomId) && row.roomId == selectedRoomId;
            row.bg.sprite = isSel ? spSocketActive : spGothicBtn;
            row.bg.color = isSel ? new Color(1f, 0.96f, 0.90f, 1f) : new Color(0.84f, 0.85f, 0.84f, 0.92f);
            row.accentBar.gameObject.SetActive(isSel);
            row.nameText.color = isSel ? Color.white : ColParchment;
            row.mapText.color = isSel ? ColParchment : ColMuted;
            row.ipText.color = isSel ? ColGold : ColMuted;
            row.playersText.color = isSel ? ColEmerald : ColParchment;
        }

        bool canJoin = selected != null && selected.currentPlayers < selected.maxPlayers;
        if (onlineJoinButton != null)
        {
            onlineJoinButton.interactable = canJoin;
            if (onlineJoinBg != null)
            {
                onlineJoinBg.sprite = canJoin ? spBtnHover : spGothicBtn;
                onlineJoinBg.color = canJoin ? new Color(1f, 0.98f, 0.92f, 1f) : new Color(0.55f, 0.55f, 0.55f, 0.72f);
            }
            if (onlineJoinLabel != null)
            {
                onlineJoinLabel.color = canJoin ? Color.white : ColDisabledText;
            }
        }

        if (selected == null)
        {
            if (onlineMapBadgeText != null) onlineMapBadgeText.text = "СЕРВЕР НЕ ВЫБРАН";
            if (onlineMaxPlayersText != null) onlineMaxPlayersText.text = "—";
            if (onlineMapSizeText != null) onlineMapSizeText.text = "—";
            if (onlineMinimapImage != null)
            {
                onlineMinimapImage.sprite = spMinimap;
                onlineMinimapImage.color = new Color(0.35f, 0.36f, 0.35f, 0.55f);
            }
            if (onlineMinimapMarkers != null) onlineMinimapMarkers.SetActive(false);
            if (onlineDescText != null)
            {
                onlineDescText.text = "Выберите сервер из списка слева или подключитесь по IP.\n\nКнопка «Подключиться к игре» активируется после выбора сервера.";
            }
            if (onlineMetaLeftText != null) onlineMetaLeftText.text = "Сервер:\nХост:\nАдрес:\nСтатус:";
            if (onlineMetaRightText != null) onlineMetaRightText.text = "Не выбран\n—\n—\nПоиск LAN";
            return;
        }

        MapEntry m = availableMaps[0];
        if (onlineMapBadgeText != null) onlineMapBadgeText.text = selected.mapName.ToUpperInvariant();
        if (onlineMaxPlayersText != null) onlineMaxPlayersText.text = selected.maxPlayers.ToString();
        if (onlineMapSizeText != null) onlineMapSizeText.text = m.mapSize;
        if (onlineMinimapImage != null)
        {
            onlineMinimapImage.sprite = m.minimap;
            onlineMinimapImage.color = Color.white;
        }
        if (onlineMinimapMarkers != null) onlineMinimapMarkers.SetActive(true);
        if (onlineDescText != null) onlineDescText.text = m.description;
        if (onlineMetaLeftText != null) onlineMetaLeftText.text = "Сервер:\nХост:\nАдрес:\nИгроки:";
        if (onlineMetaRightText != null) onlineMetaRightText.text = $"{selected.gameName}\n{selected.hostName}\n{selected.hostIp}:{selected.tcpPort}\n{selected.currentPlayers}/{selected.maxPlayers}";
    }

    private string ReadNicknameInput()
    {
        string raw = onlineNickInput != null ? onlineNickInput.text : RTSNetManager.SavedNickname;
        string clean = RTSNetManager.SanitizeNickname(raw);
        RTSNetManager.SavedNickname = clean;
        if (onlineNickInput != null) onlineNickInput.SetTextWithoutNotify(clean);
        return clean;
    }

    private void OnOnlineRefreshClicked()
    {
        RTSNetManager net = RTSNetManager.EnsureInstance();
        net.StopDiscovery();
        net.StartDiscovery();
        SelectRoom("");
        RebuildServerRows();
        AppendBrowserLog("<color=#D6B35C>[Поиск]</color> Обновление списка локальных серверов...");
    }

    private void OnOnlineCreateClicked()
    {
        string nick = ReadNicknameInput();
        MapEntry m = availableMaps[Mathf.Clamp(selectedMapIndex, 0, availableMaps.Length - 1)];

        RTSNetManager net = RTSNetManager.EnsureInstance();
        net.StopDiscovery();
        if (net.HostGame(nick, player1RaceIndex, m.displayName, m.sceneName))
        {
            lobbyChatLines.Clear();
            AppendLobbyChat("Система", $"Лобби создано. Ваш ник: {nick}. Ожидание подключения игрока...");
            ShowRootScreen(rootOnlineLobby);
            RefreshOnlineLobbyUI();
        }
    }

    private void OnOnlineJoinClicked()
    {
        RTSNetManager.DiscoveredRoom room = FindRoomById(selectedRoomId);
        if (room == null) return;

        string nick = ReadNicknameInput();
        RTSNetManager net = RTSNetManager.EnsureInstance();
        net.StopDiscovery();
        lobbyChatLines.Clear();
        AppendLobbyChat("Система", $"Подключение к {room.gameName} ({room.hostIp}:{room.tcpPort})...");
        net.JoinGame(room.hostIp, room.tcpPort, nick, player1RaceIndex);
    }

    private void OnDirectIpConnectClicked()
    {
        string nick = ReadNicknameInput();
        string rawIp = onlineIpInput != null ? onlineIpInput.text.Trim() : "127.0.0.1";
        if (string.IsNullOrEmpty(rawIp)) rawIp = "127.0.0.1";

        string ip = rawIp;
        int port = RTSNetManager.DefaultGamePort;
        int colon = rawIp.LastIndexOf(':');
        if (colon > 0 && int.TryParse(rawIp.Substring(colon + 1), out int parsedPort))
        {
            ip = rawIp.Substring(0, colon);
            port = parsedPort;
        }

        RTSNetManager net = RTSNetManager.EnsureInstance();
        net.StopDiscovery();
        lobbyChatLines.Clear();
        AppendLobbyChat("Система", $"Подключение к {ip}:{port}...");
        net.JoinGame(ip, port, nick, player1RaceIndex);
    }

    private void OnLobbyUpdated()
    {
        if (RTSNetManager.Instance == null || !RTSNetManager.Instance.IsMultiplayer) return;
        if (rootOnlineLobby != null && !rootOnlineLobby.activeSelf)
        {
            ShowRootScreen(rootOnlineLobby);
        }
        RefreshOnlineLobbyUI();
    }

    private void OnLobbyChatReceived(string sender, string text)
    {
        AppendLobbyChat(sender, text);
    }

    private void OnNetworkStatusNotice(string msg)
    {
        AppendBrowserLog($"<color=#D6B35C>[Сеть]</color> {msg}");
    }

    private void OnNetworkDisconnected(string reason)
    {
        AppendBrowserLog($"<color=#E06454>[Отключено]</color> {reason}");
        if (rootOnlineLobby != null && rootOnlineLobby.activeSelf)
        {
            OpenOnline();
        }
    }

    private void OnLobbyHostRaceClicked()
    {
        if (RTSNetManager.Instance == null || !RTSNetManager.Instance.IsHost) return;
        if (availableRaces.Length <= 1) return;
        int next = (RTSNetManager.Instance.Lobby.hostRaceIndex + 1) % availableRaces.Length;
        player1RaceIndex = next;
        RTSNetManager.Instance.SetLocalRace(next);
    }

    private void OnLobbyClientRaceClicked()
    {
        if (RTSNetManager.Instance == null || !RTSNetManager.Instance.IsClient) return;
        if (availableRaces.Length <= 1) return;
        int next = (RTSNetManager.Instance.Lobby.clientRaceIndex + 1) % availableRaces.Length;
        player1RaceIndex = next;
        RTSNetManager.Instance.SetLocalRace(next);
    }

    private void SendLobbyChatFromInput()
    {
        if (lobbyChatInput == null || RTSNetManager.Instance == null) return;
        string msg = lobbyChatInput.text;
        if (string.IsNullOrWhiteSpace(msg)) return;
        lobbyChatInput.text = "";
        RTSNetManager.Instance.SendLobbyChat(msg);
        lobbyChatInput.ActivateInputField();
    }

    private void LeaveOnlineLobby()
    {
        RTSNetManager.Instance?.LeaveSession();
        OpenOnline();
    }

    private void OnLobbyStartMatchClicked()
    {
        if (RTSNetManager.Instance == null || !RTSNetManager.Instance.IsHost) return;
        RTSNetManager.Instance.StartMultiplayerMatch();
    }

    private void RefreshOnlineLobbyUI()
    {
        RTSNetManager net = RTSNetManager.Instance;
        if (net == null) return;
        RTSNetManager.LobbyStatePayload lob = net.Lobby;

        if (lobbyRoleBadgeText != null)
        {
            lobbyRoleBadgeText.text = net.IsHost
                ? $"ХОСТ  ·  {RTSNetManager.GetLocalIPv4()}:{net.ActiveTcpPort}"
                : $"КЛИЕНТ  ·  ПОДКЛЮЧЕНО";
        }

        string hostRace = availableRaces[Mathf.Clamp(lob.hostRaceIndex, 0, availableRaces.Length - 1)].name;
        string clientRace = availableRaces[Mathf.Clamp(lob.clientRaceIndex, 0, availableRaces.Length - 1)].name;

        if (lobbyHostNameText != null) lobbyHostNameText.text = string.IsNullOrEmpty(lob.hostDisplayNick) ? "Host" : lob.hostDisplayNick;
        if (lobbyHostSubText != null) lobbyHostSubText.text = net.IsHost ? "Игрок 1  ·  Вы (Хост)" : "Игрок 1  ·  Хост";
        if (lobbyHostRaceText != null) lobbyHostRaceText.text = $"Раса: {hostRace}";
        if (lobbyHostRaceBtn != null) lobbyHostRaceBtn.interactable = net.IsHost;

        if (lob.clientConnected)
        {
            if (lobbyClientNameText != null) lobbyClientNameText.text = lob.clientDisplayNick;
            if (lobbyClientSubText != null) lobbyClientSubText.text = net.IsClient ? "Игрок 2  ·  Вы (Клиент)" : "Игрок 2  ·  Подключён";
            if (lobbyClientRaceText != null) lobbyClientRaceText.text = $"Раса: {clientRace}";
            if (lobbyClientRaceBtn != null) lobbyClientRaceBtn.interactable = net.IsClient;
        }
        else
        {
            if (lobbyClientNameText != null) lobbyClientNameText.text = "Ожидание игрока...";
            if (lobbyClientSubText != null) lobbyClientSubText.text = "Игрок 2  ·  Свободный слот";
            if (lobbyClientRaceText != null) lobbyClientRaceText.text = "Ожидание...";
            if (lobbyClientRaceBtn != null) lobbyClientRaceBtn.interactable = false;
        }

        if (lobbyIpHintText != null)
        {
            string localIp = RTSNetManager.GetLocalIPv4();
            lobbyIpHintText.text =
                $"<color=#E0C068><b>Карта:</b></color> {lob.mapName}\n" +
                $"<color=#E0C068><b>Адрес сервера (LAN):</b></color> {localIp}:{net.ActiveTcpPort}\n" +
                $"<color=#E0C068><b>На одном ПК (2 окна):</b></color> 127.0.0.1:{net.ActiveTcpPort}\n\n" +
                (lob.clientConnected
                    ? "<color=#3ED66E>Оба игрока в лобби. Выберите расы и начинайте бой!</color>"
                    : "Сообщите другу IP-адрес или пусть он выберет комнату в списке серверов LAN.");
        }

        if (lobbyStartBtn != null)
        {
            bool canStart = net.IsHost && lob.clientConnected;
            lobbyStartBtn.interactable = canStart;
            if (lobbyStartBg != null)
            {
                lobbyStartBg.sprite = canStart ? spBtnHover : spGothicBtn;
                lobbyStartBg.color = canStart ? new Color(1f, 0.98f, 0.92f, 1f) : new Color(0.55f, 0.55f, 0.55f, 0.72f);
            }
            if (lobbyStartLabel != null)
            {
                lobbyStartLabel.text = net.IsHost
                    ? (lob.clientConnected ? "НАЧАТЬ ИГРУ" : "ОЖИДАНИЕ ИГРОКА 2...")
                    : "ОЖИДАНИЕ СТАРТА ХОСТА...";
                lobbyStartLabel.color = canStart ? Color.white : ColDisabledText;
            }
        }
    }

    private void ResetOnlineBrowserLog()
    {
        onlineBrowserLines.Clear();
        onlineBrowserLines.Add("<color=#D6B35C>[LAN]</color> Введите ник и выберите сервер или создайте игру.");
        onlineBrowserLines.Add("<color=#9EA39A>[Инфо]</color> Одинаковые ники автоматически получают (1) и (2).");
        RenderBrowserLog();
    }

    private void AppendBrowserLog(string line)
    {
        onlineBrowserLines.Add(line);
        while (onlineBrowserLines.Count > 7) onlineBrowserLines.RemoveAt(0);
        RenderBrowserLog();
    }

    private void RenderBrowserLog()
    {
        if (onlineBrowserLogText != null) onlineBrowserLogText.text = string.Join("\n", onlineBrowserLines);
    }

    private void AppendLobbyChat(string sender, string text)
    {
        string color = sender == "Система" ? "#D6B35C" : "#3ED66E";
        lobbyChatLines.Add($"<color={color}>[{sender}]</color> {text}");
        while (lobbyChatLines.Count > 12) lobbyChatLines.RemoveAt(0);
        if (lobbyChatLogText != null) lobbyChatLogText.text = string.Join("\n", lobbyChatLines);
    }

    private void ShowRootScreen(GameObject target)
    {
        if (panelMapSelect != null) panelMapSelect.SetActive(false);
        if (rootMain != null) rootMain.SetActive(target == rootMain);
        if (rootSingleplayer != null) rootSingleplayer.SetActive(target == rootSingleplayer);
        if (rootOnline != null) rootOnline.SetActive(target == rootOnline);
        if (rootOnlineLobby != null) rootOnlineLobby.SetActive(target == rootOnlineLobby);
        if (dimBackdrop != null) dimBackdrop.gameObject.SetActive(target != rootMain);
    }

    private void CreateAudioChannelRow(Transform parent, float yPos, string title, Func<float> getter, Action<float> setter)
    {
        TMP_Text lbl = CreateText($"Lbl_{title}", parent, "", 15.5f, FontStyles.Bold, ColParchment, TextAlignmentOptions.Left);
        lbl.rectTransform.anchorMin = new Vector2(0f, 1f);
        lbl.rectTransform.anchorMax = new Vector2(1f, 1f);
        lbl.rectTransform.pivot = new Vector2(0f, 1f);
        lbl.rectTransform.anchoredPosition = new Vector2(26f, yPos);
        lbl.rectTransform.sizeDelta = new Vector2(-52f, 24f);

        RectTransform barBg = CreateSolidBox($"BarBg_{title}", parent, ColInsetDark);
        barBg.anchorMin = new Vector2(0f, 1f);
        barBg.anchorMax = new Vector2(0f, 1f);
        barBg.pivot = new Vector2(0f, 1f);
        barBg.anchoredPosition = new Vector2(76f, yPos - 30f);
        barBg.sizeDelta = new Vector2(344f, 22f);

        Image fill = CreateImage($"BarFill_{title}", barBg, null, ColEmerald);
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

        CreateSmallButton(parent, "-", 26f, yPos - 26f, 42f, 30f, () =>
        {
            setter(getter() - 0.1f);
            Refresh();
            RTSAudioManager.PlayUiClick();
        });

        CreateSmallButton(parent, "+", 428f, yPos - 26f, 42f, 30f, () =>
        {
            setter(getter() + 0.1f);
            Refresh();
            RTSAudioManager.PlayUiClick();
        });

        Refresh();
    }

    private void CreateSmallButton(Transform parent, string label, float x, float y, float w, float h, Action onClick)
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
        img.sprite = spGothicBtn;
        img.type = Image.Type.Sliced;

        Button btn = go.GetComponent<Button>();
        btn.onClick.AddListener(() => onClick?.Invoke());

        TMP_Text t = CreateText("Lbl", rt, label, 16, FontStyles.Bold, ColParchment, TextAlignmentOptions.Center);
        StretchFill(t.rectTransform, 6f, 0f);
        t.raycastTarget = false;
    }

    private RectTransform CreateRightCard(string name, Transform root, float w, float h)
    {
        RectTransform rt = CreatePanel(name, root, spPanel, new Color(1f, 1f, 1f, 0.96f));
        rt.anchorMin = new Vector2(1f, 0.5f);
        rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-84f, -14f);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    private void ShowSubPanel(GameObject target)
    {
        if (panelSkirmish != null) panelSkirmish.SetActive(target == panelSkirmish);
        if (panelControls != null) panelControls.SetActive(target == panelControls);
        if (panelSettings != null) panelSettings.SetActive(target == panelSettings);
    }

    private void OnPlayClicked()
    {
        if (isLoading) return;
        isLoading = true;
        RTSNetManager.Instance?.LeaveSession();
        GameSetup.SetMultiplayerSession(false, 0);
        GameSetup.SetPlayerNames("Player1", "Player2");
        GameSetup.SetFactions(availableRaces[player1RaceIndex].faction, availableRaces[player2RaceIndex].faction);
        StartCoroutine(LoadBattleSceneRoutine());
    }

    private void OnQuitClicked()
    {
        RTSNetManager.Instance?.LeaveSession();
        Debug.Log("Выход из игры.");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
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

    private static bool IsTypingInInput()
    {
        if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null) return false;
        TMP_InputField field = EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>();
        return field != null && field.isFocused;
    }

    private void Update()
    {
        float t = Time.unscaledTime;

        if (bgRect != null)
        {
            float scale = 1.02f + Mathf.Sin(t * 0.22f) * 0.02f;
            bgRect.localScale = new Vector3(scale, scale, 1f);
            bgRect.anchoredPosition = new Vector2(Mathf.Sin(t * 0.16f) * 14f, Mathf.Cos(t * 0.13f) * 8f);
        }

        for (int i = 0; i < embers.Count; i++)
        {
            EmberParticle e = embers[i];
            Vector2 p = e.rt.anchoredPosition;
            p.y += e.speedY * Time.unscaledDeltaTime;
            if (p.y > 580f)
            {
                p.y = -580f;
                e.baseX = UnityEngine.Random.Range(-940f, 940f);
            }

            p.x = e.baseX + Mathf.Sin(t * e.driftFreq + e.phase) * e.driftAmp;
            e.rt.anchoredPosition = p;

            Color c = e.img.color;
            c.a = e.alpha * (0.6f + 0.4f * Mathf.Sin(t * 2.1f + e.phase));
            e.img.color = c;
        }

        if (!isLoading && !IsTypingInInput() && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (panelMapSelect != null && panelMapSelect.activeSelf)
            {
                RTSAudioManager.PlayUiClick();
                CloseMapSelectModal();
            }
            else if (rootOnlineLobby != null && rootOnlineLobby.activeSelf)
            {
                RTSAudioManager.PlayUiClick();
                LeaveOnlineLobby();
            }
            else if (rootOnline != null && rootOnline.activeSelf)
            {
                RTSAudioManager.PlayUiClick();
                CloseOnlineToMain();
            }
            else if (rootSingleplayer != null && rootSingleplayer.activeSelf)
            {
                RTSAudioManager.PlayUiClick();
                ShowRootScreen(rootMain);
            }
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
        MapEntry selectedMap = availableMaps[Mathf.Clamp(selectedMapIndex, 0, availableMaps.Length - 1)];
        string targetScene = string.IsNullOrEmpty(selectedMap.sceneName) ? battleSceneName : selectedMap.sceneName;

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
        if (loadingText != null)
        {
            loadingText.text = $"ЗАГРУЗКА КАРТЫ {selectedMap.displayName.ToUpperInvariant()}...";
            loadingText.gameObject.SetActive(true);
        }
        yield return null;

        AsyncOperation op = SceneManager.LoadSceneAsync(targetScene);
        if (op == null)
        {
            Debug.LogError($"MainMenuController: не удалось загрузить сцену '{targetScene}'. Проверьте Build Settings.");
            isLoading = false;
            yield break;
        }

        while (!op.isDone)
        {
            yield return null;
        }
    }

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

    private class MenuButtonVisual : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private RectTransform rt;
        private Image bg;
        private TMP_Text label;
        private Image accent;
        private Sprite normalSprite;
        private Sprite hoverSprite;
        private bool isPrimary;
        private bool hovered;
        private float baseX;

        public void Init(RectTransform rect, Image image, TMP_Text lbl, Image accentStrip, Sprite norm, Sprite hov, bool primary)
        {
            rt = rect;
            bg = image;
            label = lbl;
            accent = accentStrip;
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
            if (accent != null) accent.color = ColEmerald;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            if (bg != null && normalSprite != null) bg.sprite = normalSprite;
            if (label != null && !isPrimary) label.color = ColParchment;
            if (accent != null && !isPrimary) accent.color = new Color(ColGold.r, ColGold.g, ColGold.b, 0.55f);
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
