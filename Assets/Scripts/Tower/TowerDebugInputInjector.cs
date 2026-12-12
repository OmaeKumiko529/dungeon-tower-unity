// TowerDebugInputInjector.cs
// 开发/自动化验收用输入注入器：以 InputSystem 事件驱动真实输入链路（不绕过 playerController）。
// 背景：Pipeline 的 simulate_key 在 Unity Editor 中会被每帧真实硬件状态覆盖（无法驱动 GameView）。
//       本组件在 PlayerLoop 的 Update 阶段以 DefaultExecutionOrder(-10000) 先于 playerController
//       注入 Keyboard/Mouse 状态，使 playerController 在同一帧读到 pressed/wasPressedThisFrame，
//       从而验证「输入 → 移动 / 普攻 / 闪避 / 重开」全链路。
// 范围：仅 test3D 场景由 TowerCombatRuntime 自动挂载，正式构建中不出现。
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace TowerCombat
{
    [DefaultExecutionOrder(-10000)]
    public class TowerDebugInputInjector : MonoBehaviour
    {
        public static bool InjectW;
        public static bool InjectS;
        public static bool InjectAttack;
        public static bool InjectDodge;
        public static bool InjectDive;
        public static bool InjectRestart;

        // 诊断读数：注入后同一帧 InputSystem 报告的状态（用于验证 wasPressedThisFrame 路径）
        public static bool LastMousePressedAfterInject;
        public static bool LastMouseWasPressedAfterInject;
        public static bool LastSpaceWasPressedAfterInject;
        public static bool LastRWasPressedAfterInject;
        public static int InjectedPresses;

        private bool m_WasHoldingW;
        private bool m_WasHoldingS;

        private void Update()
        {
            ApplyHold(Key.W, ref InjectW, ref m_WasHoldingW);
            ApplyHold(Key.S, ref InjectS, ref m_WasHoldingS);

            if (InjectAttack) PressMouse(MouseButton.Left);
            if (InjectDodge) PressMouse(MouseButton.Right);
            if (InjectDive) PressKey(Key.Space);
            if (InjectRestart) PressKey(Key.R);

            InjectAttack = false;
            InjectDodge = false;
            InjectDive = false;
            InjectRestart = false;
        }

        private static void ApplyHold(Key key, ref bool want, ref bool holding)
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (want)
            {
                var state = new KeyboardState();
                state.Set(key, true);
                // 只按需要点：注入事件后立即处理，随后脚本读取到按下状态。
                InputSystem.QueueStateEvent(kb, state);
                InputSystem.Update();
                holding = true;
            }
            else if (holding)
            {
                var state = new KeyboardState();
                state.Set(key, false);
                InputSystem.QueueStateEvent(kb, state);
                InputSystem.Update();
                holding = false;
            }
        }

        private static void PressMouse(MouseButton button)
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            // 关键：先强制清空全部按钮状态，避免上一次 press 的释放事件丢失导致按钮卡在按下态，
            // 从而 wasPressedThisFrame 永远为 false。
            var reset = new MouseState();
            reset.WithButton(MouseButton.Left, false);
            reset.WithButton(MouseButton.Right, false);
            reset.WithButton(MouseButton.Middle, false);
            InputSystem.QueueStateEvent(mouse, reset);
            InputSystem.Update();

            var state = new MouseState();
            state.WithButton(button, true);
            InputSystem.QueueStateEvent(mouse, state);
            InputSystem.Update();
            InjectedPresses++;

            // 诊断：同一帧读取 edge 状态
            if (button == MouseButton.Left)
            {
                LastMousePressedAfterInject = mouse.leftButton.isPressed;
                LastMouseWasPressedAfterInject = mouse.leftButton.wasPressedThisFrame;
            }

            // 关键：下一帧前释放按钮，保证每次都产生新的 press 边沿
            var release = new MouseState();
            release.WithButton(button, false);
            InputSystem.QueueStateEvent(mouse, release);
        }

        private static void PressKey(Key key)
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            // 同上：先清空该键，防止卡在按下态
            var reset = new KeyboardState();
            reset.Set(key, false);
            InputSystem.QueueStateEvent(kb, reset);
            InputSystem.Update();

            var state = new KeyboardState();
            state.Set(key, true);
            InputSystem.QueueStateEvent(kb, state);
            InputSystem.Update();
            InjectedPresses++;

            if (key == Key.Space) LastSpaceWasPressedAfterInject = kb.spaceKey.wasPressedThisFrame;
            if (key == Key.R) LastRWasPressedAfterInject = kb.rKey.wasPressedThisFrame;

            // 同上：排入释放事件（不立即 Update，留给下一帧处理）
            var release = new KeyboardState();
            release.Set(key, false);
            InputSystem.QueueStateEvent(kb, release);
        }
    }
}
