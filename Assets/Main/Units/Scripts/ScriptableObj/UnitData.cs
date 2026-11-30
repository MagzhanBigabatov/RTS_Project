using System.Collections.Generic;
using UnityEngine;

// Всё про отряд: модель бойца, ХП, скорость, оружие, броня, размер отряда, цены, иконка для HUD.
[CreateAssetMenu(menuName = "RTS/Unit", fileName = "NewUnit")]
public class UnitData : ScriptableObject
{
    [Header("Основное")]
    public string unitName = "Unit";
    public UnitType unitType = UnitType.Infantry;
    public ArmorType armorType = ArmorType.Light;

    [Header("UI")]
    public Sprite icon;
    [TextArea(1, 3)] public string description;

    [Tooltip("Префаб ОДНОГО бойца (с RTSUnit и NavMeshAgent).")]
    public GameObject memberPrefab;

    [Header("Характеристики бойца")]
    [Min(1)] public float maxHealth = 100f;
    [Min(0.1f)] public float moveSpeed = 3f;
    public Weapon weapon = new();

    [Tooltip("Урон только по событию OnShoot в анимации стрельбы (Animator с параметром IsFiring). " +
             "Cooldown оружия тогда не используется.")]
    public bool fireByAnimation = false;

    [Header("Отряд")]
    [Min(1)] public int startSquadSize = 1;
    [Min(1)] public int maxSquadSize = 1;
    [Min(0.5f)] public float formationSpacing = 1.6f;

    [Header("Заказ в здании")]
    [Min(0)] public int cost = 0;
    [Min(0.1f)] public float buildTime = 5f;

    [Header("Пополнение (Reinforce)")]
    [Min(0)] public int reinforceCost = 0;
    [Min(0.1f)] public float reinforceTime = 5f;

    [Header("Строительство (для строителей)")]
    public List<BuildingData> buildableBuildings = new();

    [Header("Скиллы")]
    public List<SkillData> skills = new();

    public bool IsBuilder => unitType == UnitType.Builder;
    public bool CanReinforce => maxSquadSize > 1;
}
