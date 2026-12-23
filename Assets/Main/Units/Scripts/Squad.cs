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
    private bool isRemoteControlled;
    private float remoteReinforceProgress;
    private float remoteReinforceRemaining;
    private bool remoteWalkingToJump;
    private bool selectedVisual;

    public int NetId { get; private set; }

    private bool hasMoveOrder;
    private Vector3 lastMovePoint;
    private Vector3 lastMoveForward = Vector3.forward;

    public UnitData Data { get; private set; }

    public UnitBonuses Bonuses { get; private set; }
    public int MaxSquadSize => Data.maxSquadSize + Bonuses.maxSquadSizeBonus;
    public bool CanEverReinforce => MaxSquadSize > 1;
    public float WeaponRange => Data.weapon.range + Bonuses.rangeBonus;

    public void AssignNetId(int id)
    {
        if (id <= 0) return;
        NetId = id;
        RTSBattleNetSync.Instance?.RegisterSquad(this);
    }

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
    public float ReinforceRemaining => isRemoteControlled ? remoteReinforceRemaining : (reinforceQueue > 0 ? Mathf.Max(0f, Data.reinforceTime - reinforceTimer) / BattleManager.WorkSpeed(PlayerId) : 0f);
    public float ReinforceProgress => isRemoteControlled ? remoteReinforceProgress : (reinforceQueue > 0 && Data.reinforceTime > 0f
        ? Mathf.Clamp01(reinforceTimer / Data.reinforceTime)
        : 0f);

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

        if (RTSBattleNetSync.IsHost)
        {
            squad.AssignNetId(RTSBattleNetSync.Instance.AllocateNetId());
        }

        Vector3 forward = rotation * Vector3.forward;
        for (int i = 0; i < data.startSquadSize; i++)
        {
            squad.AddMember(FormationSlot(position, forward, i, data.startSquadSize, data.formationSpacing), rotation);
        }

        return squad;
    }

    public static Squad SpawnRemote(UnitData data, int playerId, Vector3 position, int netId)
    {
        if (data == null || data.memberPrefab == null) return null;

        GameObject go = new GameObject($"{data.unitName} (P{playerId + 1})");
        go.transform.position = position;

        Squad squad = go.AddComponent<Squad>();
        squad.isRemoteControlled = true;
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

        squad.AssignNetId(netId);
        return squad;
    }

    public void SyncRemoteMembers(
        int count,
        System.Func<int, int> getId,
        System.Func<int, Vector3> getPos,
        System.Func<int, float> getRotY,
        System.Action<RTSUnit, int> onUpdate)
    {
        var seen = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            int memberId = getId(i);
            seen.Add(memberId);

            RTSUnit unit = null;
            for (int j = 0; j < members.Count; j++)
            {
                if (members[j] != null && members[j].NetId == memberId)
                {
                    unit = members[j];
                    break;
                }
            }

            if (unit == null)
            {
                Vector3 pos = getPos(i);
                Quaternion rot = Quaternion.Euler(0f, getRotY(i), 0f);
                GameObject go = Instantiate(Data.memberPrefab, pos, rot, transform);
                unit = go.GetComponent<RTSUnit>();
                if (unit == null)
                {
                    Destroy(go);
                    continue;
                }

                unit.InitRemote(this, Data, memberId);
                unit.SetSelected(selectedVisual);
                members.Add(unit);
            }

            onUpdate?.Invoke(unit, i);
        }

        for (int j = members.Count - 1; j >= 0; j--)
        {
            RTSUnit m = members[j];
            if (m == null || !seen.Contains(m.NetId))
            {
                if (m != null) Destroy(m.gameObject);
                members.RemoveAt(j);
            }
        }
    }

    public void ApplyRemoteSquadState(
        CombatMode mode,
        int reinfQueue,
        float reinfProg,
        float reinfRem,
        float jumpCd,
        float pulseCd,
        bool walkingToJump,
        bool isBuilding,
        Building buildSite,
        bool isWorking,
        StrategicPoint capPoint,
        Health focus)
    {
        Mode = mode;
        reinforceQueue = reinfQueue;
        remoteReinforceProgress = reinfProg;
        remoteReinforceRemaining = reinfRem;
        jumpReadyTime = Time.time + jumpCd;
        pulseReadyTime = Time.time + pulseCd;
        remoteWalkingToJump = walkingToJump;
        captureTarget = capPoint;
        focusTarget = focus;
        if (BattleManager.Instance != null)
        {
            Bonuses = BattleManager.Instance.GetBonuses(PlayerId, Data);
        }

        if (Builder != null)
        {
            Builder.ApplyRemoteBuilderState(isBuilding, buildSite, isWorking);
        }
    }

    // Призыв в точку карты: отряд появляется и пробуждается.
    public static Squad Deploy(UnitData data, int playerId, Vector3 position, Quaternion rotation)
    {
        Squad squad = Spawn(data, playerId, position, rotation);
        if (squad == null) return null;

        foreach (RTSUnit m in squad.members) m.WakeUp(data.wakeUpTime);
        return squad;
    }

    // Пробуждается: неуязвим и не слушается приказов.
    public bool IsWaking => WakeRemaining > 0f;

    public float WakeRemaining
    {
        get
        {
            float max = 0f;
            foreach (RTSUnit m in members) if (m != null) max = Mathf.Max(max, m.WakeRemaining);
            return max;
        }
    }

    // Умеет стрелять или бить.
    public bool CanFight => Data.weapon.CanShoot || HasMelee;

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);
    private void OnDestroy() => RTSBattleNetSync.Instance?.UnregisterSquad(this);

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
        if (RTSBattleNetSync.IsHost)
        {
            unit.AssignNetId(RTSBattleNetSync.Instance.AllocateNetId());
        }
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
        selectedVisual = selected;
        foreach (RTSUnit m in members) if (m != null) m.SetSelected(selected);
    }

    public void Move(Vector3 point)
    {
        if (IsWaking) return;
        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendMove(NetId, point);
            return;
        }
        OnNewOrder();

        // Любой новый приказ отменяет приказ строить (OrderBuild ставит его заново после Move).
        if (Builder != null) Builder.CancelBuildOrder();
        captureTarget = null;
        pendingJump = null;
        focusTarget = null;
        targetSquad = null;
        targetBuilding = null;

        Vector3 forward = point - Center;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = transform.forward;

        hasMoveOrder = true;
        lastMovePoint = point;
        lastMoveForward = forward.normalized;

        WalkToFormation();
    }

    // Каждый боец идёт на своё место в строю в точке последнего приказа.
    private void WalkToFormation()
    {
        for (int i = 0; i < members.Count; i++)
        {
            members[i].MoveTo(FormationSlot(lastMovePoint, lastMoveForward, i, members.Count, Data.formationSpacing));
        }
    }

    public void Stop()
    {
        if (IsWaking) return;
        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendStop(NetId);
            return;
        }
        OnNewOrder();

        if (Builder != null) Builder.CancelBuildOrder();
        captureTarget = null;
        pendingJump = null;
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
        if (IsWaking || target == null || target.IsDead || target.PlayerId == PlayerId)
        {
            return;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendAttack(NetId, target, false);
            return;
        }

        if (!CanFight)
        {
            Move(target.transform.position);
            return;
        }

        OnNewOrder();
        captureTarget = null;
        pendingJump = null;
        focusTarget = null;
        targetSquad = target.Squad;
        targetBuilding = target.Building;
        repathTimer = 0f;
    }

    public void FocusAttack(Health target)
    {
        if (IsWaking || target == null || target.IsDead || target.PlayerId == PlayerId)
        {
            return;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendAttack(NetId, target, true);
            return;
        }

        if (!CanFight)
        {
            Move(target.transform.position);
            return;
        }

        OnNewOrder();
        captureTarget = null;
        pendingJump = null;
        focusTarget = target;
        targetSquad = target.Squad;
        targetBuilding = target.Building;
        repathTimer = 0f;
    }

    private Vector3? pendingJump;
    private Vector3 jumpPoint;
    private float jumpReadyTime;
    private bool wasFlying;

    public SkillData JumpSkill => Data.skills != null ? Data.skills.Find(s => s != null && s.type == SkillType.Jump) : null;
    public float JumpCooldownLeft => Mathf.Max(0f, jumpReadyTime - Time.time);
    public bool IsWalkingToJump => isRemoteControlled ? remoteWalkingToJump : pendingJump.HasValue;

    // Радиус круга: обзор отряда в тумане войны × множитель из скилла.
    public float JumpRange => JumpSkill == null ? 0f
        : JumpSkill.rangeBySight * (FogOfWarManager.Instance != null ? FogOfWarManager.Instance.GetUnitSight(Data) : 32f);

    public bool IsFlying
    {
        get
        {
            foreach (RTSUnit m in members) if (m != null && m.IsFlying) return true;
            return false;
        }
    }

    public bool IsInJumpRange(Vector3 point)
    {
        Vector3 d = point - Center;
        d.y = 0f;
        return d.magnitude <= JumpRange;
    }

    public bool CanJump(out string reason)
    {
        reason = "";
        if (JumpSkill == null) reason = "отряд не умеет прыгать";
        else if (IsWaking) reason = "отряд пробуждается";
        else if (IsFlying) reason = "отряд уже в полёте";
        else if (JumpCooldownLeft > 0f) reason = $"перезарядка {JumpCooldownLeft:0} с";
        else if (JumpSkill.energyCost > 0 && BattleManager.Instance != null)
            BattleManager.Instance.CanAfford(PlayerId, JumpSkill.Price, out reason);
        return reason == "";
    }

    // Приземлиться можно только туда, где можно ходить.
    public static bool CanLandAt(Vector3 point, out Vector3 landing)
    {
        bool ok = NavMesh.SamplePosition(point, out NavMeshHit hit, 2.5f, NavMesh.AllAreas);
        landing = ok ? hit.position : point;
        return ok;
    }

    public bool OrderJump(Vector3 point)
    {
        if (!CanJump(out string reason))
        {
            Debug.Log($"{name}: прыжок невозможен — {reason}.");
            return false;
        }

        if (!CanLandAt(point, out point) || !IsConnected(point))
        {
            Debug.Log($"{name}: сюда нельзя приземлиться.");
            return false;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendJump(NetId, point);
            return true;
        }

        Move(point);
        if (IsInJumpRange(point)) Jump(point);
        else pendingJump = point;
        return true;
    }

    // Не прыгаем на «островки», с которых потом не уйти ногами (верх скалы и т.п.).
    private bool IsConnected(Vector3 point) => HasPath(Center, point, 4f);

    // Можно ли дойти ногами из одного места в другое. searchRadius — где искать проходимую землю вокруг from.
    public static bool HasPath(Vector3 from, Vector3 point, float searchRadius)
    {
        var path = new NavMeshPath();
        return NavMesh.SamplePosition(from, out NavMeshHit start, searchRadius, NavMesh.AllAreas) &&
               NavMesh.CalculatePath(start.position, point, NavMesh.AllAreas, path) &&
               path.status == NavMeshPathStatus.PathComplete;
    }

    private void Jump(Vector3 point)
    {
        SkillData jump = JumpSkill;
        pendingJump = null;
        if (jump.energyCost > 0 && BattleManager.Instance != null && !BattleManager.Instance.TrySpend(PlayerId, jump.Price)) return;

        jumpPoint = point;
        jumpReadyTime = Time.time + jump.cooldown;
        for (int i = 0; i < members.Count; i++)
        {
            Vector3 slot = FormationSlot(point, lastMoveForward, i, members.Count, Data.formationSpacing);
            if (!CanLandAt(slot, out slot)) slot = point;
            members[i].JumpTo(slot, jump);
        }

        Debug.Log($"{name}: прыжок.");
    }

    private void UpdateJump()
    {
        if (pendingJump.HasValue && IsInJumpRange(pendingJump.Value)) Jump(pendingJump.Value);

        bool flying = IsFlying;
        if (wasFlying && !flying) OnLanded();
        wasFlying = flying;
    }

    private void OnLanded()
    {
        if (IsSuppressed) return; // накрыло Solar Pulse в полёте — стоим, где сели
        if (targetSquad != null || targetBuilding != null || focusTarget != null) return; // цель приказали в полёте

        if (hasMoveOrder && (lastMovePoint - jumpPoint).sqrMagnitude > 0.01f)
        {
            WalkToFormation(); // приказ идти отдали в полёте
            return;
        }

        // Рядом враг — сразу в бой, в выбранном режиме (мили или дальний).
        if (captureTarget == null) Attack(Health.FindNearestEnemy(PlayerId, Center, Mathf.Max(WeaponRange, 10f)));
    }

    // ---------- захват стратегической точки ----------

    private StrategicPoint captureTarget;
    public StrategicPoint CaptureTarget => captureTarget;
    public bool IsCapturing => captureTarget != null && !IsFlying && IsNear(captureTarget);

    public void Capture(StrategicPoint point)
    {
        if (point == null || IsWaking) return;
        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendCapture(NetId, point);
            return;
        }

        Move(point.transform.position);
        if (Data.canCapturePoints && point.CanBeCapturedBy(PlayerId, out _)) captureTarget = point;
    }

    private bool IsNear(StrategicPoint point)
    {
        foreach (RTSUnit m in members)
        {
            if (m != null && point.IsInCaptureZone(m.transform.position)) return true;
        }
        return false;
    }

    private void UpdateCapture()
    {
        if (captureTarget == null) return;

        if (!captureTarget.CanBeCapturedBy(PlayerId, out _))
        {
            captureTarget = null; // уже захвачена нами или на ней стоит вражеский пост
            return;
        }

        if (IsCapturing) captureTarget.ReportCapture(PlayerId);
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
        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendToggleCombatMode(NetId);
            return;
        }
        Mode = Mode == CombatMode.Ranged ? CombatMode.Melee : CombatMode.Ranged;
        repathTimer = 0f;
        Debug.Log($"{name}: режим боя — {(Mode == CombatMode.Melee ? "ближний" : "дальний")}.");
    }

    // Приказ атаки в режиме ближнего боя → бежим вплотную и бьём, по дороге не стреляем (как в DoW).
    // В дальнем режиме по приказу стреляем с дистанции; в мили — только если враг сам подошёл вплотную.
    public bool IsCharging => HasMelee && (Mode == CombatMode.Melee || IsTiedUp || IsInPulse) &&
                              (FocusTarget != null || targetSquad != null || targetBuilding != null);

    // ---------- Solar Pulse ----------

    private float pulseReadyTime;
    private bool suppressed;

    public SkillData PulseSkill => Data.skills != null ? Data.skills.Find(s => s != null && s.type == SkillType.SolarPulse) : null;
    public float PulseCooldownLeft => Mathf.Max(0f, pulseReadyTime - Time.time);
    public bool IsCasting => members.Exists(m => m != null && m.IsCasting);

    public float PulseRadius => PulseSkill == null ? 0f
        : PulseSkill.rangeBySight * (FogOfWarManager.Instance != null ? FogOfWarManager.Instance.GetUnitSight(Data) : 32f);

    // Отряд стоит в чужом круге: стрелять нельзя, по приказу атаки идёт врукопашную.
    public bool IsInPulse => members.Count > 0 && SolarPulseZone.Blocks(PlayerId, Center);

    // Накрыло волной: стоит и сам ничего не начинает, пока игрок не даст приказ или круг не исчезнет.
    public bool IsSuppressed => suppressed && IsInPulse;

    public bool CanPulse(out string reason)
    {
        reason = "";
        if (PulseSkill == null) reason = "отряд не умеет Solar Pulse";
        else if (IsWaking) reason = "отряд пробуждается";
        else if (IsFlying) reason = "отряд в полёте";
        else if (IsCasting) reason = "уже применяется";
        else if (PulseCooldownLeft > 0f) reason = $"перезарядка {Mathf.CeilToInt(PulseCooldownLeft)} с";
        else if (PulseSkill.energyCost > 0 && BattleManager.Instance != null)
            BattleManager.Instance.CanAfford(PlayerId, PulseSkill.Price, out reason);
        return reason == "";
    }

    public bool OrderPulse()
    {
        if (members.Count == 0 || !CanPulse(out string reason)) return false;

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendPulse(NetId);
            return true;
        }

        Stop();
        members[0].BeginCast(PulseSkill, ReleasePulse);
        return true;
    }

    private void ReleasePulse()
    {
        SkillData pulse = PulseSkill;
        if (pulse.energyCost > 0 && BattleManager.Instance != null && !BattleManager.Instance.TrySpend(PlayerId, pulse.Price)) return;

        RTSUnit caster = members[0];
        Vector3 staffPos = caster.GetBonePosition(pulse.effectBone);
        if (SolarPulseZone.Spawn(pulse, PlayerId, caster.transform.position, staffPos, PulseRadius) == null) return;
        pulseReadyTime = Time.time + pulse.cooldown;
        RTSAudioManager.PlaySolarPulse(caster.transform.position);
        RTSBattleNetSync.Instance?.BroadcastSolarPulseFX(PlayerId, caster.transform.position, staffPos, PulseRadius, pulse);
    }

    // Вызывает SolarPulseZone, когда волна дошла до отряда. Строителей не трогает: они не воюют.
    public void SuppressByPulse()
    {
        if (!CanFight || IsWaking) return;

        Stop();
        suppressed = true;
    }

    // Любой приказ игрока: отряд снова слушается, а начатое применение скилла прерывается.
    private void OnNewOrder()
    {
        suppressed = false;
        foreach (RTSUnit m in members) if (m != null) m.CancelCast();
    }

    // ---------- связывание боем ----------

    private Squad tiedBy;
    private float tiedUntil;

    // Отряд связан ближним боем (Assault Marines): никто в нём не может стрелять.
    // Кто умеет драться — отбивается, остальным остаётся терпеть или уходить.
    public bool IsTiedUp => tiedBy != null && Time.time < tiedUntil;

    // Вызывает каждый кадр боец-«связыватель», пока бьёт кого-то из этого отряда.
    public void TieUp(Squad by)
    {
        tiedBy = by;
        tiedUntil = Time.time + 0.6f;
    }

    // Связанный отряд бросает стрельбу и всем составом бьётся с теми, кто его связал. Приказ уйти — слушается.
    private void UpdateTieUp()
    {
        if (!IsTiedUp || !HasMelee || IsFlying || IsSuppressed || IsCasting || targetSquad == tiedBy) return;

        bool hasTarget = focusTarget != null || targetSquad != null || targetBuilding != null;
        if (hasTarget && Mode == CombatMode.Melee) return;
        if (!hasTarget && members.Exists(m => m != null && m.IsMoving)) return;

        focusTarget = null;
        targetBuilding = null;
        targetSquad = tiedBy;
        repathTimer = 0f;
    }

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
        if (isRemoteControlled || RTSBattleNetSync.IsClient) return;

        UpdateJump();
        UpdateTieUp();
        UpdateAttackMovement();
        UpdateCapture();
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

        if (BattleManager.Instance == null)
        {
            reason = "нет BattleManager";
            return false;
        }

        if (!BattleManager.Instance.CanAfford(PlayerId, Data.ReinforcePrice, out reason)) return false;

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

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendReinforce(NetId);
            return true;
        }

        BattleManager.Instance.TrySpend(PlayerId, Data.ReinforcePrice);
        if (reinforceQueue == 0) reinforceTimer = 0f;
        reinforceQueue++;
        return true;
    }

    private void UpdateReinforce()
    {
        // Пополнение ждёт, пока отряд в полёте или пробуждается.
        if (reinforceQueue == 0 || members.Count == 0 || IsFlying || IsWaking)
        {
            return;
        }

        reinforceTimer += Time.deltaTime * BattleManager.WorkSpeed(PlayerId);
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
