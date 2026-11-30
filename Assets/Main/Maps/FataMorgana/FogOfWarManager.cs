using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

// Туман войны (Fog of War) в стиле Dawn of War: Definitive Edition:
// - Вся карта изначально видна в полутьме (рельеф и стратегические точки читаются),
//   а вокруг своих зданий и отрядов туман рассеивается.
// - Вражеские отряды и здания вне обзора скрываются и в 3D-мире, и на миникарте.
// - При переключении игрока (F1 / F2) туман мгновенно пересчитывается под активного игрока.
// - Клавиша F3 — вкл/выкл тумана войны (удобно для демонстрации).
public class FogOfWarManager : MonoBehaviour
{
    public static FogOfWarManager Instance { get; private set; }

    [Header("Настройки тумана войны")]
    [SerializeField] private bool fogEnabled = true;
    [Tooltip("Как в 1v1-схватках DoW DE: карта сразу видна в полутьме (если выкл — чёрная неразведанная пелена).")]
    [SerializeField] private bool startExplored = true;
    [SerializeField, Range(0f, 1f)] private float exploredFogAlpha = 0.60f;
    [SerializeField, Range(0f, 1f)] private float unexploredFogAlpha = 0.94f;
    [SerializeField] private float blendSpeed = 7f;

    [Header("Радиусы обзора (метры)")]
    [SerializeField] private float monolithSight = 40f;
    [SerializeField] private float buildingSight = 26f;
    [SerializeField] private float lordSight = 32f;
    [SerializeField] private float infantrySight = 28f;
    [SerializeField] private float builderSight = 24f;

    private const int GridRes = 128;

    private Texture2D fogTexture;
    private Color32[] pixels;
    private float[] currentAlpha;
    private bool[] visibleNow;
    private bool[][] exploredPerPlayer;

    private GameObject overlayGo;
    private Mesh overlayMesh;
    private Material overlayMat;

    private Vector2 boundsMin = new Vector2(-128f, -128f);
    private Vector2 boundsMax = new Vector2(128f, 128f);
    private int lastPlayerId = -1;
    private float visionTimer;

    // Кэш рендереров юнитов и зданий, чтобы не вызывать GetComponentsInChildren каждый кадр
    private readonly Dictionary<int, Renderer[]> rendererCache = new();

    public Texture2D FogTexture => fogTexture;
    public bool FogEnabled => fogEnabled;

    private void Awake()
    {
        Instance = this;
        InitBuffers();
    }

    private void Start()
    {
        if (FataMorganaTerrain.Instance != null)
        {
            boundsMin = FataMorganaTerrain.Instance.BoundsMin;
            boundsMax = FataMorganaTerrain.Instance.BoundsMax;
        }

        BuildTerrainOverlay();
        RefreshVisionGrid(true);
        ApplyEntityVisibility();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (fogTexture != null) Destroy(fogTexture);
        if (overlayMesh != null) Destroy(overlayMesh);
        if (overlayMat != null) Destroy(overlayMat);
    }

    private void InitBuffers()
    {
        int count = GridRes * GridRes;
        pixels = new Color32[count];
        currentAlpha = new float[count];
        visibleNow = new bool[count];

        int playerCount = BattleManager.Instance != null ? Mathf.Max(2, BattleManager.Instance.PlayerCount) : 2;
        exploredPerPlayer = new bool[playerCount][];
        for (int p = 0; p < playerCount; p++)
        {
            exploredPerPlayer[p] = new bool[count];
            if (startExplored)
            {
                for (int i = 0; i < count; i++) exploredPerPlayer[p][i] = true;
            }
        }

        float initA = startExplored ? exploredFogAlpha : unexploredFogAlpha;
        byte initByte = (byte)Mathf.RoundToInt(initA * 255f);
        for (int i = 0; i < count; i++)
        {
            currentAlpha[i] = initA;
            pixels[i] = new Color32(6, 10, 8, initByte);
        }

        fogTexture = new Texture2D(GridRes, GridRes, TextureFormat.RGBA32, false)
        {
            name = "FogOfWar_Tex",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        fogTexture.SetPixels32(pixels);
        fogTexture.Apply(false);
    }

    // Создаёт лёгкий 3D-слой тумана, повторяющий рельеф Fata Morgana (чуть выше земли), без коллайдера.
    private void BuildTerrainOverlay()
    {
        const int meshRes = 97;
        float worldSize = FataMorganaTerrain.Instance != null && FataMorganaTerrain.Instance.Data != null
            ? FataMorganaTerrain.Instance.Data.sizeMeters
            : 512f;
        float half = worldSize * 0.5f;
        float step = worldSize / (meshRes - 1);

        Vector3[] verts = new Vector3[meshRes * meshRes];
        Vector2[] uvs = new Vector2[meshRes * meshRes];

        for (int iz = 0; iz < meshRes; iz++)
        {
            float z = -half + iz * step;
            float v = (z - boundsMin.y) / Mathf.Max(1f, boundsMax.y - boundsMin.y);
            int row = iz * meshRes;

            for (int ix = 0; ix < meshRes; ix++)
            {
                float x = -half + ix * step;
                float u = (x - boundsMin.x) / Mathf.Max(1f, boundsMax.x - boundsMin.x);
                float y = SampleTerrainY(x, z) + 0.24f;

                verts[row + ix] = new Vector3(x, y, z);
                uvs[row + ix] = new Vector2(u, v);
            }
        }

        int[] tris = new int[(meshRes - 1) * (meshRes - 1) * 6];
        int ti = 0;
        for (int iz = 0; iz < meshRes - 1; iz++)
        {
            int r0 = iz * meshRes;
            int r1 = (iz + 1) * meshRes;
            for (int ix = 0; ix < meshRes - 1; ix++)
            {
                int i00 = r0 + ix;
                int i10 = i00 + 1;
                int i01 = r1 + ix;
                int i11 = i01 + 1;

                tris[ti++] = i00;
                tris[ti++] = i01;
                tris[ti++] = i11;
                tris[ti++] = i00;
                tris[ti++] = i11;
                tris[ti++] = i10;
            }
        }

        overlayMesh = new Mesh
        {
            name = "FogOfWar_OverlayMesh",
            indexFormat = IndexFormat.UInt32
        };
        overlayMesh.vertices = verts;
        overlayMesh.uv = uvs;
        overlayMesh.triangles = tris;
        overlayMesh.RecalculateBounds();

        Shader shader = Shader.Find("Sprites/Default")
                     ?? Shader.Find("Universal Render Pipeline/Unlit");
        overlayMat = new Material(shader)
        {
            name = "FogOfWar_Mat",
            mainTexture = fogTexture,
            renderQueue = 3000
        };
        if (overlayMat.HasProperty("_BaseMap")) overlayMat.SetTexture("_BaseMap", fogTexture);
        if (overlayMat.HasProperty("_Color")) overlayMat.SetColor("_Color", Color.white);
        if (overlayMat.HasProperty("_BaseColor")) overlayMat.SetColor("_BaseColor", Color.white);

        overlayGo = new GameObject("FogOfWar_Overlay");
        overlayGo.transform.SetParent(transform, false);
        overlayGo.layer = 2; // Ignore Raycast — не мешает кликам и NavMesh

        MeshFilter mf = overlayGo.AddComponent<MeshFilter>();
        mf.sharedMesh = overlayMesh;

        MeshRenderer mr = overlayGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = overlayMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    private static float SampleTerrainY(float x, float z)
    {
        if (FataMorganaTerrain.Instance != null)
        {
            Collider col = FataMorganaTerrain.Instance.GetComponent<Collider>();
            if (col != null && col.Raycast(new Ray(new Vector3(x, 120f, z), Vector3.down), out RaycastHit hit, 240f))
            {
                return hit.point.y;
            }
        }

        return 0f;
    }

    // ---------- обновление каждый кадр ----------

    private void Update()
    {
        // F3 — быстрое вкл/выкл тумана войны для тестирования и презентации
        if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
        {
            SetFogEnabled(!fogEnabled);
        }

        if (overlayGo != null && overlayGo.activeSelf != fogEnabled)
        {
            overlayGo.SetActive(fogEnabled);
        }

        int localId = BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : 0;
        bool switchedPlayer = localId != lastPlayerId;

        visionTimer -= Time.deltaTime;
        if (switchedPlayer || visionTimer <= 0f)
        {
            visionTimer = 0.08f; // ~12 раз в секунду — плавно и почти бесплатно для CPU
            RefreshVisionGrid(switchedPlayer);
            ApplyEntityVisibility();
        }

        if (fogEnabled)
        {
            UpdateFogTexture(switchedPlayer);
        }
    }

    public void SetFogEnabled(bool enabled)
    {
        fogEnabled = enabled;
        if (overlayGo != null) overlayGo.SetActive(fogEnabled);
        ApplyEntityVisibility();
        Debug.Log(fogEnabled ? "Туман войны: ВКЛ (F3 — переключить)." : "Туман войны: ВЫКЛ (F3 — переключить).");
    }

    // ---------- расчёт обзора ----------

    private void RefreshVisionGrid(bool instantSnap)
    {
        int localId = BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : 0;
        lastPlayerId = localId;

        System.Array.Clear(visibleNow, 0, visibleNow.Length);

        if (localId < 0 || localId >= exploredPerPlayer.Length)
        {
            return;
        }

        bool[] explored = exploredPerPlayer[localId];

        // Обзор от зданий игрока
        for (int i = 0; i < Building.All.Count; i++)
        {
            Building b = Building.All[i];
            if (b == null || b.PlayerId != localId || (b.Health != null && b.Health.IsDead)) continue;
            float r = b.Data != null && b.Data.buildingType == BuildingType.Production ? monolithSight : buildingSight;
            RevealCircle(b.transform.position, r, explored);
        }

        // Обзор от бойцов игрока
        for (int i = 0; i < Squad.All.Count; i++)
        {
            Squad s = Squad.All[i];
            if (s == null || s.PlayerId != localId || s.Data == null) continue;
            float r = GetUnitSight(s.Data);
            var members = s.Members;
            for (int m = 0; m < members.Count; m++)
            {
                RTSUnit u = members[m];
                if (u != null && (u.Health == null || !u.Health.IsDead))
                {
                    RevealCircle(u.transform.position, r, explored);
                }
            }
        }

        if (instantSnap)
        {
            UpdateFogTexture(true);
        }
    }

    private float GetUnitSight(UnitData d)
    {
        return d.unitType switch
        {
            UnitType.Builder => builderSight,
            UnitType.HeavyInfantry => lordSight,
            _ => infantrySight,
        };
    }

    private void RevealCircle(Vector3 worldPos, float radiusMeters, bool[] explored)
    {
        float mapW = Mathf.Max(1f, boundsMax.x - boundsMin.x);
        float mapH = Mathf.Max(1f, boundsMax.y - boundsMin.y);

        float cx = (worldPos.x - boundsMin.x) / mapW * (GridRes - 1);
        float cz = (worldPos.z - boundsMin.y) / mapH * (GridRes - 1);
        float radCells = radiusMeters / mapW * GridRes;
        float radSq = radCells * radCells;

        int minX = Mathf.Max(0, Mathf.FloorToInt(cx - radCells));
        int maxX = Mathf.Min(GridRes - 1, Mathf.CeilToInt(cx + radCells));
        int minZ = Mathf.Max(0, Mathf.FloorToInt(cz - radCells));
        int maxZ = Mathf.Min(GridRes - 1, Mathf.CeilToInt(cz + radCells));

        for (int z = minZ; z <= maxZ; z++)
        {
            float dz = z - cz;
            float dzSq = dz * dz;
            int row = z * GridRes;

            for (int x = minX; x <= maxX; x++)
            {
                float dx = x - cx;
                if (dx * dx + dzSq <= radSq)
                {
                    int idx = row + x;
                    visibleNow[idx] = true;
                    explored[idx] = true;
                }
            }
        }
    }

    private void UpdateFogTexture(bool instant)
    {
        int localId = BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : 0;
        bool[] explored = (localId >= 0 && localId < exploredPerPlayer.Length) ? exploredPerPlayer[localId] : null;
        float step = instant ? 1f : Mathf.Clamp01(Time.deltaTime * blendSpeed);
        bool dirty = instant;

        for (int i = 0; i < currentAlpha.Length; i++)
        {
            float target = visibleNow[i]
                ? 0f
                : (explored != null && explored[i] ? exploredFogAlpha : unexploredFogAlpha);

            float cur = currentAlpha[i];
            if (Mathf.Abs(cur - target) > 0.002f)
            {
                cur = instant ? target : Mathf.MoveTowards(cur, target, step);
                currentAlpha[i] = cur;
                pixels[i].a = (byte)Mathf.RoundToInt(cur * 255f);
                dirty = true;
            }
        }

        if (dirty)
        {
            fogTexture.SetPixels32(pixels);
            fogTexture.Apply(false);
        }
    }

    // ---------- видимость вражеских юнитов и зданий ----------

    public bool IsPositionVisible(Vector3 worldPos)
    {
        if (!fogEnabled || visibleNow == null)
        {
            return true;
        }

        float mapW = Mathf.Max(1f, boundsMax.x - boundsMin.x);
        float mapH = Mathf.Max(1f, boundsMax.y - boundsMin.y);

        int x = Mathf.Clamp(Mathf.RoundToInt((worldPos.x - boundsMin.x) / mapW * (GridRes - 1)), 0, GridRes - 1);
        int z = Mathf.Clamp(Mathf.RoundToInt((worldPos.z - boundsMin.y) / mapH * (GridRes - 1)), 0, GridRes - 1);
        return visibleNow[z * GridRes + x];
    }

    private void ApplyEntityVisibility()
    {
        int localId = BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : 0;

        for (int i = 0; i < Building.All.Count; i++)
        {
            Building b = Building.All[i];
            if (b == null) continue;
            bool show = !fogEnabled || b.PlayerId == localId || IsPositionVisible(b.transform.position);
            SetRenderersVisible(b.gameObject, show);
        }

        for (int i = 0; i < Squad.All.Count; i++)
        {
            Squad s = Squad.All[i];
            if (s == null) continue;
            bool isOwn = s.PlayerId == localId;
            var members = s.Members;

            for (int m = 0; m < members.Count; m++)
            {
                RTSUnit u = members[m];
                if (u == null) continue;
                bool show = !fogEnabled || isOwn || IsPositionVisible(u.transform.position);
                SetRenderersVisible(u.gameObject, show);
            }
        }
    }

    private void SetRenderersVisible(GameObject go, bool visible)
    {
        int id = go.GetInstanceID();
        if (!rendererCache.TryGetValue(id, out Renderer[] rends) || rends == null)
        {
            rends = go.GetComponentsInChildren<Renderer>(true);
            rendererCache[id] = rends;
        }

        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] != null && rends[i].enabled != visible)
            {
                rends[i].enabled = visible;
            }
        }
    }
}
