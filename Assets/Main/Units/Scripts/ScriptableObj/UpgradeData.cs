using System.Collections.Generic;
using UnityEngine;

// Улучшение (исследование) в здании: выход на следующий Тир или прибавка к статам отрядов.
// Исследуется один раз на игрока и действует и на уже существующие отряды.
[CreateAssetMenu(menuName = "RTS/Upgrade", fileName = "NewUpgrade")]
public class UpgradeData : ScriptableObject
{
    [Header("Основное")]
    public string upgradeName = "Upgrade";
    public Sprite icon;
    [TextArea(1, 3)] public string description;

    [Header("Цена и время")]
    [Tooltip("Цена в энергии.")]
    [Min(0)] public int cost = 100;
    [Tooltip("Цена в реквизиции.")]
    [Min(0)] public int requisitionCost = 0;
    [Tooltip("Время исследования, если не заданы клипы анимации (ниже).")]
    [Min(0.1f)] public float researchTime = 30f;
    [Tooltip("Клипы анимации здания во время исследования, по порядку (имена в FBX здания). " +
             "Время исследования = их общая длина. После исследования здание остаётся в позе последнего клипа. " +
             "Состояния в Animator создаёт Tools → RTS → Setup Construction Animators.")]
    public List<string> researchClipNames = new();
    [Tooltip("Заполняется автоматически командой Setup Construction Animators.")]
    public List<AnimationClip> researchClips = new();

    [Header("Требования")]
    [Tooltip("Нужный Тир игрока (1 — с начала игры).")]
    [Min(1)] public int requiredTier = 1;
    [Tooltip("Здания, которые должны быть построены у игрока.")]
    public List<BuildingData> requiredBuildings = new();
    [Tooltip("Улучшения, которые нужно исследовать раньше.")]
    public List<UpgradeData> requiredUpgrades = new();

    [Header("Тир")]
    [Tooltip("0 — не меняет Тир. 2 — после исследования игрок выходит в Тир 2, и т.д.")]
    [Min(0)] public int grantsTier = 0;

    [Header("Кому даёт бонус (пусто — никому)")]
    public List<UnitData> affectedUnits = new();

    [Header("Бонусы")]
    [Tooltip("+% к урону стрельбы. 25 = +25%.")]
    public float rangedDamagePercent = 0f;
    [Tooltip("+% к урону ближнего боя.")]
    public float meleeDamagePercent = 0f;
    [Tooltip("+% к максимальному ХП бойца.")]
    public float healthPercent = 0f;
    [Tooltip("+ к дальности стрельбы (метры).")]
    public float rangeBonus = 0f;
    [Tooltip("+% к скорости движения.")]
    public float speedPercent = 0f;
    [Tooltip("+ к максимальному размеру отряда.")]
    public int maxSquadSizeBonus = 0;

    public ResourceCost Price => new ResourceCost(requisitionCost, cost);

    // Длительность исследования: сумма клипов или researchTime.
    public float ResearchDuration
    {
        get
        {
            float sum = 0f;
            if (researchClips != null)
            {
                foreach (AnimationClip c in researchClips) if (c != null) sum += c.length;
            }
            return sum > 0.1f ? sum : researchTime;
        }
    }

    public bool Affects(UnitData unit) => unit != null && affectedUnits != null && affectedUnits.Contains(unit);
}
