using UnityEngine;

[CreateAssetMenu(menuName = "RTS/Faction", fileName = "NewFaction")]
public class FactionData : ScriptableObject
{
    public string factionName = "Necrons";
    public BuildingData mainBuilding;
    public UnitData startingUnit;

    [Header("Меню выбора расы и HUD")]
    [Tooltip("Название в меню, например «Некроны».")]
    public string displayName = "";
    [Tooltip("Для подписей в HUD: «Пехота Некронов».")]
    public string nameGenitive = "";
    public string tagline = "";

    [Header("Экономика")]
    [Tooltip("Раса использует реквизицию (Космодесант — да, Некроны — нет, только энергия).")]
    public bool usesRequisition = false;
    [Tooltip("Реквизиция в минуту за каждую захваченную стратегическую точку.")]
    [Min(0)] public int requisitionPerPoint = 0;

    [Header("Стратегическая точка")]
    [Tooltip("Состояние в Animator точки, когда её захватила эта раса (флаг расы).")]
    public string pointCapturedState = "";

    public string DisplayName => string.IsNullOrEmpty(displayName) ? factionName : displayName;
    public string NameGenitive => string.IsNullOrEmpty(nameGenitive) ? DisplayName : nameGenitive;
}
