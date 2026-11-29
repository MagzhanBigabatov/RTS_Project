using UnityEngine;
using UnityEngine.AI;

// Один боец отряда: движение, анимация, стрельба.
// Данные (ХП, скорость, оружие) приходят из UnitData через Squad.
[RequireComponent(typeof(NavMeshAgent))]
public class RTSUnit : MonoBehaviour
{
    [Header("Selection")]
    [SerializeField] private GameObject selectionIndicator;

    [Header("Animation")]
    [SerializeField] private Animator animator;

    private NavMeshAgent agent;
    private float cooldownTimer;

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
        }

        SetSelected(false);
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
            !NavMesh.SamplePosition(position, out NavMeshHit hit, 3f, agent.areaMask))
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

    private void UpdateShooting()
    {
        if (Squad == null || !Squad.Data.weapon.CanShoot)
        {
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

        // Пока без анимации и снарядов: линия выстрела видна в Scene (Gizmos).
        Debug.DrawLine(transform.position + Vector3.up, target.ClosestPoint(transform.position), Color.green, 0.15f);
        target.TakeDamage(weapon.DamageAgainst(target.Armor));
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

        animator.SetFloat("Speed", speed);
    }
}
