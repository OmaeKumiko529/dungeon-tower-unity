using UnityEngine;
using UnityEngine.InputSystem;

//主角控制器：WASD / 手柄左摇杆 在水平面上移动，并转身面朝移动方向，同时驱动动画机的移动参数
public class playerController : MonoBehaviour
{
    [Header("移动")]
    [SerializeField] private float moveSpeed = 1.5f;      //移动速度（单位/秒）
    [SerializeField] private float turnSpeed = 720f;      //转身速度（度/秒）
    [SerializeField] private float stickDeadzone = 0.2f;  //左摇杆死区，小于这个值当作没推

    [Header("朝向")]
    [SerializeField] private float modelYawOffset = 0f;   //模型正前方与 +Z 轴的夹角，模型背对镜头时填 180

    [Header("动画")]
    [SerializeField] private Animator animator;           //留空则自动在本体/子物体上查找
    [SerializeField] private string movingParameter = "IsMoving"; //动画机里的 bool 参数名
    [SerializeField] private float walkClipSpeed = 0.87f; //walk 动作自带的行走速度（单位/秒），用来同步播放速度，避免脚打滑

    private Camera viewCamera;

    private void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        viewCamera = Camera.main;
    }

    private void Update()
    {
        //moveDirection 的长度就是推杆幅度（键盘按死为 1，摇杆轻推会小于 1）
        Vector3 moveDirection = ReadMoveDirection();
        float inputAmount = Mathf.Clamp01(moveDirection.magnitude);
        bool moving = inputAmount > 0.1f;

        if (moving)
        {
            //位移
            transform.position += moveDirection * moveSpeed * Time.deltaTime;

            //转身：只绕 Y 轴，朝向移动方向
            float targetYaw = Mathf.Atan2(moveDirection.x, moveDirection.z) * Mathf.Rad2Deg + modelYawOffset;
            Quaternion targetRotation = Quaternion.Euler(0f, targetYaw, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, turnSpeed * Time.deltaTime);
        }

        //通知动画机：走 / 不走
        if (animator != null && !string.IsNullOrEmpty(movingParameter))
            animator.SetBool(movingParameter, moving);

        //按实际移动速度缩放动作播放速度：动作本身按 0.87 单位/秒编排，走得比它快时腿也要摆得更快，脚才不会滑
        if (animator != null)
            animator.speed = (moving && walkClipSpeed > 0.01f) ? Mathf.Clamp(moveSpeed * inputAmount / walkClipSpeed, 0.25f, 4f) : 1f;
    }

    //把键盘 / 摇杆输入转成世界方向（相对摄像机，W 永远朝着镜头正前方），长度保留摇杆幅度
    private Vector3 ReadMoveDirection()
    {
        Vector2 input = ReadMoveInput();
        if (input.sqrMagnitude < 0.0001f)
            return Vector3.zero;

        if (viewCamera == null)
            viewCamera = Camera.main;

        Vector3 forward = Vector3.forward;
        Vector3 right = Vector3.right;
        if (viewCamera != null)
        {
            forward = viewCamera.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;

            right = viewCamera.transform.right;
            right.y = 0f;
            right = right.sqrMagnitude > 0.0001f ? right.normalized : Vector3.right;
        }

        Vector3 world = forward * input.y + right * input.x;
        return world.normalized * Mathf.Clamp01(world.magnitude);
    }

    //读输入：WASD + 手柄左摇杆，合成一个 -1..1 的二维摇杆量
    private Vector2 ReadMoveInput()
    {
        Vector2 input = Vector2.zero;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
        }

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null)
        {
            Vector2 stick = gamepad.leftStick.ReadValue();
            if (stick.magnitude > stickDeadzone)   //死区以内的漂移直接忽略
                input += stick;
        }

        return Vector2.ClampMagnitude(input, 1f);
    }
}

