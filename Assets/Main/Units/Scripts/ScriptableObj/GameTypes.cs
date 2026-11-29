using System.Collections.Generic;
using UnityEngine;

// Общие типы для юнитов и зданий (из RTS_logic.txt).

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

public enum BuildingType
{
    ObservationPost,
    EnergyCore,
    Production,
    Defense,
}

// Процент урона оружия по конкретному типу брони.
[System.Serializable]
public class ArmorPenetration
{
    public ArmorType armor;
    [Range(0, 200)] public float percent = 100f;
}

// Оружие отряда или здания.
// Итоговый урон = damage × процент пробития по броне цели.
[System.Serializable]
public class Weapon
{
    [Min(0)] public float damage = 0f;
    [Min(0)] public float range = 15f;
    [Min(0.1f)] public float cooldown = 1.5f;

    // Если типа брони нет в списке — урон 100%.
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
