using UnityEngine;

[CreateAssetMenu(menuName = "RTS/Faction", fileName = "NewFaction")]
public class FactionData : ScriptableObject
{
    public string factionName = "Necrons";
    public BuildingData mainBuilding;
    public UnitData startingUnit;
}
