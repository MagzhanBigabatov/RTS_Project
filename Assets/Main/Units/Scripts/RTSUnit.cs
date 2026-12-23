using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class RTSUnit : MonoBehaviour
{
    [Header("Selection")]
    [SerializeField] private GameObject selectionIndicator;

    [Header("Animation")]
    [SerializeField] private Animator animator;

    [Header("Shooting FX")]
    [Tooltip("Точка вылета снаряда (если пусто — вычисляется автоматически от ствола).")]
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private Color shotColor = new Color(0.22f, 1f, 0.45f, 1f);
    [SerializeField, Min(5f)] private float projectileSpeed = 55f;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int IsFiringHash = Animator.StringToHash("IsFiring");

    private static readonly int IsMeleeHash = Animator.StringToHash("IsMelee");
    private static readonly int IsBuildingHash = Animator.StringToHash("IsBuilding");
    private static readonly int IsFlyingHash = Animator.StringToHash("IsFlying");
    private static readonly int IsCapturingHash = Animator.StringToHash("IsCapturing");

    private NavMeshAgent agent;

    // Стрельба.
    private float cooldownTimer;
    private bool hasFiringParam;
    private Health fireTarget;
    private float lastShotTime = -999f;

    // Ближний бой — своя цель и свой таймер, не пересекаются со стрельбой.
    private bool hasMeleeParam;
    private bool hasBuildingParam;
    private bool hasCapturingParam;
    private bool hasFlyingParam;
    private Health meleeTarget;
    private float meleeCooldown;
    private float lastHitTime = -999f;

    private bool isRemoteControlled;
    private Vector3 remoteTargetPos;
    private Quaternion remoteTargetRot;
    private bool remoteCasting;
    private float remoteWakeRemaining;
    private bool lastRemoteFiring;
    private bool lastRemoteMelee;
    private bool lastRemoteBuilding;
    private bool lastRemoteCapturing;
    private bool lastRemoteWaking;
    private bool lastRemoteCasting;

    public int NetId { get; private set; }
    public float NetAnimSpeed { get; private set; }
    public Squad Squad { get; private set; }
    public Health Health { get; private set; }
    public int PlayerId => Squad != null ? Squad.PlayerId : -1;

    public void AssignNetId(int id)
    {
        if (id <= 0) return;
        NetId = id;
        RTSBattleNetSync.Instance?.RegisterUnit(this);
    }

    public int GetNetAnimFlags()
    {
        int flags = 0;
        if (fireTarget != null || (hasFiringParam && animator != null && animator.GetBool(IsFiringHash))) flags |= 1;
        if (meleeTarget != null || (hasMeleeParam && animator != null && animator.GetBool(IsMeleeHash))) flags |= 2;
        if (Squad != null && Squad.Builder != null && Squad.Builder.IsWorking) flags |= 4;
        if (Squad != null && Squad.IsCapturing) flags |= 8;
        if (IsFlying) flags |= 16;
        if (IsWaking) flags |= 32;
        if (IsCasting) flags |= 64;
        return flags;
    }

    private void OnDestroy()
    {
        RTSBattleNetSync.Instance?.UnregisterUnit(this);
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = true;

        // Разный приоритет обхода: при встрече лоб в лоб один уступает другому, а не стоят оба.
        agent.avoidancePriority = Random.Range(30, 70);

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (animator != null)
        {
            animator.applyRootMotion = false;

            // Запоминаем, какие параметры есть в Animator этого бойца,
            // чтобы не вызывать SetBool для несуществующих (ошибка «Parameter 'Hash …' does not exist»).
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.type != AnimatorControllerParameterType.Bool) continue;
                if (p.nameHash == IsFiringHash) hasFiringParam = true;
                if (p.nameHash == IsMeleeHash) hasMeleeParam = true;
                if (p.nameHash == IsBuildingHash) hasBuildingParam = true;
                if (p.nameHash == IsCapturingHash) hasCapturingParam = true;
                if (p.nameHash == IsFlyingHash) hasFlyingParam = true;
            }

            hasMeleeEvent = HasClipEvent(animator.runtimeAnimatorController, nameof(OnMelee));

            if (animator.gameObject != gameObject)
            {
                AnimationEventRelay relay = animator.GetComponent<AnimationEventRelay>();
                if (relay == null) relay = animator.gameObject.AddComponent<AnimationEventRelay>();
                relay.Unit = this;
            }
        }

        if (muzzlePoint == null)
        {
            muzzlePoint = FindMuzzleTransform(transform);
        }

        SetSelected(false);
    }

    private static Transform FindMuzzleTransform(Transform root)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("muzzle") || n.Contains("firepoint") || n.Contains("barrel"))
            {
                return t;
            }
        }

        return null;
    }

    public void Init(Squad squad, UnitData data)
    {
        Squad = squad;
        UnitBonuses bonus = squad.Bonuses;
        agent.speed = data.moveSpeed * bonus.SpeedMul;
        agent.stoppingDistance = 0.35f;

        Health = GetComponent<Health>();
        if (Health == null)
        {
            Health = gameObject.AddComponent<Health>();
        }

        Health.Init(squad.PlayerId, data.armorType, data.maxHealth * bonus.HealthMul, squad, null);

        cooldownTimer = Random.Range(0f, data.weapon.cooldown);
        meleeCooldown = Random.Range(0f, data.melee.cooldown);
    }

    public void InitRemote(Squad squad, UnitData data, int netId)
    {
        isRemoteControlled = true;
        Squad = squad;
        UnitBonuses bonus = squad.Bonuses;

        if (agent != null)
        {
            agent.enabled = false;
        }

        Health = GetComponent<Health>();
        if (Health == null)
        {
            Health = gameObject.AddComponent<Health>();
        }

        Health.Init(squad.PlayerId, data.armorType, data.maxHealth * bonus.HealthMul, squad, null);
        remoteTargetPos = transform.position;
        remoteTargetRot = transform.rotation;
        AssignNetId(netId);
    }

    public void ApplyRemoteState(Vector3 pos, float rotY, float hp, float maxHp, float animSpeed, int animFlags, float wakeRem)
    {
        remoteTargetPos = pos;
        remoteTargetRot = Quaternion.Euler(0f, rotY, 0f);
        if (Vector3.Distance(transform.position, pos) > 12f)
        {
            transform.SetPositionAndRotation(pos, remoteTargetRot);
        }

        if (Health != null) Health.SetRemoteHealth(hp, maxHp);

        bool firing = (animFlags & 1) != 0;
        bool melee = (animFlags & 2) != 0;
        bool building = (animFlags & 4) != 0;
        bool capturing = (animFlags & 8) != 0;
        bool flying = (animFlags & 16) != 0;
        bool waking = (animFlags & 32) != 0;
        bool casting = (animFlags & 64) != 0;

        IsFlying = flying;
        IsWaking = waking;
        remoteWakeRemaining = wakeRem;
        remoteCasting = casting;
        if (Health != null) Health.IsInvulnerable = waking;

        if (animator != null)
        {
            animator.SetFloat(SpeedHash, animSpeed);
            if (hasFiringParam && firing != lastRemoteFiring) animator.SetBool(IsFiringHash, firing);
            if (hasMeleeParam && melee != lastRemoteMelee) animator.SetBool(IsMeleeHash, melee);
            if (hasBuildingParam && building != lastRemoteBuilding) animator.SetBool(IsBuildingHash, building);
            if (hasCapturingParam && capturing != lastRemoteCapturing) animator.SetBool(IsCapturingHash, capturing);
            if (hasFlyingParam) animator.SetBool(IsFlyingHash, flying);

            if (waking && !lastRemoteWaking && animator.HasState(0, SpawnStateHash))
            {
                animator.Play(SpawnStateHash, 0, 0f);
            }
            else if (!waking && lastRemoteWaking && animator.HasState(0, IdleStateHash))
            {
                animator.CrossFadeInFixedTime(IdleStateHash, 0.2f);
            }

            if (casting && !lastRemoteCasting && animator.HasState(0, SolarPulseStateHash))
            {
                animator.CrossFadeInFixedTime(SolarPulseStateHash, 0.15f, 0, 0f);
            }
            else if (!casting && lastRemoteCasting && animator.HasState(0, IdleStateHash))
            {
                animator.CrossFadeInFixedTime(IdleStateHash, 0.2f);
            }
        }

        lastRemoteFiring = firing;
        lastRemoteMelee = melee;
        lastRemoteBuilding = building;
        lastRemoteCapturing = capturing;
        lastRemoteWaking = waking;
        lastRemoteCasting = casting;
    }

    // Новые бонусы улучшений: скорость и максимум ХП (текущее ХП растёт в той же пропорции).
    public void ApplyBonuses(UnitBonuses old, UnitBonuses now)
    {
        if (Squad == null) return;
        agent.speed = Squad.Data.moveSpeed * now.SpeedMul;
        if (Health != null && !Mathf.Approximately(old.HealthMul, now.HealthMul))
        {
            Health.SetMax(Squad.Data.maxHealth * now.HealthMul);
        }
    }

    public void SetSelected(bool selected)
    {
        if (selectionIndicator != null)
        {
            selectionIndicator.SetActive(selected);
        }
    }

    public bool IsMoving => agent.enabled && agent.isOnNavMesh && !agent.isStopped &&
                            (agent.pathPending || (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.1f));

    public bool MoveTo(Vector3 position)
    {
        if (IsWaking || !agent.enabled || !agent.isOnNavMesh ||
            !NavMesh.SamplePosition(position, out NavMeshHit hit, 4f, agent.areaMask))
        {
            return false;
        }

        agent.isStopped = false;
        return agent.SetDestination(hit.position);
    }

    public void Stop()
    {
        if (!agent.enabled || !agent.isOnNavMesh || agent.isStopped)
        {
            return;
        }

        agent.isStopped = true;
        agent.ResetPath();
        agent.velocity = Vector3.zero;
    }

    private void Update()
    {
        if (isRemoteControlled)
        {
            float k = Mathf.Clamp01(Time.deltaTime * 16f);
            transform.position = Vector3.Lerp(transform.position, remoteTargetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, remoteTargetRot, k);
            return;
        }

        if (IsWaking)
        {
            UpdateWakeUp();
            return;
        }

        if (IsFlying)
        {
            UpdateFlight();
            return;
        }

        if (IsCasting)
        {
            UpdateCast();
            return;
        }

        UpdateStuck();
        bool inMelee = UpdateMelee();
        UpdateShooting(inMelee);
        UpdateAnimation();
    }

    // ---------- пробуждение после призыва ----------

    private static readonly int SpawnStateHash = Animator.StringToHash("Spawn");
    private static readonly int IdleStateHash = Animator.StringToHash("Idle");

    private float wakeTime;
    private float wakeDuration;
    private bool hasSpawnState;

    public bool IsWaking { get; private set; }
    public float WakeRemaining => isRemoteControlled ? remoteWakeRemaining : (IsWaking ? wakeDuration - wakeTime : 0f);

    // Боец встаёт из-под земли. Пока идёт анимация — неуязвим и не слушается приказов.
    public void WakeUp(float duration)
    {
        if (duration <= 0f) return;

        IsWaking = true;
        wakeTime = 0f;
        wakeDuration = duration;
        Health.IsInvulnerable = true;
        hasSpawnState = animator != null && animator.HasState(0, SpawnStateHash);
        if (hasSpawnState) animator.Play(SpawnStateHash, 0, 0f);
    }

    private void UpdateWakeUp()
    {
        wakeTime += Time.deltaTime;
        if (wakeTime < wakeDuration)
        {
            // Клип растянут ровно на время пробуждения.
            if (hasSpawnState) animator.Play(SpawnStateHash, 0, wakeTime / wakeDuration);
            return;
        }

        IsWaking = false;
        Health.IsInvulnerable = false;
        if (hasSpawnState) animator.CrossFadeInFixedTime(IdleStateHash, 0.25f);
    }

    // ---------- применение скилла (Solar Pulse) ----------

    private static readonly int SolarPulseStateHash = Animator.StringToHash("SolarPulse");

    private SkillData castSkill;
    private System.Action castRelease;
    private float castTimer;
    private bool hasCastState;

    public bool IsCasting => isRemoteControlled ? remoteCasting : castSkill != null;

    // Где сейчас кость модели с таким именем. Нет такой — точка выстрела или точка над головой.
    public Vector3 GetBonePosition(string boneName)
    {
        if (!string.IsNullOrEmpty(boneName))
        {
            foreach (Transform t in GetComponentsInChildren<Transform>())
            {
                if (t.name == boneName) return t.position;
            }
        }
        return muzzlePoint != null ? muzzlePoint.position : transform.position + Vector3.up * 3f;
    }

    // Боец стоит и играет анимацию, в нужный её момент вызывается release.
    public void BeginCast(SkillData skill, System.Action release)
    {
        Stop();
        fireTarget = null;
        meleeTarget = null;
        SetFiring(false);
        SetMelee(false);
        if (animator != null) animator.SetFloat(SpeedHash, 0f);

        castSkill = skill;
        castRelease = release;
        castTimer = 0f;
        hasCastState = animator != null && animator.HasState(0, SolarPulseStateHash);
        if (hasCastState) animator.CrossFadeInFixedTime(SolarPulseStateHash, 0.15f, 0, 0f);
    }

    private void UpdateCast()
    {
        castTimer += Time.deltaTime;
        if (castRelease != null && castTimer >= castSkill.castTime)
        {
            System.Action release = castRelease;
            castRelease = null;
            release();
        }

        if (castSkill != null && castTimer >= castSkill.castLength) castSkill = null;
    }

    // Новый приказ прерывает анимацию. Если волна ещё не вышла — скилл не потрачен.
    public void CancelCast()
    {
        if (!IsCasting) return;

        castSkill = null;
        castRelease = null;
        if (hasCastState) animator.CrossFadeInFixedTime(IdleStateHash, 0.2f);
    }

    // ---------- прыжок ----------

    private const float TakeoffTime = 0.65f; // присед перед взлётом (клип fly_launch)
    private const float LandingTime = 0.6f;  // присед после касания (клип fly_land)
    private const float ClimbTime = 0.8f;    // подъём и спуск

    private Vector3 flyFrom;
    private Vector3 flyTo;
    private float flyTime;
    private float flyDuration;
    private float flyHeight;

    public bool IsFlying { get; private set; }

    // Перелёт в точку. destination — уже проверенная точка на NavMesh.
    // На время полёта агент выключен: боец летит над стенами, не стреляет и не дерётся.
    public void JumpTo(Vector3 destination, SkillData jump)
    {
        if (IsFlying) return;

        Stop();
        agent.enabled = false;
        fireTarget = null;
        meleeTarget = null;
        SetFiring(false);
        SetMelee(false);
        if (animator != null) animator.SetFloat(SpeedHash, 0f);
        if (hasBuildingParam) animator.SetBool(IsBuildingHash, false);
        if (hasCapturingParam) animator.SetBool(IsCapturingHash, false);
        if (hasFlyingParam) animator.SetBool(IsFlyingHash, true);

        IsFlying = true;
        flyTime = 0f;
        flyFrom = transform.position;
        flyTo = destination + Vector3.up * agent.baseOffset;
        Vector3 flat = flyTo - flyFrom;
        flat.y = 0f;
        flyDuration = Mathf.Max(ClimbTime * 2f, flat.magnitude / jump.flightSpeed);
        flyHeight = FindFlightHeight(jump.jumpHeight);
        Health.DamageTakenMultiplier = 1f - jump.flightDamageReduction / 100f;
    }

    // 0 на земле, 1 на полной высоте.
    private float HeightShare(float t) =>
        Mathf.SmoothStep(0f, 1f, Mathf.Min(t, flyDuration - t) / ClimbTime);

    // Точка над линией «откуда → куда». Разгон и торможение плавные: сначала набираем высоту, потом летим вперёд.
    private Vector3 FlatPosition(float t) =>
        Vector3.Lerp(flyFrom, flyTo, Mathf.SmoothStep(0f, 1f, t / flyDuration));

    // Если по пути высокое здание или скала — вся дуга поднимается так, чтобы пройти над ними.
    private float FindFlightHeight(float height)
    {
        const int samples = 64;
        for (int i = 1; i < samples; i++)
        {
            float t = flyDuration * i / samples;
            float share = HeightShare(t);
            if (share < 0.3f) continue;

            Vector3 p = FlatPosition(t);
            if (Physics.Raycast(p + Vector3.up * 100f, Vector3.down, out RaycastHit hit, 200f) &&
                hit.collider.GetComponentInParent<RTSUnit>() == null)
            {
                height = Mathf.Max(height, (hit.point.y + 2f - p.y) / share);
            }
        }
        return height;
    }

    private void UpdateFlight()
    {
        flyTime += Time.deltaTime;

        Vector3 dir = flyTo - flyFrom;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.LookRotation(dir), 540f * Time.deltaTime);
        }

        float t = Mathf.Clamp(flyTime - TakeoffTime, 0f, flyDuration);
        transform.position = FlatPosition(t) + Vector3.up * (flyHeight * HeightShare(t));
        if (t < flyDuration) return;

        // Коснулись земли.
        Health.DamageTakenMultiplier = 1f;
        if (hasFlyingParam) animator.SetBool(IsFlyingHash, false);
        if (flyTime < TakeoffTime + flyDuration + LandingTime) return;

        IsFlying = false;
        agent.enabled = true;
        agent.Warp(flyTo - Vector3.up * agent.baseOffset);
        Stop();
    }

    private bool FiresByAnimation => Squad != null && Squad.Data.fireByAnimation && hasFiringParam;

    // Удары по событию OnMelee в анимации, если оно есть в клипах этого бойца. Иначе — по melee.cooldown.
    private bool MeleeByAnimation => hasMeleeParam && hasMeleeEvent;

    private bool hasMeleeEvent;

    private static bool HasClipEvent(RuntimeAnimatorController controller, string eventName)
    {
        if (controller == null) return false;

        foreach (AnimationClip clip in controller.animationClips)
        {
            foreach (AnimationEvent e in clip.events)
            {
                if (e.functionName == eventName) return true;
            }
        }

        return false;
    }

    private void SetFiring(bool value)
    {
        if (hasFiringParam) animator.SetBool(IsFiringHash, value);
    }

    private void SetMelee(bool value)
    {
        if (hasMeleeParam) animator.SetBool(IsMeleeHash, value);
    }

    private void UpdateShooting(bool inMelee)
    {
        if (Squad == null || !Squad.Data.weapon.CanShoot)
        {
            return;
        }

        // В ближнем бою, во время рывка к цели, пока отряд связан боем и в круге Solar Pulse — не стреляем.
        if (inMelee || Squad.IsCharging || Squad.IsTiedUp || SolarPulseZone.Blocks(PlayerId, transform.position))
        {
            fireTarget = null;
            SetFiring(false);
            return;
        }

        if (FiresByAnimation)
        {
            UpdateAnimationFiring();
            return;
        }

        cooldownTimer -= Time.deltaTime;
        if (cooldownTimer > 0f)
        {
            return;
        }

        Health target = Squad.GetTargetFor(this);
        if (target == null)
        {
            return;
        }

        Weapon weapon = Squad.Data.weapon;
        cooldownTimer = weapon.cooldown;

        Vector3 look = target.transform.position - transform.position;
        look.y = 0f;
        if (look.sqrMagnitude > 0.01f && (agent.isStopped || !agent.hasPath))
        {
            transform.rotation = Quaternion.LookRotation(look);
        }

        SpawnShotFX(target);
        target.TakeDamage(weapon.DamageAgainst(target.Armor) * Squad.Bonuses.RangedMul);
    }

    private void UpdateAnimationFiring()
    {
        fireTarget = Squad.GetTargetFor(this);
        SetFiring(fireTarget != null);

        if (fireTarget != null && (agent.isStopped || !agent.hasPath))
        {
            Vector3 look = fireTarget.transform.position - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, Quaternion.LookRotation(look), 360f * Time.deltaTime);
            }
        }
    }

    public void OnShoot()
    {
        if (!FiresByAnimation || fireTarget == null || fireTarget.IsDead)
        {
            return;
        }

        float clipLength = animator.GetCurrentAnimatorStateInfo(0).length;
        if (Time.time - lastShotTime < clipLength * 0.8f)
        {
            return;
        }

        Weapon weapon = Squad.Data.weapon;
        Vector3 from = transform.position;
        if (Vector3.Distance(from, fireTarget.ClosestPoint(from)) > Squad.WeaponRange)
        {
            return;
        }

        lastShotTime = Time.time;
        SpawnShotFX(fireTarget);
        fireTarget.TakeDamage(weapon.DamageAgainst(fireTarget.Armor) * Squad.Bonuses.RangedMul);
    }



    // ---------- ближний бой ----------

    // Возвращает true, если боец сейчас дерётся в ближнем бою.
    private bool UpdateMelee()
    {
        if (Squad == null || !Squad.HasMelee)
        {
            meleeTarget = null;
            SetMelee(false);
            return false;
        }

        meleeTarget = Squad.GetMeleeTargetFor(this);
        bool inMelee = meleeTarget != null;
        SetMelee(inMelee);

        if (!inMelee)
        {
            return false;
        }

        if (Squad.Data.tiesUpInMelee && meleeTarget.Squad != null) meleeTarget.Squad.TieUp(Squad);

        // Лицом к цели.
        Vector3 look = meleeTarget.transform.position - transform.position;
        look.y = 0f;
        if (look.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.LookRotation(look), 540f * Time.deltaTime);
        }

        // Без анимации удара — бьём по таймеру.
        if (!MeleeByAnimation)
        {
            meleeCooldown -= Time.deltaTime;
            if (meleeCooldown <= 0f)
            {
                meleeCooldown = Squad.Data.melee.cooldown;
                DealMeleeDamage();
            }
        }

        return true;
    }

    // Событие OnMelee из анимации удара (в melee_attack_1 их два — два удара за цикл).
    public void OnMelee()
    {
        if (!MeleeByAnimation)
        {
            return;
        }

        // Защита от двойного срабатывания одного и того же удара при смене состояний.
        if (Time.time - lastHitTime < 0.25f)
        {
            return;
        }

        DealMeleeDamage();
    }

    private void DealMeleeDamage()
    {
        if (meleeTarget == null || meleeTarget.IsDead)
        {
            return;
        }

        Melee melee = Squad.Data.melee;
        Vector3 from = transform.position;

        // Небольшой запас: за время замаха цель могла чуть отойти.
        if (Vector3.Distance(from, meleeTarget.ClosestPoint(from)) > melee.range + 0.5f)
        {
            return;
        }

        lastHitTime = Time.time;
        meleeTarget.TakeDamage(melee.DamageAgainst(meleeTarget.Armor) * Squad.Bonuses.MeleeMul);
    }

    private void SpawnShotFX(Health target)
    {
        Vector3 hitPoint = target.ClosestPoint(transform.position);
        Collider col = target.MainCollider;
        if (col != null)
        {
            hitPoint.y = Mathf.Clamp(col.bounds.center.y, target.transform.position.y + 0.5f, col.bounds.max.y - 0.1f);
        }
        else
        {
            hitPoint += Vector3.up * 0.9f;
        }

        Vector3 origin = GetMuzzlePosition(hitPoint);
        GaussProjectileFX.SpawnShot(origin, hitPoint, shotColor, projectileSpeed);
        bool heavy = Squad != null && Squad.Data != null && Squad.Data.unitType == UnitType.HeavyInfantry;
        RTSAudioManager.PlayGaussShot(origin, heavy);
        RTSBattleNetSync.Instance?.BroadcastShotFX(origin, hitPoint, shotColor, projectileSpeed, 1.55f, 0.36f, heavy);
    }

    private Vector3 GetMuzzlePosition(Vector3 targetPoint)
    {
        if (muzzlePoint != null)
        {
            return muzzlePoint.position;
        }

        Vector3 dir = targetPoint - transform.position;
        dir.y = 0f;
        Vector3 forward = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        return transform.position + Vector3.up * 1.15f + forward * 0.72f + right * 0.14f;
    }

    // ---------- застревание ----------

    private float stuckTimer;
    private int stuckCount;

    // Юнит хочет идти, но почти не двигается (упёрся в другого) → пробуем обойти,
    // а если он уже рядом со своей точкой или не может пройти несколько раз подряд — считаем, что пришёл.
    private void UpdateStuck()
    {
        if (!agent.enabled || !agent.isOnNavMesh || agent.isStopped || agent.pathPending || !agent.hasPath ||
            agent.remainingDistance <= agent.stoppingDistance + 0.05f)
        {
            stuckTimer = 0f;
            return;
        }

        float slow = agent.speed * 0.15f;
        if (agent.velocity.sqrMagnitude > slow * slow)
        {
            stuckTimer = 0f;
            stuckCount = 0;
            return;
        }

        stuckTimer += Time.deltaTime;
        if (stuckTimer < 0.6f)
        {
            return;
        }

        stuckTimer = 0f;
        stuckCount++;

        if (agent.remainingDistance < 2.5f || stuckCount >= 3)
        {
            stuckCount = 0;
            Stop();
            return;
        }

        Vector2 r = Random.insideUnitCircle * 1.2f;
        MoveTo(agent.destination + new Vector3(r.x, 0f, r.y));
    }

    private void UpdateAnimation()
    {
        if (animator == null || !agent.enabled || !agent.isOnNavMesh)
        {
            return;
        }

        float speed = 0f;

        if (!agent.isStopped && (agent.hasPath || agent.pathPending))
        {
            // Только реальная скорость: застрявший юнит не должен «бежать на месте».
            float v = agent.pathPending
                ? agent.speed * 0.5f
                : agent.velocity.magnitude;

            speed = Mathf.Clamp01(v / Mathf.Max(agent.speed, 0.01f));
        }

        NetAnimSpeed = speed;
        animator.SetFloat(SpeedHash, speed);

        // Анимации работы (если они есть в Animator): строит здание, захватывает точку.
        if (hasBuildingParam) animator.SetBool(IsBuildingHash, Squad != null && Squad.Builder != null && Squad.Builder.IsWorking);
        if (hasCapturingParam) animator.SetBool(IsCapturingHash, Squad != null && Squad.IsCapturing);
    }
}
