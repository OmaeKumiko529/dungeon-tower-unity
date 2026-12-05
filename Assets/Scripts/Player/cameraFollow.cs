using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 摄像机跟随：保持固定的视角方向，平滑跟随角色。
/// 鼠标滚轮 / 手柄左右扳机可以拉近拉远，中键（或手柄右摇杆按下）恢复默认距离。
/// </summary>
[RequireComponent(typeof(Camera))]
public class cameraFollow : MonoBehaviour
{
    [Header("跟随目标")]
    [SerializeField] private Transform target;
    [Tooltip("注视点在角色位置上的偏移，用于抬高镜头对准上半身")]
    [SerializeField] private Vector3 targetOffset = new Vector3(0f, 0.55f, 0f);
    [SerializeField] private float smoothTime = 0.15f;

    [Header("缩放")]
    [Tooltip("默认观察距离（进入播放模式时的镜头距离）")]
    [SerializeField] private float defaultDistance = 5.5f;
    [SerializeField] private float minDistance = 3.5f;
    [SerializeField] private float maxDistance = 12f;
    [Tooltip("鼠标滚轮每一格的缩放距离")]
    [SerializeField] private float zoomStep = 0.6f;
    [SerializeField] private float zoomSmoothSpeed = 10f;
    [Tooltip("手柄扳机每秒缩放距离")]
    [SerializeField] private float triggerZoomSpeed = 6f;
    [SerializeField] private float triggerDeadzone = 0.08f;
    [SerializeField] private float lastScroll;

    private Vector3 viewDirection = Vector3.back;
    private Vector3 velocity;
    private float distance = 5.5f;
    private float targetDistance = 5.5f;
    private bool initialized;

    void Start()
    {
        Initialize();
    }

    /// <summary>初始化跟随参数（把镜头放到默认距离上）。</summary>
    public void Initialize()
    {
        if (target == null)
        {
            var player = FindAnyObjectByType<playerController>();
            if (player != null) target = player.transform;
        }

        if (target == null)
        {
            Debug.LogWarning("[cameraFollow] 没有找到跟随目标", this);
            enabled = false;
            return;
        }

        Vector3 focus = target.position + targetOffset;
        // 视角方向取自摄像机自身的朝向（-forward），与摄像机当前所在位置无关，保证重新初始化时构图一致
        viewDirection = -transform.forward;
        if (viewDirection.sqrMagnitude < 0.0001f) viewDirection = Vector3.back;
        viewDirection.Normalize();

        targetDistance = Mathf.Clamp(defaultDistance, minDistance, maxDistance);
        distance = targetDistance;
        transform.position = focus + viewDirection * distance;
        transform.rotation = Quaternion.LookRotation(focus - transform.position, Vector3.up);
        velocity = Vector3.zero;
        initialized = true;
    }

    /// <summary>把镜头恢复成默认距离。</summary>
    public void ResetZoom()
    {
        targetDistance = Mathf.Clamp(defaultDistance, minDistance, maxDistance);
    }

    void LateUpdate()
    {
        if (!initialized || target == null) return;

        ReadZoomInput();

        // 距离平滑过渡，再用 SmoothDamp 让镜头跟随
        distance = Mathf.Lerp(distance, targetDistance, 1f - Mathf.Exp(-zoomSmoothSpeed * Time.deltaTime));
        Vector3 focus = target.position + targetOffset;
        Vector3 desired = focus + viewDirection * distance;
        transform.position = Vector3.SmoothDamp(transform.position, desired, ref velocity, smoothTime);
    }

    /// <summary>读取滚轮 / 扳机 / 中键的缩放输入。</summary>
    private void ReadZoomInput()
    {
        var mouse = Mouse.current;
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                lastScroll = scroll;
                // Windows 鼠标滚轮一格是 120；触摸板 / 部分驱动是 ±1
                float notches = Mathf.Abs(scroll) >= 10f ? scroll / 120f : scroll;
                targetDistance = Mathf.Clamp(targetDistance - notches * zoomStep, minDistance, maxDistance);
            }

            if (mouse.middleButton.wasPressedThisFrame) ResetZoom();
        }

        var gamepad = Gamepad.current;
        if (gamepad != null)
        {
            float trigger = gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
            if (Mathf.Abs(trigger) > triggerDeadzone)
            {
                targetDistance = Mathf.Clamp(targetDistance - trigger * triggerZoomSpeed * Time.deltaTime, minDistance, maxDistance);
            }

            if (gamepad.rightStickButton.wasPressedThisFrame) ResetZoom();
        }
    }
}
