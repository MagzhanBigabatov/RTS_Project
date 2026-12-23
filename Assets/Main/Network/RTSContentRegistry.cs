using System.Collections.Generic;
using UnityEngine;

public static class RTSContentRegistry
{
    private static bool initialized;
    private static readonly Dictionary<string, FactionData> factionsByName = new();
    private static readonly Dictionary<string, UnitData> unitsByName = new();
    private static readonly Dictionary<string, BuildingData> buildingsByName = new();
    private static readonly Dictionary<string, UpgradeData> upgradesByName = new();
    private static readonly Dictionary<string, SkillData> skillsByName = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        initialized = false;
        factionsByName.Clear();
        unitsByName.Clear();
        buildingsByName.Clear();
        upgradesByName.Clear();
        skillsByName.Clear();
    }

    public static void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        factionsByName.Clear();
        unitsByName.Clear();
        buildingsByName.Clear();
        upgradesByName.Clear();
        skillsByName.Clear();

        GameContent content = GameContent.Instance;
        if (content != null && content.factions != null)
        {
            foreach (FactionData f in content.factions)
            {
                RegisterFaction(f);
            }
        }

        if (BattleManager.Instance != null)
        {
            for (int i = 0; i < BattleManager.Instance.PlayerCount; i++)
            {
                RegisterFaction(BattleManager.Instance.GetFaction(i));
            }
        }
    }

    public static void RegisterFaction(FactionData faction)
    {
        if (faction == null) return;
        string key = GetKey(faction);
        if (!factionsByName.ContainsKey(key)) factionsByName[key] = faction;

        RegisterBuilding(faction.mainBuilding);
        RegisterUnit(faction.startingUnit);
    }

    private static void RegisterBuilding(BuildingData b)
    {
        if (b == null) return;
        string key = GetKey(b);
        if (buildingsByName.ContainsKey(key)) return;
        buildingsByName[key] = b;

        if (b.producibleUnits != null)
        {
            foreach (UnitData u in b.producibleUnits) RegisterUnit(u);
        }

        if (b.researchableUpgrades != null)
        {
            foreach (UpgradeData up in b.researchableUpgrades) RegisterUpgrade(up);
        }

        if (b.skills != null)
        {
            foreach (SkillData s in b.skills) RegisterSkill(s);
        }
    }

    private static void RegisterUnit(UnitData u)
    {
        if (u == null) return;
        string key = GetKey(u);
        if (unitsByName.ContainsKey(key)) return;
        unitsByName[key] = u;

        if (u.buildableBuildings != null)
        {
            foreach (BuildingData b in u.buildableBuildings) RegisterBuilding(b);
        }

        if (u.requiredBuildings != null)
        {
            foreach (BuildingData req in u.requiredBuildings) RegisterBuilding(req);
        }

        if (u.skills != null)
        {
            foreach (SkillData s in u.skills) RegisterSkill(s);
        }
    }

    private static void RegisterUpgrade(UpgradeData up)
    {
        if (up == null) return;
        string key = GetKey(up);
        if (upgradesByName.ContainsKey(key)) return;
        upgradesByName[key] = up;

        if (up.requiredBuildings != null)
        {
            foreach (BuildingData req in up.requiredBuildings) RegisterBuilding(req);
        }

        if (up.requiredUpgrades != null)
        {
            foreach (UpgradeData req in up.requiredUpgrades) RegisterUpgrade(req);
        }

        if (up.affectedUnits != null)
        {
            foreach (UnitData u in up.affectedUnits) RegisterUnit(u);
        }
    }

    private static void RegisterSkill(SkillData s)
    {
        if (s == null) return;
        string key = GetKey(s);
        if (!skillsByName.ContainsKey(key)) skillsByName[key] = s;
    }

    public static string GetKey(Object asset) => asset != null ? asset.name : "";

    public static FactionData FindFaction(string key)
    {
        EnsureInitialized();
        return !string.IsNullOrEmpty(key) && factionsByName.TryGetValue(key, out FactionData v) ? v : null;
    }

    public static UnitData FindUnit(string key)
    {
        EnsureInitialized();
        return !string.IsNullOrEmpty(key) && unitsByName.TryGetValue(key, out UnitData v) ? v : null;
    }

    public static BuildingData FindBuilding(string key)
    {
        EnsureInitialized();
        return !string.IsNullOrEmpty(key) && buildingsByName.TryGetValue(key, out BuildingData v) ? v : null;
    }

    public static UpgradeData FindUpgrade(string key)
    {
        EnsureInitialized();
        return !string.IsNullOrEmpty(key) && upgradesByName.TryGetValue(key, out UpgradeData v) ? v : null;
    }

    public static SkillData FindSkill(string key)
    {
        EnsureInitialized();
        return !string.IsNullOrEmpty(key) && skillsByName.TryGetValue(key, out SkillData v) ? v : null;
    }

    public static FactionData GetFactionByIndex(int index)
    {
        GameContent content = GameContent.Instance;
        if (content == null || content.factions == null || content.factions.Count == 0) return null;
        return content.factions[Mathf.Clamp(index, 0, content.factions.Count - 1)];
    }

    public static int GetFactionIndex(FactionData faction)
    {
        GameContent content = GameContent.Instance;
        if (content == null || content.factions == null || faction == null) return 0;
        int idx = content.factions.IndexOf(faction);
        return idx >= 0 ? idx : 0;
    }
}
