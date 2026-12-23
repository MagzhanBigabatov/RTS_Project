using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class Building : MonoBehaviour
{
    public static readonly List<Building> All = new();

    // Элемент очереди здания: юнит или исследование.
    public class QueueItem
    {
        public UnitData unit;
        public UpgradeData upgrade;

        public string Name => unit != null ? unit.unitName : upgrade != null ? upgrade.upgradeName : "?";
        public ResourceCost Price => unit != null ? unit.Price : upgrade != null ? upgrade.Price : default;
        public float Duration => unit != null ? unit.buildTime : upgrade != null ? upgrade.ResearchDuration : 1f;
    }

    private readonly List<QueueItem> queue = new();
    private float timer;
    private int spawnIndex;
    private float weaponCooldown;
    private bool incomeAdded;

    private float constructionProgress = 1f;
    private int buildersThisFrame;
    private Animator animator;
    private bool isRemoteControlled;
    private float remoteProductionProgress;
    private float remoteRemainingTime;

    public int NetId { get; private set; }
    public bool IsConstructed { get; private set; } = true;
    public float ConstructionProgress => constructionProgress;
    public float ConstructionRemaining => (1f - constructionProgress) * (Data != null ? Data.ConstructionDuration : 0f) / WorkSpeed;

    private float WorkSpeed => BattleManager.WorkSpeed(PlayerId);
    public event System.Action<Building> Constructed;

    public BuildingData Data { get; private set; }
    public int PlayerId { get; private set; }
    public Health Health { get; private set; }

    public int QueueCount => queue.Count;
    public IReadOnlyList<QueueItem> Queue => queue;
    public QueueItem CurrentItem => queue.Count > 0 ? queue[0] : null;
    public UnitData Current => CurrentItem?.unit;
    public float RemainingTime => isRemoteControlled ? remoteRemainingTime : (CurrentItem != null ? Mathf.Max(0f, CurrentItem.Duration - timer) / WorkSpeed : 0f);
    public float ProductionProgress => isRemoteControlled ? remoteProductionProgress : (CurrentItem != null && CurrentItem.Duration > 0f ? Mathf.Clamp01(timer / CurrentItem.Duration) : 0f);

    public void AssignNetId(int id)
    {
        if (id <= 0) return;
        NetId = id;
        RTSBattleNetSync.Instance?.RegisterBuilding(this);
    }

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
        if (RTSBattleNetSync.IsHost) b.AssignNetId(RTSBattleNetSync.Instance.AllocateNetId());
        BuildingStatusBar.Attach(b);
        return b;
    }

    public static Building SpawnRemote(BuildingData data, int playerId, Vector3 position, Quaternion rotation, bool constructed, int netId)
    {
        if (data == null || data.prefab == null) return null;

        GameObject go = Instantiate(data.prefab, position, rotation);
        go.name = $"{data.buildingName} (P{playerId + 1})";

        EnsureCollider(go, data);

        Building b = go.GetComponent<Building>();
        if (b == null) b = go.AddComponent<Building>();
        b.isRemoteControlled = true;
        b.Init(data, playerId, constructed);
        b.AssignNetId(netId);
        BuildingStatusBar.Attach(b);
        return b;
    }

    public void ApplyRemoteState(
        float hp,
        float maxHp,
        bool constructed,
        float buildProg,
        float prodProg,
        float remTime,
        List<string> queueKeys,
        List<bool> queueIsUpgrade)
    {
        if (Health != null) Health.SetRemoteHealth(hp, maxHp);

        constructionProgress = buildProg;
        if (!IsConstructed && constructed)
        {
            FinishConstruction(false);
        }
        else if (!constructed)
        {
            IsConstructed = false;
            if (useAnimatorConstruction && animator != null)
            {
                PlayBuildAt(buildProg);
                animator.speed = 0f;
            }
        }

        remoteProductionProgress = prodProg;
        remoteRemainingTime = remTime;

        queue.Clear();
        if (queueKeys != null && queueIsUpgrade != null)
        {
            int count = Mathf.Min(queueKeys.Count, queueIsUpgrade.Count);
            for (int i = 0; i < count; i++)
            {
                if (queueIsUpgrade[i])
                {
                    UpgradeData up = RTSContentRegistry.FindUpgrade(queueKeys[i]);
                    if (up != null) queue.Add(new QueueItem { upgrade = up });
                }
                else
                {
                    UnitData u = RTSContentRegistry.FindUnit(queueKeys[i]);
                    if (u != null) queue.Add(new QueueItem { unit = u });
                }
            }
        }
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

    // Есть ли у игрока ключевое здание (BuildingData.keepsPlayerAlive), считая недострой.
    public static bool HasLifeBuilding(int playerId)
    {
        foreach (Building b in All)
        {
            if (b != null && b.Data != null && b.Data.keepsPlayerAlive && b.PlayerId == playerId &&
                b.Health != null && !b.Health.IsDead) return true;
        }
        return false;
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

        // Недострой: 10% ХП (или startProgress, если он больше: Listening Post — 30%), без дохода и производства. Стройку играет Animator (состояния Build_0, Build_1, …),
        // скорость Animator задаёт число строителей рядом (0 — стоит на месте).
        IsConstructed = false;
        constructionProgress = data.startProgress;
        Health.SetCurrent(data.maxHealth * StartHealthShare);

        CacheBuildStates();
        if (useAnimatorConstruction)
        {
            PlayBuildAt(data.startProgress);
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

    private float StartHealthShare => Mathf.Max(0.1f, Data.startProgress);

    // Поставить анимацию стройки на нужный прогресс (0..1 от общей длины клипов).
    private void PlayBuildAt(float progress)
    {
        float total = 0f;
        foreach (float l in buildStateLengths) total += l;

        float time = progress * total;
        int i = 0;
        while (i < buildStateLengths.Length - 1 && time >= buildStateLengths[i])
        {
            time -= buildStateLengths[i];
            i++;
        }

        animator.Play(buildStateHashes[i], 0, Mathf.Clamp01(time / Mathf.Max(0.01f, buildStateLengths[i])));
    }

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
        float speed = builders == 0 ? 0f : (1f + Data.extraBuilderSpeed * (builders - 1)) * WorkSpeed;
        float before = constructionProgress;

        if (useAnimatorConstruction)
        {
            animator.speed = speed * Data.ConstructionClipSpeed;
            constructionProgress = Mathf.Max(constructionProgress, ReadAnimatorProgress(out bool finished));
            if (finished) constructionProgress = 1f;
        }
        else if (speed > 0f)
        {
            constructionProgress = Mathf.Min(1f, constructionProgress + Time.deltaTime * speed / Mathf.Max(0.1f, Data.ConstructionDuration));
        }

        // ХП растёт вместе с прогрессом: от стартовых 10% (или startProgress) до 100%.
        float delta = constructionProgress - before;
        if (delta > 0f)
        {
            float share = (1f - StartHealthShare) / Mathf.Max(0.01f, 1f - Data.startProgress);
            Health.SetCurrent(Health.Current + Data.maxHealth * share * delta);
        }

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

        if (!isRemoteControlled && !incomeAdded && BattleManager.Instance != null)
        {
            BattleManager.Instance.AddIncome(PlayerId, Data.energyIncome);
            incomeAdded = true;
        }

        if (log)
        {
            RTSAudioManager.PlayBuildComplete(transform.position);
            RTSBattleNetSync.Instance?.BroadcastSfx(1, transform.position);
            Debug.Log($"{Data.buildingName} построен!");
        }

        Constructed?.Invoke(this);
    }

    private void OnEnable() => All.Add(this);

    private void OnDisable() => All.Remove(this);

    private void OnDestroy()
    {
        RTSBattleNetSync.Instance?.UnregisterBuilding(this);
        if (incomeAdded && BattleManager.Instance != null)
        {
            BattleManager.Instance.AddIncome(PlayerId, -Data.energyIncome);
        }
    }

    // ---------- очередь: юниты и исследования ----------

    public bool CanOrder(UnitData unit, out string reason)
    {
        if (unit == null || unit.memberPrefab == null)
        {
            reason = "у юнита не задан префаб";
            return false;
        }

        if (!CanQueue(out reason)) return false;

        BattleManager bm = BattleManager.Instance;
        if (bm == null || !bm.MeetsRequirements(PlayerId, unit.requiredTier, unit.requiredBuildings, null, out reason))
        {
            return false;
        }

        if (!bm.CanAfford(PlayerId, unit.Price, out reason)) return false;

        reason = "";
        return true;
    }

    public bool CanResearch(UpgradeData up, out string reason)
    {
        BattleManager bm = BattleManager.Instance;
        if (up == null || bm == null)
        {
            reason = "нет данных";
            return false;
        }

        if (bm.HasUpgrade(PlayerId, up))
        {
            reason = "уже исследовано";
            return false;
        }

        if (IsResearchQueuedAnywhere(PlayerId, up))
        {
            reason = "уже исследуется";
            return false;
        }

        if (!CanQueue(out reason)) return false;

        if (!bm.MeetsRequirements(PlayerId, up.requiredTier, up.requiredBuildings, up.requiredUpgrades, out reason))
        {
            return false;
        }

        if (!bm.CanAfford(PlayerId, up.Price, out reason)) return false;

        reason = "";
        return true;
    }

    private bool CanQueue(out string reason)
    {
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

        reason = "";
        return true;
    }

    // Одно и то же исследование нельзя поставить дважды (даже в разных зданиях игрока).
    public static bool IsResearchQueuedAnywhere(int playerId, UpgradeData up)
    {
        foreach (Building b in All)
        {
            if (b == null || b.PlayerId != playerId) continue;
            foreach (QueueItem q in b.queue) if (q.upgrade == up) return true;
        }
        return false;
    }

    public bool Order(UnitData unit)
    {
        if (!CanOrder(unit, out string reason))
        {
            Debug.Log($"Нельзя заказать {unit?.unitName}: {reason}.");
            return false;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendOrderUnit(NetId, unit);
            return true;
        }

        BattleManager.Instance.TrySpend(PlayerId, unit.Price);
        Enqueue(new QueueItem { unit = unit });
        return true;
    }

    public bool Research(UpgradeData up)
    {
        if (!CanResearch(up, out string reason))
        {
            Debug.Log($"Нельзя исследовать {up?.upgradeName}: {reason}.");
            return false;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendResearch(NetId, up);
            return true;
        }

        BattleManager.Instance.TrySpend(PlayerId, up.Price);
        Enqueue(new QueueItem { upgrade = up });
        return true;
    }

    private void Enqueue(QueueItem item)
    {
        if (queue.Count == 0) timer = 0f;
        queue.Add(item);
    }

    public bool CancelLastOrder()
    {
        if (queue.Count == 0)
        {
            return false;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendCancelOrder(NetId);
            return true;
        }

        int lastIdx = queue.Count - 1;
        QueueItem cancelled = queue[lastIdx];
        queue.RemoveAt(lastIdx);

        if (lastIdx == 0)
        {
            timer = 0f;
            if (researchStarted && animator != null && researchRestState != 0)
            {
                animator.speed = 1f;
                animator.Play(researchRestState, 0, researchRestTime);
            }
            researchStarted = false;
        }

        if (BattleManager.Instance != null)
        {
            BattleManager.Instance.Refund(PlayerId, cancelled.Price);
        }

        Debug.Log($"Отменён заказ: {cancelled.Name}.");
        return true;
    }

    private void Update()
    {
        if (isRemoteControlled || RTSBattleNetSync.IsClient) return;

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

        QueueItem item = queue[0];

        if (item.upgrade != null)
        {
            UpdateResearch(item.upgrade);
            return;
        }

        timer += Time.deltaTime * WorkSpeed;
        if (timer < item.unit.buildTime)
        {
            return;
        }

        timer = 0f;
        queue.RemoveAt(0);

        // Flayed Ones не выходят из здания: ждут, пока игрок выберет точку на карте.
        if (item.unit.deployAnywhere && BattleManager.Instance != null) BattleManager.Instance.AddReadySquad(PlayerId, item.unit);
        else SpawnSquadNearby(item.unit);
    }

    // ---------- исследование по анимации ----------

    public const string ResearchStatePrefix = "Res_";

    private bool researchStarted;
    private int[] researchHashes = new int[0];
    private float[] researchLengths = new float[0];
    private int researchRestState;
    private float researchRestTime;
    private float researchProgress;

    public static string ResearchStateName(UpgradeData up, int i) => $"{ResearchStatePrefix}{up.name}_{i}";

    private void UpdateResearch(UpgradeData up)
    {
        if (!researchStarted) StartResearch(up);

        float total = 0f;
        foreach (float l in researchLengths) total += l;

        if (researchHashes.Length > 0 && total > 0f)
        {
            animator.speed = WorkSpeed;

            // Время идёт по Animator: цепочка Res_<улучшение>_0 → _1 → … (переходы по Exit Time).
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            float done = 0f;
            for (int i = 0; i < researchHashes.Length; i++)
            {
                if (info.shortNameHash == researchHashes[i])
                {
                    researchProgress = Mathf.Max(researchProgress,
                        Mathf.Clamp01((done + Mathf.Clamp01(info.normalizedTime) * researchLengths[i]) / total));
                    if (i == researchHashes.Length - 1 && info.normalizedTime >= 1f) researchProgress = 1f;
                    break;
                }
                done += researchLengths[i];
            }
            timer = researchProgress * total;
        }
        else
        {
            timer += Time.deltaTime * WorkSpeed;
            researchProgress = Mathf.Clamp01(timer / Mathf.Max(0.1f, up.ResearchDuration));
        }

        if (researchProgress < 1f) return;

        queue.RemoveAt(0);
        researchStarted = false;
        if (animator != null) animator.speed = 1f;
        timer = 0f;
        BattleManager.Instance?.CompleteUpgrade(PlayerId, up);
    }

    private void StartResearch(UpgradeData up)
    {
        researchStarted = true;
        researchProgress = 0f;
        timer = 0f;

        var hashes = new List<int>();
        var lengths = new List<float>();
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            for (int i = 0; i < 16; i++)
            {
                int h = Animator.StringToHash(ResearchStateName(up, i));
                if (!animator.HasState(0, h)) break;
                hashes.Add(h);
                AnimationClip c = up.researchClips != null && i < up.researchClips.Count ? up.researchClips[i] : null;
                lengths.Add(c != null ? c.length : 1f);
            }
        }

        researchHashes = hashes.ToArray();
        researchLengths = lengths.ToArray();

        if (researchHashes.Length > 0)
        {
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            researchRestState = info.shortNameHash;
            researchRestTime = info.normalizedTime % 1f;
            animator.speed = 1f;
            animator.Play(researchHashes[0], 0, 0f);
        }
        else if (up.researchClipNames != null && up.researchClipNames.Count > 0)
        {
            Debug.LogWarning($"{Data.buildingName}: в Animator нет состояний исследования «{up.upgradeName}». " +
                             "Запустите Tools → RTS → Setup Construction Animators. Пока исследование идёт по таймеру.", this);
        }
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
        RTSBattleNetSync.Instance?.BroadcastSfx(0, pos);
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
        Color beamCol = new Color(0.25f, 1f, 0.65f, 1f);
        GaussProjectileFX.SpawnShot(origin, hitPoint, beamCol, 60f, 2.4f, 0.55f);
        RTSAudioManager.PlayGaussShot(origin, true);
        RTSBattleNetSync.Instance?.BroadcastShotFX(origin, hitPoint, beamCol, 60f, 2.4f, 0.55f, true);
        target.TakeDamage(Data.weapon.DamageAgainst(target.Armor));
    }
}
