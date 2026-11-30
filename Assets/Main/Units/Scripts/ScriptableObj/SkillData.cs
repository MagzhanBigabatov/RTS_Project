using UnityEngine;
using UnityEngine.InputSystem;

// Заготовка скилла: данные есть, эффекты сделаем позже.
[CreateAssetMenu(menuName = "RTS/Skill", fileName = "NewSkill")]
public class SkillData : ScriptableObject
{
    public string skillName = "Skill";
    [TextArea] public string description;
    public Key hotkey = Key.Q;
    [Min(0)] public float cooldown = 10f;
    [Min(0)] public int energyCost = 0;
}
