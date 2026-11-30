using System.Collections.Generic;
using UnityEngine;

// Всё про здание: модель, ХП, тип, цена, время стройки, доход энергии, оружие, иконка для HUD.
[CreateAssetMenu(menuName = "RTS/Building", fileName = "NewBuilding")]
public class BuildingData : ScriptableObject
{
    [Header("Основное")]
    public string buildingName = "Building";
    public BuildingType buildingType = BuildingType.Production;
    public GameObject prefab;

    [Header("UI")]
    public Sprite icon;
    [TextArea(1, 3)] public string description;

    [Header("Характеристики")]
    [Min(1)] public float maxHealth = 1000f;
    public ArmorType armorType = ArmorType.Building;
    [Tooltip("Урон > 0 — здание само стреляет по врагам (оборонительное).")]
    public Weapon weapon = new();

    [Header("Стройка")]
    [Min(0)] public int cost = 100;
    [Min(0.1f)] public float buildTime = 20f;
    [Tooltip("Размер на земле (X, Z) в метрах.")]
    public Vector2 footprint = new Vector2(4f, 4f);

    [Header("Экономика")]
    [Tooltip("Энергия в минуту: +10 = +1 каждые 6 секунд.")]
    public int energyIncome = 0;

    [Header("Производство")]
    [Min(1)] public int maxQueue = 5;
    public List<UnitData> producibleUnits = new();

    [Header("Скиллы")]
    public List<SkillData> skills = new();
}
