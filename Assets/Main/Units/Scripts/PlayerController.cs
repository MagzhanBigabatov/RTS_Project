using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Ввод игрока: выделение отрядов и зданий, приказы (ПКМ и горячие клавиши M/S/A/R/B/Q/W/E),
// режим выбора цели стрельбы (кнопка A) и выбор места для стройки.
// Управляет игроком BattleManager.LocalPlayerId. F1 / F2 — переключение Player1 / Player2.
public class PlayerController : MonoBehaviour
{
    public enum CommandMode
    {
        None,
        Move,
        FocusAttack,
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

    // Просмотр чужого отряда/здания по ЛКМ (только информация в HUD, без права отдавать приказы).
    private Squad inspectedEnemySquad;
    private Building inspectedEnemyBuilding;

    private bool isSelecting;
    private bool isDragging;
    private Vector2 dragStartPosition;
    private Vector2 pointerPosition;

    // Режим выбора места для здания (после нажатия кнопки постройки).
    private SquadBuilder placingBuilder;
    private BuildingData placingBuilding;

    // Режим приказа с кнопки HUD или горячей клавиши (A — фокус цели, M — движение).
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
    public bool IsPlacingBuilding => placingBuilder != null;
    public BuildingData PlacingBuilding => placingBuilding;

    private void Awake()
    {
        Instance = this;

        if (worldCamera == null)
        {
            worldCamera = Camera.main;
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

        // Пока выбираем место для здания, обычное выделение не работает.
        if (placingBuilder != null)
        {
            HandlePlacementInput();
            return;
        }

        // Режимы приказов с правой панели HUD (A — выбор цели стрельбы, M — движение).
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

    // ---------- F1 / F2 ----------

    private void HandlePlayerSwitch()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || BattleManager.Instance == null) return;

        // F2 — переключает по кругу: Player1 → Player2 → Player1 ...  F1 — сразу к Player1.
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

    // ---------- горячие клавиши приказов (A, M, S, R, B, Q/W/E, X, Esc) ----------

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

            if (kb.rKey.wasPressedThisFrame && PrimarySquad != null && PrimarySquad.Data.CanReinforce)
            {
                PrimarySquad.RequestReinforce();
                return;
            }

            if (kb.bKey.wasPressedThisFrame && PrimarySquad != null && PrimarySquad.Builder != null)
            {
                var buildables = PrimarySquad.Data.buildableBuildings;
                if (buildables != null && buildables.Count > 0 && buildables[0] != null)
                {
                    BeginBuildPlacement(PrimarySquad.Builder, buildables[0]);
                }
                return;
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
            }

            if (kb.xKey.wasPressedThisFrame)
            {
                selectedBuilding.CancelLastOrder();
            }
        }
    }

    // ---------- режимы приказов с HUD / горячих клавиш ----------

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

    private void HandleCommandModeInput()
    {
        if (selectedSquads.Count == 0)
        {
            commandMode = CommandMode.None;
            return;
        }

        if (IsPointerOverUI()) return;

        // ПКМ отменяет режим выбора цели / движения.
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
                    anyShooter |= s.Data.weapon.CanShoot;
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

    // Поиск врага под курсором (прямой луч + небольшой радиус захвата вокруг точки клика для удобства).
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

    // ---------- стройка ----------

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

        // Если место не подошло, остаёмся в режиме выбора — можно кликнуть ещё раз.
        if (placingBuilder.TryStartBuild(placingBuilding, hit.point))
        {
            placingBuilder = null;
            placingBuilding = null;
        }
    }

    // ---------- выделение ----------

    private void HandleSelectionInput()
    {
        // Клик по кнопкам HUD не должен сбрасывать выделение.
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

    // Клик: по бойцу — выделяется весь его отряд, по своему зданию — здание.
    private void SelectAtPointer()
    {
        ClearSelection();

        // Берём первый отряд или здание на луче, даже если перед ним стена.
        if (!TryGetSelectable(pointerPosition, out Building building, out RTSUnit unit)) return;

        int owner = building != null ? building.PlayerId : unit.PlayerId;
        if (owner != PlayerId)
        {
            // Врага в тумане войны нельзя выделить или посмотреть.
            Vector3 enemyPos = building != null ? building.transform.position : unit.transform.position;
            if (FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsPositionVisible(enemyPos))
            {
                return;
            }

            // Показываем врага в HUD (ХП, броня, оружие), но управлять им нельзя.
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

    // Рамка: все свои отряды, у которых хоть один боец внутри. Главный — ближайший к началу рамки.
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

    // Уничтоженные отряды и здания убираем из выделения.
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

        if (selectedSquads.Count == 0 && commandMode != CommandMode.None)
        {
            commandMode = CommandMode.None;
        }
    }

    // ---------- приказы (ПКМ) ----------

    private void IssueCommand(Vector2 position)
    {
        if (selectedSquads.Count == 0) return;

        // ПКМ по врагу (боец или здание) — атака + красное кольцо под целью.
        // Строители и отряды без оружия просто подойдут к цели.
        if (TryGetSelectable(position, out Building building, out RTSUnit unit))
        {
            Health target = building != null ? building.Health : unit.Health;
            if (target != null && target.PlayerId != PlayerId &&
                (FogOfWarManager.Instance == null || FogOfWarManager.Instance.IsPositionVisible(target.transform.position)))
            {
                bool anyShooter = false;
                foreach (Squad s in selectedSquads)
                {
                    s.Attack(target);
                    anyShooter |= s.Data.weapon.CanShoot;
                }

                if (anyShooter) OrderMarker.ShowAttack(target);
                else OrderMarker.ShowMove(target.transform.position);
                return;
            }
        }

        if (!TryGetHit(position, out RaycastHit hit)) return;

        CommandPoint commandPoint = hit.collider.GetComponentInParent<CommandPoint>();
        Vector3 point = commandPoint != null ? commandPoint.WorldPosition : hit.point;

        // ПКМ по земле — движение + зелёное кольцо в точке.
        MoveSelected(point);
        OrderMarker.ShowMove(point);
        RTSAudioManager.PlayOrderMove();
    }

    // Несколько отрядов встают в ряд, чтобы не толкаться в одной точке.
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

    // ---------- помощники ----------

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
