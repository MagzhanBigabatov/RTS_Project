using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Здание на карте: ХП, доход энергии, производство отрядов, оборонительная стрельба.
// Все данные берутся из BuildingData.
public class Building : MonoBehaviour
{
    public static readonly List<Building> All = new();

    private readonly List<UnitData> queue = new();
    private float timer;
    private int spawnIndex;
    private float weaponCooldown;
    private bool incomeAdded;

    public BuildingData Data { get; private set; }
    public int PlayerId { get; private set; }
    public Health Health { get; private set; }

    public int QueueCount => queue.Count;
    public UnitData Current => queue.Count > 0 ? queue[0] : null;
    public float RemainingTime => Current != null ? Mathf.Max(0f, Current.buildTime - timer) : 0f;
    public float ProductionProgress => Current != null && Current.buildTime > 0f ? Mathf.Clamp01(timer / Current.buildTime) : 0f;

    // ---------- создание ----------

    public static Building Spawn(BuildingData data, int playerId, Vector3 position, Quaternion rotation)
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
        b.Init(data, playerId);
        return b;
    }

    // Коллайдер нужен для клика и выстрелов, NavMeshObstacle — чтобы юниты обходили здание.
    private static void EnsureCollider(GameObject go, BuildingData data)
    {
        Collider col = go.GetComponentInChildren<Collider>();
        if (col == null)
        {
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(data.footprint.x, 3f, data.footprint.y);
            box.center = new Vector3(0f, 1.5f, 0f);
            col = box;
        }

        if (go.GetComponentInChildren<NavMeshObstacle>() == null)
        {
            Bounds b = col.bounds;
            Vector3 scale = go.transform.lossyScale;
            NavMeshObstacle obstacle = go.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = go.transform.InverseTransformPoint(b.center);
            obstacle.size = new Vector3(
                b.size.x / Mathf.Max(Mathf.Abs(scale.x), 0.001f),
                b.size.y / Mathf.Max(Mathf.Abs(scale.y), 0.001f),
                b.size.z / Mathf.Max(Mathf.Abs(scale.z), 0.001f));
            obstacle.carving = true;
        }
    }

    private void Init(BuildingData data, int playerId)
    {
        Data = data;
        PlayerId = playerId;

        Health = GetComponent<Health>();
        if (Health == null) Health = gameObject.AddComponent<Health>();
        Health.Init(playerId, data.armorType, data.maxHealth, null, this);
        Health.Died += h => Debug.Log($"Здание {name} разрушено.");

        if (BattleManager.Instance != null)
        {
            BattleManager.Instance.AddIncome(playerId, data.energyIncome);
            incomeAdded = true;
        }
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

    // ---------- производство ----------

    public bool CanOrder(UnitData unit, out string reason)
    {
        if (unit == null || unit.memberPrefab == null)
        {
            reason = "у юнита не задан префаб";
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

    // Отмена последнего заказа в очереди с возвратом энергии.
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

    // Отряд появляется по кругу вокруг здания, за его краем.
    public Squad SpawnSquadNearby(UnitData unit)
    {
        Bounds bounds = GetComponentInChildren<Collider>().bounds;
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z) + unit.formationSpacing * 2f;

        Vector3 dir = Quaternion.Euler(0f, spawnIndex * 40f, 0f) * transform.forward;
        spawnIndex++;

        Vector3 pos = new Vector3(bounds.center.x, transform.position.y, bounds.center.z) + dir * radius;
        RTSAudioManager.PlaySpawnTeleport(pos);
        return Squad.Spawn(unit, PlayerId, pos, Quaternion.LookRotation(dir));
    }

    // ---------- оборона ----------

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
