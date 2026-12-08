using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class Building : MonoBehaviour
{
    public static readonly List<Building> All = new();

    private readonly List<UnitData> queue = new();
    private float timer;
    private int spawnIndex;
    private float weaponCooldown;
    private bool incomeAdded;

    // Стройка: здание стоит на месте и «растёт» по клипам стройки, пока рядом работают строители.
    private float constructionProgress = 1f;
    private int buildersThisFrame;
    private Animator animator;

    public bool IsConstructed { get; private set; } = true;
    public float ConstructionProgress => constructionProgress;
    public float ConstructionRemaining => (1f - constructionProgress) * (Data != null ? Data.ConstructionDuration : 0f);
    public event System.Action<Building> Constructed;

    public BuildingData Data { get; private set; }
    public int PlayerId { get; private set; }
    public Health Health { get; private set; }

    public int QueueCount => queue.Count;
    public IReadOnlyList<UnitData> Queue => queue;
    public UnitData Current => queue.Count > 0 ? queue[0] : null;
    public float RemainingTime => Current != null ? Mathf.Max(0f, Current.buildTime - timer) : 0f;
    public float ProductionProgress => Current != null && Current.buildTime > 0f ? Mathf.Clamp01(timer / Current.buildTime) : 0f;

    // constructed = false — поставить недострой (строят скарабы), true — сразу готовое здание (старт боя).
    public static Building Spawn(BuildingData data, int playerId, Vector3 position, Quaternion rotation, bool constructed = true)
    {
        if (data == null || data.prefab == null)
        {
            Debug.LogError("Building.Spawn: не задан BuildingData или префаб.");
            return null;
        }

        GameObject go = Instantiate(data.prefab, position, rotation);
        go.name = $"{data.buildingName} (P{playerId + 1})";

        EnsureCollider(go, data);

        Building b = go.GetComponent<Building>();
        if (b == null) b = go.AddComponent<Building>();
        b.Init(data, playerId, constructed);
        BuildingStatusBar.Attach(b);
        return b;
    }

    // Коллайдер и препятствие для NavMesh — коробка размером с Footprint здания,
    // а не по модели: клик, выстрелы, обход юнитами и проверка места работают по одной и той же площади.
    private static void EnsureCollider(GameObject go, BuildingData data)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
        {
            if (!c.isTrigger) c.enabled = false;
        }

        foreach (NavMeshObstacle o in go.GetComponentsInChildren<NavMeshObstacle>(true))
        {
            o.enabled = false;
        }

        Vector2 fp = data.Footprint;
        Vector3 scale = go.transform.lossyScale;
        Vector3 size = new Vector3(
            fp.x / Mathf.Max(Mathf.Abs(scale.x), 0.001f),
            data.Height / Mathf.Max(Mathf.Abs(scale.y), 0.001f),
            fp.y / Mathf.Max(Mathf.Abs(scale.z), 0.001f));
        // Центр коробки — по фактическому центру модели (модель в префабе может быть смещена от точки установки).
        Vector3 bc = data.BoxCenter;
        Vector3 center = new Vector3(bc.x, bc.y, bc.z);

        BoxCollider box = go.AddComponent<BoxCollider>();
        box.size = size;
        box.center = center;

        NavMeshObstacle obstacle = go.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.size = size;
        obstacle.center = center;
        obstacle.carving = true;
    }

    // ---------- подсчёт зданий игрока (цены и лимиты) ----------

    public static int CountOwned(int playerId, BuildingData data)
    {
        int n = 0;
        foreach (Building b in All)
        {
            if (b != null && b.Data == data && b.PlayerId == playerId && b.Health != null && !b.Health.IsDead) n++;
        }
        return n;
    }

    public static int CountOfType(int playerId, BuildingType type)
    {
        int n = 0;
        foreach (Building b in All)
        {
            if (b != null && b.Data != null && b.PlayerId == playerId && b.Data.buildingType == type && b.Health != null && !b.Health.IsDead) n++;
        }
        return n;
    }

    // Сколько энергоядер разрешено игроку: сумма по его зданиям (каждый Монолит +10).
    public static int EnergyCoreCapacity(int playerId)
    {
        int n = 0;
        foreach (Building b in All)
        {
            if (b != null && b.Data != null && b.PlayerId == playerId && b.IsConstructed && b.Health != null && !b.Health.IsDead) n += b.Data.energyCoreCapacity;
        }
        return n;
    }

    private void Init(BuildingData data, int playerId, bool constructed)
    {
        Data = data;
        PlayerId = playerId;
        animator = GetComponentInChildren<Animator>();

        // Анимация не должна двигать само здание (root motion) — только его части.
        // Пустой OnAnimatorMove в BuildingRootMotionBlocker забирает root motion себе и никуда его не применяет.
        if (animator != null)
        {
            animator.applyRootMotion = true;
            if (animator.GetComponent<BuildingRootMotionBlocker>() == null)
            {
                animator.gameObject.AddComponent<BuildingRootMotionBlocker>();
            }
        }

        Health = GetComponent<Health>();
        if (Health == null) Health = gameObject.AddComponent<Health>();
        Health.Init(playerId, data.armorType, data.maxHealth, null, this);
        Health.Died += h => Debug.Log($"Здание {name} разрушено.");

        if (constructed)
        {
            FinishConstruction(false);
            return;
        }

        // Недострой: 10% ХП, без дохода и производства. Стройку играет Animator (состояния Build_0, Build_1, …),
        // скорость Animator задаёт число строителей рядом (0 — стоит на месте).
        IsConstructed = false;
        constructionProgress = 0f;
        Health.SetCurrent(data.maxHealth * 0.1f);

        CacheBuildStates();
        if (useAnimatorConstruction)
        {
            animator.Play(buildStateHashes[0], 0, 0f);
            animator.speed = 0f;
        }
        else
        {
            Debug.LogWarning($"{data.buildingName}: в Animator нет состояний стройки (Build_0…). " +
                             "Запустите Tools → RTS → Setup Construction Animators. Пока стройка идёт по таймеру без анимации.", this);
        }
    }

    // ---------- стройка ----------

    public const string BuildStatePrefix = "Build_";

    private int[] buildStateHashes = new int[0];
    private float[] buildStateLengths = new float[0];
    private bool useAnimatorConstruction;

    // Ищем в Animator состояния Build_0, Build_1, … (их создаёт Tools → RTS → Setup Construction Animators).
    private void CacheBuildStates()
    {
        var hashes = new List<int>();
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            for (int i = 0; i < 16; i++)
            {
                int h = Animator.StringToHash(BuildStatePrefix + i);
                if (!animator.HasState(0, h)) break;
                hashes.Add(h);
            }
        }

        buildStateHashes = hashes.ToArray();
        buildStateLengths = new float[buildStateHashes.Length];
        for (int i = 0; i < buildStateLengths.Length; i++)
        {
            AnimationClip c = Data.constructionClips != null && i < Data.constructionClips.Count ? Data.constructionClips[i] : null;
            buildStateLengths[i] = c != null ? c.length : 1f;
        }

        useAnimatorConstruction = buildStateHashes.Length > 0;
    }

    // Вызывается каждый кадр каждым строителем, который стоит рядом и имеет приказ строить.
    public void ReportBuilder()
    {
        if (!IsConstructed) buildersThisFrame++;
    }

    private void UpdateConstruction()
    {
        int builders = buildersThisFrame;
        buildersThisFrame = 0;

        // 0 строителей — стоим. 1 — 100%, каждый следующий + extraBuilderSpeed.
        float speed = builders == 0 ? 0f : 1f + Data.extraBuilderSpeed * (builders - 1);
        float before = constructionProgress;

        if (useAnimatorConstruction)
        {
            animator.speed = speed;
            constructionProgress = Mathf.Max(constructionProgress, ReadAnimatorProgress(out bool finished));
            if (finished) constructionProgress = 1f;
        }
        else if (speed > 0f)
        {
            constructionProgress = Mathf.Min(1f, constructionProgress + Time.deltaTime * speed / Mathf.Max(0.1f, Data.ConstructionDuration));
        }

        // ХП растёт вместе с прогрессом: от 10% до 100%.
        float delta = constructionProgress - before;
        if (delta > 0f) Health.SetCurrent(Health.Current + Data.maxHealth * 0.9f * delta);

        if (constructionProgress >= 1f)
        {
            FinishConstruction(true);
        }
    }

    // Прогресс по текущему состоянию Animator: сумма пройденных клипов стройки / общая длина.
    // finished = Animator ушёл из состояний стройки (дошёл до Idle).
    private float ReadAnimatorProgress(out bool finished)
    {
        finished = false;
        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);

        float total = 0f;
        foreach (float l in buildStateLengths) total += l;
        if (total <= 0f) total = 1f;

        float done = 0f;
        for (int i = 0; i < buildStateHashes.Length; i++)
        {
            if (info.shortNameHash == buildStateHashes[i])
            {
                return Mathf.Clamp01((done + Mathf.Clamp01(info.normalizedTime) * buildStateLengths[i]) / total);
            }
            done += buildStateLengths[i];
        }

        // Не в состоянии стройки: либо ещё не начали (сразу после Play), либо уже в Idle.
        if (!animator.IsInTransition(0) && constructionProgress > 0.5f)
        {
            finished = true;
            return 1f;
        }

        return constructionProgress;
    }

    private void FinishConstruction(bool log)
    {
        IsConstructed = true;
        constructionProgress = 1f;
        if (animator != null)
        {
            animator.enabled = true;
            animator.speed = 1f;
        }

        if (!incomeAdded && BattleManager.Instance != null)
        {
            BattleManager.Instance.AddIncome(PlayerId, Data.energyIncome);
            incomeAdded = true;
        }

        if (log)
        {
            RTSAudioManager.PlayBuildComplete(transform.position);
            Debug.Log($"{Data.buildingName} построен! Доход +{Data.energyIncome}/мин.");
        }

        Constructed?.Invoke(this);
    }

    private void OnEnable() => All.Add(this);

    private void OnDisable() => All.Remove(this);

    private void OnDestroy()
    {
        if (incomeAdded && BattleManager.Instance != null)
        {
            BattleManager.Instance.AddIncome(PlayerId, -Data.energyIncome);
        }
    }

    public bool CanOrder(UnitData unit, out string reason)
    {
        if (unit == null || unit.memberPrefab == null)
        {
            reason = "у юнита не задан префаб";
            return false;
        }

        if (!IsConstructed)
        {
            reason = "здание ещё строится";
            return false;
        }

        if (queue.Count >= Data.maxQueue)
        {
            reason = "очередь заполнена";
            return false;
        }

        if (BattleManager.Instance == null || !BattleManager.Instance.CanAfford(PlayerId, unit.cost))
        {
            reason = $"не хватает энергии (нужно {unit.cost})";
            return false;
        }

        reason = "";
        return true;
    }

    public bool Order(UnitData unit)
    {
        if (!CanOrder(unit, out string reason))
        {
            Debug.Log($"Нельзя заказать {unit?.unitName}: {reason}.");
            return false;
        }

        BattleManager.Instance.TrySpend(PlayerId, unit.cost);
        if (queue.Count == 0) timer = 0f;
        queue.Add(unit);
        return true;
    }

    public bool CancelLastOrder()
    {
        if (queue.Count == 0)
        {
            return false;
        }

        int lastIdx = queue.Count - 1;
        UnitData cancelled = queue[lastIdx];
        queue.RemoveAt(lastIdx);

        if (queue.Count == 0)
        {
            timer = 0f;
        }

        if (BattleManager.Instance != null && cancelled != null && cancelled.cost > 0)
        {
            BattleManager.Instance.Refund(PlayerId, cancelled.cost);
        }

        Debug.Log($"Отменён заказ: {cancelled?.unitName}.");
        return true;
    }

    private void Update()
    {
        if (!IsConstructed)
        {
            UpdateConstruction();
            return;
        }

        UpdateProduction();
        UpdateWeapon();
    }

    private void UpdateProduction()
    {
        if (queue.Count == 0)
        {
            return;
        }

        timer += Time.deltaTime;
        if (timer < queue[0].buildTime)
        {
            return;
        }

        timer = 0f;
        UnitData ready = queue[0];
        queue.RemoveAt(0);
        SpawnSquadNearby(ready);
    }

    public Squad SpawnSquadNearby(UnitData unit)
    {
        Collider col = Health != null ? Health.MainCollider : null;
        Bounds bounds = col != null ? col.bounds : new Bounds(transform.position, new Vector3(Data.Footprint.x, 1f, Data.Footprint.y));
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z) + unit.formationSpacing * 2f;

        Vector3 dir = Quaternion.Euler(0f, spawnIndex * 40f, 0f) * transform.forward;
        spawnIndex++;

        Vector3 pos = new Vector3(bounds.center.x, transform.position.y, bounds.center.z) + dir * radius;
        RTSAudioManager.PlaySpawnTeleport(pos);
        return Squad.Spawn(unit, PlayerId, pos, Quaternion.LookRotation(dir));
    }

    private void UpdateWeapon()
    {
        if (!Data.weapon.CanShoot)
        {
            return;
        }

        weaponCooldown -= Time.deltaTime;
        if (weaponCooldown > 0f)
        {
            return;
        }

        Health target = Health.FindNearestEnemy(PlayerId, transform.position, Data.weapon.range);
        if (target == null)
        {
            return;
        }

        weaponCooldown = Data.weapon.cooldown;
        Vector3 origin = transform.position + Vector3.up * 3f;
        Vector3 hitPoint = target.ClosestPoint(origin) + Vector3.up * 0.6f;
        GaussProjectileFX.SpawnShot(origin, hitPoint, new Color(0.25f, 1f, 0.65f, 1f), 60f, 2.4f, 0.55f);
        RTSAudioManager.PlayGaussShot(origin, true);
        target.TakeDamage(Data.weapon.DamageAgainst(target.Armor));
    }
}
