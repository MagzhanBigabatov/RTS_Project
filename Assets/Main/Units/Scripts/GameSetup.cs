using UnityEngine;

// Что выбрали в меню перед боем. Живёт между сценами MainMenu → BattleScene.
public static class GameSetup
{
    private static FactionData[] factions = new FactionData[0];

    public static void SetFactions(params FactionData[] chosen) => factions = chosen ?? new FactionData[0];

    // null — выбора не было (сцену боя запустили напрямую из редактора).
    public static FactionData GetFaction(int playerId) =>
        playerId >= 0 && playerId < factions.Length ? factions[playerId] : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => factions = new FactionData[0];
}
