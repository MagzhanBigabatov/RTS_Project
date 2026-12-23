using System;
using System.Collections.Generic;
using UnityEngine;

public class Health : MonoBehaviour
{
    public static readonly List<Health> All = new();

    public int PlayerId { get; private set; }
    public ArmorType Armor { get; private set; }
    public float Current { get; private set; }
    public float Max { get; private set; }
    public bool IsDead => Current <= 0f;

    public Squad Squad { get; private set; }
    public Building Building { get; private set; }

    public event Action<Health> Died;

    // Доля получаемого урона: 1 — обычный, 0.5 — вдвое меньше (прыжок Assault Marines).
    public float DamageTakenMultiplier { get; set; } = 1f;

    public void Init(int playerId, ArmorType armor, float maxHealth, Squad squad, Building building)
    {
        PlayerId = playerId;
        Armor = armor;
        Max = maxHealth;
        Current = maxHealth;
        Squad = squad;
        Building = building;
    }

    // Улучшение ХП: новый максимум, текущее ХП меняется в той же пропорции.
    public void SetMax(float newMax)
    {
        if (IsDead || newMax <= 0f) return;
        float ratio = Max > 0f ? Current / Max : 1f;
        Max = newMax;
        Current = Mathf.Clamp(newMax * ratio, 0.01f, newMax);
    }

    public void SetCurrent(float value)
    {
        if (IsDead) return;
        Current = Mathf.Clamp(value, 0.01f, Max);
    }

    public void SetRemoteHealth(float current, float max)
    {
        if (max > 0f) Max = max;
        Current = Mathf.Clamp(current, 0f, Max);
    }

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public bool IsInvulnerable { get; set; }

    public void TakeDamage(float amount)
    {
        if (RTSBattleNetSync.IsClient) return;
        if (IsInvulnerable) return;
        amount *= DamageTakenMultiplier;
        if (IsDead || amount <= 0f)
        {
            return;
        }

        Current = Mathf.Max(0f, Current - amount);

        if (IsDead)
        {
            if (Building != null)
            {
                RTSAudioManager.PlayBuildingExplode(transform.position);
                RTSBattleNetSync.Instance?.BroadcastSfx(3, transform.position);
            }
            else
            {
                RTSAudioManager.PlayUnitDie(transform.position);
                RTSBattleNetSync.Instance?.BroadcastSfx(2, transform.position);
            }

            Died?.Invoke(this);
            Destroy(gameObject);
        }
    }

    public Vector3 ClosestPoint(Vector3 from)
    {
        Collider c = MainCollider;
        return c != null ? c.ClosestPoint(from) : transform.position;
    }

    private Collider cachedCollider;

    // Первый включённый «твёрдый» коллайдер (у зданий старые коллайдеры модели выключены,
    // включён только коллайдер по Footprint).
    public Collider MainCollider
    {
        get
        {
            if (cachedCollider != null && cachedCollider.enabled) return cachedCollider;
            cachedCollider = null;
            foreach (Collider c in GetComponentsInChildren<Collider>())
            {
                if (c.enabled && !c.isTrigger) { cachedCollider = c; break; }
            }
            return cachedCollider;
        }
    }

    public static Health FindNearestEnemy(int playerId, Vector3 from, float range)
    {
        Health best = null;
        float bestDist = range;

        foreach (Health h in All)
        {
            if (h.PlayerId == playerId || h.IsDead || h.IsInvulnerable)
            {
                continue;
            }

            float d = Vector3.Distance(from, h.ClosestPoint(from));
            if (d <= bestDist)
            {
                bestDist = d;
                best = h;
            }
        }

        return best;
    }
}
