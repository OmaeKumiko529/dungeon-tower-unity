using UnityEngine;
using UnityEngine.InputSystem;

//摄像机跟随：保持起始的相对位置，平滑跟在目标后面；滚轮沿视线推近/拉远视角
//（测试场景用，正式场景可以换成 Cinemachine 之类的方案）
public class cameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;        //跟随目标，留空则自动找场景里的 playerController
    [SerializeField] private float smoothTime = 0.15f; //跟随平滑时间，0 为瞬间跟随

    [Header("滚轮缩放")]
    [SerializeField] private float zoomStep = 0.6f;    //滚轮每一格拉近/推远的距离（想要更灵敏就调大）
    [SerializeField] private float zoomSmoothSpeed = 10f; //缩放过渡速度，越大越跟手
    [SerializeField] private float minDistance = 5f;   //最近能推到多近（太小会穿进模型）
    [SerializeField] private float maxDistance = 20f;  //最远能拉到多远
    [SerializeField] private float lastScroll;         //调试用：最近一次读到的滚轮原始值

    [Header("手柄扳机缩放")]
    [SerializeField] private float triggerZoomSpeed = 6f;  //扳机按到底时每秒拉近/推远的距离
    [SerializeField] private float triggerDeadzone = 0.08f; //扳机死区，防止没按到底时镜头自己慢慢移动

    private Vector3 offset;
    private Vector3 velocity;
    private Vector3 viewDirection;   //从目标指向摄像机的方向，缩放就沿这条线前后走
    private float distance;          //当前距离
    private float targetDistance;    //滚轮想要的距离

    private void Start()
    {
        if (target == null)
        {
            playerController player = FindAnyObjectByType<playerController>();
            if (player != null) target = player.transform;
        }

        if (target != null)
            offset = transform.position - target.position;

        distance = offset.magnitude;
        viewDirection = distance > 0.001f ? offset / distance : Vector3.back;
        targetDistance = distance;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        ReadZoomInput();

        //平滑地靠近滚轮给的目标距离
        distance = Mathf.Lerp(distance, targetDistance, 1f - Mathf.Exp(-zoomSmoothSpeed * Time.deltaTime));

        Vector3 desired = target.position + viewDirection * distance;
        transform.position = Vector3.SmoothDamp(transform.position, desired, ref velocity, smoothTime);
    }

    //读缩放输入：滚轮一格一格地走，手柄扳机是按住连续推拉
    private void ReadZoomInput()
    {
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) >= 0.01f)
            {
                lastScroll = scroll;

                //不同平台一格滚轮的数值差得很多：Windows 滚轮一格通常是 120，触控板/部分驱动只有 ±1
                //这里统一折算成“格”，两种设备的手感才一致
                float notches = Mathf.Abs(scroll) >= 10f ? scroll / 120f : scroll;

                targetDistance = Mathf.Clamp(targetDistance - notches * zoomStep, minDistance, maxDistance);
            }
        }

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null)
        {
            //左扳机拉远（视野变小），右扳机拉近（视野放大），扳机是 0~1 的模拟量
            float trigger = gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
            if (Mathf.Abs(trigger) > triggerDeadzone)
                targetDistance = Mathf.Clamp(targetDistance - trigger * triggerZoomSpeed * Time.deltaTime, minDistance, maxDistance);
        }
    }
}
