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

    private NavMeshAgent agent;

    // Стрельба.
    private float cooldownTimer;
    private bool hasFiringParam;
    private Health fireTarget;
    private float lastShotTime = -999f;

    // Ближний бой — своя цель и свой таймер, не пересекаются со стрельбой.
    private bool hasMeleeParam;
    private Health meleeTarget;
    private float meleeCooldown;
    private float lastHitTime = -999f;

    public Squad Squad { get; private set; }
    public Health Health { get; private set; }
    public int PlayerId => Squad != null ? Squad.PlayerId : -1;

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
            }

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
        if (!agent.enabled || !agent.isOnNavMesh ||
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
        UpdateStuck();
        bool inMelee = UpdateMelee();
        UpdateShooting(inMelee);
        UpdateAnimation();
    }

    private bool FiresByAnimation => Squad != null && Squad.Data.fireByAnimation && hasFiringParam;

    // Удары по событию OnMelee в анимации, если в Animator есть IsMelee. Иначе — по melee.cooldown.
    private bool MeleeByAnimation => hasMeleeParam;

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

        // В ближнем бою и во время рывка к цели не стреляем.
        if (inMelee || Squad.IsCharging)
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

        animator.SetFloat(SpeedHash, speed);
    }
}
