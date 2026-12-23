using UnityEngine;

public static class GameSetup
{
    private static FactionData[] factions = new FactionData[0];
    private static string[] playerNames = new string[0];
    private static bool isMultiplayer;
    private static int localPlayerId;

    public static bool IsMultiplayer => isMultiplayer;
    public static int LocalPlayerId => localPlayerId;

    public static void SetFactions(params FactionData[] chosen) => factions = chosen ?? new FactionData[0];

    public static void SetPlayerNames(params string[] names) => playerNames = names ?? new string[0];

    public static void SetMultiplayerSession(bool multiplayer, int localId)
    {
        isMultiplayer = multiplayer;
        localPlayerId = Mathf.Max(0, localId);
    }

    public static FactionData GetFaction(int playerId) =>
        playerId >= 0 && playerId < factions.Length ? factions[playerId] : null;

    public static string GetPlayerName(int playerId) =>
        playerId >= 0 && playerId < playerNames.Length && !string.IsNullOrWhiteSpace(playerNames[playerId])
            ? playerNames[playerId]
            : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        factions = new FactionData[0];
        playerNames = new string[0];
        isMultiplayer = false;
        localPlayerId = 0;
    }
}
