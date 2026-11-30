using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

// Загружает карту Fata Morgana (Dawn of War: Definitive Edition) в полном масштабе 512×512 м
// (игровая арена 256×256 м в центре + 128 м каньонных скал по краям, чтобы не было пустоты за картой).
// Строит 3D-рельеф, расставляет все 345 аутентичных объектов окружения из .sgb (скалы, шпили,
// укрепления центрального моста, руины, трубы, баррикады, пустынную растительность, стратегические
// точки и реликты) в объединённые статические батчи и запекает NavMesh до спавна баз.
[ExecuteAlways]
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
public class FataMorganaTerrain : MonoBehaviour
{
    [Serializable]
    public struct MapPoint
    {
        public float x;
        public float y;
        public float z;
        public Vector3 ToVector3() => new Vector3(x, y, z);
    }

    [Serializable]
    public struct PropEntry
    {
        public string kind;
        public float x;
        public float y;
        public float z;
        public float yaw;
        public float scale;
    }

    [Serializable]
    public class MapData
    {
        public string mapName;
        public float sizeMeters = 512f;
        public float playableSizeMeters = 256f;
        public float minX = -128f;
        public float maxX = 128f;
        public float minZ = -128f;
        public float maxZ = 128f;
        public int heightmapResolution = 257;
        public float maxHeight = 23.69f;
        public MapPoint[] playerStarts;
        public MapPoint[] strategicPoints;
        public MapPoint[] criticalLocations;
        public MapPoint[] relics;
        public PropEntry[] props;
    }

    public static FataMorganaTerrain Instance { get; private set; }

    [Header("Ассеты карты")]
    [SerializeField] private Material terrainMaterial;
    [SerializeField] private bool buildEnvironmentProps = true;
    [SerializeField] private bool spawnStrategicMarkers = true;
    [SerializeField] private bool applyDesertAtmosphere = true;
    [SerializeField] private bool bakeNavMeshOnAwake = true;

    public MapData Data { get; private set; }
    public float MapSize => Data != null ? Data.playableSizeMeters : 256f;
    public Vector2 BoundsMin => Data != null ? new Vector2(Data.minX, Data.minZ) : new Vector2(-128f, -128f);
    public Vector2 BoundsMax => Data != null ? new Vector2(Data.maxX, Data.maxZ) : new Vector2(128f, 128f);

    private Mesh generatedMesh;
    private readonly List<Mesh> runtimeMeshes = new();

    private void OnEnable()
    {
        Instance = this;
        BuildTerrainMesh();
    }

    private void Awake()
    {
        Instance = this;
        BuildTerrainMesh();

        if (Application.isPlaying)
        {
            if (applyDesertAtmosphere)
            {
                ApplyDesertAtmosphere();
            }

            if (buildEnvironmentProps)
            {
                BuildEnvironmentProps();
            }

            if (spawnStrategicMarkers)
            {
                EnsurePointMarkers();
            }

            if (bakeNavMeshOnAwake)
            {
                RebuildNavMesh();
            }

            if (FogOfWarManager.Instance == null && GetComponent<FogOfWarManager>() == null)
            {
                gameObject.AddComponent<FogOfWarManager>();
            }
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ReleaseMesh(ref generatedMesh);
        for (int i = 0; i < runtimeMeshes.Count; i++)
        {
            Mesh m = runtimeMeshes[i];
            ReleaseMesh(ref m);
        }

        runtimeMeshes.Clear();
    }

    private static void ReleaseMesh(ref Mesh m)
    {
        if (m == null) return;
        if (Application.isPlaying) Destroy(m);
        else DestroyImmediate(m);
        m = null;
    }

    // ---------- 1. ПОСТРОЕНИЕ 3D-РЕЛЬЕФА 512×512 м ----------

    [ContextMenu("Rebuild Fata Morgana Terrain")]
    public void BuildTerrainMesh()
    {
        TextAsset metaAsset = Resources.Load<TextAsset>("FataMorgana/FataMorgana_MapData");
        if (metaAsset != null)
        {
            Data = JsonUtility.FromJson<MapData>(metaAsset.text);
        }
        else if (Data == null)
        {
            Data = new MapData();
        }

        TextAsset heightAsset = Resources.Load<TextAsset>("FataMorgana/FataMorgana_Heightmap_257");
        if (heightAsset == null)
        {
            Debug.LogWarning("FataMorganaTerrain: не найден Resources/FataMorgana/FataMorgana_Heightmap_257.bytes");
            return;
        }

        int res = Data.heightmapResolution;
        byte[] raw = heightAsset.bytes;
        if (raw.Length < res * res * 2)
        {
            Debug.LogError($"FataMorganaTerrain: некорректный размер heightmap ({raw.Length} байт).");
            return;
        }

        float size = Data.sizeMeters;
        float half = size * 0.5f;
        float step = size / (res - 1);
        float maxH = Data.maxHeight;

        Vector3[] verts = new Vector3[res * res];
        Vector2[] uvs = new Vector2[res * res];

        for (int iz = 0; iz < res; iz++)
        {
            float z = -half + iz * step;
            float v = iz / (float)(res - 1);
            int row = iz * res;

            for (int ix = 0; ix < res; ix++)
            {
                int idx = row + ix;
                ushort sample = (ushort)(raw[idx * 2] | (raw[idx * 2 + 1] << 8));
                float y = (sample / 65535f) * maxH;
                float x = -half + ix * step;

                verts[idx] = new Vector3(x, y, z);
                uvs[idx] = new Vector2(ix / (float)(res - 1), v);
            }
        }

        int quadCount = (res - 1) * (res - 1);
        int[] tris = new int[quadCount * 6];
        int ti = 0;

        for (int iz = 0; iz < res - 1; iz++)
        {
            int row0 = iz * res;
            int row1 = (iz + 1) * res;

            for (int ix = 0; ix < res - 1; ix++)
            {
                int i00 = row0 + ix;
                int i10 = i00 + 1;
                int i01 = row1 + ix;
                int i11 = i01 + 1;

                tris[ti++] = i00;
                tris[ti++] = i01;
                tris[ti++] = i11;

                tris[ti++] = i00;
                tris[ti++] = i11;
                tris[ti++] = i10;
            }
        }

        ReleaseMesh(ref generatedMesh);
        generatedMesh = new Mesh
        {
            name = "FataMorgana_TerrainMesh",
            indexFormat = IndexFormat.UInt32
        };
        generatedMesh.vertices = verts;
        generatedMesh.uv = uvs;
        generatedMesh.triangles = tris;
        generatedMesh.RecalculateNormals();
        generatedMesh.RecalculateTangents();
        generatedMesh.RecalculateBounds();

        MeshFilter mf = GetComponent<MeshFilter>();
        MeshRenderer mr = GetComponent<MeshRenderer>();
        MeshCollider mc = GetComponent<MeshCollider>();

        mf.sharedMesh = generatedMesh;
        mc.sharedMesh = null;
        mc.sharedMesh = generatedMesh;

        if (terrainMaterial != null)
        {
            mr.sharedMaterial = terrainMaterial;
        }
        else if (mr.sharedMaterial == null)
        {
            mr.sharedMaterial = CreateFallbackTerrainMaterial();
        }
    }

    private static Material CreateFallbackTerrainMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader) { name = "FataMorgana_RuntimeMat" };

        Texture2D albedo = Resources.Load<Texture2D>("FataMorgana/FataMorgana_Albedo");
        Texture2D normal = Resources.Load<Texture2D>("FataMorgana/FataMorgana_Normal");

        if (albedo != null)
        {
            mat.mainTexture = albedo;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
        }

        if (normal != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
        }

        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
        return mat;
    }

    // ---------- 2. ПУСТЫННАЯ АТМОСФЕРА И ДЫМКА КАНЬОНА ----------

    private void ApplyDesertAtmosphere()
    {
        Color haze = new Color(0.56f, 0.49f, 0.39f, 1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = haze;
        RenderSettings.fogStartDistance = 90f;
        RenderSettings.fogEndDistance = 240f;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.58f, 0.54f, 0.46f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.45f, 0.38f, 0.30f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.24f, 0.20f, 0.15f, 1f);

        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.backgroundColor = haze;
        }

        Light sun = FindFirstObjectByType<Light>();
        if (sun != null && sun.type == LightType.Directional)
        {
            sun.color = new Color(1f, 0.92f, 0.78f, 1f);
            sun.intensity = 1.65f;
            sun.transform.rotation = Quaternion.Euler(46f, 132f, 0f);
        }
    }

    // ---------- 3. 3D-ОБЪЕКТЫ ОКРУЖЕНИЯ ИЗ FATA MORGANA (СКАЛЫ, МОСТ, РУИНЫ, КУСТЫ) ----------

    private void BuildEnvironmentProps()
    {
        if (Data == null || transform.Find("EnvironmentProps") != null)
        {
            return;
        }

        GameObject root = new GameObject("EnvironmentProps");
        root.transform.SetParent(transform, false);

        var rocks = new MeshBatch();
        var stone = new MeshBatch();
        var metal = new MeshBatch();
        var foliage = new MeshBatch();

        // 3a) Центральный каменный мост (парапеты и контрфорсы между двумя кратерами, как в DoW)
        BuildCentralBridgeBattlements(stone, root.transform);

        // 3b) Все 345 аутентичных объектов из 2p_fata_morgana.sgb
        if (Data.props != null)
        {
            for (int i = 0; i < Data.props.Length; i++)
            {
                PropEntry p = Data.props[i];
                Vector3 pos = new Vector3(p.x, p.y, p.z);
                float yaw = p.yaw;
                float s = Mathf.Max(0.4f, p.scale);
                int seed = i * 73856093 ^ Mathf.RoundToInt(p.x * 13f) ^ Mathf.RoundToInt(p.z * 29f);

                switch (p.kind)
                {
                    case "spire":
                        AddRockSpire(rocks, pos, yaw, s, seed);
                        AddStaticObstacle(root.transform, pos, new Vector3(3.2f * s, 5f * s, 3.2f * s), yaw);
                        break;

                    case "boulder":
                        AddBoulderCluster(rocks, pos, yaw, s, seed);
                        if (s >= 1.1f)
                        {
                            AddStaticObstacle(root.transform, pos, new Vector3(3.0f * s, 3f * s, 3.0f * s), yaw);
                        }
                        break;

                    case "rock_flat":
                        AddFlatRock(rocks, pos, yaw, s, seed);
                        break;

                    case "wall":
                    case "ruin":
                        AddRuinedWall(stone, pos, yaw, s, seed);
                        AddStaticObstacle(root.transform, pos, new Vector3(4.5f * s, 3.5f, 1.4f * s), yaw);
                        break;

                    case "dome":
                        AddRuinDome(stone, pos, yaw, s, seed);
                        AddStaticObstacle(root.transform, pos, new Vector3(5.2f * s, 4f, 5.2f * s), yaw);
                        break;

                    case "pipe":
                        AddIndustrialPipe(metal, pos, yaw, s);
                        break;

                    case "barricade":
                        AddTankTrap(metal, pos, yaw, s);
                        break;

                    case "fossil":
                        AddDesertFossil(stone, pos, yaw, s);
                        break;

                    case "bush":
                        AddDesertScrub(foliage, pos, yaw, s, seed);
                        break;
                }
            }
        }

        // Создаём 4 объединённых статических меша (всего 4 Draw Call на всю карту!)
        Material rockMat = MakeTexturedLitMat("PropRocks_Mat", "FataMorgana/prop_rock", new Color(0.86f, 0.74f, 0.60f, 1f), 0.08f, 0f);
        Material stoneMat = MakeTexturedLitMat("PropStone_Mat", "FataMorgana/prop_stone", new Color(0.84f, 0.80f, 0.72f, 1f), 0.12f, 0f);
        Material metalMat = MakeLitColorMat("PropMetal_Mat", new Color(0.28f, 0.25f, 0.22f, 1f), 0.35f, 0.55f);
        Material foliageMat = MakeLitColorMat("PropFoliage_Mat", new Color(0.36f, 0.38f, 0.20f, 1f), 0.05f, 0f);

        SpawnBatchObject(root.transform, "Props_Rocks", rocks, rockMat, true);
        SpawnBatchObject(root.transform, "Props_BridgeAndRuins", stone, stoneMat, true);
        SpawnBatchObject(root.transform, "Props_Industrial", metal, metalMat, true);
        SpawnBatchObject(root.transform, "Props_Vegetation", foliage, foliageMat, false);
    }

    private void BuildCentralBridgeBattlements(MeshBatch stone, Transform obstacleParent)
    {
        // Два каменных парапета с контрфорсами по бокам центрального моста (x = ±12.8, z от -30 до +30)
        float[] sides = { -12.8f, 12.8f };
        for (int sIdx = 0; sIdx < sides.Length; sIdx++)
        {
            float sx = sides[sIdx];
            float yMid = SampleSurfaceY(sx, 0f);

            // Основная стена парапета
            AddBox(stone, new Vector3(sx, yMid + 0.85f, 0f), new Vector3(1.5f, 2.2f, 52f), Quaternion.identity);
            AddStaticObstacle(obstacleParent, new Vector3(sx, yMid + 1f, 0f), new Vector3(1.8f, 3f, 52f), 0f);

            // Контрфорсы-опоры вдоль моста (как на оригинальной Fata Morgana)
            for (int i = -3; i <= 3; i++)
            {
                float pz = i * 7.6f;
                float py = SampleSurfaceY(sx, pz);
                float outDir = sx > 0f ? 1f : -1f;
                AddBox(stone, new Vector3(sx + outDir * 1.15f, py + 0.55f, pz), new Vector3(2.2f, 2.4f, 1.5f), Quaternion.identity);
                // Зубец сверху парапета
                AddBox(stone, new Vector3(sx, py + 2.15f, pz), new Vector3(1.7f, 0.65f, 1.9f), Quaternion.identity);
            }
        }
    }

    private float SampleSurfaceY(float x, float z)
    {
        if (Physics.Raycast(new Vector3(x, 80f, z), Vector3.down, out RaycastHit hit, 160f))
        {
            return hit.point.y;
        }

        return 3f;
    }

    private void SpawnBatchObject(Transform parent, string name, MeshBatch batch, Material mat, bool castShadows)
    {
        if (batch.Vertices.Count == 0) return;

        Mesh mesh = batch.BuildMesh(name);
        runtimeMeshes.Add(mesh);

        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = true;
    }

    private static void AddStaticObstacle(Transform parent, Vector3 pos, Vector3 size, float yawDeg)
    {
        GameObject go = new GameObject("Obstacle");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yawDeg, 0f));

        NavMeshObstacle obs = go.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.size = size;
        obs.center = new Vector3(0f, size.y * 0.4f, 0f);
        obs.carving = true;
    }

    // ---------- 4. СТРАТЕГИЧЕСКИЕ ТОЧКИ И РЕЛИКТЫ (3D-ОБЕЛИСКИ + ЗАХВАТНЫЕ КОЛЬЦА) ----------

    private void EnsurePointMarkers()
    {
        if (Data == null || transform.Find("MapPoints") != null)
        {
            return;
        }

        GameObject root = new GameObject("MapPoints");
        root.transform.SetParent(transform, false);

        Material plinthMat = MakeLitColorMat("PointPlinth_Mat", new Color(0.18f, 0.20f, 0.19f, 1f), 0.22f, 0.45f);
        Material spGlow = MakeEmissiveMat("SPGlow_Mat", new Color(1f, 0.80f, 0.20f, 1f), 1.4f);
        Material critGlow = MakeEmissiveMat("CritGlow_Mat", new Color(0.22f, 0.92f, 1f, 1f), 1.5f);
        Material relicGlow = MakeEmissiveMat("RelicGlow_Mat", new Color(0.20f, 1f, 0.48f, 1f), 1.8f);

        SpawnShrineGroup(root.transform, "StrategicPoint", Data.strategicPoints, plinthMat, spGlow, 2.2f, 3.2f, false);
        SpawnShrineGroup(root.transform, "CriticalLocation", Data.criticalLocations, plinthMat, critGlow, 2.8f, 4.4f, true);
        SpawnShrineGroup(root.transform, "Relic", Data.relics, plinthMat, relicGlow, 3.0f, 5.0f, true);
    }

    private static void SpawnShrineGroup(
        Transform parent, string prefix, MapPoint[] points, Material plinthMat, Material glowMat,
        float radius, float height, bool withPillars)
    {
        if (points == null) return;

        for (int i = 0; i < points.Length; i++)
        {
            Vector3 pos = points[i].ToVector3();
            GameObject go = new GameObject($"{prefix}_{i + 1}");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<CommandPoint>();

            // Каменный постамент
            CreateCleanPrimitive(PrimitiveType.Cylinder, "Plinth", go.transform,
                new Vector3(0f, 0.18f, 0f), new Vector3(radius * 1.45f, 0.22f, radius * 1.45f), plinthMat);

            // Светящееся кольцо захвата на постаменте
            CreateCleanPrimitive(PrimitiveType.Cylinder, "EnergyRing", go.transform,
                new Vector3(0f, 0.36f, 0f), new Vector3(radius * 1.15f, 0.05f, radius * 1.15f), glowMat);

            // Центральный пилон / флагшток
            CreateCleanPrimitive(PrimitiveType.Cube, "PylonCore", go.transform,
                new Vector3(0f, height * 0.5f + 0.2f, 0f), new Vector3(0.45f, height, 0.45f), plinthMat);

            // Кристалл-маяк на вершине
            GameObject crystal = CreateCleanPrimitive(PrimitiveType.Cube, "BeaconCrystal", go.transform,
                new Vector3(0f, height + 0.55f, 0f), new Vector3(0.55f, 0.85f, 0.55f), glowMat);
            crystal.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);

            // Боковые стелы для Реликтов и Критических точек
            if (withPillars)
            {
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * 90f * Mathf.Deg2Rad;
                    Vector3 pOff = new Vector3(Mathf.Cos(ang) * radius * 0.8f, height * 0.32f, Mathf.Sin(ang) * radius * 0.8f);
                    CreateCleanPrimitive(PrimitiveType.Cube, $"Stele_{k}", go.transform,
                        pOff, new Vector3(0.32f, height * 0.58f, 0.32f), plinthMat);
                }
            }
        }
    }

    private static GameObject CreateCleanPrimitive(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        Collider c = go.GetComponent<Collider>();
        if (c != null) Destroy(c);
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // ---------- 5. ЗАПЕКАНИЕ NAVMESH ПО ИГРОВОЙ АРЕНЕ ----------

    private void RebuildNavMesh()
    {
        NavMeshSurface surface = FindFirstObjectByType<NavMeshSurface>();
        if (surface == null)
        {
            surface = gameObject.AddComponent<NavMeshSurface>();
        }

        // Запекаем NavMesh строго в пределах игровой арены 256×256 м, чтобы юниты не уходили за карту.
        surface.collectObjects = CollectObjects.Volume;
        surface.center = new Vector3(0f, 12f, 0f);
        surface.size = new Vector3(260f, 40f, 260f);
        surface.BuildNavMesh();
        Debug.Log("FataMorganaTerrain: рельеф 512×512 м, 3D-пропсы и игровой NavMesh 256×256 м готовы.");
    }

    // ---------- ПРОЦЕДУРНЫЕ ГЕНЕРАТОРЫ 3D-ГЕОМЕТРИИ ПРОПСОВ ----------

    private static void AddBoulderCluster(MeshBatch b, Vector3 pos, float yaw, float s, int seed)
    {
        AddSculptedRock(b, pos + new Vector3(0f, 0.45f * s, 0f), new Vector3(1.8f, 1.35f, 1.55f) * s, yaw, seed);
        AddSculptedRock(b, pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(1.3f * s, 0.25f * s, 0.6f * s),
            new Vector3(1.1f, 0.85f, 1.0f) * s, yaw + 55f, seed + 17);
        AddSculptedRock(b, pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(-1.1f * s, 0.2f * s, -0.7f * s),
            new Vector3(0.95f, 0.7f, 1.15f) * s, yaw - 40f, seed + 31);
    }

    private static void AddRockSpire(MeshBatch b, Vector3 pos, float yaw, float s, int seed)
    {
        AddSculptedRock(b, pos + new Vector3(0f, 2.2f * s, 0f), new Vector3(1.85f, 3.8f, 1.65f) * s, yaw, seed);
        AddSculptedRock(b, pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(1.5f * s, 1.0f * s, 0.5f * s),
            new Vector3(1.35f, 2.1f, 1.25f) * s, yaw + 35f, seed + 13);
        AddSculptedRock(b, pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(-1.4f * s, 0.7f * s, -0.8f * s),
            new Vector3(1.25f, 1.4f, 1.35f) * s, yaw - 50f, seed + 29);
    }

    private static void AddFlatRock(MeshBatch b, Vector3 pos, float yaw, float s, int seed)
    {
        AddSculptedRock(b, pos + new Vector3(0f, 0.15f * s, 0f), new Vector3(2.2f, 0.55f, 1.85f) * s, yaw, seed);
    }

    // Гранёная скала (деформированный октаэдр с подразбиением — выглядит естественно с тенями)
    private static void AddSculptedRock(MeshBatch b, Vector3 center, Vector3 radii, float yawDeg, int seed)
    {
        Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
        const int segs = 7;
        const int rings = 4;

        Vector3[,] ringVerts = new Vector3[rings + 1, segs];
        for (int r = 0; r <= rings; r++)
        {
            float v = r / (float)rings;
            float phi = (v - 0.5f) * Mathf.PI;
            float cosP = Mathf.Cos(phi);
            float sinP = Mathf.Sin(phi);

            for (int k = 0; k < segs; k++)
            {
                float ang = (k / (float)segs) * Mathf.PI * 2f;
                float n = 0.78f + 0.44f * Hash01(seed + r * 31 + k * 17);
                // Слегка сплющиваем основание, чтобы скала прочно сидела в песке
                float yFactor = sinP < 0f ? sinP * 0.65f : sinP;
                Vector3 local = new Vector3(Mathf.Cos(ang) * cosP * radii.x * n, yFactor * radii.y * n, Mathf.Sin(ang) * cosP * radii.z * n);
                ringVerts[r, k] = center + rot * local;
            }
        }

        for (int r = 0; r < rings; r++)
        {
            for (int k = 0; k < segs; k++)
            {
                int kn = (k + 1) % segs;
                Vector3 a = ringVerts[r, k];
                Vector3 c = ringVerts[r, kn];
                Vector3 d = ringVerts[r + 1, kn];
                Vector3 e = ringVerts[r + 1, k];

                float u0 = k / (float)segs;
                float u1 = (k + 1) / (float)segs;
                float v0 = r / (float)rings;
                float v1 = (r + 1) / (float)rings;

                b.AddQuad(a, e, d, c, new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
            }
        }
    }

    private static void AddRuinedWall(MeshBatch b, Vector3 pos, float yaw, float s, int seed)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        AddBox(b, pos + rot * new Vector3(0f, 1.3f * s, 0f), new Vector3(4.6f * s, 2.8f * s, 0.9f * s), rot);
        AddBox(b, pos + rot * new Vector3(-2.1f * s, 1.8f * s, 0f), new Vector3(1.1f * s, 3.8f * s, 1.2f * s), rot);
        AddBox(b, pos + rot * new Vector3(2.1f * s, 1.5f * s, 0f), new Vector3(1.1f * s, 3.2f * s, 1.2f * s), rot);
        // Обломки у основания
        AddBox(b, pos + rot * new Vector3(0.8f * s, 0.35f * s, 0.9f * s), new Vector3(1.4f * s, 0.7f * s, 1.0f * s), rot * Quaternion.Euler(8f, 25f, -6f));
    }

    private static void AddRuinDome(MeshBatch b, Vector3 pos, float yaw, float s, int seed)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        AddBox(b, pos + new Vector3(0f, 0.6f * s, 0f), new Vector3(4.8f * s, 1.2f * s, 4.8f * s), rot);
        for (int k = 0; k < 4; k++)
        {
            float a = (k * 90f + 45f) * Mathf.Deg2Rad;
            Vector3 off = rot * new Vector3(Mathf.Cos(a) * 1.9f * s, 2.0f * s, Mathf.Sin(a) * 1.9f * s);
            float h = (3.4f - (k == 2 ? 1.1f : 0f)) * s;
            AddBox(b, pos + off, new Vector3(0.75f * s, h, 0.75f * s), rot);
        }

        AddSculptedRock(b, pos + new Vector3(0f, 3.4f * s, 0f), new Vector3(2.3f, 1.2f, 2.3f) * s, yaw, seed);
    }

    private static void AddIndustrialPipe(MeshBatch b, Vector3 pos, float yaw, float s)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        AddBox(b, pos + new Vector3(0f, 0.75f * s, 0f), new Vector3(4.2f * s, 0.75f * s, 0.75f * s), rot);
        AddBox(b, pos + rot * new Vector3(-1.5f * s, 0.45f * s, 0f), new Vector3(0.35f * s, 1.05f * s, 1.05f * s), rot);
        AddBox(b, pos + rot * new Vector3(1.5f * s, 0.45f * s, 0f), new Vector3(0.35f * s, 1.05f * s, 1.05f * s), rot);
    }

    private static void AddTankTrap(MeshBatch b, Vector3 pos, float yaw, float s)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        Vector3 c = pos + new Vector3(0f, 0.8f * s, 0f);
        AddBox(b, c, new Vector3(2.4f * s, 0.24f * s, 0.24f * s), rot * Quaternion.Euler(35f, 0f, 45f));
        AddBox(b, c, new Vector3(2.4f * s, 0.24f * s, 0.24f * s), rot * Quaternion.Euler(-35f, 60f, -45f));
        AddBox(b, c, new Vector3(2.4f * s, 0.24f * s, 0.24f * s), rot * Quaternion.Euler(35f, 120f, -45f));
    }

    private static void AddDesertFossil(MeshBatch b, Vector3 pos, float yaw, float s)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        for (int i = -2; i <= 2; i++)
        {
            Vector3 off = rot * new Vector3(i * 1.15f * s, 1.1f * s, 0f);
            AddBox(b, pos + off, new Vector3(0.32f * s, 2.4f * s, 0.45f * s), rot * Quaternion.Euler(26f, 0f, 0f));
            AddBox(b, pos + off + rot * new Vector3(0f, 0f, 1.2f * s), new Vector3(0.32f * s, 2.2f * s, 0.45f * s), rot * Quaternion.Euler(-26f, 0f, 0f));
        }
    }

    private static void AddDesertScrub(MeshBatch b, Vector3 pos, float yaw, float s, int seed)
    {
        int blades = 5;
        for (int i = 0; i < blades; i++)
        {
            float a = yaw + i * (180f / blades) + Hash01(seed + i * 11) * 28f;
            float h = (0.65f + Hash01(seed + i * 23) * 0.55f) * s;
            float w = (0.95f + Hash01(seed + i * 37) * 0.55f) * s;
            Quaternion rot = Quaternion.Euler(14f - Hash01(seed + i * 7) * 28f, a, 0f);
            AddBox(b, pos + new Vector3(0f, h * 0.45f, 0f), new Vector3(w, h, 0.14f * s), rot);
        }
    }

    private static void AddBox(MeshBatch b, Vector3 center, Vector3 size, Quaternion rot)
    {
        Vector3 hx = rot * new Vector3(size.x * 0.5f, 0f, 0f);
        Vector3 hy = rot * new Vector3(0f, size.y * 0.5f, 0f);
        Vector3 hz = rot * new Vector3(0f, 0f, size.z * 0.5f);

        Vector3 p000 = center - hx - hy - hz;
        Vector3 p100 = center + hx - hy - hz;
        Vector3 p110 = center + hx + hy - hz;
        Vector3 p010 = center - hx + hy - hz;
        Vector3 p001 = center - hx - hy + hz;
        Vector3 p101 = center + hx - hy + hz;
        Vector3 p111 = center + hx + hy + hz;
        Vector3 p011 = center - hx + hy + hz;

        Vector2 uv0 = Vector2.zero, uv1 = new Vector2(0f, 1f), uv2 = Vector2.one, uv3 = new Vector2(1f, 0f);

        // +Y (верх)
        b.AddQuad(p010, p011, p111, p110, uv0, uv1, uv2, uv3);
        // -Z
        b.AddQuad(p000, p010, p110, p100, uv0, uv1, uv2, uv3);
        // +Z
        b.AddQuad(p101, p111, p011, p001, uv0, uv1, uv2, uv3);
        // -X
        b.AddQuad(p001, p011, p010, p000, uv0, uv1, uv2, uv3);
        // +X
        b.AddQuad(p100, p110, p111, p101, uv0, uv1, uv2, uv3);
    }

    private static float Hash01(int x)
    {
        unchecked
        {
            uint n = (uint)x;
            n = (n ^ 61u) ^ (n >> 16);
            n *= 9u;
            n ^= n >> 4;
            n *= 0x27d4eb2du;
            n ^= n >> 15;
            return (n & 0xFFFFu) / 65535f;
        }
    }

    // ---------- МАТЕРИАЛЫ ----------

    private static Material MakeTexturedLitMat(string name, string resourcePath, Color tint, float smoothness, float metallic)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader) { name = name };
        Texture2D tex = Resources.Load<Texture2D>(resourcePath);
        if (tex != null)
        {
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
        mat.color = tint;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        return mat;
    }

    private static Material MakeLitColorMat(string name, Color color, float smoothness, float metallic)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader) { name = name };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        mat.color = color;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        return mat;
    }

    private static Material MakeEmissiveMat(string name, Color color, float intensity)
    {
        Material mat = MakeLitColorMat(name, color, 0.5f, 0.2f);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * intensity);
        }

        return mat;
    }

    private class MeshBatch
    {
        public readonly List<Vector3> Vertices = new();
        public readonly List<Vector2> UVs = new();
        public readonly List<int> Triangles = new();

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uva, Vector2 uvb, Vector2 uvc, Vector2 uvd)
        {
            int idx = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Vertices.Add(d);

            UVs.Add(uva);
            UVs.Add(uvb);
            UVs.Add(uvc);
            UVs.Add(uvd);

            Triangles.Add(idx);
            Triangles.Add(idx + 1);
            Triangles.Add(idx + 2);
            Triangles.Add(idx);
            Triangles.Add(idx + 2);
            Triangles.Add(idx + 3);
        }

        public Mesh BuildMesh(string name)
        {
            Mesh m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(Vertices);
            m.SetUVs(0, UVs);
            m.SetTriangles(Triangles, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
