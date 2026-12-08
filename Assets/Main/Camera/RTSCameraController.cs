using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class RTSCameraController : MonoBehaviour
{
    [Header("Movement Input")]
    [SerializeField] private InputActionReference moveAction;

    [Header("Camera Middle Mouse Input")]
    [SerializeField] private InputActionReference rotateAction;
    [SerializeField] private InputActionReference lookDeltaAction;

    [Header("Camera Zoom Input")]
    [SerializeField] private InputActionReference zoomAction;

    [Header("Camera")]
    [SerializeField] private Transform viewCamera;
    [SerializeField] private float moveSpeed = 38f;
    [SerializeField] private float smoothTime = 0.12f;

    [Header("Middle Mouse Pan & Alt-Rotate")]
    [Tooltip("Чувствительность перетаскивания карты средней кнопкой мыши (как в Dota 2 / SC2).")]
    [SerializeField] private float middleDragSpeed = 0.065f;
    [SerializeField] private float rotationSensitivity = 0.22f;
    [SerializeField] private float minPitch = 42f;
    [SerializeField] private float maxPitch = 64f;

    [Header("Edge Scrolling")]
    [Tooltip("Прокрутка камеры у края экрана. Курсор заперт в окне игры, Esc — отпустить, клик по окну — снова запереть.")]
    [SerializeField] private bool edgeScrollEnabled = true;
    [Tooltip("Ширина зоны у края экрана в пикселях.")]
    [SerializeField, Min(1f)] private float edgeSize = 18f;

    [Header("Zoom Settings")]
    [SerializeField] private float zoomSpeed = 4.5f;
    [SerializeField] private float minCameraHeight = 11f;
    [SerializeField] private float maxCameraHeight = 28f;

    [Header("Map Bounds (точка обзора на земле)")]
    [SerializeField] private bool clampToMap = true;
    [SerializeField] private Vector2 mapBoundsMin = new Vector2(-102f, -102f);
    [SerializeField] private Vector2 mapBoundsMax = new Vector2(102f, 102f);

    private Vector3 focusPoint;
    private float targetZoomHeight = 19f;
    private float currentZoomHeight = 19f;
    private Vector3 smoothVelocity;
    private bool middleDragActive;

    private float yaw;
    private float pitch;

    private void Awake()
    {
        if (viewCamera == null)
        {
            viewCamera = GetComponent<Camera>() != null
                ? transform
                : Camera.main != null ? Camera.main.transform : transform;
        }

        Vector3 angles = transform.eulerAngles;
        yaw = angles.y;
        pitch = angles.x;
        if (pitch > 180f) pitch -= 360f;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

        targetZoomHeight = Mathf.Clamp(19f, minCameraHeight, maxCameraHeight);
        currentZoomHeight = targetZoomHeight;

        Vector3 fwd = transform.forward;
        if (fwd.y < -0.1f)
        {
            float t = Mathf.Max(1f, transform.position.y / -fwd.y);
            focusPoint = transform.position + fwd * t;
        }
        else
        {
            focusPoint = new Vector3(transform.position.x, 0f, transform.position.z);
        }

        ClampFocusPoint();
        focusPoint.y = SampleGroundY(focusPoint);
    }

    private void OnEnable()
    {
        SetActionEnabled(moveAction, true);
        SetActionEnabled(rotateAction, true);
        SetActionEnabled(lookDeltaAction, true);
        SetActionEnabled(zoomAction, true);
    }

    private void OnDisable()
    {
        SetActionEnabled(moveAction, false);
        SetActionEnabled(rotateAction, false);
        SetActionEnabled(lookDeltaAction, false);
        SetActionEnabled(zoomAction, false);
    }

    private static void SetActionEnabled(InputActionReference actionReference, bool enabled)
    {
        if (actionReference == null || actionReference.action == null) return;
        if (enabled) actionReference.action.Enable();
        else actionReference.action.Disable();
    }

    private void Update()
    {
        UpdateCursorCapture();
        HandleMiddleMouse();
        HandleMovement();
        HandleZoom();
    }

    private void HandleMiddleMouse()
    {
        if (rotateAction == null || rotateAction.action == null ||
            lookDeltaAction == null || lookDeltaAction.action == null)
        {
            return;
        }

        if (rotateAction.action.WasPressedThisFrame())
        {
            bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            middleDragActive = !overUI;
        }

        if (!rotateAction.action.IsPressed())
        {
            middleDragActive = false;
            return;
        }

        if (!middleDragActive)
        {
            return;
        }

        Vector2 mouseDelta = lookDeltaAction.action.ReadValue<Vector2>();
        if (mouseDelta.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Keyboard kb = Keyboard.current;
        bool altHeld = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);

        if (altHeld)
        {
            yaw += mouseDelta.x * rotationSensitivity;
            pitch -= mouseDelta.y * rotationSensitivity;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }
        else
        {
            float zoomScale = Mathf.Max(0.5f, currentZoomHeight / 19f);
            Vector3 dragLocal = new Vector3(-mouseDelta.x, 0f, -mouseDelta.y);
            Vector3 dragWorld = Quaternion.Euler(0f, yaw, 0f) * dragLocal;
            focusPoint += dragWorld * (middleDragSpeed * zoomScale);
            ClampFocusPoint();
        }
    }

    private void HandleMovement()
    {
        Vector2 input = Vector2.zero;
        if (moveAction != null && moveAction.action != null)
        {
            input += moveAction.action.ReadValue<Vector2>();
        }

        input += GetEdgeScrollInput();

        Vector3 direction = new Vector3(input.x, 0f, input.y);
        if (direction.sqrMagnitude > 1f)
        {
            direction.Normalize();
        }

        Vector3 worldDirection = Quaternion.Euler(0f, yaw, 0f) * direction;
        focusPoint += worldDirection * moveSpeed * Time.deltaTime;

        ClampFocusPoint();
        float groundY = SampleGroundY(focusPoint);
        focusPoint.y = Mathf.Lerp(focusPoint.y, groundY, Time.deltaTime * 8f);
    }

    // Курсор заперт в окне игры (как в DoW). Esc — отпустить, клик по окну — снова запереть.
    private bool cursorCaptured = true;

    private void UpdateCursorCapture()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            cursorCaptured = false;
        }
        else if (!cursorCaptured && mouse != null && Application.isFocused &&
                 (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame) &&
                 IsInsideScreen(mouse.position.ReadValue(), 0f))
        {
            cursorCaptured = true;
        }

        CursorLockMode wanted = cursorCaptured && Application.isFocused ? CursorLockMode.Confined : CursorLockMode.None;
        if (Cursor.lockState != wanted) Cursor.lockState = wanted;
    }

    private static bool IsInsideScreen(Vector2 p, float margin)
    {
        return p.x >= -margin && p.y >= -margin && p.x <= Screen.width + margin && p.y <= Screen.height + margin;
    }

    private void OnApplicationFocus(bool focus)
    {
        if (!focus) Cursor.lockState = CursorLockMode.None;
    }

    private Vector2 GetEdgeScrollInput()
    {
        Mouse mouse = Mouse.current;

        if (!edgeScrollEnabled || !cursorCaptured || mouse == null || !Application.isFocused || middleDragActive)
        {
            return Vector2.zero;
        }

        Vector2 p = mouse.position.ReadValue();

        // В редакторе Unity курсор нельзя по-настоящему запереть в окне Game:
        // если он чуть вышел за край — тоже считаем это краем. Далеко за окном — не двигаемся.
        if (!IsInsideScreen(p, 80f))
        {
            return Vector2.zero;
        }

        Vector2 dir = Vector2.zero;
        if (p.x <= edgeSize) dir.x = -1f;
        else if (p.x >= Screen.width - edgeSize) dir.x = 1f;

        if (p.y <= edgeSize) dir.y = -1f;
        else if (p.y >= Screen.height - edgeSize) dir.y = 1f;

        return dir;
    }

    private void HandleZoom()
    {
        if (zoomAction == null || zoomAction.action == null)
        {
            return;
        }

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        Vector2 scroll = zoomAction.action.ReadValue<Vector2>();
        if (Mathf.Abs(scroll.y) < 0.01f)
        {
            return;
        }

        float scrollAmount = scroll.y;
        if (Mathf.Abs(scrollAmount) > 1f)
        {
            scrollAmount /= 120f;
        }

        targetZoomHeight = Mathf.Clamp(targetZoomHeight - scrollAmount * zoomSpeed, minCameraHeight, maxCameraHeight);
    }

    private void ClampFocusPoint()
    {
        if (!clampToMap) return;
        focusPoint.x = Mathf.Clamp(focusPoint.x, mapBoundsMin.x, mapBoundsMax.x);
        focusPoint.z = Mathf.Clamp(focusPoint.z, mapBoundsMin.y, mapBoundsMax.y);
    }

    private Vector3 ComputeDesiredCameraPosition()
    {
        Vector3 forward = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
        float dist = currentZoomHeight / Mathf.Max(0.25f, -forward.y);
        return focusPoint - forward * dist;
    }

    private static float SampleGroundY(Vector3 pos)
    {
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(pos.x, 120f, pos.z), Vector3.down, 240f);
        float bestY = 0f;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c.GetComponentInParent<RTSUnit>() != null || c.GetComponentInParent<Building>() != null)
            {
                continue;
            }

            if (!found || hits[i].point.y > bestY)
            {
                bestY = hits[i].point.y;
                found = true;
            }
        }

        return found ? bestY : 0f;
    }

    public void FocusOn(Vector3 point)
    {
        focusPoint = point;
        ClampFocusPoint();
        focusPoint.y = SampleGroundY(focusPoint);

        currentZoomHeight = targetZoomHeight;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        transform.position = ComputeDesiredCameraPosition();
        smoothVelocity = Vector3.zero;
    }

    private void LateUpdate()
    {
        currentZoomHeight = Mathf.Lerp(currentZoomHeight, targetZoomHeight, Time.deltaTime * 10f);
        Vector3 desired = ComputeDesiredCameraPosition();
        transform.position = Vector3.SmoothDamp(transform.position, desired, ref smoothVelocity, smoothTime);
    }
}
