using UnityEngine;
using UnityEngine.AI;

// Строители (UnitType.Builder). Как в DoW:
// 1) выбрали место → сразу ставится недострой, строители идут к нему;
// 2) строят, только пока есть приказ «строить» И строитель стоит вплотную к недострою;
// 3) любой другой приказ (движение, атака, стоп) полностью останавливает стройку;
// 4) ПКМ по своему недострою — снова приказ строить (так же можно помочь другим отрядом).
[RequireComponent(typeof(Squad))]
public class SquadBuilder : MonoBehaviour
{
    // Насколько близко к краю недостроя должен стоять строитель.
    private const float BuildRange = 2.5f;
    // Размер клетки сетки проверки места.
    public const float CellSize = 1f;

    private Squad squad;
    private Building site;
    private bool buildOrder;
    private bool wasWorking;
    private float reapproachTimer;

    public Building Site => site;
    public bool IsBuilding => buildOrder && site != null && !site.IsConstructed;
    // Стоит вплотную к недострою и строит (для анимации).
    public bool IsWorking => IsBuilding && wasWorking;
    public BuildingData CurrentBuilding => IsBuilding ? site.Data : null;
    public float Progress => IsBuilding ? site.ConstructionProgress * site.Data.ConstructionDuration : 0f;
    public float Duration => IsBuilding ? site.Data.ConstructionDuration : 0f;

    private void Awake()
    {
        squad = GetComponent<Squad>();
    }

    // ---------- приказы ----------

    // Выбрали место для нового здания.
    public bool TryStartBuild(BuildingData data, Vector3 point)
    {
        if (data == null || data.prefab == null)
        {
            Debug.LogWarning("Не задан BuildingData или его префаб.");
            return false;
        }

        // Listening Post встаёт точно на стратегическую точку.
        StrategicPoint strategicPoint = null;
        if (data.RequiresStrategicPoint)
        {
            strategicPoint = StrategicPoint.FindAt(point);
            if (strategicPoint != null) point = strategicPoint.transform.position;
        }

        if (!CanPlace(data, point, squad.PlayerId, out string reason) || !CanAffordAndLimit(data, squad.PlayerId, out reason))
        {
            Debug.Log($"Нельзя строить {data.buildingName}: {reason}.");
            return false;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendStartBuild(squad.NetId, data, point);
            return true;
        }

        ResourceCost price = data.GetPrice(squad.PlayerId);
        BattleManager.Instance.TrySpend(squad.PlayerId, price);

        Building newSite = Building.Spawn(data, squad.PlayerId, point, Quaternion.identity, false);
        if (newSite == null) return false;
        if (strategicPoint != null) strategicPoint.SetPost(newSite);

        Debug.Log($"Стройка {data.buildingName} за {price} ({data.ConstructionDuration:0} с). {squad.name} идёт к площадке.");
        OrderBuild(newSite);
        return true;
    }

    public void OrderBuild(Building target)
    {
        if (target == null || target.IsConstructed || target.PlayerId != squad.PlayerId) return;

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendOrderBuild(squad.NetId, target);
            return;
        }

        squad.Move(GetApproachPoint(target));
        site = target;
        buildOrder = true;
        wasWorking = false;
    }

    public void ApplyRemoteBuilderState(bool isBuilding, Building targetSite, bool isWorking)
    {
        buildOrder = isBuilding;
        site = targetSite;
        wasWorking = isWorking;
    }

    public void CancelBuildOrder()
    {
        if (buildOrder && site != null && !site.IsConstructed)
        {
            Debug.Log($"{squad.name}: стройка {site.Data.buildingName} остановлена. ПКМ по недострою — продолжить.");
        }

        buildOrder = false;
        site = null;
    }

    private void Update()
    {
        if (RTSBattleNetSync.IsClient) return;
        if (!buildOrder) return;

        if (site == null || site.Health == null || site.Health.IsDead || site.IsConstructed)
        {
            buildOrder = false;
            site = null;
            return;
        }

        int near = 0;
        foreach (RTSUnit m in squad.Members)
        {
            if (m == null) continue;
            Vector3 p = m.transform.position;
            if (FlatDistance(p, site.Health.ClosestPoint(p)) <= BuildRange)
            {
                near++;
                site.ReportBuilder();
            }
        }

        // Приказ строить есть, но никто не дошёл и все стоят (упёрлись, их растолкали) —
        // подводим строителей к недострою ещё раз, не отменяя приказ.
        if (near == 0)
        {
            reapproachTimer -= Time.deltaTime;
            bool anyMoving = false;
            foreach (RTSUnit m in squad.Members) if (m != null && m.IsMoving) { anyMoving = true; break; }

            if (!anyMoving && reapproachTimer <= 0f)
            {
                reapproachTimer = 1f;
                Vector3 target = GetApproachPoint(site);
                foreach (RTSUnit m in squad.Members) if (m != null) m.MoveTo(target);
            }
        }

        bool working = near > 0;
        if (working != wasWorking)
        {
            wasWorking = working;
            if (working) Debug.Log($"{squad.name} строит {site.Data.buildingName}.");
        }
    }

    // ---------- проверка места ----------

    public static bool CanAffordAndLimit(BuildingData data, int playerId, out string reason)
    {
        if (!data.IsWithinLimit(playerId, out reason)) return false;

        BattleManager bm = BattleManager.Instance;
        if (bm == null)
        {
            reason = "нет BattleManager";
            return false;
        }

        return bm.CanAfford(playerId, data.GetPrice(playerId), out reason);
    }

    // Размер сетки клеток под зданием.
    public static void GetGrid(BuildingData data, out int cellsX, out int cellsZ)
    {
        Vector2 fp = data.Footprint;
        cellsX = Mathf.Max(1, Mathf.CeilToInt(fp.x / CellSize));
        cellsZ = Mathf.Max(1, Mathf.CeilToInt(fp.y / CellSize));
    }

    // Центр клетки (ix, iz) сетки здания с центром в point.
    public static Vector3 CellCenter(BuildingData data, Vector3 point, int ix, int iz)
    {
        Vector2 fp = data.Footprint;
        GetGrid(data, out int cx, out int cz);
        float sx = fp.x / cx, sz = fp.y / cz;
        Vector3 c = point + BoxOffsetXZ(data);
        return c + new Vector3(-fp.x * 0.5f + (ix + 0.5f) * sx, 0f, -fp.y * 0.5f + (iz + 0.5f) * sz);
    }

    // Смещение центра коробки здания от точки установки (по X и Z).
    public static Vector3 BoxOffsetXZ(BuildingData data)
    {
        Vector3 bc = data.BoxCenter;
        return new Vector3(bc.x, 0f, bc.z);
    }

    // Можно ли строить в этой клетке: есть NavMesh и нет другого здания (или недостроя).
    public static bool IsCellFree(Vector3 cell, out string reason)
    {
        foreach (Building b in Building.All)
        {
            if (b == null || b.Health == null || b.Health.IsDead) continue;
            Collider c = b.Health.MainCollider;
            if (c == null) continue;

            Bounds bb = c.bounds;
            if (cell.x > bb.min.x && cell.x < bb.max.x && cell.z > bb.min.z && cell.z < bb.max.z)
            {
                reason = $"мешает здание {b.name}";
                return false;
            }
        }

        if (!NavMesh.SamplePosition(cell, out NavMeshHit hit, 1f, NavMesh.AllAreas) ||
            FlatDistance(hit.position, cell) > 0.35f)
        {
            reason = "сюда юниты не могут пройти (нет NavMesh)";
            return false;
        }

        // TODO: запретные зоны (триггеры) — добавим, когда появятся.

        reason = "";
        return true;
    }

    // Место подходит, если свободны все клетки под зданием.
    // Listening Post — только на своей стратегической точке, остальные здания — в стороне от точек.
    public static bool CanPlace(BuildingData data, Vector3 point, int playerId, out string reason)
    {
        if (data.RequiresStrategicPoint)
        {
            StrategicPoint sp = StrategicPoint.FindAt(point);
            if (sp == null)
            {
                reason = "нужна захваченная стратегическая точка";
                return false;
            }
            return sp.CanBuildPost(playerId, out reason);
        }

        Vector2 size = data.Footprint;
        if (StrategicPoint.Overlaps(point + BoxOffsetXZ(data), size))
        {
            reason = "слишком близко к стратегической точке";
            return false;
        }

        GetGrid(data, out int cx, out int cz);
        for (int x = 0; x < cx; x++)
        {
            for (int z = 0; z < cz; z++)
            {
                if (!IsCellFree(CellCenter(data, point, x, z), out reason)) return false;
            }
        }

        reason = "";
        return true;
    }

    private Vector3 GetApproachPoint(Building target)
    {
        Collider col = target.Health != null ? target.Health.MainCollider : null;
        Vector3 center = col != null ? col.bounds.center : target.transform.position;
        center.y = target.transform.position.y;
        Vector3 dir = squad.Center - center;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward;

        Vector2 fp = target.Data.Footprint;
        return center + dir * (Mathf.Max(fp.x, fp.y) * 0.5f + 0.6f);
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
