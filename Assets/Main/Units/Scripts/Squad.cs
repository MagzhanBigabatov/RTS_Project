using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class Squad : MonoBehaviour
{
    public static readonly List<Squad> All = new();

    private readonly List<RTSUnit> members = new();

    private Squad targetSquad;
    private Building targetBuilding;

    private Health focusTarget;
    private float repathTimer;

    private int reinforceQueue;
    private float reinforceTimer;

    // Последний приказ движения — пополнение идёт на своё место в этом строю.
    private bool hasMoveOrder;
    private Vector3 lastMovePoint;
    private Vector3 lastMoveForward = Vector3.forward;

    public UnitData Data { get; private set; }

    // Бонусы исследованных улучшений игрока для этого типа отряда.
    public UnitBonuses Bonuses { get; private set; }
    public int MaxSquadSize => Data.maxSquadSize + Bonuses.maxSquadSizeBonus;
    public bool CanEverReinforce => MaxSquadSize > 1;
    public float WeaponRange => Data.weapon.range + Bonuses.rangeBonus;

    // Вызывается BattleManager, когда игрок исследовал улучшение: обновляем скорость, ХП и т.д. у всех бойцов.
    public void RefreshUpgradeStats()
    {
        UnitBonuses old = Bonuses;
        Bonuses = BattleManager.Instance != null ? BattleManager.Instance.GetBonuses(PlayerId, Data) : new UnitBonuses();
        foreach (RTSUnit m in members) if (m != null) m.ApplyBonuses(old, Bonuses);
    }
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
        squad.Bonuses = BattleManager.Instance != null ? BattleManager.Instance.GetBonuses(playerId, data) : new UnitBonuses();
        squad.Mode = data.melee != null && data.melee.CanHit && (!data.weapon.CanShoot || data.defaultCombatMode == CombatMode.Melee)
            ? CombatMode.Melee
            : CombatMode.Ranged;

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

    private RTSUnit AddMember(Vector3 position, Quaternion rotation)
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
            return null;
        }

        unit.Init(this, Data);
        unit.Health.Died += OnMemberDied;
        members.Add(unit);
        return unit;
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

    public void SetSelected(bool selected)
    {
        foreach (RTSUnit m in members) m.SetSelected(selected);
    }

    public void Move(Vector3 point)
    {
        // Любой новый приказ отменяет приказ строить (OrderBuild ставит его заново после Move).
        if (Builder != null) Builder.CancelBuildOrder();
        focusTarget = null;
        targetSquad = null;
        targetBuilding = null;

        Vector3 forward = point - Center;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = transform.forward;

        hasMoveOrder = true;
        lastMovePoint = point;
        lastMoveForward = forward.normalized;

        for (int i = 0; i < members.Count; i++)
        {
            members[i].MoveTo(FormationSlot(point, forward.normalized, i, members.Count, Data.formationSpacing));
        }
    }

    public void Stop()
    {
        if (Builder != null) Builder.CancelBuildOrder();
        focusTarget = null;
        targetSquad = null;
        targetBuilding = null;
        hasMoveOrder = false;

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

        if (!Data.weapon.CanShoot && !HasMelee)
        {
            Move(target.transform.position);
            return;
        }

        focusTarget = null;
        targetSquad = target.Squad;
        targetBuilding = target.Building;
        repathTimer = 0f;
    }

    public void FocusAttack(Health target)
    {
        if (target == null || target.IsDead || target.PlayerId == PlayerId)
        {
            return;
        }

        if (!Data.weapon.CanShoot && !HasMelee)
        {
            Move(target.transform.position);
            return;
        }

        focusTarget = target;
        targetSquad = target.Squad;
        targetBuilding = target.Building;
        repathTimer = 0f;
    }

    // ---------- ближний бой ----------

    public bool HasMelee => Data.melee != null && Data.melee.CanHit;

    // Текущий режим боя (из UnitData.defaultCombatMode, переключается кнопкой [F]).
    public CombatMode Mode { get; private set; } = CombatMode.Ranged;

    // Переключать режим можно, только если у отряда есть и стрельба, и ближний бой.
    public bool CanToggleMode => HasMelee && Data.weapon.CanShoot;

    public void ToggleCombatMode()
    {
        if (!CanToggleMode) return;
        Mode = Mode == CombatMode.Ranged ? CombatMode.Melee : CombatMode.Ranged;
        repathTimer = 0f;
        Debug.Log($"{name}: режим боя — {(Mode == CombatMode.Melee ? "ближний" : "дальний")}.");
    }

    // Приказ атаки в режиме ближнего боя → бежим вплотную и бьём, по дороге не стреляем (как в DoW).
    // В дальнем режиме по приказу стреляем с дистанции; в мили — только если враг сам подошёл вплотную.
    public bool IsCharging => HasMelee && Mode == CombatMode.Melee &&
                              (FocusTarget != null || targetSquad != null || targetBuilding != null);

    // Цель для удара: сначала приказанная, иначе любой враг в радиусе ближнего боя.
    public Health GetMeleeTargetFor(RTSUnit member)
    {
        if (!HasMelee) return null;

        float range = Data.melee.range;
        Vector3 from = member.transform.position;

        Health ordered = NearestOrderedTarget(from);
        if (ordered != null && !ordered.IsDead && Vector3.Distance(from, ordered.ClosestPoint(from)) <= range)
        {
            return ordered;
        }

        return Health.FindNearestEnemy(PlayerId, from, range);
    }

    public Health GetTargetFor(RTSUnit member)
    {
        float range = WeaponRange;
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

        // При рывке в мили подходим вплотную, иначе — на дистанцию выстрела.
        float range = IsCharging ? Data.melee.range * 0.8f : WeaponRange * 0.9f;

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

    public bool CanReinforce(out string reason)
    {
        if (!CanEverReinforce || members.Count + reinforceQueue >= MaxSquadSize)
        {
            reason = $"отряд полный ({members.Count}/{MaxSquadSize})";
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

        // Новый боец появляется прямо за отрядом — там, где отряд сейчас, а не где нажали кнопку.
        Vector3 center = Center;
        Vector3 forward = hasMoveOrder ? lastMoveForward : members[0].transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        forward.Normalize();

        Vector3 spawn = center - forward * Data.formationSpacing * 1.5f;
        RTSUnit unit = AddMember(spawn, Quaternion.LookRotation(forward));

        // И сразу встаёт в строй: идёт на своё место в точке последнего приказа.
        // Если отряд атакует — UpdateAttackMovement сам поведёт его к цели.
        if (unit != null && targetSquad == null && targetBuilding == null && FocusTarget == null)
        {
            Vector3 point = hasMoveOrder ? lastMovePoint : center;
            unit.MoveTo(FormationSlot(point, forward, members.Count - 1, members.Count, Data.formationSpacing));
        }

        Debug.Log($"{Data.unitName}: пополнение прибыло ({members.Count}/{MaxSquadSize}).");
    }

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
