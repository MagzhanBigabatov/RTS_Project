using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class RTSBattleNetSync : MonoBehaviour
{
    public static RTSBattleNetSync Instance { get; private set; }

    public static bool IsActive => Instance != null && RTSNetManager.Instance != null && RTSNetManager.Instance.IsMultiplayer;
    public static bool IsHost => IsActive && RTSNetManager.Instance.IsHost;
    public static bool IsClient => IsActive && RTSNetManager.Instance.IsClient;

    private const float SnapshotInterval = 0.066f;

    private int nextNetId = 1;
    private float snapshotTimer;
    private bool clientCameraFocused;
    private string disconnectBannerText;

    private readonly Dictionary<int, Building> buildingsById = new();
    private readonly Dictionary<int, Squad> squadsById = new();
    private readonly Dictionary<int, RTSUnit> unitsById = new();
    private readonly List<StrategicPoint> sortedPoints = new();

    private readonly HashSet<int> seenBuildingIds = new();
    private readonly HashSet<int> seenSquadIds = new();

    public string DisconnectMessage => disconnectBannerText;

    [Serializable]
    private class SnapshotPayload
    {
        public List<PlayerSnap> players = new();
        public List<BuildingSnap> buildings = new();
        public List<SquadSnap> squads = new();
        public List<PointSnap> points = new();
    }

    [Serializable]
    private class PlayerSnap
    {
        public int id;
        public float energy;
        public int income;
        public float requisition;
        public int tier;
        public bool defeated;
        public List<string> upgrades = new();
        public List<string> readySquads = new();
    }

    [Serializable]
    private class BuildingSnap
    {
        public int id;
        public int owner;
        public string dataKey;
        public Vector3 pos;
        public float rotY;
        public float hp;
        public float maxHp;
        public bool constructed;
        public float buildProg;
        public float prodProg;
        public float remTime;
        public List<string> queueKeys = new();
        public List<bool> queueIsUpgrade = new();
    }

    [Serializable]
    private class SquadSnap
    {
        public int id;
        public int owner;
        public string dataKey;
        public Vector3 pos;
        public int mode;
        public int reinforceQueue;
        public float reinforceProg;
        public float reinforceRem;
        public float jumpCd;
        public float pulseCd;
        public bool walkingToJump;
        public bool isBuilding;
        public int buildSiteId;
        public bool isWorking;
        public int capturePointIdx;
        public int focusTargetId;
        public bool focusIsBuilding;
        public List<UnitSnap> members = new();
    }

    [Serializable]
    private class UnitSnap
    {
        public int id;
        public Vector3 pos;
        public float rotY;
        public float hp;
        public float maxHp;
        public float animSpeed;
        public int animFlags;
        public float wakeRem;
    }

    [Serializable]
    private class PointSnap
    {
        public int idx;
        public int owner;
        public int flagPlayer;
        public float flagProg;
        public int postBuildingId;
    }

    [Serializable]
    private class CmdPointPayload
    {
        public int squadId;
        public Vector3 point;
    }

    [Serializable]
    private class CmdSquadPayload
    {
        public int squadId;
    }

    [Serializable]
    private class CmdAttackPayload
    {
        public int squadId;
        public int targetId;
        public bool isBuilding;
        public bool isFocus;
    }

    [Serializable]
    private class CmdCapturePayload
    {
        public int squadId;
        public int pointIdx;
    }

    [Serializable]
    private class CmdStartBuildPayload
    {
        public int squadId;
        public string buildingKey;
        public Vector3 point;
    }

    [Serializable]
    private class CmdOrderBuildPayload
    {
        public int squadId;
        public int buildingId;
    }

    [Serializable]
    private class CmdBuildingOrderPayload
    {
        public int buildingId;
        public string assetKey;
    }

    [Serializable]
    private class CmdDeployPayload
    {
        public string unitKey;
        public Vector3 point;
    }

    [Serializable]
    private class FxShotPayload
    {
        public Vector3 origin;
        public Vector3 hit;
        public float r;
        public float g;
        public float b;
        public float speed;
        public float beamWidth;
        public float flashScale;
        public bool heavy;
    }

    [Serializable]
    private class FxPulsePayload
    {
        public int ownerId;
        public Vector3 center;
        public Vector3 staff;
        public float radius;
        public string skillKey;
    }

    [Serializable]
    private class FxSfxPayload
    {
        public int kind;
        public Vector3 pos;
    }

    [Serializable]
    private class GameOverPayload
    {
        public int winnerId;
    }

    public static RTSBattleNetSync EnsureInBattle()
    {
        if (RTSNetManager.Instance == null || !RTSNetManager.Instance.IsMultiplayer) return null;
        if (Instance != null) return Instance;
        GameObject go = new GameObject("RTSBattleNetSync");
        return go.AddComponent<RTSBattleNetSync>();
    }

    private void Awake()
    {
        Instance = this;
        RTSContentRegistry.EnsureInitialized();

        if (RTSNetManager.Instance != null)
        {
            RTSNetManager.Instance.BattlePacketReceived += OnBattlePacket;
            RTSNetManager.Instance.Disconnected += OnNetworkDisconnected;
        }
    }

    private void OnDestroy()
    {
        if (RTSNetManager.Instance != null)
        {
            RTSNetManager.Instance.BattlePacketReceived -= OnBattlePacket;
            RTSNetManager.Instance.Disconnected -= OnNetworkDisconnected;
        }

        if (Instance == this) Instance = null;
    }

    private void OnNetworkDisconnected(string reason)
    {
        disconnectBannerText = string.IsNullOrEmpty(reason) ? "Соединение разорвано." : reason;
    }

    private void Update()
    {
        if (!IsHost) return;
        if (RTSNetManager.Instance == null || !RTSNetManager.Instance.IsRemoteConnected) return;

        snapshotTimer -= Time.unscaledDeltaTime;
        if (snapshotTimer <= 0f)
        {
            snapshotTimer = SnapshotInterval;
            SendSnapshot();
        }
    }

    public int AllocateNetId() => nextNetId++;

    public void RegisterBuilding(Building b)
    {
        if (b == null || b.NetId <= 0) return;
        buildingsById[b.NetId] = b;
    }

    public void UnregisterBuilding(Building b)
    {
        if (b == null || b.NetId <= 0) return;
        if (buildingsById.TryGetValue(b.NetId, out Building cur) && cur == b)
        {
            buildingsById.Remove(b.NetId);
        }
    }

    public void RegisterSquad(Squad s)
    {
        if (s == null || s.NetId <= 0) return;
        squadsById[s.NetId] = s;
    }

    public void UnregisterSquad(Squad s)
    {
        if (s == null || s.NetId <= 0) return;
        if (squadsById.TryGetValue(s.NetId, out Squad cur) && cur == s)
        {
            squadsById.Remove(s.NetId);
        }
    }

    public void RegisterUnit(RTSUnit u)
    {
        if (u == null || u.NetId <= 0) return;
        unitsById[u.NetId] = u;
    }

    public void UnregisterUnit(RTSUnit u)
    {
        if (u == null || u.NetId <= 0) return;
        if (unitsById.TryGetValue(u.NetId, out RTSUnit cur) && cur == u)
        {
            unitsById.Remove(u.NetId);
        }
    }

    private void EnsureSortedPoints()
    {
        if (sortedPoints.Count == StrategicPoint.All.Count && sortedPoints.Count > 0)
        {
            bool clean = true;
            for (int i = 0; i < sortedPoints.Count; i++)
            {
                if (sortedPoints[i] == null) { clean = false; break; }
            }
            if (clean) return;
        }

        sortedPoints.Clear();
        foreach (StrategicPoint sp in StrategicPoint.All)
        {
            if (sp != null) sortedPoints.Add(sp);
        }
        sortedPoints.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
    }

    public int GetStrategicPointIndex(StrategicPoint sp)
    {
        if (sp == null) return -1;
        EnsureSortedPoints();
        return sortedPoints.IndexOf(sp);
    }

    public StrategicPoint GetStrategicPointByIndex(int index)
    {
        EnsureSortedPoints();
        return index >= 0 && index < sortedPoints.Count ? sortedPoints[index] : null;
    }

    public void BroadcastShotFX(Vector3 origin, Vector3 hit, Color color, float speed, float beamWidth, float flashScale, bool heavy)
    {
        if (!IsHost) return;
        RTSNetManager.Instance.SendBattlePacket("FX_SHOT", JsonUtility.ToJson(new FxShotPayload
        {
            origin = origin,
            hit = hit,
            r = color.r,
            g = color.g,
            b = color.b,
            speed = speed,
            beamWidth = beamWidth,
            flashScale = flashScale,
            heavy = heavy,
        }));
    }

    public void BroadcastSolarPulseFX(int ownerId, Vector3 center, Vector3 staff, float radius, SkillData skill)
    {
        if (!IsHost) return;
        RTSNetManager.Instance.SendBattlePacket("FX_PULSE", JsonUtility.ToJson(new FxPulsePayload
        {
            ownerId = ownerId,
            center = center,
            staff = staff,
            radius = radius,
            skillKey = RTSContentRegistry.GetKey(skill),
        }));
    }

    public void BroadcastSfx(int kind, Vector3 pos)
    {
        if (!IsHost) return;
        RTSNetManager.Instance.SendBattlePacket("FX_SFX", JsonUtility.ToJson(new FxSfxPayload
        {
            kind = kind,
            pos = pos,
        }));
    }

    public void BroadcastGameOver(int winnerId)
    {
        if (!IsHost) return;
        SendSnapshot();
        RTSNetManager.Instance.SendBattlePacket("GAME_OVER", JsonUtility.ToJson(new GameOverPayload { winnerId = winnerId }));
    }

    public void SendMove(int squadId, Vector3 point) =>
        SendCmd("CMD_MOVE", JsonUtility.ToJson(new CmdPointPayload { squadId = squadId, point = point }));

    public void SendStop(int squadId) =>
        SendCmd("CMD_STOP", JsonUtility.ToJson(new CmdSquadPayload { squadId = squadId }));

    public void SendAttack(int squadId, Health target, bool isFocus)
    {
        if (target == null) return;
        bool isBuilding = target.Building != null;
        int targetId = isBuilding ? target.Building.NetId : (target.GetComponent<RTSUnit>() != null ? target.GetComponent<RTSUnit>().NetId : 0);
        if (targetId <= 0) return;

        SendCmd("CMD_ATTACK", JsonUtility.ToJson(new CmdAttackPayload
        {
            squadId = squadId,
            targetId = targetId,
            isBuilding = isBuilding,
            isFocus = isFocus,
        }));
    }

    public void SendCapture(int squadId, StrategicPoint sp)
    {
        int idx = GetStrategicPointIndex(sp);
        if (idx < 0) return;
        SendCmd("CMD_CAPTURE", JsonUtility.ToJson(new CmdCapturePayload { squadId = squadId, pointIdx = idx }));
    }

    public void SendToggleCombatMode(int squadId) =>
        SendCmd("CMD_MODE", JsonUtility.ToJson(new CmdSquadPayload { squadId = squadId }));

    public void SendJump(int squadId, Vector3 point) =>
        SendCmd("CMD_JUMP", JsonUtility.ToJson(new CmdPointPayload { squadId = squadId, point = point }));

    public void SendPulse(int squadId) =>
        SendCmd("CMD_PULSE", JsonUtility.ToJson(new CmdSquadPayload { squadId = squadId }));

    public void SendReinforce(int squadId) =>
        SendCmd("CMD_REINFORCE", JsonUtility.ToJson(new CmdSquadPayload { squadId = squadId }));

    public void SendStartBuild(int squadId, BuildingData data, Vector3 point) =>
        SendCmd("CMD_START_BUILD", JsonUtility.ToJson(new CmdStartBuildPayload
        {
            squadId = squadId,
            buildingKey = RTSContentRegistry.GetKey(data),
            point = point,
        }));

    public void SendOrderBuild(int squadId, Building site)
    {
        if (site == null || site.NetId <= 0) return;
        SendCmd("CMD_ORDER_BUILD", JsonUtility.ToJson(new CmdOrderBuildPayload { squadId = squadId, buildingId = site.NetId }));
    }

    public void SendOrderUnit(int buildingId, UnitData unit) =>
        SendCmd("CMD_ORDER_UNIT", JsonUtility.ToJson(new CmdBuildingOrderPayload
        {
            buildingId = buildingId,
            assetKey = RTSContentRegistry.GetKey(unit),
        }));

    public void SendResearch(int buildingId, UpgradeData up) =>
        SendCmd("CMD_RESEARCH", JsonUtility.ToJson(new CmdBuildingOrderPayload
        {
            buildingId = buildingId,
            assetKey = RTSContentRegistry.GetKey(up),
        }));

    public void SendCancelOrder(int buildingId) =>
        SendCmd("CMD_CANCEL_ORDER", JsonUtility.ToJson(new CmdBuildingOrderPayload { buildingId = buildingId }));

    public void SendDeploySquad(UnitData unit, Vector3 point) =>
        SendCmd("CMD_DEPLOY", JsonUtility.ToJson(new CmdDeployPayload
        {
            unitKey = RTSContentRegistry.GetKey(unit),
            point = point,
        }));

    private void SendCmd(string type, string payload)
    {
        if (!IsClient || RTSNetManager.Instance == null) return;
        RTSNetManager.Instance.SendBattlePacket(type, payload);
    }

    private void SendSnapshot()
    {
        BattleManager bm = BattleManager.Instance;
        if (bm == null) return;

        EnsureSortedPoints();
        SnapshotPayload snap = new SnapshotPayload();

        for (int i = 0; i < bm.PlayerCount; i++)
        {
            PlayerSnap ps = new PlayerSnap
            {
                id = i,
                energy = bm.GetRawEnergy(i),
                income = bm.GetIncome(i),
                requisition = bm.GetRawRequisition(i),
                tier = bm.GetTier(i),
                defeated = bm.IsDefeated(i),
            };

            bm.CopyPlayerUpgrades(i, ps.upgrades);
            foreach (UnitData u in bm.GetReadySquads(i))
            {
                if (u != null) ps.readySquads.Add(RTSContentRegistry.GetKey(u));
            }
            snap.players.Add(ps);
        }

        foreach (Building b in Building.All)
        {
            if (b == null || b.Data == null || b.Health == null || b.Health.IsDead) continue;
            if (b.NetId <= 0) b.AssignNetId(AllocateNetId());

            BuildingSnap bs = new BuildingSnap
            {
                id = b.NetId,
                owner = b.PlayerId,
                dataKey = RTSContentRegistry.GetKey(b.Data),
                pos = b.transform.position,
                rotY = b.transform.eulerAngles.y,
                hp = b.Health.Current,
                maxHp = b.Health.Max,
                constructed = b.IsConstructed,
                buildProg = b.ConstructionProgress,
                prodProg = b.ProductionProgress,
                remTime = b.RemainingTime,
            };

            foreach (Building.QueueItem qi in b.Queue)
            {
                if (qi.upgrade != null)
                {
                    bs.queueKeys.Add(RTSContentRegistry.GetKey(qi.upgrade));
                    bs.queueIsUpgrade.Add(true);
                }
                else if (qi.unit != null)
                {
                    bs.queueKeys.Add(RTSContentRegistry.GetKey(qi.unit));
                    bs.queueIsUpgrade.Add(false);
                }
            }

            snap.buildings.Add(bs);
        }

        foreach (Squad s in Squad.All)
        {
            if (s == null || s.Data == null || s.Count == 0) continue;
            if (s.NetId <= 0) s.AssignNetId(AllocateNetId());

            Health focus = s.FocusTarget;
            int focusId = 0;
            bool focusIsBld = false;
            if (focus != null)
            {
                if (focus.Building != null)
                {
                    focusIsBld = true;
                    focusId = focus.Building.NetId;
                }
                else
                {
                    RTSUnit fu = focus.GetComponent<RTSUnit>();
                    if (fu != null) focusId = fu.NetId;
                }
            }

            SquadSnap ss = new SquadSnap
            {
                id = s.NetId,
                owner = s.PlayerId,
                dataKey = RTSContentRegistry.GetKey(s.Data),
                pos = s.Center,
                mode = (int)s.Mode,
                reinforceQueue = s.ReinforceQueue,
                reinforceProg = s.ReinforceProgress,
                reinforceRem = s.ReinforceRemaining,
                jumpCd = s.JumpCooldownLeft,
                pulseCd = s.PulseCooldownLeft,
                walkingToJump = s.IsWalkingToJump,
                isBuilding = s.Builder != null && s.Builder.IsBuilding,
                buildSiteId = s.Builder != null && s.Builder.Site != null ? s.Builder.Site.NetId : 0,
                isWorking = s.Builder != null && s.Builder.IsWorking,
                capturePointIdx = GetStrategicPointIndex(s.CaptureTarget),
                focusTargetId = focusId,
                focusIsBuilding = focusIsBld,
            };

            foreach (RTSUnit m in s.Members)
            {
                if (m == null || m.Health == null || m.Health.IsDead) continue;
                if (m.NetId <= 0) m.AssignNetId(AllocateNetId());

                ss.members.Add(new UnitSnap
                {
                    id = m.NetId,
                    pos = m.transform.position,
                    rotY = m.transform.eulerAngles.y,
                    hp = m.Health.Current,
                    maxHp = m.Health.Max,
                    animSpeed = m.NetAnimSpeed,
                    animFlags = m.GetNetAnimFlags(),
                    wakeRem = m.WakeRemaining,
                });
            }

            if (ss.members.Count > 0) snap.squads.Add(ss);
        }

        for (int i = 0; i < sortedPoints.Count; i++)
        {
            StrategicPoint sp = sortedPoints[i];
            if (sp == null) continue;
            snap.points.Add(new PointSnap
            {
                idx = i,
                owner = sp.OwnerId,
                flagPlayer = sp.FlagPlayerId,
                flagProg = sp.FlagProgress,
                postBuildingId = sp.HasPost ? sp.Post.NetId : 0,
            });
        }

        RTSNetManager.Instance.SendBattlePacket("STATE", JsonUtility.ToJson(snap));
    }

    private void OnBattlePacket(string type, string json)
    {
        if (IsHost)
        {
            HandleClientCommandOnHost(type, json);
        }
        else if (IsClient)
        {
            HandleHostPacketOnClient(type, json);
        }
    }

    private void HandleClientCommandOnHost(string type, string json)
    {
        const int clientPlayerId = 1;

        switch (type)
        {
            case "CMD_MOVE":
            {
                CmdPointPayload c = JsonUtility.FromJson<CmdPointPayload>(json);
                if (c != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s)) s.Move(c.point);
                break;
            }
            case "CMD_STOP":
            {
                CmdSquadPayload c = JsonUtility.FromJson<CmdSquadPayload>(json);
                if (c != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s)) s.Stop();
                break;
            }
            case "CMD_ATTACK":
            {
                CmdAttackPayload c = JsonUtility.FromJson<CmdAttackPayload>(json);
                if (c != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s))
                {
                    Health target = ResolveTargetHealth(c.targetId, c.isBuilding);
                    if (target != null)
                    {
                        if (c.isFocus) s.FocusAttack(target);
                        else s.Attack(target);
                    }
                }
                break;
            }
            case "CMD_CAPTURE":
            {
                CmdCapturePayload c = JsonUtility.FromJson<CmdCapturePayload>(json);
                StrategicPoint sp = c != null ? GetStrategicPointByIndex(c.pointIdx) : null;
                if (sp != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s)) s.Capture(sp);
                break;
            }
            case "CMD_MODE":
            {
                CmdSquadPayload c = JsonUtility.FromJson<CmdSquadPayload>(json);
                if (c != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s)) s.ToggleCombatMode();
                break;
            }
            case "CMD_JUMP":
            {
                CmdPointPayload c = JsonUtility.FromJson<CmdPointPayload>(json);
                if (c != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s)) s.OrderJump(c.point);
                break;
            }
            case "CMD_PULSE":
            {
                CmdSquadPayload c = JsonUtility.FromJson<CmdSquadPayload>(json);
                if (c != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s)) s.OrderPulse();
                break;
            }
            case "CMD_REINFORCE":
            {
                CmdSquadPayload c = JsonUtility.FromJson<CmdSquadPayload>(json);
                if (c != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s)) s.RequestReinforce();
                break;
            }
            case "CMD_START_BUILD":
            {
                CmdStartBuildPayload c = JsonUtility.FromJson<CmdStartBuildPayload>(json);
                BuildingData bd = c != null ? RTSContentRegistry.FindBuilding(c.buildingKey) : null;
                if (bd != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s) && s.Builder != null)
                {
                    s.Builder.TryStartBuild(bd, c.point);
                }
                break;
            }
            case "CMD_ORDER_BUILD":
            {
                CmdOrderBuildPayload c = JsonUtility.FromJson<CmdOrderBuildPayload>(json);
                if (c != null && TryGetOwnedSquad(c.squadId, clientPlayerId, out Squad s) && s.Builder != null &&
                    buildingsById.TryGetValue(c.buildingId, out Building site) && site != null && site.PlayerId == clientPlayerId)
                {
                    s.Builder.OrderBuild(site);
                }
                break;
            }
            case "CMD_ORDER_UNIT":
            {
                CmdBuildingOrderPayload c = JsonUtility.FromJson<CmdBuildingOrderPayload>(json);
                UnitData u = c != null ? RTSContentRegistry.FindUnit(c.assetKey) : null;
                if (u != null && TryGetOwnedBuilding(c.buildingId, clientPlayerId, out Building b)) b.Order(u);
                break;
            }
            case "CMD_RESEARCH":
            {
                CmdBuildingOrderPayload c = JsonUtility.FromJson<CmdBuildingOrderPayload>(json);
                UpgradeData up = c != null ? RTSContentRegistry.FindUpgrade(c.assetKey) : null;
                if (up != null && TryGetOwnedBuilding(c.buildingId, clientPlayerId, out Building b)) b.Research(up);
                break;
            }
            case "CMD_CANCEL_ORDER":
            {
                CmdBuildingOrderPayload c = JsonUtility.FromJson<CmdBuildingOrderPayload>(json);
                if (c != null && TryGetOwnedBuilding(c.buildingId, clientPlayerId, out Building b)) b.CancelLastOrder();
                break;
            }
            case "CMD_DEPLOY":
            {
                CmdDeployPayload c = JsonUtility.FromJson<CmdDeployPayload>(json);
                UnitData u = c != null ? RTSContentRegistry.FindUnit(c.unitKey) : null;
                if (u != null && BattleManager.Instance != null)
                {
                    BattleManager.Instance.DeploySquadAuthoritative(clientPlayerId, u, c.point);
                }
                break;
            }
        }
    }

    private void HandleHostPacketOnClient(string type, string json)
    {
        switch (type)
        {
            case "STATE":
            {
                SnapshotPayload snap = JsonUtility.FromJson<SnapshotPayload>(json);
                if (snap != null) ApplySnapshotOnClient(snap);
                break;
            }
            case "FX_SHOT":
            {
                FxShotPayload fx = JsonUtility.FromJson<FxShotPayload>(json);
                if (fx != null)
                {
                    bool visible = FogOfWarManager.Instance == null ||
                                   FogOfWarManager.Instance.IsPositionVisible(fx.origin) ||
                                   FogOfWarManager.Instance.IsPositionVisible(fx.hit);
                    if (visible)
                    {
                        GaussProjectileFX.SpawnShot(fx.origin, fx.hit, new Color(fx.r, fx.g, fx.b, 1f), fx.speed, fx.beamWidth, fx.flashScale);
                        RTSAudioManager.PlayGaussShot(fx.origin, fx.heavy);
                    }
                }
                break;
            }
            case "FX_PULSE":
            {
                FxPulsePayload fx = JsonUtility.FromJson<FxPulsePayload>(json);
                SkillData skill = fx != null ? RTSContentRegistry.FindSkill(fx.skillKey) : null;
                if (fx != null && skill != null)
                {
                    SolarPulseZone.Spawn(skill, fx.ownerId, fx.center, fx.staff, fx.radius);
                    RTSAudioManager.PlaySolarPulse(fx.center);
                }
                break;
            }
            case "FX_SFX":
            {
                FxSfxPayload fx = JsonUtility.FromJson<FxSfxPayload>(json);
                if (fx != null)
                {
                    switch (fx.kind)
                    {
                        case 0: RTSAudioManager.PlaySpawnTeleport(fx.pos); break;
                        case 1: RTSAudioManager.PlayBuildComplete(fx.pos); break;
                        case 2: RTSAudioManager.PlayUnitDie(fx.pos); break;
                        case 3: RTSAudioManager.PlayBuildingExplode(fx.pos); break;
                    }
                }
                break;
            }
            case "GAME_OVER":
            {
                GameOverPayload go = JsonUtility.FromJson<GameOverPayload>(json);
                if (go != null && BattleManager.Instance != null)
                {
                    BattleManager.Instance.ApplyRemoteGameOver(go.winnerId);
                }
                break;
            }
        }
    }

    private void ApplySnapshotOnClient(SnapshotPayload snap)
    {
        BattleManager bm = BattleManager.Instance;
        if (bm == null) return;

        foreach (PlayerSnap ps in snap.players)
        {
            bm.ApplyRemotePlayerState(ps.id, ps.energy, ps.income, ps.requisition, ps.tier, ps.defeated, ps.upgrades, ps.readySquads);
        }

        seenBuildingIds.Clear();
        foreach (BuildingSnap bs in snap.buildings)
        {
            seenBuildingIds.Add(bs.id);
            if (!buildingsById.TryGetValue(bs.id, out Building b) || b == null)
            {
                BuildingData bd = RTSContentRegistry.FindBuilding(bs.dataKey);
                if (bd == null) continue;
                b = Building.SpawnRemote(bd, bs.owner, bs.pos, Quaternion.Euler(0f, bs.rotY, 0f), bs.constructed, bs.id);
                if (b == null) continue;
            }

            b.ApplyRemoteState(bs.hp, bs.maxHp, bs.constructed, bs.buildProg, bs.prodProg, bs.remTime, bs.queueKeys, bs.queueIsUpgrade);

            if (bs.owner == bm.LocalPlayerId && b.Data != null && b.Data.keepsPlayerAlive)
            {
                bm.SetRemoteMainBuilding(bs.owner, b);
                if (!clientCameraFocused)
                {
                    clientCameraFocused = true;
                    RTSCameraController cam = FindFirstObjectByType<RTSCameraController>();
                    if (cam != null) cam.FocusOn(b.transform.position);
                }
            }
        }

        var deadBuildings = new List<Building>();
        foreach (var kv in buildingsById)
        {
            if (kv.Value == null || !seenBuildingIds.Contains(kv.Key))
            {
                deadBuildings.Add(kv.Value);
            }
        }
        foreach (Building db in deadBuildings)
        {
            if (db != null)
            {
                UnregisterBuilding(db);
                Destroy(db.gameObject);
            }
        }

        seenSquadIds.Clear();
        foreach (SquadSnap ss in snap.squads)
        {
            seenSquadIds.Add(ss.id);
            if (!squadsById.TryGetValue(ss.id, out Squad s) || s == null)
            {
                UnitData ud = RTSContentRegistry.FindUnit(ss.dataKey);
                if (ud == null) continue;
                s = Squad.SpawnRemote(ud, ss.owner, ss.pos, ss.id);
                if (s == null) continue;
            }

            s.SyncRemoteMembers(ss.members.Count, i => ss.members[i].id, i => ss.members[i].pos, i => ss.members[i].rotY, (u, i) =>
            {
                UnitSnap us = ss.members[i];
                u.ApplyRemoteState(us.pos, us.rotY, us.hp, us.maxHp, us.animSpeed, us.animFlags, us.wakeRem);
            });

            Health focusTarget = ResolveTargetHealth(ss.focusTargetId, ss.focusIsBuilding);
            Building site = ss.buildSiteId > 0 && buildingsById.TryGetValue(ss.buildSiteId, out Building foundSite) ? foundSite : null;
            StrategicPoint capPoint = GetStrategicPointByIndex(ss.capturePointIdx);

            s.ApplyRemoteSquadState(
                (CombatMode)ss.mode,
                ss.reinforceQueue,
                ss.reinforceProg,
                ss.reinforceRem,
                ss.jumpCd,
                ss.pulseCd,
                ss.walkingToJump,
                ss.isBuilding,
                site,
                ss.isWorking,
                capPoint,
                focusTarget);
        }

        var deadSquads = new List<Squad>();
        foreach (var kv in squadsById)
        {
            if (kv.Value == null || !seenSquadIds.Contains(kv.Key))
            {
                deadSquads.Add(kv.Value);
            }
        }
        foreach (Squad ds in deadSquads)
        {
            if (ds != null)
            {
                UnregisterSquad(ds);
                Destroy(ds.gameObject);
            }
        }

        EnsureSortedPoints();
        foreach (PointSnap ps in snap.points)
        {
            StrategicPoint sp = GetStrategicPointByIndex(ps.idx);
            if (sp == null) continue;
            Building post = ps.postBuildingId > 0 && buildingsById.TryGetValue(ps.postBuildingId, out Building b) ? b : null;
            sp.ApplyRemoteState(ps.owner, ps.flagPlayer, ps.flagProg, post);
        }
    }

    private bool TryGetOwnedSquad(int squadId, int ownerId, out Squad squad)
    {
        if (squadsById.TryGetValue(squadId, out squad) && squad != null && squad.PlayerId == ownerId)
        {
            return true;
        }
        squad = null;
        return false;
    }

    private bool TryGetOwnedBuilding(int buildingId, int ownerId, out Building building)
    {
        if (buildingsById.TryGetValue(buildingId, out building) && building != null && building.PlayerId == ownerId)
        {
            return true;
        }
        building = null;
        return false;
    }

    private Health ResolveTargetHealth(int targetId, bool isBuilding)
    {
        if (targetId <= 0) return null;
        if (isBuilding)
        {
            return buildingsById.TryGetValue(targetId, out Building b) && b != null ? b.Health : null;
        }
        return unitsById.TryGetValue(targetId, out RTSUnit u) && u != null ? u.Health : null;
    }

    private void OnGUI()
    {
        if (string.IsNullOrEmpty(disconnectBannerText)) return;

        float w = 480f;
        float h = 150f;
        Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.Box(box, "");
        GUI.Label(new Rect(box.x + 20f, box.y + 24f, box.width - 40f, 54f), $"Сетевое соединение прервано:\n{disconnectBannerText}");
        if (GUI.Button(new Rect(box.x + 140f, box.y + 92f, 200f, 38f), "В главное меню"))
        {
            Time.timeScale = 1f;
            RTSNetManager.Instance?.LeaveSession();
            SceneManager.LoadScene("MainMenu");
        }
    }
}
