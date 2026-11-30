using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Отряд: группа бойцов одного UnitData. Приказы, бой, фокус цели (кнопка A) и пополнение — здесь.
public class Squad : MonoBehaviour
{
    public static readonly List<Squad> All = new();

    private readonly List<RTSUnit> members = new();

    // Явная цель атаки (отряд или здание). Если нет — бьём ближайшего врага в радиусе.
    private Squad targetSquad;
    private Building targetBuilding;

    // Жёсткий фокус конкретной цели (кнопка A): отряд не отвлекается на других врагов, пока цель жива.
    private Health focusTarget;
    private float repathTimer;

    private int reinforceQueue;
    private float reinforceTimer;

    public UnitData Data { get; private set; }
    public int PlayerId { get; private set; }
    public IReadOnlyList<RTSUnit> Members => members;
    public int Count => members.Count;
    public SquadBuilder Builder { get; private set; }

    public Health FocusTarget => (focusTarget != null && !focusTarget.IsDead) ? focusTarget : null;
    public bool HasFocusTarget => FocusTarget != null;

    public int ReinforceQueue => reinforceQueue;
    public float ReinforceRemaining => reinforceQueue > 0 ? Mathf.Max(0f, Data.reinforceTime - reinforceTimer) : 0f;
    public float ReinforceProgress => reinforceQueue > 0 && Data.reinforceTime > 0f
        ? Mathf.Clamp01(reinforceTimer / Data.reinforceTime)
        : 0f;

    public Vector3 Center
    {
        get
        {
            if (members.Count == 0) return transform.position;
            Vector3 sum = Vector3.zero;
            foreach (RTSUnit m in members) sum += m.transform.position;
            return sum / members.Count;
        }
    }

    // ---------- создание ----------

    public static Squad Spawn(UnitData data, int playerId, Vector3 position, Quaternion rotation)
    {
        if (data == null || data.memberPrefab == null)
        {
            Debug.LogError("Squad.Spawn: не задан UnitData или префаб бойца.");
            return null;
        }

        GameObject go = new GameObject($"{data.unitName} (P{playerId + 1})");
        go.transform.SetPositionAndRotation(position, rotation);

        Squad squad = go.AddComponent<Squad>();
        squad.Data = data;
        squad.PlayerId = playerId;

        if (data.IsBuilder)
        {
            squad.Builder = go.AddComponent<SquadBuilder>();
        }

        Vector3 forward = rotation * Vector3.forward;
        for (int i = 0; i < data.startSquadSize; i++)
        {
            squad.AddMember(FormationSlot(position, forward, i, data.startSquadSize, data.formationSpacing), rotation);
        }

        return squad;
    }

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    private void AddMember(Vector3 position, Quaternion rotation)
    {
        if (NavMesh.SamplePosition(position, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            position = hit.position;
        }

        GameObject go = Instantiate(Data.memberPrefab, position, rotation, transform);
        RTSUnit unit = go.GetComponent<RTSUnit>();

        if (unit == null)
        {
            Debug.LogError($"У префаба {Data.memberPrefab.name} нет компонента RTSUnit.", Data.memberPrefab);
            Destroy(go);
            return;
        }

        unit.Init(this, Data);
        unit.Health.Died += OnMemberDied;
        members.Add(unit);
    }

    private void OnMemberDied(Health health)
    {
        members.RemoveAll(m => m == null || m.Health == health);

        if (members.Count == 0)
        {
            Debug.Log($"Отряд {name} уничтожен.");
            Destroy(gameObject);
        }
    }

    // ---------- выделение ----------

    public void SetSelected(bool selected)
    {
        foreach (RTSUnit m in members) m.SetSelected(selected);
    }

    // ---------- приказы ----------

    public void Move(Vector3 point)
    {
        focusTarget = null;
        targetSquad = null;
        targetBuilding = null;

        Vector3 forward = point - Center;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = transform.forward;

        for (int i = 0; i < members.Count; i++)
        {
            members[i].MoveTo(FormationSlot(point, forward.normalized, i, members.Count, Data.formationSpacing));
        }
    }

    public void Stop()
    {
        focusTarget = null;
        targetSquad = null;
        targetBuilding = null;

        foreach (RTSUnit m in members)
        {
            if (m != null) m.Stop();
        }
    }

    public void Attack(Health target)
    {
        if (target == null || target.IsDead || target.PlayerId == PlayerId)
        {
            return;
        }

        // Строители и юниты без оружия просто подходят к цели.
        if (!Data.weapon.CanShoot)
        {
            Move(target.transform.position);
            return;
        }

        focusTarget = null;
        targetSquad = target.Squad;
        targetBuilding = target.Building;
        repathTimer = 0f;
    }

    // Приказ «Выбор цели» (кнопка A): все бойцы фокусируются строго на одной цели
    // и не отвлекаются на других врагов, пока выбранная цель не будет уничтожена.
    public void FocusAttack(Health target)
    {
        if (target == null || target.IsDead || target.PlayerId == PlayerId)
        {
            return;
        }

        if (!Data.weapon.CanShoot)
        {
            Move(target.transform.position);
            return;
        }

        focusTarget = target;
        targetSquad = target.Squad;
        targetBuilding = target.Building;
        repathTimer = 0f;
    }

    // Цель для конкретного бойца:
    // 1) При активном фокусе (кнопка A) — стреляем ТОЛЬКО по focusTarget (не отвлекаемся!).
    // 2) Иначе — приказанная цель, либо ближайший враг в радиусе.
    public Health GetTargetFor(RTSUnit member)
    {
        float range = Data.weapon.range;
        Vector3 from = member.transform.position;

        if (focusTarget != null)
        {
            if (focusTarget.IsDead)
            {
                focusTarget = null;
            }
            else
            {
                return Vector3.Distance(from, focusTarget.ClosestPoint(from)) <= range
                    ? focusTarget
                    : null;
            }
        }

        Health ordered = NearestOrderedTarget(from);
        if (ordered != null && Vector3.Distance(from, ordered.ClosestPoint(from)) <= range)
        {
            return ordered;
        }

        return Health.FindNearestEnemy(PlayerId, from, range);
    }

    private Health NearestOrderedTarget(Vector3 from)
    {
        if (focusTarget != null && !focusTarget.IsDead)
        {
            return focusTarget;
        }

        if (targetBuilding != null)
        {
            return targetBuilding.Health;
        }

        if (targetSquad == null)
        {
            return null;
        }

        Health best = null;
        float bestDist = float.MaxValue;

        foreach (RTSUnit m in targetSquad.Members)
        {
            if (m == null) continue;
            float d = Vector3.Distance(from, m.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = m.Health;
            }
        }

        return best;
    }

    private void Update()
    {
        UpdateAttackMovement();
        UpdateReinforce();
    }

    // Подводим бойцов к приказанной (или сфокусированной) цели на дистанцию выстрела.
    private void UpdateAttackMovement()
    {
        if (focusTarget != null && focusTarget.IsDead)
        {
            focusTarget = null;
        }

        if (focusTarget == null && targetSquad == null && targetBuilding == null)
        {
            return;
        }

        if (focusTarget == null &&
            ((targetSquad != null && targetSquad.Count == 0) || (targetSquad == null && targetBuilding == null)))
        {
            targetSquad = null;
            targetBuilding = null;
            return;
        }

        repathTimer -= Time.deltaTime;
        bool repath = repathTimer <= 0f;
        if (repath) repathTimer = 0.45f;

        float range = Data.weapon.range * 0.9f;

        foreach (RTSUnit m in members)
        {
            Vector3 from = m.transform.position;
            Health t = NearestOrderedTarget(from);
            if (t == null) continue;

            Vector3 point = t.ClosestPoint(from);
            if (Vector3.Distance(from, point) > range)
            {
                if (repath) m.MoveTo(point);
            }
            else
            {
                m.Stop();
            }
        }
    }

    // ---------- пополнение ----------

    public bool CanReinforce(out string reason)
    {
        if (!Data.CanReinforce || members.Count + reinforceQueue >= Data.maxSquadSize)
        {
            reason = $"отряд полный ({members.Count}/{Data.maxSquadSize})";
            return false;
        }

        if (BattleManager.Instance == null || !BattleManager.Instance.CanAfford(PlayerId, Data.reinforceCost))
        {
            reason = $"не хватает энергии (нужно {Data.reinforceCost})";
            return false;
        }

        reason = "";
        return true;
    }

    public bool RequestReinforce()
    {
        if (!CanReinforce(out string reason))
        {
            Debug.Log($"Пополнение {Data.unitName} невозможно: {reason}.");
            return false;
        }

        BattleManager.Instance.TrySpend(PlayerId, Data.reinforceCost);
        if (reinforceQueue == 0) reinforceTimer = 0f;
        reinforceQueue++;
        return true;
    }

    private void UpdateReinforce()
    {
        if (reinforceQueue == 0 || members.Count == 0)
        {
            return;
        }

        reinforceTimer += Time.deltaTime;
        if (reinforceTimer < Data.reinforceTime)
        {
            return;
        }

        reinforceTimer = 0f;
        reinforceQueue--;

        // Новый боец появляется рядом с отрядом.
        Transform leader = members[0].transform;
        Vector2 r = Random.insideUnitCircle.normalized * Data.formationSpacing * 1.5f;
        AddMember(leader.position + new Vector3(r.x, 0f, r.y), leader.rotation);

        Debug.Log($"{Data.unitName}: пополнение прибыло ({members.Count}/{Data.maxSquadSize}).");
    }

    // ---------- строй ----------

    // Позиция бойца i в строю из n бойцов вокруг точки, лицом по forward.
    public static Vector3 FormationSlot(Vector3 center, Vector3 forward, int i, int n, float spacing)
    {
        int cols = Mathf.CeilToInt(Mathf.Sqrt(n));
        int rows = Mathf.CeilToInt(n / (float)cols);
        int row = i / cols;
        int col = i % cols;

        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        float x = (col - (cols - 1) * 0.5f) * spacing;
        float z = ((rows - 1) * 0.5f - row) * spacing;

        return center + right * x + forward * z;
    }
}
