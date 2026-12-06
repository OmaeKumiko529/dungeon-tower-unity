using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace TowerCombat
{
    /// <summary>
    /// Stage 2（塔层场景化）集成层：把 kit v1.2 塔层房间、固定第三人称相机、光照/氛围、
    /// 接触阴影（blob shadow）与玩家出生点接到现有 TowerCombatRuntime 战斗逻辑上。
    /// 运行时生效，不改场景/prefab。由 TowerCombatRuntime.AutoBootstrap 调用 Initialize()。
    /// 房间构建与材质调色分别由 TowerKitRoomBuilder / TowerLookTuner 提供（反射调用，弱耦合）。
    /// </summary>
    [DefaultExecutionOrder(-5000)]
    public class TowerStageIntegration : MonoBehaviour
    {
        public static TowerStageIntegration Instance { get; private set; }
        public static bool Initialized { get; private set; }

        const string PLAYER_SCENE_NAME = "seletrea";
        const string CAMERA_TAG = "MainCamera";

        Transform m_Player;
        Camera m_Camera;
        Material m_ShadowMat;
        Mesh m_QuadMesh;
        readonly List<ShadowBlob> m_Blobs = new List<ShadowBlob>();
        float m_LogTimer;

        class ShadowBlob
        {
            public Transform Target;
            public Transform Quad;
        }

        /// <summary>由 TowerCombatRuntime 在创建 TowerCombatRoot 后调用（幂等）。</summary>
        public static void Initialize()
        {
            if (Initialized) return;
            var go = new GameObject("TowerStage");
            go.AddComponent<TowerStageIntegration>();
            Initialized = true;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void Start()
        {
            ApplyKitRoom();
            SetupCamera();
            RespawnPlayer();
            TryApplyLookTuner();
            SetupLightingFallback();
            CreateBlobShadows();
            Debug.Log("[TowerStage] 初始化完成：房间/相机/氛围/出生点就绪");
        }

        /// <summary>反射调用 kit-builder 交付的 TowerKitRoomBuilder.BuildRoom()（兼容 Build()/静态或实例）。</summary>
        void ApplyKitRoom()
        {
            var t = Type.GetType("TowerCombat.TowerKitRoomBuilder, Assembly-CSharp");
            if (t == null) { Debug.LogWarning("[TowerStage] 未找到 TowerKitRoomBuilder（尚未编译？）"); return; }
            try
            {
                var m = t.GetMethod("BuildRoom", BindingFlags.Public | BindingFlags.Static);
                if (m != null && m.GetParameters().Length == 0) { m.Invoke(null, null); Debug.Log("[TowerStage] BuildRoom() 已调用"); return; }
                m = t.GetMethod("Build", BindingFlags.Public | BindingFlags.Static);
                if (m != null && m.GetParameters().Length == 0) { m.Invoke(null, null); Debug.Log("[TowerStage] Build() 已调用"); return; }
                var inst = FindFirstObjectByType(t) as MonoBehaviour;
                if (inst != null) { Debug.Log("[TowerStage] 场景已有 TowerKitRoomBuilder 实例，视为已构建"); return; }
                var go = new GameObject("TowerKitRoomBuilder");
                go.AddComponent(t);
                Debug.Log("[TowerStage] TowerKitRoomBuilder 组件已挂载（Awake 构建）");
            }
            catch (Exception e) { Debug.LogWarning("[TowerStage] 房间构建异常：" + e.Message); }
        }

        void SetupCamera()
        {
            m_Camera = Camera.main;
            if (m_Camera == null)
            {
                var camGo = GameObject.FindGameObjectWithTag(CAMERA_TAG);
                if (camGo != null) m_Camera = camGo.GetComponent<Camera>();
            }
            var t = Type.GetType("TowerCombat.TowerKitCameraRig, Assembly-CSharp");
            if (t != null && m_Camera != null && m_Camera.GetComponent(t) == null)
            {
                m_Camera.gameObject.AddComponent(t);
                Debug.Log("[TowerStage] TowerKitCameraRig 已挂到 Main Camera");
            }
            else if (m_Camera != null)
            {
                // 兜底：即使 rig 缺失也固定 FOV/天空盒，避免棋盘观感
                m_Camera.fieldOfView = 58f;
                m_Camera.clearFlags = CameraClearFlags.Skybox;
            }
            foreach (var cf in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (cf == null) continue;
                if (cf.GetType().Name == "cameraFollow") cf.enabled = false;
            }
        }

        /// <summary>look-tuner 的 Apply() 提供环境材质 + 深色天空盒 + 主光 + 氛围；失败时用本类兜底。</summary>
        void TryApplyLookTuner()
        {
            var t = Type.GetType("TowerCombat.TowerLookTuner, Assembly-CSharp");
            if (t == null) { Debug.LogWarning("[TowerStage] 未找到 TowerLookTuner，使用内置兜底光照"); return; }
            try
            {
                var m = t.GetMethod("Apply", BindingFlags.Public | BindingFlags.Static);
                if (m != null && m.GetParameters().Length == 0) { m.Invoke(null, null); Debug.Log("[TowerStage] TowerLookTuner.Apply() 已调用"); return; }
                m = t.GetMethod("ApplyAll", BindingFlags.Public | BindingFlags.Static);
                if (m != null) { m.Invoke(null, null); Debug.Log("[TowerStage] TowerLookTuner.ApplyAll() 已调用"); return; }
            }
            catch (Exception e) { Debug.LogWarning("[TowerStage] LookTuner 异常：" + e.Message); }
        }

        /// <summary>兜底光照：若场景仍无 Directional Light / skybox，则建主光+深色天空盒+雾。</summary>
        void SetupLightingFallback()
        {
            bool hasDirectional = false;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l != null && l.type == LightType.Directional) { hasDirectional = true; break; }
            }
            if (!hasDirectional)
            {
                var go = new GameObject("TowerKeyLight");
                var l = go.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.25f;
                l.color = new Color(1.0f, 0.95f, 0.86f);
                l.shadows = LightShadows.Soft;
                l.shadowStrength = 0.75f;
                go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                Debug.Log("[TowerStage] 兜底主光 TowerKeyLight 已创建");
            }
            if (RenderSettings.skybox == null)
            {
                var sh = Shader.Find("Skybox/Procedural");
                if (sh != null)
                {
                    var mat = new Material(sh);
                    if (mat.HasProperty("_SkyTint")) mat.SetColor("_SkyTint", new Color(0.09f, 0.11f, 0.17f));
                    if (mat.HasProperty("_GroundColor")) mat.SetColor("_GroundColor", new Color(0.03f, 0.03f, 0.05f));
                    if (mat.HasProperty("_AtmosphereThickness")) mat.SetFloat("_AtmosphereThickness", 0.6f);
                    if (mat.HasProperty("_Exposure")) mat.SetFloat("_Exposure", 1.0f);
                    RenderSettings.skybox = mat;
                }
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.18f, 0.24f);
            RenderSettings.ambientEquatorColor = new Color(0.10f, 0.11f, 0.14f);
            RenderSettings.ambientGroundColor = new Color(0.04f, 0.04f, 0.05f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.015f;
            RenderSettings.fogColor = new Color(0.05f, 0.07f, 0.11f);
        }

        /// <summary>把玩家放到塔层房间入口内侧（相机 5.5m 后拉不穿墙），朝向房间中心 +Z。</summary>
        void RespawnPlayer()
        {
            var pc = FindFirstObjectByType<playerController>();
            if (pc == null) { Debug.LogWarning("[TowerStage] 未找到 playerController"); return; }
            m_Player = pc.transform;
            // 房间 z 范围 ±8.33；入口 -6.6 会令相机(-11.8)穿出南墙，改到 -2.0（相机 -7.2 仍在房内）
            m_Player.position = new Vector3(0f, 0.05f, -2.0f);
            m_Player.rotation = Quaternion.Euler(0f, 0f, 0f);
            // 让玩家位置变化不打断相机跟随
            m_Camera = m_Camera != null ? m_Camera : Camera.main;
            if (m_Camera != null)
            {
                var rig = m_Camera.GetComponent(Type.GetType("TowerCombat.TowerKitCameraRig, Assembly-CSharp")) as Behaviour;
                if (rig != null) rig.enabled = true;
            }
            Debug.Log("[TowerStage] 玩家出生点已设为 (0,0,-6.6)");
        }

        /// <summary>接触阴影：玩家与每个存活敌人的脚下贴一块径向渐变黑斑（无光照 Unlit）。</summary>
        void CreateBlobShadows()
        {
            m_ShadowMat = CreateBlobMaterial();
            m_QuadMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (m_ShadowMat == null || m_QuadMesh == null) { Debug.LogWarning("[TowerStage] 接触阴影初始化失败"); return; }
            AddBlob(m_Player);
        }

        void AddBlob(Transform target)
        {
            if (target == null) return;
            var go = new GameObject("TowerBlobShadow");
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = m_QuadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m_ShadowMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            m_Blobs.Add(new ShadowBlob { Target = target, Quad = go.transform });
        }

        static Material CreateBlobMaterial()
        {
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2f - 1f;
                    float dy = (y + 0.5f) / S * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * 0.55f;
                    tex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
                }
            }
            tex.Apply();
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Unlit/Transparent");
            if (sh == null) return null;
            var mat = new Material(sh);
            mat.mainTexture = tex;
            mat.color = new Color(0f, 0f, 0f, 0.6f);
            mat.renderQueue = 3000;
            return mat;
        }

        void LateUpdate()
        {
            // 每帧把 blob 贴到玩家/敌人脚下；敌人对象动态出现，低频补齐
            m_LogTimer += Time.unscaledDeltaTime;
            if (m_LogTimer > 1.0f)
            {
                m_LogTimer = 0f;
                var alive = new List<Transform>();
                foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                {
                    if (mb == null) continue;
                    if (mb is ICombatEnemy ic && ic.IsAlive && ic.Transform != null) alive.Add(ic.Transform);
                }
                foreach (var t in alive)
                {
                    bool found = false;
                    foreach (var b in m_Blobs) { if (b.Target == t) { found = true; break; } }
                    if (!found) AddBlob(t);
                }
            }
            foreach (var b in m_Blobs)
            {
                if (b.Target == null || b.Quad == null) continue;
                bool visible = b.Target.gameObject.activeInHierarchy;
                if (!visible) { b.Quad.gameObject.SetActive(false); continue; }
                b.Quad.gameObject.SetActive(true);
                var p = b.Target.position;
                b.Quad.position = new Vector3(p.x, 0.02f, p.z);
                b.Quad.localScale = new Vector3(1.0f, 1.0f, 1.0f);
            }
        }
    }
}
