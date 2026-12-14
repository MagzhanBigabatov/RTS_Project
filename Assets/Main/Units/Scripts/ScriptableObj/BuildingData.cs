using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "RTS/Building", fileName = "NewBuilding")]
public class BuildingData : ScriptableObject
{
    [Header("Основное")]
    public string buildingName = "Building";
    public BuildingType buildingType = BuildingType.Production;
    public GameObject prefab;
    [Tooltip("Ключевое здание: пока у игрока стоит хотя бы одно такое (даже недостроенное), он не проиграл. " +
             "Некроны — Монолит, Космодесант — штаб и казармы.")]
    public bool keepsPlayerAlive = false;

    [Header("UI")]
    public Sprite icon;
    [TextArea(1, 3)] public string description;

    [Header("Характеристики")]
    [Min(1)] public float maxHealth = 1000f;
    public ArmorType armorType = ArmorType.Building;
    [Tooltip("Урон > 0 — здание само стреляет по врагам (оборонительное).")]
    public Weapon weapon = new();

    [Header("Стройка")]
    [Tooltip("Цена первого здания этого типа у игрока.")]
    [Min(0)] public int cost = 100;
    [Tooltip("На сколько дороже каждое следующее такое здание игрока (стоящие + строящиеся). " +
             "Пример: генератор 0, 25, 50, 75…")]
    [Min(0)] public int costIncreasePerOwned = 0;
    [Tooltip("Время стройки, если не найдены клипы стройки (ниже).")]
    [Min(0.1f)] public float buildTime = 20f;
    [Tooltip("Клипы анимации стройки по порядку (имена в FBX, например build_stage_1). " +
             "Время стройки = их общая длина. Здание растёт по этим клипам в такт прогрессу.")]
    public List<string> constructionClipNames = new();
    [Tooltip("Заполняется автоматически по именам выше (в редакторе). Можно перетащить клипы вручную.")]
    public List<AnimationClip> constructionClips = new();
    [Tooltip("Ускорение от каждого следующего строителя: 0.5 = второй строитель +50%, третий ещё +50%.")]
    [Min(0)] public float extraBuilderSpeed = 0.5f;
    [Tooltip("Размер на земле (X, Z) в метрах. 0 × 0 — посчитать автоматически по модели префаба.")]
    public Vector2 footprint = Vector2.zero;

    [Header("Экономика")]
    [Tooltip("Энергия в минуту: +10 = +1 каждые 6 секунд.")]
    public int energyIncome = 0;
    [Tooltip("Сколько энергоядер (BuildingType.EnergyCore) разрешает это здание. Монолит: 10.")]
    [Min(0)] public int energyCoreCapacity = 0;

    [Header("Производство")]
    [Min(1)] public int maxQueue = 5;
    public List<UnitData> producibleUnits = new();
    [Tooltip("Исследования в этом здании: выход в Тир и улучшения отрядов.")]
    public List<UpgradeData> researchableUpgrades = new();

    [Header("Скиллы")]
    public List<SkillData> skills = new();

    // ---------- размер ----------

    [System.NonSerialized] private bool autoSizeReady;
    [System.NonSerialized] private Vector3 autoSize;
    [System.NonSerialized] private Vector3 autoCenter;

    // Итоговый размер на земле: ручной из поля footprint или автоматический по модели.
    public Vector2 Footprint
    {
        get
        {
            if (footprint.x > 0.01f && footprint.y > 0.01f) return footprint;
            Vector3 s = ModelSize;
            return new Vector2(Mathf.Max(1f, s.x), Mathf.Max(1f, s.z));
        }
    }

    // Высота коллайдера здания — по модели.
    public float Height => Mathf.Max(1f, ModelSize.y);

    // Центр коробки-коллайдера относительно точки установки здания (модель в префабе может быть смещена).
    // Y — середина коробки по высоте модели.
    public Vector3 BoxCenter
    {
        get
        {
            _ = ModelSize; // посчитать габариты, если ещё не посчитаны
            return autoCenter;
        }
    }

    // Габариты префаба (X, Y, Z) по его мешам, без поворота.
    private Vector3 ModelSize
    {
        get
        {
            if (!autoSizeReady)
            {
                Bounds b = MeasurePrefab(prefab);
                autoSize = b.size;
                autoCenter = b.center;
                autoSizeReady = true;
            }

            return autoSize;
        }
    }

    private void OnValidate()
    {
        autoSizeReady = false;
        clipsResolved = false;
        ResolveConstructionClips();
    }

    // ---------- стройка по анимации ----------

    // Длительность стройки: сумма длин клипов стройки, иначе buildTime.
    public float ConstructionDuration
    {
        get
        {
            ResolveConstructionClips();
            float sum = 0f;
            foreach (AnimationClip c in constructionClips)
            {
                if (c != null) sum += c.length;
            }
            return sum > 0.1f ? sum : buildTime;
        }
    }

    // Ищет клипы по именам в FBX модели префаба (только в редакторе; в билде используется сохранённый список).
    [System.NonSerialized] private bool clipsResolved;

    public void ResolveConstructionClips(bool force = false)
    {
#if UNITY_EDITOR
        if (force) { clipsResolved = false; constructionClips = new List<AnimationClip>(); }
        if (clipsResolved) return;
        clipsResolved = true;

        if (prefab == null || constructionClipNames == null || constructionClipNames.Count == 0) return;

        bool complete = constructionClips != null && constructionClips.Count == constructionClipNames.Count;
        if (complete)
        {
            foreach (AnimationClip c in constructionClips) if (c == null) { complete = false; break; }
        }
        if (complete) return;

        Object source = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(prefab);
        string path = UnityEditor.AssetDatabase.GetAssetPath(source != null ? source : prefab);
        var all = new List<AnimationClip>();
        foreach (Object o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (o is AnimationClip clip && !clip.name.StartsWith("__preview__")) all.Add(clip);
        }

        var found = new List<AnimationClip>();
        foreach (string n in constructionClipNames)
        {
            AnimationClip match = all.Find(c => c.name == n) ?? all.Find(c => c.name.EndsWith("|" + n));
            if (match != null) found.Add(match);
            else Debug.LogWarning($"{name}: клип стройки «{n}» не найден в {path}.", this);
        }

        constructionClips = found;
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    private static Bounds MeasurePrefab(GameObject go)
    {
        if (go == null) return new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(4f, 3f, 4f));

        Matrix4x4 toRoot = go.transform.worldToLocalMatrix;
        bool any = false;
        Bounds total = new Bounds();

        void Add(Bounds local, Transform t)
        {
            Matrix4x4 m = toRoot * t.localToWorldMatrix;
            Vector3 c = local.center, e = local.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!any) { total = new Bounds(p, Vector3.zero); any = true; }
                else total.Encapsulate(p);
            }
        }

        foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh != null) Add(mf.sharedMesh.bounds, mf.transform);
        }

        foreach (SkinnedMeshRenderer smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr.sharedMesh != null) Add(smr.sharedMesh.bounds, smr.transform);
        }

        return any ? total : new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(4f, 3f, 4f));
    }

    // ---------- цена и лимит ----------

    // Цена для игрока: базовая + надбавка за каждое уже стоящее или строящееся такое же здание.
    public int GetCost(int playerId)
    {
        if (costIncreasePerOwned <= 0) return cost;
        return cost + costIncreasePerOwned * Building.CountOwned(playerId, this);
    }

    // Можно ли игроку строить ещё одно такое здание (лимит энергоядер от Монолитов).
    public bool IsWithinLimit(int playerId, out string reason)
    {
        reason = "";
        if (buildingType != BuildingType.EnergyCore) return true;

        int capacity = Building.EnergyCoreCapacity(playerId);
        // Недострои тоже считаются (они уже стоят на карте).
        int used = Building.CountOfType(playerId, BuildingType.EnergyCore);

        if (used < capacity) return true;

        reason = $"лимит генераторов {used}/{capacity} — постройте ещё Монолит";
        return false;
    }
}
