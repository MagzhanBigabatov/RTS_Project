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
        [Tooltip("Стартовая реквизиция (только для рас, которые её используют).")]
        [Min(0)] public int startRequisition = 1000;

        [System.NonSerialized] public float energy;
        [System.NonSerialized] public int income;
        [System.NonSerialized] public float requisition;
        [System.NonSerialized] public Building mainBuilding;

        // Тир и исследованные улучшения игрока.
        [System.NonSerialized] public int tier = 1;
        [System.NonSerialized] public System.Collections.Generic.HashSet<UpgradeData> upgrades = new();

        // Готовые отряды, которые ждут призыва в точку карты (Flayed Ones).
        [System.NonSerialized] public System.Collections.Generic.List<UnitData> readySquads = new();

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

        if (GameSetup.IsMultiplayer || (RTSNetManager.Instance != null && RTSNetManager.Instance.IsMultiplayer))
        {
            localPlayerId = RTSNetManager.Instance != null ? RTSNetManager.Instance.LocalPlayerId : GameSetup.LocalPlayerId;
            RTSBattleNetSync.EnsureInBattle();
        }

        for (int i = 0; i < players.Length; i++)
        {
            FactionData chosen = GameSetup.GetFaction(i);
            if (chosen != null) players[i].faction = chosen;

            string customName = GameSetup.GetPlayerName(i);
            if (!string.IsNullOrWhiteSpace(customName)) players[i].playerName = customName;
        }

        RTSContentRegistry.EnsureInitialized();

        foreach (PlayerSlot p in players)
        {
            p.requisition = UsesRequisition(p) ? p.startRequisition : 0;
            p.energy = p.startEnergy;
            p.income = 0;
            p.tier = 1;
            p.upgrades = new System.Collections.Generic.HashSet<UpgradeData>();
            p.readySquads = new System.Collections.Generic.List<UnitData>();
            p.defeated = false;
        }
    }

    private void Start()
    {
        if (RTSBattleNetSync.IsClient) return;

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
        if (RTSBattleNetSync.IsClient) return;

        for (int i = 0; i < players.Length; i++)
        {
            players[i].energy += players[i].income / 60f * Time.deltaTime;
            players[i].requisition += GetRequisitionIncome(i) / 60f * Time.deltaTime;
        }

        CheckVictory();
    }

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
        RTSBattleNetSync.Instance?.BroadcastGameOver(last);
        Time.timeScale = 0f;
        GameOver?.Invoke(last);

        if (FindFirstObjectByType<GameOverPanel>(FindObjectsInactive.Include) == null)
            Debug.LogWarning("В сцене нет окна конца игры. Остановите игру, выберите Tools → RTS → Create Game Over Panel и сохраните сцену (Ctrl+S).", this);
    }

    public void ApplyRemoteGameOver(int winnerId)
    {
        if (IsGameOver) return;
        IsGameOver = true;
        WinnerId = winnerId;
        Time.timeScale = 0f;
        GameOver?.Invoke(winnerId);
    }

    public float GetRawEnergy(int id) => IsValid(id) ? players[id].energy : 0f;
    public float GetRawRequisition(int id) => IsValid(id) ? players[id].requisition : 0f;

    public void CopyPlayerUpgrades(int id, System.Collections.Generic.List<string> dst)
    {
        if (!IsValid(id) || dst == null) return;
        foreach (UpgradeData up in players[id].upgrades)
        {
            if (up != null) dst.Add(RTSContentRegistry.GetKey(up));
        }
    }

    public void SetRemoteMainBuilding(int id, Building b)
    {
        if (IsValid(id)) players[id].mainBuilding = b;
    }

    public void ApplyRemotePlayerState(
        int id,
        float energy,
        int income,
        float requisition,
        int tier,
        bool defeated,
        System.Collections.Generic.List<string> upgradeKeys,
        System.Collections.Generic.List<string> readySquadKeys)
    {
        if (!IsValid(id)) return;
        PlayerSlot p = players[id];
        p.energy = energy;
        p.income = income;
        p.requisition = requisition;
        p.tier = tier;
        p.defeated = defeated;

        p.upgrades.Clear();
        if (upgradeKeys != null)
        {
            foreach (string k in upgradeKeys)
            {
                UpgradeData up = RTSContentRegistry.FindUpgrade(k);
                if (up != null) p.upgrades.Add(up);
            }
        }

        p.readySquads.Clear();
        if (readySquadKeys != null)
        {
            foreach (string k in readySquadKeys)
            {
                UnitData u = RTSContentRegistry.FindUnit(k);
                if (u != null) p.readySquads.Add(u);
            }
        }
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

    // ---------- реквизиция ----------

    public FactionData GetFaction(int id) => IsValid(id) ? players[id].faction : null;

    private static bool UsesRequisition(PlayerSlot p) => p.faction != null && p.faction.usesRequisition;

    public bool UsesRequisition(int id) => IsValid(id) && UsesRequisition(players[id]);

    public int GetRequisition(int id) => IsValid(id) ? Mathf.FloorToInt(players[id].requisition) : 0;

    // Доход в минуту: построенные здания (штаб, Listening Post) + захваченные точки.
    public int GetRequisitionIncome(int id)
    {
        if (!UsesRequisition(id)) return 0;

        int sum = StrategicPoint.CountOwned(id) * players[id].faction.requisitionPerPoint;
        foreach (Building b in Building.All)
        {
            if (IsWorking(b, id)) sum += b.Data.requisitionIncome;
        }
        return sum;
    }

    private static bool IsWorking(Building b, int id) =>
        b != null && b.Data != null && b.PlayerId == id && b.IsConstructed && b.Health != null && !b.Health.IsDead;

    // ---------- ускорение от Listening Post Некронов ----------

    // Доля от обычного времени: 1 — без бонуса, 0.85 — один пост, 0.72 — два, и т.д.
    public float GetTimeMultiplier(int id)
    {
        float m = 1f;
        foreach (Building b in Building.All)
        {
            if (IsWorking(b, id) && b.Data.timeReductionPercent > 0f) m *= 1f - b.Data.timeReductionPercent / 100f;
        }
        return Mathf.Max(0.05f, m);
    }

    // Во сколько раз быстрее идут найм, пополнение, стройка и исследования.
    public static float WorkSpeed(int id) => Instance != null ? 1f / Instance.GetTimeMultiplier(id) : 1f;

    // ---------- призыв в точку карты ----------

    public System.Collections.Generic.IReadOnlyList<UnitData> GetReadySquads(int id) =>
        IsValid(id) ? players[id].readySquads : System.Array.Empty<UnitData>();

    public void AddReadySquad(int id, UnitData unit)
    {
        if (!IsValid(id)) return;
        players[id].readySquads.Add(unit);
        Debug.Log($"{unit.unitName} готовы: нажмите иконку над панелью и выберите видимую точку карты.");
    }

    // Призвать можно только туда, что видно сейчас (не в туман войны) и где можно ходить.
    public bool CanDeployAt(int id, Vector3 point, out Vector3 ground, out string reason)
    {
        reason = "";
        ground = point;
        if (!IsValid(id)) reason = "нет игрока";
        else if (FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsPositionVisible(point)) reason = "точка в тумане войны";
        else if (!Squad.CanLandAt(point, out ground) ||
                 (players[id].baseSpawnPoint != null && !Squad.HasPath(players[id].baseSpawnPoint.position, ground, 25f)))
            reason = "здесь нельзя пройти";
        return reason == "";
    }

    public bool TryRequestDeploy(int id, UnitData unit, Vector3 point)
    {
        if (!IsValid(id) || !players[id].readySquads.Contains(unit)) return false;

        if (!CanDeployAt(id, point, out _, out string reason))
        {
            Debug.Log($"{unit.unitName}: призвать нельзя — {reason}.");
            return false;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendDeploySquad(unit, point);
            return true;
        }

        return DeploySquad(id, unit, point) != null;
    }

    public Squad DeploySquadAuthoritative(int id, UnitData unit, Vector3 point)
    {
        if (!IsValid(id) || !players[id].readySquads.Contains(unit)) return null;
        if (!Squad.CanLandAt(point, out Vector3 ground)) return null;
        if (players[id].baseSpawnPoint != null && !Squad.HasPath(players[id].baseSpawnPoint.position, ground, 25f)) return null;

        Vector3 forward = players[id].baseSpawnPoint != null ? ground - players[id].baseSpawnPoint.position : Vector3.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;

        players[id].readySquads.Remove(unit);
        RTSAudioManager.PlaySpawnTeleport(ground);
        RTSBattleNetSync.Instance?.BroadcastSfx(0, ground);
        return Squad.Deploy(unit, id, ground, Quaternion.LookRotation(forward));
    }

    public Squad DeploySquad(int id, UnitData unit, Vector3 point)
    {
        if (!IsValid(id) || !players[id].readySquads.Contains(unit)) return null;

        if (!CanDeployAt(id, point, out Vector3 ground, out string reason))
        {
            Debug.Log($"{unit.unitName}: призвать нельзя — {reason}.");
            return null;
        }

        if (RTSBattleNetSync.IsClient)
        {
            RTSBattleNetSync.Instance.SendDeploySquad(unit, point);
            return null;
        }

        Vector3 forward = players[id].baseSpawnPoint != null ? ground - players[id].baseSpawnPoint.position : Vector3.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;

        players[id].readySquads.Remove(unit);
        RTSAudioManager.PlaySpawnTeleport(ground);
        RTSBattleNetSync.Instance?.BroadcastSfx(0, ground);
        return Squad.Deploy(unit, id, ground, Quaternion.LookRotation(forward));
    }

    // ---------- оплата ----------

    public bool CanAfford(int id, ResourceCost price) =>
        GetEnergy(id) >= price.energy && GetRequisition(id) >= price.requisition;

    public bool CanAfford(int id, ResourceCost price, out string reason)
    {
        reason = "";
        if (GetRequisition(id) < price.requisition) reason = $"не хватает реквизиции (нужно {price.requisition})";
        else if (GetEnergy(id) < price.energy) reason = $"не хватает энергии (нужно {price.energy})";
        return reason == "";
    }

    public bool TrySpend(int id, ResourceCost price)
    {
        if (!IsValid(id) || !CanAfford(id, price))
        {
            return false;
        }

        players[id].requisition -= price.requisition;
        players[id].energy -= price.energy;
        return true;
    }

    public void Refund(int id, ResourceCost price)
    {
        if (!IsValid(id)) return;
        players[id].requisition += price.requisition;
        players[id].energy += price.energy;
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
