using UnityEngine;

public class BattleManager : MonoBehaviour
{
    [System.Serializable]
    public class PlayerSlot
    {
        public string playerName = "Player";
        public FactionData faction;
        [Tooltip("Пустой объект на карте: где стоит главное здание игрока.")]
        public Transform baseSpawnPoint;
        [Min(0)] public int startEnergy = 300;

        [System.NonSerialized] public float energy;
        [System.NonSerialized] public int income;
        [System.NonSerialized] public Building mainBuilding;

        // Тир и исследованные улучшения игрока.
        [System.NonSerialized] public int tier = 1;
        [System.NonSerialized] public System.Collections.Generic.HashSet<UpgradeData> upgrades = new();

        // Поражение: у игрока не осталось ни одного ключевого здания (BuildingData.keepsPlayerAlive).
        [System.NonSerialized] public bool defeated;
    }

    // Конец игры: id победителя (-1 — ничья). Окно GameOverPanel подписывается на это событие.
    public static event System.Action<int> GameOver;
    public bool IsGameOver { get; private set; }
    public int WinnerId { get; private set; } = -1;
    public bool IsDefeated(int id) => IsValid(id) && players[id].defeated;

    public static BattleManager Instance { get; private set; }

    [SerializeField] private PlayerSlot[] players =
    {
        new PlayerSlot { playerName = "Player1" },
        new PlayerSlot { playerName = "Player2" },
    };

    [Tooltip("За кого сейчас играем на этом компьютере (0 = Player1, 1 = Player2).")]
    [SerializeField] private int localPlayerId = 0;

    public int LocalPlayerId => localPlayerId;
    public int PlayerCount => players.Length;

    private void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;

        foreach (PlayerSlot p in players)
        {
            p.energy = p.startEnergy;
            p.income = 0;
            p.tier = 1;
            p.upgrades = new System.Collections.Generic.HashSet<UpgradeData>();
            p.defeated = false;
        }
    }

    private void Start()
    {
        for (int i = 0; i < players.Length; i++)
        {
            SpawnPlayerBase(i);
        }

        FocusCameraOnLocalBase();
    }

    private void FocusCameraOnLocalBase()
    {
        Building b = players[localPlayerId].mainBuilding;
        RTSCameraController cam = FindFirstObjectByType<RTSCameraController>();

        if (b != null && cam != null)
        {
            cam.FocusOn(b.transform.position);
        }
    }

    private void SpawnPlayerBase(int id)
    {
        PlayerSlot p = players[id];

        if (p.faction == null || p.faction.mainBuilding == null || p.baseSpawnPoint == null)
        {
            Debug.LogError($"BattleManager: у {p.playerName} не задана раса, главное здание или точка базы.", this);
            return;
        }

        Transform point = p.baseSpawnPoint;
        p.mainBuilding = Building.Spawn(p.faction.mainBuilding, id, point.position, point.rotation);

        if (p.mainBuilding != null && p.faction.startingUnit != null)
        {
            p.mainBuilding.SpawnSquadNearby(p.faction.startingUnit);
        }

        Debug.Log($"{p.playerName} ({p.faction.factionName}): база на {point.position}.");
    }

    private void Update()
    {
        foreach (PlayerSlot p in players)
        {
            p.energy += p.income / 60f * Time.deltaTime;
        }

        CheckVictory();
    }

    // ---------- победа и поражение ----------

    // Игрок проиграл, когда у него не осталось ни одного ключевого здания (Монолит у Некронов,
    // в будущем казармы у Космодесанта — галочка Keeps Player Alive в BuildingData).
    // Побеждает последний оставшийся игрок.
    private void CheckVictory()
    {
        if (IsGameOver) return;

        for (int i = 0; i < players.Length; i++)
        {
            PlayerSlot p = players[i];
            if (p.defeated || p.faction == null) continue;
            if (Building.HasLifeBuilding(i)) continue;

            p.defeated = true;
            Debug.Log($"{p.playerName}: все ключевые здания уничтожены — поражение.");
        }

        int alive = 0, last = -1;
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].faction != null && !players[i].defeated) { alive++; last = i; }
        }

        if (alive > 1) return;

        IsGameOver = true;
        WinnerId = last;
        Debug.Log(last >= 0 ? $"Победа: {players[last].playerName}!" : "Ничья: ключевых зданий не осталось ни у кого.");
        Time.timeScale = 0f;
        GameOver?.Invoke(last);

        if (FindFirstObjectByType<GameOverPanel>(FindObjectsInactive.Include) == null)
            Debug.LogWarning("В сцене нет окна конца игры. Остановите игру, выберите Tools → RTS → Create Game Over Panel и сохраните сцену (Ctrl+S).", this);
    }

    public void SetLocalPlayer(int id)
    {
        if (id < 0 || id >= players.Length || id == localPlayerId)
        {
            return;
        }

        localPlayerId = id;
        FocusCameraOnLocalBase();
        Debug.Log($"Управление переключено на {players[id].playerName}.");
    }

    public string GetPlayerName(int id) => IsValid(id) ? players[id].playerName : "?";

    public int GetEnergy(int id) => IsValid(id) ? Mathf.FloorToInt(players[id].energy) : 0;

    public int GetIncome(int id) => IsValid(id) ? players[id].income : 0;

    public void AddIncome(int id, int perMinute)
    {
        if (IsValid(id)) players[id].income += perMinute;
    }

    public bool CanAfford(int id, int amount) => GetEnergy(id) >= amount;

    public bool TrySpend(int id, int amount)
    {
        if (!CanAfford(id, amount))
        {
            return false;
        }

        players[id].energy -= amount;
        return true;
    }

    public void Refund(int id, int amount)
    {
        if (IsValid(id) && amount > 0)
        {
            players[id].energy += amount;
        }
    }

    private bool IsValid(int id) => id >= 0 && id < players.Length;

    // ---------- Тир и улучшения ----------

    public int GetTier(int id) => IsValid(id) ? players[id].tier : 1;

    public bool HasUpgrade(int id, UpgradeData up) => IsValid(id) && up != null && players[id].upgrades.Contains(up);

    // Есть ли у игрока ПОСТРОЕННОЕ (не недострой) здание этого типа.
    public static bool HasConstructedBuilding(int id, BuildingData data)
    {
        foreach (Building b in Building.All)
        {
            if (b != null && b.Data == data && b.PlayerId == id && b.IsConstructed && b.Health != null && !b.Health.IsDead) return true;
        }
        return false;
    }

    // Общая проверка требований (Тир, здания, улучшения). reason — что не хватает, для подсказки на кнопке.
    public bool MeetsRequirements(int id, int requiredTier, System.Collections.Generic.List<BuildingData> buildings,
                                  System.Collections.Generic.List<UpgradeData> ups, out string reason)
    {
        if (GetTier(id) < requiredTier)
        {
            reason = $"Требуется: Тир {requiredTier}";
            return false;
        }

        if (buildings != null)
        {
            foreach (BuildingData b in buildings)
            {
                if (b != null && !HasConstructedBuilding(id, b))
                {
                    reason = $"Требуется: {b.buildingName}";
                    return false;
                }
            }
        }

        if (ups != null)
        {
            foreach (UpgradeData u in ups)
            {
                if (u != null && !HasUpgrade(id, u))
                {
                    reason = $"Требуется: {u.upgradeName}";
                    return false;
                }
            }
        }

        reason = "";
        return true;
    }

    public void CompleteUpgrade(int id, UpgradeData up)
    {
        if (!IsValid(id) || up == null || !players[id].upgrades.Add(up)) return;

        if (up.grantsTier > players[id].tier)
        {
            players[id].tier = up.grantsTier;
            Debug.Log($"{players[id].playerName}: выход в Тир {up.grantsTier}!");
        }
        else
        {
            Debug.Log($"{players[id].playerName}: исследовано «{up.upgradeName}».");
        }

        // Бонусы действуют и на уже существующие отряды.
        foreach (Squad s in Squad.All)
        {
            if (s != null && s.PlayerId == id) s.RefreshUpgradeStats();
        }
    }

    // Сумма бонусов всех исследованных улучшений игрока для данного юнита.
    public UnitBonuses GetBonuses(int id, UnitData unit)
    {
        var b = new UnitBonuses();
        if (!IsValid(id) || unit == null) return b;

        foreach (UpgradeData u in players[id].upgrades)
        {
            if (!u.Affects(unit)) continue;
            b.rangedDamagePercent += u.rangedDamagePercent;
            b.meleeDamagePercent += u.meleeDamagePercent;
            b.healthPercent += u.healthPercent;
            b.rangeBonus += u.rangeBonus;
            b.speedPercent += u.speedPercent;
            b.maxSquadSizeBonus += u.maxSquadSizeBonus;
        }

        return b;
    }
}

// Суммарные бонусы от улучшений для одного типа юнита у одного игрока.
public struct UnitBonuses
{
    public float rangedDamagePercent;
    public float meleeDamagePercent;
    public float healthPercent;
    public float rangeBonus;
    public float speedPercent;
    public int maxSquadSizeBonus;

    public float RangedMul => 1f + rangedDamagePercent / 100f;
    public float MeleeMul => 1f + meleeDamagePercent / 100f;
    public float HealthMul => 1f + healthPercent / 100f;
    public float SpeedMul => 1f + speedPercent / 100f;
}
