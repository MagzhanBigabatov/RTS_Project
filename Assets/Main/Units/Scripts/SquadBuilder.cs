using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Добавляется к отряду строителей (UnitType.Builder): проверка места и стройка здания.
// Стройка идёт, только пока хоть один строитель рядом с площадкой.
[RequireComponent(typeof(Squad))]
public class SquadBuilder : MonoBehaviour
{
    private class Site
    {
        public BuildingData data;
        public Vector3 position;
        public float progress;
    }

    // Площадки, где сейчас идёт стройка (у всех игроков).
    private static readonly List<Site> pendingSites = new();

    private const float BuildRange = 2f;

    private Squad squad;
    private Site current;
    private bool wasNear;
    private int lastLoggedSecond;

    public bool IsBuilding => current != null;
    public BuildingData CurrentBuilding => current?.data;
    public float Progress => current != null ? current.progress : 0f;

    private void Awake()
    {
        squad = GetComponent<Squad>();
    }

    public bool TryStartBuild(BuildingData data, Vector3 point)
    {
        if (data == null || data.prefab == null)
        {
            Debug.LogWarning("Не задан BuildingData или его префаб.");
            return false;
        }

        if (current != null)
        {
            Debug.Log($"{squad.name} уже строит {current.data.buildingName}.");
            return false;
        }

        if (!CanPlace(data, point, out string reason))
        {
            Debug.Log($"Нельзя строить {data.buildingName}: {reason}.");
            return false;
        }

        BattleManager bm = BattleManager.Instance;
        if (bm == null || !bm.TrySpend(squad.PlayerId, data.cost))
        {
            Debug.Log($"Нельзя строить {data.buildingName}: не хватает энергии (нужно {data.cost}).");
            return false;
        }

        Debug.Log($"Можно строить {data.buildingName}. {squad.name} идёт к площадке ({data.buildTime:0} с).");

        squad.Move(GetApproachPoint(data, point));

        current = new Site { data = data, position = point };
        pendingSites.Add(current);
        wasNear = false;
        lastLoggedSecond = 0;
        return true;
    }

    private void Update()
    {
        if (current == null)
        {
            return;
        }

        bool near = IsAnyMemberNear();

        if (near != wasNear)
        {
            Debug.Log(near
                ? $"{squad.name} строит {current.data.buildingName}: {current.progress:0}/{current.data.buildTime:0} с."
                : $"Стройка {current.data.buildingName} на паузе: строители ушли. Верните их к площадке.");
            wasNear = near;
        }

        if (!near)
        {
            return;
        }

        current.progress += Time.deltaTime;

        int second = Mathf.FloorToInt(current.progress);
        if (second >= lastLoggedSecond + 5)
        {
            lastLoggedSecond = second;
            Debug.Log($"Строится {current.data.buildingName}: {second}/{current.data.buildTime:0} с");
        }

        if (current.progress >= current.data.buildTime)
        {
            Site site = current;
            pendingSites.Remove(site);
            current = null;

            Building.Spawn(site.data, squad.PlayerId, site.position, Quaternion.identity);
            Debug.Log($"{site.data.buildingName} построен! Доход +{site.data.energyIncome}/мин.");
        }
    }

    private bool IsAnyMemberNear()
    {
        float need = Mathf.Max(current.data.footprint.x, current.data.footprint.y) * 0.5f + BuildRange;

        foreach (RTSUnit m in squad.Members)
        {
            if (m != null && FlatDistance(m.transform.position, current.position) <= need)
            {
                return true;
            }
        }

        return false;
    }

    private void OnDestroy()
    {
        if (current != null)
        {
            pendingSites.Remove(current);
        }
    }

    // ---------- проверка места ----------

    public static bool CanPlace(BuildingData data, Vector3 point, out string reason)
    {
        float hx = data.footprint.x * 0.5f;
        float hz = data.footprint.y * 0.5f;

        // 1) Центр и углы — там, где могут ходить юниты (NavMesh).
        Vector3[] checkPoints =
        {
            point,
            point + new Vector3(hx, 0f, hz),
            point + new Vector3(-hx, 0f, hz),
            point + new Vector3(hx, 0f, -hz),
            point + new Vector3(-hx, 0f, -hz),
        };

        foreach (Vector3 p in checkPoints)
        {
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1f, NavMesh.AllAreas) ||
                FlatDistance(hit.position, p) > 0.3f)
            {
                reason = "сюда юниты не могут пройти (нет NavMesh)";
                return false;
            }
        }

        // 2) Не на другом здании.
        foreach (Collider c in Physics.OverlapBox(point + Vector3.up * 2f, new Vector3(hx, 2f, hz)))
        {
            Building b = c.GetComponentInParent<Building>();
            if (b != null)
            {
                reason = $"мешает здание {b.name}";
                return false;
            }
        }

        // 3) Не на чужой стройке.
        foreach (Site s in pendingSites)
        {
            float sx = (data.footprint.x + s.data.footprint.x) * 0.5f;
            float sz = (data.footprint.y + s.data.footprint.y) * 0.5f;

            if (Mathf.Abs(point.x - s.position.x) < sx && Mathf.Abs(point.z - s.position.z) < sz)
            {
                reason = "здесь уже идёт стройка";
                return false;
            }
        }

        // 4) TODO: запретные зоны (триггеры) — добавим, когда появятся.

        reason = "";
        return true;
    }

    private Vector3 GetApproachPoint(BuildingData data, Vector3 site)
    {
        Vector3 dir = squad.Center - site;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward;

        return site + dir * (Mathf.Max(data.footprint.x, data.footprint.y) * 0.5f + 0.5f);
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
