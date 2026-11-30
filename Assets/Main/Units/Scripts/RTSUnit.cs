using UnityEngine;
using UnityEngine.AI;

// Один боец отряда: движение, анимация, стрельба и FX выстрела.
// Данные (ХП, скорость, оружие) приходят из UnitData через Squad.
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

    private NavMeshAgent agent;
    private float cooldownTimer;

    // Стрельба по анимации: текущая цель и защита от двойного выстрела при смене состояния.
    private bool hasFiringParam;
    private Health fireTarget;
    private float lastShotTime = -999f;

    public Squad Squad { get; private set; }
    public Health Health { get; private set; }
    public int PlayerId => Squad != null ? Squad.PlayerId : -1;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = true;

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (animator != null)
        {
            animator.applyRootMotion = false;

            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.nameHash == IsFiringHash && p.type == AnimatorControllerParameterType.Bool)
                {
                    hasFiringParam = true;
                }
            }

            // События анимации приходят на объект с Animator — передаём их сюда.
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
        agent.speed = data.moveSpeed;
        agent.stoppingDistance = 0.1f;

        Health = GetComponent<Health>();
        if (Health == null)
        {
            Health = gameObject.AddComponent<Health>();
        }

        Health.Init(squad.PlayerId, data.armorType, data.maxHealth, squad, null);

        // Небольшой разброс, чтобы бойцы не стреляли одновременно.
        cooldownTimer = Random.Range(0f, data.weapon.cooldown);
    }

    public void SetSelected(bool selected)
    {
        if (selectionIndicator != null)
        {
            selectionIndicator.SetActive(selected);
        }
    }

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
        UpdateShooting();
        UpdateAnimation();
    }

    private bool FiresByAnimation => Squad != null && Squad.Data.fireByAnimation && hasFiringParam;

    private void UpdateShooting()
    {
        if (Squad == null || !Squad.Data.weapon.CanShoot)
        {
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
        target.TakeDamage(weapon.DamageAgainst(target.Armor));
    }

    // Враг в радиусе → IsFiring = true: Animator играет idle_firing (стоим) или move_firing (идём).
    // Некроны стреляют на ходу без остановки. Урон наносится в OnShoot — в кадре отдачи.
    private void UpdateAnimationFiring()
    {
        fireTarget = Squad.GetTargetFor(this);
        animator.SetBool(IsFiringHash, fireTarget != null);

        // Стоя — поворачиваемся к цели. На ходу корпус смотрит по движению.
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

    // Событие OnShoot из анимации стрельбы.
    public void OnShoot()
    {
        if (!FiresByAnimation || fireTarget == null || fireTarget.IsDead)
        {
            return;
        }

        // При переходе Idle Firing ↔ Move Firing клип начинается заново и событие
        // может прийти раньше времени — второй выстрел за один цикл не считаем.
        float clipLength = animator.GetCurrentAnimatorStateInfo(0).length;
        if (Time.time - lastShotTime < clipLength * 0.8f)
        {
            return;
        }

        Weapon weapon = Squad.Data.weapon;
        Vector3 from = transform.position;
        if (Vector3.Distance(from, fireTarget.ClosestPoint(from)) > weapon.range)
        {
            return;
        }

        lastShotTime = Time.time;
        SpawnShotFX(fireTarget);
        fireTarget.TakeDamage(weapon.DamageAgainst(fireTarget.Armor));
    }

    private void SpawnShotFX(Health target)
    {
        Vector3 hitPoint = target.ClosestPoint(transform.position);
        // Приподнимаем точку попадания до центра корпуса цели
        Collider col = target.GetComponentInChildren<Collider>();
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

    private void UpdateAnimation()
    {
        if (animator == null || !agent.enabled || !agent.isOnNavMesh)
        {
            return;
        }

        float speed = 0f;

        if (!agent.isStopped && (agent.hasPath || agent.pathPending))
        {
            float v = agent.pathPending
                ? agent.speed
                : Mathf.Max(agent.velocity.magnitude, agent.desiredVelocity.magnitude);

            speed = Mathf.Clamp01(v / Mathf.Max(agent.speed, 0.01f));
        }

        animator.SetFloat(SpeedHash, speed);
    }
}
