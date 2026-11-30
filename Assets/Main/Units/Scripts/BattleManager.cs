using UnityEngine;

// Менеджер боя: игроки, их расы, базы и энергия.
// Сюда же потом будет записывать выбор рас сетевое лобби (Netcode).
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

        // Состояние во время боя (в инспекторе не показывается).
        [System.NonSerialized] public float energy;
        [System.NonSerialized] public int income;
        [System.NonSerialized] public Building mainBuilding;
    }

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

        foreach (PlayerSlot p in players)
        {
            p.energy = p.startEnergy;
            p.income = 0;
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

    // Камера смотрит на базу того игрока, за которого сейчас играем.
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
        // Доход в минуту: +10 = +1 энергия каждые 6 секунд.
        foreach (PlayerSlot p in players)
        {
            p.energy += p.income / 60f * Time.deltaTime;
        }
    }

    // ---------- игроки ----------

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

    // ---------- энергия ----------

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
}
