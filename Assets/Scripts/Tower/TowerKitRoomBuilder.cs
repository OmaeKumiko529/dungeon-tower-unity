// TowerKitRoomBuilder.cs
// 用途：Stage 2「把 3D 战斗搬进塔层房间」的视觉层运行时装配（不修改场景 / prefab / ProjectSettings / 其它资产）。
//   ① TowerKitRoomBuilder：运行时从 Resources/TowerKit 读取 layout.json，实例化合并房间 shell（失败则用 env 模块回退）
//      与 27 件道具；隐藏 test3D 场景遗留的棋盘 Plane。房间与道具一律不挂 Collider（战斗用 transform 移动）。
//   ② TowerKitCameraRig：固定第三人称相机（高度 2.34m / 距离 5.5m / 俯角 19° / FOV 58），并禁用场景 cameraFollow。
// 接线方式（由 TowerCombatRuntime 调用，无需改场景）：
//   TowerKitRoomBuilder.Build();   // 幂等；也可 AddComponent<TowerKitRoomBuilder>().BuildRoom()
//   TowerKitCameraRig.Build();     // 幂等；也可 AddComponent<TowerKitCameraRig>()
// 资源说明：Resources 加载路径不带扩展名；layout.json 的 file 已含 "props/"、"env/" 前缀。
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TowerCombat
{
    // JsonUtility 通过反射给下列字段赋值，编译器无从得知，故屏蔽 CS0649。
#pragma warning disable 0649
    /// <summary>layout.json 的单个实例条目（环境模块或道具）。pos 用 float[] 以适配 JsonUtility。</summary>
    [Serializable]
    internal sealed class TowerKitLayoutInstance
    {
        public string id;
        public string module;
        public string file;
        public float[] pos;
        public float rotY;
        public string tag;
    }

    /// <summary>layout.json 根对象（本构建器只取 instances；props_summary / colliders 等不用）。</summary>
    [Serializable]
    internal sealed class TowerKitLayout
    {
        public TowerKitLayoutInstance[] instances;
    }
#pragma warning restore 0649

    /// <summary>
    /// 塔层白盒房间运行时装配器：幂等，重复调用不会重复生成；资源缺失只告警跳过，不抛异常。
    /// </summary>
    public class TowerKitRoomBuilder : MonoBehaviour
    {
        public const string LayoutResourcePath = "TowerKit/layout";
        public const string ShellResourcePath = "TowerKit/env/env_tower_room_shell_whitebox";
        public const string ResourcePrefix = "TowerKit/";
        public const string RoomRootName = "TowerRoomRoot";

        // 判定「棋盘」材质/物体的关键字（小写匹配）。
        private static readonly string[] BoardTokens = { "chess", "checker", "board", "棋盘" };

        private bool m_Built;
        private Transform m_Root;
        private GameObject m_Shell;
        private int m_PropCount;

        /// <summary>统一父物体 TowerRoomRoot（构建后有效）。</summary>
        public Transform RoomRoot => m_Root;

        /// <summary>合并房间 shell 实例（回退模式为 null）。</summary>
        public GameObject Shell => m_Shell;

        /// <summary>成功摆放的道具数量。</summary>
        public int PropCount => m_PropCount;

        /// <summary>幂等工厂：场景里已有本组件则复用，否则新建；随后执行 BuildRoom()。</summary>
        public static TowerKitRoomBuilder Build()
        {
            TowerKitRoomBuilder builder = FindAnyObjectByType<TowerKitRoomBuilder>();
            if (builder == null)
            {
                var go = new GameObject("TowerKitRoomBuilder");
                builder = go.AddComponent<TowerKitRoomBuilder>();
            }
            builder.BuildRoom();
            return builder;
        }

        /// <summary>装配房间；重复调用直接返回。不修改场景资产，全部为运行时生成。</summary>
        public void BuildRoom()
        {
            if (m_Built && m_Root != null) return;
            if (m_Built && m_Root == null) m_Built = false; // 根被外部销毁时允许重建

            // 场景里已有 TowerRoomRoot（例如别的组件已构建过）→ 视为已装配，避免重复生成。
            GameObject existingRoot = GameObject.Find(RoomRootName);
            if (existingRoot != null)
            {
                m_Root = existingRoot.transform;
                m_PropCount = Mathf.Max(0, m_Root.childCount - 1);
                m_Built = true;
                Debug.Log("[TowerKitRoom] 已存在 " + RoomRootName + "，跳过重复构建。");
                return;
            }
            m_Built = true;

            HideLegacyBoardObjects();
            EnsureRoomRoot();

            TowerKitLayout layout = LoadLayout();
            string shellStatus = BuildShell(layout);
            m_PropCount = BuildProps(layout);

            Debug.Log("[TowerKitRoom] shell=" + shellStatus + ", props=" + m_PropCount);
            Debug.Log("[TowerKitRoom] props spawned=" + m_PropCount);
        }

        // ---------------- 场景清理 / 根节点 ----------------

        /// <summary>隐藏 test3D 遗留的棋盘 Plane 及使用棋盘类材质的物体（运行时隐藏，不改场景）。</summary>
        private static void HideLegacyBoardObjects()
        {
            GameObject plane = GameObject.Find("Plane");
            if (plane != null) plane.SetActive(false);

            Renderer[] renderers = FindObjectsByType<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                GameObject go = renderer.gameObject;
                if (go == plane) continue;
                bool isBoard = ContainsBoardToken(go.name);
                if (!isBoard && renderer.sharedMaterial != null) isBoard = ContainsBoardToken(renderer.sharedMaterial.name);
                if (isBoard) go.SetActive(false);
            }
        }

        private static bool ContainsBoardToken(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string lower = text.ToLowerInvariant();
            for (int i = 0; i < BoardTokens.Length; i++)
            {
                if (lower.Contains(BoardTokens[i])) return true;
            }
            return false;
        }

        private void EnsureRoomRoot()
        {
            var go = new GameObject(RoomRootName);
            m_Root = go.transform;
        }

        // ---------------- 资源加载 / 摆放 ----------------

        private static TowerKitLayout LoadLayout()
        {
            TextAsset asset = Resources.Load<TextAsset>(LayoutResourcePath);
            if (asset == null) asset = Resources.Load<TextAsset>(LayoutResourcePath + ".json"); // 兼容带扩展名的写法
            if (asset == null)
            {
                Debug.LogWarning("[TowerKitRoom] 缺少 Resources/" + LayoutResourcePath + ".json，仅摆放 shell。");
                return null;
            }
            try
            {
                return JsonUtility.FromJson<TowerKitLayout>(asset.text);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[TowerKitRoom] layout.json 解析失败：" + e.Message);
                return null;
            }
        }

        private string BuildShell(TowerKitLayout layout)
        {
            GameObject shellPrefab = Resources.Load<GameObject>(ShellResourcePath);
            if (shellPrefab != null)
            {
                m_Shell = Instantiate(shellPrefab, Vector3.zero, Quaternion.identity, m_Root);
                m_Shell.name = "RoomShell_Whitebox";
                RemoveColliders(m_Shell);
                return "ok";
            }

            Debug.LogWarning("[TowerKitRoom] 合并 shell 缺失，回退为 env 模块逐个实例化。");
            int envCount = BuildEnvFallback(layout);
            return "fallback(env=" + envCount + ")";
        }

        /// <summary>shell 缺失时的回退：按 layout.instances 里 file 以 env/ 开头的条目逐个实例化。</summary>
        private int BuildEnvFallback(TowerKitLayout layout)
        {
            if (layout == null || layout.instances == null) return 0;
            int count = 0;
            var warned = new HashSet<string>();
            for (int i = 0; i < layout.instances.Length; i++)
            {
                TowerKitLayoutInstance instance = layout.instances[i];
                if (instance == null || string.IsNullOrEmpty(instance.file)) continue;
                if (!instance.file.StartsWith("env/", StringComparison.OrdinalIgnoreCase)) continue;

                string resourcePath = ResourcePathFor(instance.file);
                GameObject prefab = Resources.Load<GameObject>(resourcePath);
                if (prefab == null)
                {
                    if (warned.Add(resourcePath)) Debug.LogWarning("[TowerKitRoom] 环境模块资源缺失，跳过：" + resourcePath);
                    continue;
                }
                GameObject module = Instantiate(prefab, ToVector3(instance.pos), Quaternion.Euler(0f, instance.rotY, 0f), m_Root);
                module.name = string.IsNullOrEmpty(instance.id) ? Path.GetFileNameWithoutExtension(instance.file) : instance.id;
                RemoveColliders(module);
                count++;
            }
            return count;
        }

        /// <summary>只实例化 file 以 props/ 开头的条目；缺失资源 log 一次后跳过。</summary>
        private int BuildProps(TowerKitLayout layout)
        {
            if (layout == null || layout.instances == null) return 0;
            int count = 0;
            var warned = new HashSet<string>();
            for (int i = 0; i < layout.instances.Length; i++)
            {
                TowerKitLayoutInstance instance = layout.instances[i];
                if (instance == null || string.IsNullOrEmpty(instance.file)) continue;
                if (!instance.file.StartsWith("props/", StringComparison.OrdinalIgnoreCase)) continue;

                string resourcePath = ResourcePathFor(instance.file);
                GameObject prefab = Resources.Load<GameObject>(resourcePath);
                if (prefab == null)
                {
                    if (warned.Add(resourcePath)) Debug.LogWarning("[TowerKitRoom] 道具资源缺失，跳过：" + resourcePath);
                    continue;
                }

                GameObject prop = Instantiate(prefab, ToVector3(instance.pos), Quaternion.Euler(0f, instance.rotY, 0f), m_Root);
                prop.name = string.IsNullOrEmpty(instance.id) ? Path.GetFileNameWithoutExtension(instance.file) : instance.id;
                RemoveColliders(prop);
                count++;
            }
            return count;
        }

        /// <summary>"env/xxx.fbx" / "props/xxx.fbx" → "TowerKit/env/xxx" / "TowerKit/props/xxx"（无扩展名）。</summary>
        private static string ResourcePathFor(string file)
        {
            string directory = Path.GetDirectoryName(file);
            directory = string.IsNullOrEmpty(directory) ? string.Empty : directory.Replace('\\', '/') + "/";
            return ResourcePrefix + directory + Path.GetFileNameWithoutExtension(file);
        }

        private static Vector3 ToVector3(float[] values)
        {
            if (values == null || values.Length < 3) return Vector3.zero;
            return new Vector3(values[0], values[1], values[2]);
        }

        /// <summary>去掉实例上的 Collider：战斗用 transform 移动，Collider 会干扰。</summary>
        private static void RemoveColliders(GameObject instance)
        {
            if (instance == null) return;
            Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null) Destroy(colliders[i]);
            }
        }
    }

    /// <summary>
    /// 固定第三人称相机：每帧 LateUpdate 覆盖 Main Camera 的位置/朝向，禁用场景里所有 cameraFollow，避免与其抢占。
    /// 不读输入，玩家死亡/胜利后仍持续跟随；找不到 playerController / Camera.main 时静默等待。
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class TowerKitCameraRig : MonoBehaviour
    {
        public const float CameraHeight = 2.10f;
        public const float CameraDistance = 3.80f;
        public const float CameraPitchDegrees = 19f;
        public const float CameraFov = 58f;
        public const float LookAtHeight = 1.05f;
        private const float PlayerLookupInterval = 0.5f;

        // ---- 演示取景（G1 可视化证据用，默认关闭，不影响正常战斗视角）----
        /// <summary>true 时使用侧向近景机位（角色占屏约 50%），供录屏/截图取证。</summary>
        public static bool DemoFraming;
        /// <summary>演示机位：相对玩家的世界偏移（玩家默认朝 +X 时为正侧视角）。</summary>
        public static Vector3 DemoCameraOffset = new Vector3(0.90f, 1.60f, -3.00f);
        /// <summary>演示机位看向点高度（米）。</summary>
        public static float DemoLookAtHeight = 1.05f;
        /// <summary>演示机位看向点水平偏移（用于把玩家与正前方敌人同时纳入画面）。</summary>
        public static Vector3 DemoLookAtOffset = new Vector3(1.00f, 0f, 0.15f);

        private playerController m_Player;
        private Camera m_Camera;
        private bool m_CameraFollowDisabled;
        private float m_NextPlayerLookupTime;

        /// <summary>幂等工厂：场景里已有本组件则复用，否则新建。</summary>
        public static TowerKitCameraRig Build()
        {
            TowerKitCameraRig rig = FindAnyObjectByType<TowerKitCameraRig>();
            if (rig == null)
            {
                var go = new GameObject("TowerKitCameraRig");
                rig = go.AddComponent<TowerKitCameraRig>();
            }
            return rig;
        }

        private void LateUpdate()
        {
            if (!ResolveReferences()) return;

            Vector3 playerPosition = m_Player.transform.position;
            Vector3 playerForward = m_Player.transform.forward;
            playerForward.y = 0f;
            if (playerForward.sqrMagnitude < 0.0001f) playerForward = Vector3.forward;
            playerForward.Normalize();

            // layout.json.camera：高度 2.34m / 距离 5.5m / 俯角 19°，固定机位，不自由旋转。
            float horizontalDistance = CameraDistance * Mathf.Cos(CameraPitchDegrees * Mathf.Deg2Rad);
            // 固定第三人称：相机始终位于房间 -Z 方向后方（不随玩家转身摆动，避免镜头贴墙/甩动）；
            // 并把机位夹在房间内部（房间 12.66 x 16.66，中心原点），避免穿出南墙。
            Vector3 desired;
            float lookHeight;
            if (DemoFraming)
            {
                // 演示取景：固定世界侧向机位（不随玩家转身），角色占屏约 50%。
                desired = playerPosition + DemoCameraOffset;
                lookHeight = DemoLookAtHeight;
            }
            else
            {
                desired = playerPosition + Vector3.up * CameraHeight - Vector3.forward * horizontalDistance;
                lookHeight = LookAtHeight;
            }
            desired.x = Mathf.Clamp(desired.x, -5.2f, 5.2f);
            desired.z = Mathf.Clamp(desired.z, -7.8f, 7.8f);
            m_Camera.transform.position = desired;
            m_Camera.transform.LookAt(playerPosition + Vector3.up * lookHeight
                + (DemoFraming ? DemoLookAtOffset : Vector3.zero));

            m_Camera.fieldOfView = CameraFov;
            m_Camera.clearFlags = CameraClearFlags.Skybox;
        }

        /// <summary>获取玩家与主相机；玩家未完成装配时按间隔重试，期间静默等待。</summary>
        private bool ResolveReferences()
        {
            if (m_Player == null)
            {
                if (Time.unscaledTime < m_NextPlayerLookupTime) return false;
                m_NextPlayerLookupTime = Time.unscaledTime + PlayerLookupInterval;
                m_Player = FindAnyObjectByType<playerController>();
                if (m_Player == null) return false;
            }

            if (m_Camera == null)
            {
                m_Camera = Camera.main;
                if (m_Camera == null) return false;
            }

            if (!m_CameraFollowDisabled) DisableCameraFollowComponents();
            return true;
        }

        /// <summary>用 enabled=false（而不是 SetActive）禁用 cameraFollow，避免连带关闭同物体上的 Camera/AudioListener。</summary>
        private void DisableCameraFollowComponents()
        {
            cameraFollow[] follows = FindObjectsByType<cameraFollow>();
            for (int i = 0; i < follows.Length; i++)
            {
                if (follows[i] != null) follows[i].enabled = false;
            }
            m_CameraFollowDisabled = true;
            if (follows.Length > 0) Debug.Log("[TowerKitCamera] 固定相机接管，已禁用 cameraFollow ×" + follows.Length + "。");
        }
    }
}
