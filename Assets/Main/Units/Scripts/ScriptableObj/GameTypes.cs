using System.Collections.Generic;
using UnityEngine;

public enum UnitType
{
    Builder,
    Infantry,
    HeavyInfantry,
    Vehicle,
    HeavyVehicle,
}

public enum ArmorType
{
    Light,
    Heavy,
    Commander,
    Vehicle,
    HeavyVehicle,
    Lord,
    Building,
}

// Основной режим боя отряда: что он делает по ПКМ/[A] на врага.
public enum CombatMode
{
    Ranged, // подходит на дистанцию выстрела и стреляет (NW)
    Melee,  // бежит вплотную и бьёт, по дороге не стреляет (Лорд)
}

public enum BuildingType
{
    ObservationPost,
    EnergyCore,
    Production,
    Defense,
}

[System.Serializable]
public class ArmorPenetration
{
    public ArmorType armor;
    [Range(0, 200)] public float percent = 100f;
}

[System.Serializable]
public class Weapon
{
    [Min(0)] public float damage = 0f;
    [Min(0)] public float range = 15f;
    [Min(0.1f)] public float cooldown = 1.5f;

    public List<ArmorPenetration> penetration = new();

    public bool CanShoot => damage > 0f;

    public float DamageAgainst(ArmorType armor)
    {
        foreach (ArmorPenetration p in penetration)
        {
            if (p.armor == armor)
            {
                return damage * p.percent / 100f;
            }
        }

        return damage;
    }

    
}

[System.Serializable]
// Ближний бой. Итоговый урон = damage × процент пробития по броне цели.
public class Melee
{
    [Min(0)] public float damage = 0f;
    [Tooltip("Дистанция удара: от бойца до края коллайдера цели.")]
    [Min(0)] public float range = 2.5f;
    [Min(0.1f)] public float cooldown = 1.5f;

    public List<ArmorPenetration> penetration = new();

    public bool CanHit => damage > 0f;

    public float DamageAgainst(ArmorType armor)
    {
        foreach (ArmorPenetration p in penetration)
        {
            if (p.armor == armor)
            {
                return damage * p.percent / 100f;
            }
        }

        return damage;
    }

    
}


