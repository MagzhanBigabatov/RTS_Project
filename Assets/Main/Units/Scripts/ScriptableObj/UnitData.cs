using System.Collections.Generic;
using UnityEngine;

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

    public Melee melee = new();

    [Tooltip("Урон только по событию OnShoot в анимации стрельбы (Animator с параметром IsFiring). " +
             "Cooldown оружия тогда не используется.")]
    public bool fireByAnimation = false;

    [Tooltip("Что отряд делает по ПКМ/[A] на врага: Ranged — стреляет с дистанции, Melee — бежит в рукопашную. " +
             "Если у отряда есть и стрельба, и мили, режим можно переключать кнопкой [F]. " +
             "Ближний бой в любом режиме — если враг сам подошёл вплотную.")]
    public CombatMode defaultCombatMode = CombatMode.Ranged;

    [Header("Отряд")]
    [Min(1)] public int startSquadSize = 1;
    [Min(1)] public int maxSquadSize = 1;
    [Min(0.5f)] public float formationSpacing = 1.6f;

    [Header("Требования для заказа")]
    [Tooltip("Нужный Тир игрока (1 — с начала игры).")]
    [Min(1)] public int requiredTier = 1;
    [Tooltip("Здания, которые должны быть построены у игрока (например, SummoningCore).")]
    public List<BuildingData> requiredBuildings = new();

    [Header("Заказ в здании")]
    [Tooltip("Цена в энергии.")]
    [Min(0)] public int cost = 0;
    [Tooltip("Цена в реквизиции.")]
    [Min(0)] public int requisitionCost = 0;
    [Min(0.1f)] public float buildTime = 5f;

    [Header("Пополнение (Reinforce)")]
    [Tooltip("Цена бойца в энергии.")]
    [Min(0)] public int reinforceCost = 0;
    [Tooltip("Цена бойца в реквизиции.")]
    [Min(0)] public int reinforceRequisition = 0;
    [Min(0.1f)] public float reinforceTime = 5f;

    [Header("Призыв на карту (Flayed Ones)")]
    [Tooltip("Готовый отряд не выходит из здания, а ждёт иконкой над панелью. Игрок ставит его в любую видимую точку карты.")]
    public bool deployAnywhere = false;
    [Tooltip("Сколько секунд отряд пробуждается после призыва (состояние «Spawn» в Animator). " +
             "Всё это время он неуязвим и не слушается приказов.")]
    [Min(0f)] public float wakeUpTime = 0f;

    [Header("Ближний бой: связывание")]
    [Tooltip("Пока боец этого отряда бьёт врага вплотную, весь вражеский отряд не может стрелять (Assault Marines).")]
    public bool tiesUpInMelee = false;

    [Header("Стратегические точки")]
    [Tooltip("Может захватывать стратегические точки. У Некронов — только Scarabs, у Космодесанта — все, кроме Servitor.")]
    public bool canCapturePoints = false;

    [Header("Строительство (для строителей)")]
    public List<BuildingData> buildableBuildings = new();

    [Header("Скиллы")]
    public List<SkillData> skills = new();

    public ResourceCost Price => new ResourceCost(requisitionCost, cost);
    public ResourceCost ReinforcePrice => new ResourceCost(reinforceRequisition, reinforceCost);
    public bool IsBuilder => unitType == UnitType.Builder;
    public bool CanReinforce => maxSquadSize > 1;
}
