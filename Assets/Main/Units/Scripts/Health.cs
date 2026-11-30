using System;
using System.Collections.Generic;
using UnityEngine;

// ХП бойца или здания. Всё, по чему можно стрелять, имеет Health.
public class Health : MonoBehaviour
{
    // Все живые цели на карте — для поиска ближайшего врага.
    public static readonly List<Health> All = new();

    public int PlayerId { get; private set; }
    public ArmorType Armor { get; private set; }
    public float Current { get; private set; }
    public float Max { get; private set; }
    public bool IsDead => Current <= 0f;

    // Кому принадлежит: отряду или зданию (одно из двух).
    public Squad Squad { get; private set; }
    public Building Building { get; private set; }

    public event Action<Health> Died;

    public void Init(int playerId, ArmorType armor, float maxHealth, Squad squad, Building building)
    {
        PlayerId = playerId;
        Armor = armor;
        Max = maxHealth;
        Current = maxHealth;
        Squad = squad;
        Building = building;
    }

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f)
        {
            return;
        }

        Current = Mathf.Max(0f, Current - amount);

        if (IsDead)
        {
            if (Building != null) RTSAudioManager.PlayBuildingExplode(transform.position);
            else RTSAudioManager.PlayUnitDie(transform.position);

            Died?.Invoke(this);
            Destroy(gameObject);
        }
    }

    // Точка, до которой меряем дистанцию выстрела (край здания, а не центр).
    public Vector3 ClosestPoint(Vector3 from)
    {
        Collider c = GetComponentInChildren<Collider>();
        return c != null && c.enabled ? c.ClosestPoint(from) : transform.position;
    }

    // Ближайший враг в радиусе от точки.
    public static Health FindNearestEnemy(int playerId, Vector3 from, float range)
    {
        Health best = null;
        float bestDist = range;

        foreach (Health h in All)
        {
            if (h.PlayerId == playerId || h.IsDead)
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
