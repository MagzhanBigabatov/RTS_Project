using UnityEngine;
using UnityEngine.InputSystem;

public enum SkillType
{
    None,
    Jump, // прыжок на ранцах: отряд перелетает в выбранную точку
    SolarPulse, // волна вокруг отряда: враги в круге не могут стрелять
}

[CreateAssetMenu(menuName = "RTS/Skill", fileName = "NewSkill")]
public class SkillData : ScriptableObject
{
    public string skillName = "Skill";
    [TextArea] public string description;
    public SkillType type = SkillType.None;
    public Sprite icon;
    public Key hotkey = Key.Q;
    [Min(0)] public float cooldown = 10f;
    [Min(0)] public int energyCost = 0;

    [Tooltip("Радиус скилла = обзор отряда в тумане войны × это число.")]
    [Min(0.1f)] public float rangeBySight = 1.5f;

    [Header("Прыжок (type = Jump)")]
    [Tooltip("Высота полёта, м. Над высокими зданиями и скалами отряд поднимается выше сам.")]
    [Min(0f)] public float jumpHeight = 5f;
    [Tooltip("Скорость полёта, м/с.")]
    [Min(1f)] public float flightSpeed = 14f;
    [Tooltip("На сколько % меньше урона получает боец в полёте.")]
    [Range(0f, 100f)] public float flightDamageReduction = 50f;

    [Header("Solar Pulse (type = SolarPulse)")]
    [Tooltip("Сколько секунд держится круг, в котором враги не могут стрелять.")]
    [Min(0f)] public float effectDuration = 30f;
    [Tooltip("Через сколько секунд после нажатия выходит волна (момент в анимации, когда посох поднят).")]
    [Min(0f)] public float castTime = 1.5f;
    [Tooltip("Длина всей анимации (состояние «SolarPulse» в Animator).")]
    [Min(0f)] public float castLength = 3.4f;
    [Tooltip("Кость модели, из которой выходит вспышка (верхушка посоха). Пусто — точка выстрела.")]
    public string effectBone = "";
    [Tooltip("Префаб с компонентом SolarPulseZone.")]
    public GameObject effectPrefab;

    public ResourceCost Price => new ResourceCost(0, energyCost);
}
