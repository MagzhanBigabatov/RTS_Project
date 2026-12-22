using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    public enum CommandMode
    {
        None,
        Move,
        FocusAttack,
        Jump,
        Deploy,
    }

    public static PlayerController Instance { get; private set; }

    [Header("Input Actions")]
    [SerializeField] private InputActionReference selectAction;
    [SerializeField] private InputActionReference commandAction;
    [SerializeField] private InputActionReference pointerPositionAction;

    [Header("Scene")]
    [SerializeField] private Camera worldCamera;
    [SerializeField] private LayerMask raycastMask = ~0;

    [Header("Selection")]
    [SerializeField, Min(1f)] private float dragThreshold = 10f;

    private readonly List<Squad> selectedSquads = new();
    private Building selectedBuilding;

    private Squad inspectedEnemySquad;
    private Building inspectedEnemyBuilding;

    private bool isSelecting;
    private bool isDragging;
    private Vector2 dragStartPosition;
    private Vector2 pointerPosition;

    private SquadBuilder placingBuilder;
    private BuildingData placingBuilding;

    private CommandMode commandMode = CommandMode.None;

    public int PlayerId => BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : 0;
    public IReadOnlyList<Squad> SelectedSquads => selectedSquads;
    public Squad PrimarySquad => selectedSquads.Count > 0 ? selectedSquads[0] : null;
    public Building SelectedBuilding => selectedBuilding;
    public Squad InspectedEnemySquad => inspectedEnemySquad;
    public Building InspectedEnemyBuilding => inspectedEnemyBuilding;

    public CommandMode CurrentMode => commandMode;
    public bool IsFocusAttackMode => commandMode == CommandMode.FocusAttack;
    public bool IsMoveMode => commandMode == CommandMode.Move;
    public bool IsJumpMode => commandMode == CommandMode.Jump;
    public bool IsDeployMode => commandMode == CommandMode.Deploy;
    public UnitData DeployUnit { get; private set; }
    public bool IsPlacingBuilding => placingBuilder != null;
    public BuildingData PlacingBuilding => placingBuilding;

    private void Awake()
    {
        Instance = this;

        if (worldCamera == null)
        {
            worldCamera = Camera.main;
        }

        // Рамка под здание при выборе места для стройки.
        if (GetComponent<PlacementGhost>() == null)
        {
            gameObject.AddComponent<PlacementGhost>();
        }

        // Круг дальности прыжка.
        if (GetComponent<JumpTargeting>() == null)
        {
            gameObject.AddComponent<JumpTargeting>();
        }
    }

    private void OnEnable()
    {
        SetActionEnabled(selectAction, true);
        SetActionEnabled(commandAction, true);
        SetActionEnabled(pointerPositionAction, true);
    }

    private void OnDisable()
    {
        SetActionEnabled(selectAction, false);
        SetActionEnabled(commandAction, false);
        SetActionEnabled(pointerPositionAction, false);
    }

    private static void SetActionEnabled(InputActionReference reference, bool enabled)
    {
        if (reference == null || reference.action == null) return;
        if (enabled) reference.action.Enable();
        else reference.action.Disable();
    }

    private void Update()
    {
        HandlePlayerSwitch();

        if (worldCamera == null)
        {
            worldCamera = Camera.main;
        }

        if (worldCamera == null ||
            selectAction?.action == null ||
            commandAction?.action == null ||
            pointerPositionAction?.action == null)
        {
            return;
        }

        pointerPosition = pointerPositionAction.action.ReadValue<Vector2>();
        CleanupSelection();
        HandleCommandHotkeys();

        if (placingBuilder != null)
        {
            HandlePlacementInput();
            return;
        }

        if (commandMode != CommandMode.None)
        {
            HandleCommandModeInput();
            return;
        }

        HandleSelectionInput();

        if (commandAction.action.WasPressedThisFrame() && !IsPointerOverUI())
        {
            IssueCommand(pointerPosition);
        }
    }

    private void HandlePlayerSwitch()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || BattleManager.Instance == null) return;

        int id = -1;
        if (kb.f1Key.wasPressedThisFrame) id = 0;
        if (kb.f2Key.wasPressedThisFrame) id = (PlayerId + 1) % BattleManager.Instance.PlayerCount;

        if (id >= 0 && id != PlayerId)
        {
            ClearSelection();
            CancelCommandMode();
            BattleManager.Instance.SetLocalPlayer(id);
        }
    }

    private void HandleCommandHotkeys()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            CancelCommandMode();
            return;
        }

        if (selectedSquads.Count > 0)
        {
            if (kb.aKey.wasPressedThisFrame)
            {
                BeginFocusAttackMode();
                return;
            }

            if (kb.mKey.wasPressedThisFrame)
            {
                BeginMoveMode();
                return;
            }

            if (kb.sKey.wasPressedThisFrame)
            {
                IssueStopCommand();
                return;
            }

            if (kb.fKey.wasPressedThisFrame)
            {
                foreach (Squad s in selectedSquads) if (s != null) s.ToggleCombatMode();
                return;
            }

            SkillData jump = PrimarySquad != null ? PrimarySquad.JumpSkill : null;
            if (jump != null && jump.hotkey != Key.None && kb[jump.hotkey].wasPressedThisFrame)
            {
                BeginJumpMode();
                return;
            }

            SkillData pulse = PrimarySquad != null ? PrimarySquad.PulseSkill : null;
            if (pulse != null && pulse.hotkey != Key.None && kb[pulse.hotkey].wasPressedThisFrame)
            {
                PulseSelected();
                return;
            }

            if (kb.rKey.wasPressedThisFrame && PrimarySquad != null && PrimarySquad.CanEverReinforce)
            {
                PrimarySquad.RequestReinforce();
                return;
            }

            // Постройки строителя: B, G, H, J — по порядку в списке buildableBuildings.
            if (PrimarySquad != null && PrimarySquad.Builder != null)
            {
                int slot = kb.bKey.wasPressedThisFrame ? 0 : kb.gKey.wasPressedThisFrame ? 1 :
                           kb.hKey.wasPressedThisFrame ? 2 : kb.jKey.wasPressedThisFrame ? 3 : -1;
                var buildables = PrimarySquad.Data.buildableBuildings;
                if (slot >= 0 && buildables != null && slot < buildables.Count && buildables[slot] != null)
                {
                    BeginBuildPlacement(PrimarySquad.Builder, buildables[slot]);
                    return;
                }
            }
        }
        else if (selectedBuilding != null && selectedBuilding.Data != null)
        {
            var units = selectedBuilding.Data.producibleUnits;
            if (units != null)
            {
                if (kb.qKey.wasPressedThisFrame && units.Count > 0) selectedBuilding.Order(units[0]);
                else if (kb.wKey.wasPressedThisFrame && units.Count > 1) selectedBuilding.Order(units[1]);
                else if (kb.eKey.wasPressedThisFrame && units.Count > 2) selectedBuilding.Order(units[2]);
                else if (kb.rKey.wasPressedThisFrame && units.Count > 3) selectedBuilding.Order(units[3]);
                else if (kb.tKey.wasPressedThisFrame && units.Count > 4) selectedBuilding.Order(units[4]);
            }

            // Исследования (Тир, улучшения): Z, C, V, N.
            var ups = selectedBuilding.Data.researchableUpgrades;
            if (ups != null)
            {
                if (kb.zKey.wasPressedThisFrame && ups.Count > 0) selectedBuilding.Research(ups[0]);
                else if (kb.cKey.wasPressedThisFrame && ups.Count > 1) selectedBuilding.Research(ups[1]);
                else if (kb.vKey.wasPressedThisFrame && ups.Count > 2) selectedBuilding.Research(ups[2]);
                else if (kb.nKey.wasPressedThisFrame && ups.Count > 3) selectedBuilding.Research(ups[3]);
            }

            if (kb.xKey.wasPressedThisFrame)
            {
                selectedBuilding.CancelLastOrder();
            }
        }
    }

    public void BeginFocusAttackMode()
    {
        if (selectedSquads.Count == 0) return;

        placingBuilder = null;
        placingBuilding = null;
        isSelecting = false;
        isDragging = false;
        commandMode = CommandMode.FocusAttack;
        Debug.Log("[A] Выбор цели стрельбы: ЛКМ по врагу — фокус цели, ПКМ/Esc — отмена.");
    }

    public void BeginMoveMode()
    {
        if (selectedSquads.Count == 0) return;

        placingBuilder = null;
        placingBuilding = null;
        isSelecting = false;
        isDragging = false;
        commandMode = CommandMode.Move;
    }

    // Скилл «прыжок»: показать круг и ждать ПКМ по точке приземления.
    public void BeginJumpMode()
    {
        if (!AnySquadCanJump()) return;

        placingBuilder = null;
        placingBuilding = null;
        isSelecting = false;
        isDragging = false;
        commandMode = CommandMode.Jump;
    }

    private bool AnySquadCanJump()
    {
        foreach (Squad s in selectedSquads) if (s != null && s.CanJump(out _)) return true;
        return false;
    }

    // ПКМ — прыгнуть, ЛКМ — отмена.
    private void HandleJumpInput()
    {
        if (!AnySquadCanJump() || selectAction.action.WasPressedThisFrame())
        {
            commandMode = CommandMode.None;
            return;
        }

        if (commandAction.action.WasPressedThisFrame() && TryGetHit(pointerPosition, out RaycastHit hit)) JumpSelected(hit.point);
    }

    private void JumpSelected(Vector3 point)
    {
        List<Squad> jumpers = selectedSquads.FindAll(s => s != null && s.CanJump(out _));
        if (jumpers.Count == 0) return;

        Vector3 forward = point - jumpers[0].Center;
        forward.y = 0f;
        Vector3 right = forward.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, forward.normalized) : Vector3.right;
        bool any = false;

        // Несколько отрядов садятся рядом, а не друг в друга.
        for (int i = 0; i < jumpers.Count; i++)
        {
            Squad s = jumpers[i];
            float width = Mathf.Ceil(Mathf.Sqrt(Mathf.Max(1, s.Count))) * s.Data.formationSpacing + 2f;
            any |= s.OrderJump(point + right * ((i - (jumpers.Count - 1) * 0.5f) * width));
        }

        if (!any) return; // сюда нельзя — круг остаётся, можно выбрать другую точку
        commandMode = CommandMode.None;
        OrderMarker.ShowMove(point);
        RTSAudioManager.PlayOrderMove();
    }

    // Solar Pulse: применяется сразу, точку выбирать не нужно. Если Лордов несколько — первый, у кого скилл готов.
    public void PulseSelected()
    {
        CancelCommandMode();
        foreach (Squad s in selectedSquads)
        {
            if (s != null && s.OrderPulse()) return;
        }
    }

    public void IssueStopCommand()
    {
        CancelCommandMode();
        foreach (Squad s in selectedSquads)
        {
            if (s != null) s.Stop();
        }
    }

    public void CancelCommandMode()
    {
        commandMode = CommandMode.None;
        placingBuilder = null;
        placingBuilding = null;
    }

    public void SelectSquadOnly(Squad squad)
    {
        if (squad == null || squad.PlayerId != PlayerId) return;
        ClearSelection();
        CancelCommandMode();
        AddSquad(squad);
    }

    // Призыв готового отряда (иконка над панелью): ЛКМ по видимой точке — поставить, ПКМ/Esc — отмена.
    public void BeginDeployMode(UnitData unit)
    {
        if (unit == null) return;

        bool sameAgain = IsDeployMode && DeployUnit == unit;
        CancelCommandMode();
        if (sameAgain) return; // повторный клик по иконке — отмена

        isSelecting = false;
        isDragging = false;
        DeployUnit = unit;
        commandMode = CommandMode.Deploy;
    }

    private void HandleDeployInput()
    {
        if (IsPointerOverUI()) return;

        if (commandAction.action.WasPressedThisFrame())
        {
            commandMode = CommandMode.None;
            return;
        }

        if (!selectAction.action.WasPressedThisFrame() || !TryGetHit(pointerPosition, out RaycastHit hit)) return;

        // В тумане или на скале — остаёмся в режиме, можно выбрать другую точку.
        Squad squad = BattleManager.Instance != null ? BattleManager.Instance.DeploySquad(PlayerId, DeployUnit, hit.point) : null;
        if (squad == null) return;

        commandMode = CommandMode.None;
        OrderMarker.ShowMove(hit.point);
    }

    private void HandleCommandModeInput()
    {
        if (commandMode == CommandMode.Deploy)
        {
            HandleDeployInput();
            return;
        }

        if (selectedSquads.Count == 0)
        {
            commandMode = CommandMode.None;
            return;
        }

        if (IsPointerOverUI()) return;

        if (commandMode == CommandMode.Jump)
        {
            HandleJumpInput();
            return;
        }

        if (commandAction.action.WasPressedThisFrame())
        {
            commandMode = CommandMode.None;
            return;
        }

        if (!selectAction.action.WasPressedThisFrame())
        {
            return;
        }

        if (commandMode == CommandMode.FocusAttack)
        {
            Health enemy = FindEnemyAtPointer(pointerPosition);
            if (enemy != null)
            {
                bool anyShooter = false;
                foreach (Squad s in selectedSquads)
                {
                    s.FocusAttack(enemy);
                    anyShooter |= s.CanFight;
                }

                if (anyShooter) OrderMarker.ShowAttack(enemy);
                else OrderMarker.ShowMove(enemy.transform.position);

                RTSAudioManager.PlayOrderFocus();
                Debug.Log($"[A] Фокус цели установлен: {enemy.name} (юниты не отвлекаются).");
                commandMode = CommandMode.None;
            }
            else
            {
                Debug.Log("[A] Кликните ЛКМ по вражескому юниту или зданию (ПКМ/Esc — отмена).");
            }
            return;
        }

        if (commandMode == CommandMode.Move)
        {
            if (TryGetHit(pointerPosition, out RaycastHit hit))
            {
                CommandPoint cp = hit.collider.GetComponentInParent<CommandPoint>();
                Vector3 point = cp != null ? cp.WorldPosition : hit.point;
                MoveSelected(point);
                OrderMarker.ShowMove(point);
                commandMode = CommandMode.None;
            }
        }
    }

    private Health FindEnemyAtPointer(Vector2 position)
    {
        if (TryGetSelectable(position, out Building building, out RTSUnit unit))
        {
            Health direct = building != null ? building.Health : unit.Health;
            if (direct != null && !direct.IsDead && direct.PlayerId != PlayerId &&
                (FogOfWarManager.Instance == null || FogOfWarManager.Instance.IsPositionVisible(direct.transform.position)))
            {
                return direct;
            }
        }

        if (TryGetHit(position, out RaycastHit hit))
        {
            Health nearest = Health.FindNearestEnemy(PlayerId, hit.point, 2.2f);
            if (nearest != null &&
                (FogOfWarManager.Instance == null || FogOfWarManager.Instance.IsPositionVisible(nearest.transform.position)))
            {
                return nearest;
            }
        }

        return null;
    }

    // Точка земли под курсором — для рамки здания при выборе места.
    public bool TryGetPointerGroundPoint(out Vector3 point)
    {
        point = Vector3.zero;
        if (worldCamera == null || !TryGetHit(pointerPosition, out RaycastHit hit)) return false;
        point = hit.point;
        return true;
    }

    public void BeginBuildPlacement(SquadBuilder builder, BuildingData building)
    {
        if (builder == null || building == null) return;

        commandMode = CommandMode.None;
        placingBuilder = builder;
        placingBuilding = building;
        isSelecting = false;
        isDragging = false;

        Debug.Log($"Выберите место для {building.buildingName}: ЛКМ — построить, ПКМ — отмена.");
    }

    private void HandlePlacementInput()
    {
        if (IsPointerOverUI()) return;

        if (commandAction.action.WasPressedThisFrame())
        {
            placingBuilder = null;
            placingBuilding = null;
            Debug.Log("Строительство отменено.");
            return;
        }

        if (!selectAction.action.WasPressedThisFrame() || !TryGetHit(pointerPosition, out RaycastHit hit))
        {
            return;
        }

        if (placingBuilder.TryStartBuild(placingBuilding, hit.point))
        {
            placingBuilder = null;
            placingBuilding = null;
        }
    }

    private void HandleSelectionInput()
    {
        if (selectAction.action.WasPressedThisFrame() && !IsPointerOverUI())
        {
            isSelecting = true;
            isDragging = false;
            dragStartPosition = pointerPosition;
        }

        if (isSelecting && Vector2.Distance(dragStartPosition, pointerPosition) >= dragThreshold)
        {
            isDragging = true;
        }

        if (selectAction.action.WasReleasedThisFrame() && isSelecting)
        {
            if (isDragging) SelectInRectangle();
            else SelectAtPointer();

            isSelecting = false;
            isDragging = false;
        }
    }

    private void SelectAtPointer()
    {
        ClearSelection();

        if (!TryGetSelectable(pointerPosition, out Building building, out RTSUnit unit)) return;

        int owner = building != null ? building.PlayerId : unit.PlayerId;
        if (owner != PlayerId)
        {
            Vector3 enemyPos = building != null ? building.transform.position : unit.transform.position;
            if (FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsPositionVisible(enemyPos))
            {
                return;
            }

            if (building != null) inspectedEnemyBuilding = building;
            else if (unit.Squad != null) inspectedEnemySquad = unit.Squad;
            return;
        }

        if (building != null)
        {
            selectedBuilding = building;
            RTSAudioManager.PlaySelect();
        }
        else if (unit.Squad != null)
        {
            AddSquad(unit.Squad);
            RTSAudioManager.PlaySelect();
        }
    }

    private Building FindOwnSiteAtPointer(Vector2 position)
    {
        Ray ray = worldCamera.ScreenPointToRay(position);
        foreach (RaycastHit h in Physics.RaycastAll(ray, 5000f, raycastMask))
        {
            Building b = h.collider.GetComponentInParent<Building>();
            if (b != null && b.PlayerId == PlayerId && !b.IsConstructed) return b;
        }

        if (!TryGetHit(position, out RaycastHit ground)) return null;

        foreach (Building b in Building.All)
        {
            if (b == null || b.IsConstructed || b.PlayerId != PlayerId || b.Health == null) continue;
            Collider c = b.Health.MainCollider;
            if (c == null) continue;

            Bounds bb = c.bounds;
            bb.Expand(new Vector3(1f, 0f, 1f));
            Vector3 p = ground.point;
            if (p.x > bb.min.x && p.x < bb.max.x && p.z > bb.min.z && p.z < bb.max.z) return b;
        }

        return null;
    }

    private bool TryGetSelectable(Vector2 position, out Building building, out RTSUnit unit)
    {
        building = null;
        unit = null;

        RaycastHit[] hits = Physics.RaycastAll(worldCamera.ScreenPointToRay(position), 5000f, raycastMask);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit h in hits)
        {
            building = h.collider.GetComponentInParent<Building>();
            if (building != null) return true;

            unit = h.collider.GetComponentInParent<RTSUnit>();
            if (unit != null) return true;
        }

        return false;
    }

    private void SelectInRectangle()
    {
        ClearSelection();

        Rect rect = GetScreenRect(dragStartPosition, pointerPosition);
        var found = new List<(Squad squad, float dist)>();

        foreach (Squad squad in Squad.All)
        {
            if (squad.PlayerId != PlayerId) continue;

            float best = float.MaxValue;
            foreach (RTSUnit m in squad.Members)
            {
                Vector3 sp = worldCamera.WorldToScreenPoint(m.transform.position);
                if (sp.z > 0f && rect.Contains(new Vector2(sp.x, sp.y)))
                {
                    best = Mathf.Min(best, Vector2.Distance(dragStartPosition, sp));
                }
            }

            if (best < float.MaxValue) found.Add((squad, best));
        }

        found.Sort((a, b) => a.dist.CompareTo(b.dist));
        foreach (var f in found) AddSquad(f.squad);
    }

    private void AddSquad(Squad squad)
    {
        if (squad == null || selectedSquads.Contains(squad)) return;

        selectedSquads.Add(squad);
        squad.SetSelected(true);
    }

    private void ClearSelection()
    {
        foreach (Squad s in selectedSquads)
        {
            if (s != null) s.SetSelected(false);
        }

        selectedSquads.Clear();
        selectedBuilding = null;
        inspectedEnemySquad = null;
        inspectedEnemyBuilding = null;
    }

    private void CleanupSelection()
    {
        selectedSquads.RemoveAll(s => s == null);
        if (selectedBuilding == null) selectedBuilding = null;
        if (inspectedEnemySquad == null ||
            (FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsPositionVisible(inspectedEnemySquad.Center)))
        {
            inspectedEnemySquad = null;
        }

        if (inspectedEnemyBuilding == null ||
            (FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsPositionVisible(inspectedEnemyBuilding.transform.position)))
        {
            inspectedEnemyBuilding = null;
        }

        if (placingBuilder == null && placingBuilding != null)
        {
            placingBuilding = null;
        }

        // Призыву выделенный отряд не нужен, остальным режимам — нужен.
        if (selectedSquads.Count == 0 && commandMode != CommandMode.None && commandMode != CommandMode.Deploy)
        {
            commandMode = CommandMode.None;
        }
    }

    private void IssueCommand(Vector2 position)
    {
        if (selectedSquads.Count == 0) return;

        // ПКМ по своему недострою — строители идут достраивать, остальные просто подходят.
        // Ищем недострой по всему лучу (даже если перед ним стоит свой юнит) и по точке на земле под ним.
        Building site = FindOwnSiteAtPointer(position);
        if (site != null)
        {
            bool anyBuilder = false;
            foreach (Squad s in selectedSquads)
            {
                if (s.Builder != null) { s.Builder.OrderBuild(site); anyBuilder = true; }
                else s.Move(site.transform.position);
            }

            OrderMarker.ShowMove(site.transform.position);
            if (anyBuilder) Debug.Log($"Приказ достраивать {site.Data.buildingName}.");
            RTSAudioManager.PlayOrderMove();
            return;
        }

        if (TryGetSelectable(position, out Building building, out RTSUnit unit))
        {
            if (building != null && building.PlayerId == PlayerId && !building.IsConstructed)
            {
                bool anyBuilder = false;
                foreach (Squad s in selectedSquads)
                {
                    if (s.Builder != null) { s.Builder.OrderBuild(building); anyBuilder = true; }
                    else s.Move(building.transform.position);
                }

                OrderMarker.ShowMove(building.transform.position);
                if (anyBuilder) Debug.Log($"Приказ достраивать {building.Data.buildingName}.");
                RTSAudioManager.PlayOrderMove();
                return;
            }

            Health target = building != null ? building.Health : unit.Health;
            if (target != null && target.PlayerId != PlayerId &&
                (FogOfWarManager.Instance == null || FogOfWarManager.Instance.IsPositionVisible(target.transform.position)))
            {
                bool anyShooter = false;
                foreach (Squad s in selectedSquads)
                {
                    s.Attack(target);
                    anyShooter |= s.CanFight;
                }

                if (anyShooter) OrderMarker.ShowAttack(target);
                else OrderMarker.ShowMove(target.transform.position);
                return;
            }
        }

        if (!TryGetHit(position, out RaycastHit hit)) return;

        // ПКМ по стратегической точке — захват отрядами, которые это умеют; остальные просто подходят.
        StrategicPoint strategicPoint = StrategicPoint.FindAt(hit.point);
        if (strategicPoint != null)
        {
            CaptureWithSelected(strategicPoint);
            return;
        }

        CommandPoint commandPoint = hit.collider.GetComponentInParent<CommandPoint>();
        Vector3 point = commandPoint != null ? commandPoint.WorldPosition : hit.point;

        MoveSelected(point);
        OrderMarker.ShowMove(point);
        RTSAudioManager.PlayOrderMove();
    }

    private void CaptureWithSelected(StrategicPoint point)
    {
        bool canCapture = point.CanBeCapturedBy(PlayerId, out string reason);
        bool anyCapturer = false;

        foreach (Squad s in selectedSquads)
        {
            s.Capture(point);
            anyCapturer |= s.Data.canCapturePoints;
        }

        OrderMarker.ShowMove(point.transform.position);
        RTSAudioManager.PlayOrderMove();

        if (!canCapture) Debug.Log($"Точку нельзя захватить: {reason}.");
        else if (!anyCapturer) Debug.Log("Выделенные отряды не умеют захватывать стратегические точки.");
        else Debug.Log("Приказ захватить стратегическую точку.");
    }

    private void MoveSelected(Vector3 point)
    {
        int n = selectedSquads.Count;
        Vector3 forward = point - selectedSquads[0].Center;
        forward.y = 0f;
        Vector3 right = forward.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, forward.normalized) : Vector3.right;

        for (int i = 0; i < n; i++)
        {
            Squad s = selectedSquads[i];
            float width = Mathf.Ceil(Mathf.Sqrt(Mathf.Max(1, s.Count))) * s.Data.formationSpacing + 2f;
            s.Move(point + right * ((i - (n - 1) * 0.5f) * width));
        }
    }

    private static bool IsPointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    private bool TryGetHit(Vector2 position, out RaycastHit hit)
    {
        return Physics.Raycast(worldCamera.ScreenPointToRay(position), out hit, 5000f, raycastMask);
    }

    private static Rect GetScreenRect(Vector2 a, Vector2 b)
    {
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    private void OnGUI()
    {
        if (!isSelecting || !isDragging) return;

        Rect rect = GetScreenRect(dragStartPosition, pointerPosition);
        rect.y = Screen.height - rect.y - rect.height;
        GUI.Box(rect, GUIContent.none);
    }
}
