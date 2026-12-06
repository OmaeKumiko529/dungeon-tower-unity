// TowerLookTuner.cs
// Stage 2「3D 塔层房间视觉可展示」运行时观感修正（由 TowerStageIntegration 反射调用 Apply()）。
// 只做运行时调整：不改场景/prefab、不回写 FBX 内嵌材质资产（环境材质改的是运行时共享材质，Play 结束自然失效）。
// 职责：1) ApplyEnvironmentMaterials() 按 art kit v1.2 materials.json 给 M_Env_/M_Enemy_ 材质统一 URP/Lit 并上色；
//       2) ApplyPlayerFix() 玩家 seletrea 材质降高光（保留贴图，只 clamp _Smoothness）；
//       3) ApplyLightingFix() 降过曝点光、补主方向光、深色 ambient/skybox/fog，修「整体发白」。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TowerCombat
{
    public static class TowerLookTuner
    {
        const string MaterialsResourcePath = "TowerKit/materials";
        const string UrpLitShaderName = "Universal Render Pipeline/Lit";
        const string BaseColorProperty = "_BaseColor";
        const string BaseMapProperty = "_BaseMap";
        const string SmoothnessProperty = "_Smoothness";
        const string MetallicProperty = "_Metallic";

        [Serializable]
        public class MatEntry
        {
            public string name;
            public float[] linear;
            public string unity_srgb_hex;
            public float rough;
            public float metal;
            public float[] emission;
            public float emission_strength;
        }

        [Serializable]
        public class MatTable
        {
            public List<MatEntry> environments = new List<MatEntry>();
            public List<MatEntry> enemy = new List<MatEntry>();
        }

        static bool s_LoggedMissingTable;

        /// <summary>总入口：环境材质 + 玩家降高光 + 光照氛围。幂等，可重复调用。</summary>
        public static void Apply()
        {
            ApplyEnvironmentMaterials();
            ApplyPlayerFix();
            ApplyLightingFix();
        }

        /// <summary>按 materials.json 给 kit 环境/敌人材质上色（URP/Lit）。</summary>
        public static int ApplyEnvironmentMaterials()
        {
            MatTable table = LoadTable();
            if (table == null) { Debug.LogWarning("[TowerLookTuner] 未找到 TowerKit/materials.json，跳过环境材质调色"); return 0; }

            var lookup = new Dictionary<string, MatEntry>();
            foreach (var e in table.environments) if (e != null && !string.IsNullOrEmpty(e.name)) lookup[e.name] = e;
            foreach (var e in table.enemy) if (e != null && !string.IsNullOrEmpty(e.name)) lookup[e.name] = e;

            Shader lit = Shader.Find(UrpLitShaderName);
            var processed = new HashSet<Material>();
            int changed = 0, unknown = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r == null) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || processed.Contains(m)) continue;
                    string n = NormalizeMaterialName(m.name);
                    if (!n.StartsWith("M_Env_") && !n.StartsWith("M_Enemy_")) continue;
                    processed.Add(m);
                    if (!lookup.TryGetValue(n, out MatEntry entry))
                    {
                        // 允许前缀匹配：FBX 材质名可能带后缀（如 M_Env_Stone_0）
                        foreach (var kv in lookup) { if (n.StartsWith(kv.Key)) { entry = kv.Value; break; } }
                    }
                    if (entry == null) { unknown++; continue; }

                    if (lit != null && m.shader != lit) m.shader = lit;
                    Color c = ResolveColor(entry);
                    if (m.HasProperty(BaseColorProperty)) m.SetColor(BaseColorProperty, c);
                    if (m.HasProperty(SmoothnessProperty)) m.SetFloat(SmoothnessProperty, Mathf.Clamp01(1f - entry.rough));
                    if (m.HasProperty(MetallicProperty)) m.SetFloat(MetallicProperty, Mathf.Clamp01(entry.metal));
                    if (entry.emission != null && entry.emission.Length >= 3)
                    {
                        float strength = entry.emission_strength > 0f ? Mathf.Clamp(entry.emission_strength, 1f, 3f) : 2f;
                        Color e = new Color(entry.emission[0], entry.emission[1], entry.emission[2], 1f) * strength;
                        if (m.HasProperty("_EmissionColor"))
                        {
                            m.EnableKeyword("_EMISSION");
                            m.SetColor("_EmissionColor", e);
                            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                        }
                    }
                    changed++;
                }
            }
            Debug.Log("[TowerLookTuner] envMat changed=" + changed + " unknown=" + unknown + " (table=" + lookup.Count + ")");
            return changed;
        }

        /// <summary>玩家材质：保留 Tripo 贴图，仅避免点光过曝导致的高光死白。</summary>
        public static int ApplyPlayerFix()
        {
            var pc = UnityEngine.Object.FindFirstObjectByType<playerController>();
            GameObject player = pc != null ? pc.gameObject : GameObject.Find("seletrea");
            if (player == null) { Debug.LogWarning("[TowerLookTuner] 未找到玩家，跳过玩家材质修正"); return 0; }
            var processed = new HashSet<Material>();
            int changed = 0;
            foreach (var r in player.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                foreach (var m in r.materials) // 实例材质，不改共享资产
                {
                    if (m == null || processed.Contains(m)) continue;
                    processed.Add(m);
                    if (m.HasProperty(SmoothnessProperty))
                    {
                        float cur = m.GetFloat(SmoothnessProperty);
                        if (cur > 0.45f) { m.SetFloat(SmoothnessProperty, 0.45f); changed++; }
                    }
                }
            }
            Debug.Log("[TowerLookTuner] playerMat touched=" + changed + " total=" + processed.Count);
            return changed;
        }

        /// <summary>光照/氛围：降过曝点光（实测 seletrea 下 2 盏 intensity 10 / 1000）、补主光、深色天空盒+雾。</summary>
        public static void ApplyLightingFix()
        {            var pc = UnityEngine.Object.FindFirstObjectByType<playerController>();
            Transform playerRoot = pc != null ? pc.transform.root : null;

            bool hasDirectional = false;
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l == null) continue;
                if (l.type == LightType.Directional)
                {
                    if (l.name == "TowerKeyLight" || !hasDirectional)
                    {
                        // 统一主光参数（含兜底阶段已创建的 TowerKeyLight）
                        l.intensity = 1.2f;
                        l.color = new Color(1.0f, 0.94f, 0.84f);
                        l.shadows = LightShadows.Soft;
                        l.shadowStrength = 0.8f;
                        l.transform.rotation = Quaternion.Euler(52f, -32f, 0f);
                        l.name = "TowerKeyLight";
                    }
                    hasDirectional = true;
                }
                if (l.type != LightType.Point) continue;
                bool onPlayer = playerRoot != null && l.transform.IsChildOf(playerRoot);
                if (onPlayer || l.intensity > 8f)
                {
                    l.intensity = 0f; // 玩家自带点光关闭：白衣过曝根因
                    l.range = 6f;
                }
            }

            if (!hasDirectional)
            {
                var go = new GameObject("TowerKeyLight");
                var l = go.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.2f;
                l.color = new Color(1.0f, 0.94f, 0.84f);
                l.shadows = LightShadows.Soft;
                l.shadowStrength = 0.8f;
                go.transform.rotation = Quaternion.Euler(52f, -32f, 0f);

                // 冷色补光（无阴影），避免背光面死黑，增强白盒可读性
                var fillGo = new GameObject("TowerFillLight");
                var fill = fillGo.AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.intensity = 0.35f;
                fill.color = new Color(0.55f, 0.68f, 0.90f);
                fill.shadows = LightShadows.None;
                fillGo.transform.rotation = Quaternion.Euler(28f, 150f, 0f);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.10f, 0.12f, 0.17f);
            RenderSettings.ambientEquatorColor = new Color(0.07f, 0.08f, 0.11f);
            RenderSettings.ambientGroundColor = new Color(0.03f, 0.03f, 0.04f);
            RenderSettings.ambientIntensity = 1.0f;
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 30f);
            ApplyRoomDressing();

            // 房间中央暖色补光，制造明暗层次（灰盒展示用）
            if (NoLightNamed("TowerRoomFill"))
            {
                var warmGo = new GameObject("TowerRoomFill");
                var warm = warmGo.AddComponent<Light>();
                warm.type = LightType.Point;
                warm.intensity = 6f;
                warm.range = 14f;
                warm.color = new Color(1.0f, 0.78f, 0.52f);
                warm.shadows = LightShadows.None;
                warmGo.transform.position = new Vector3(0f, 3.2f, 1.5f);
            }

            if (RenderSettings.skybox == null)
            {
                Shader sh = Shader.Find("Skybox/Procedural");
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

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.015f;
            RenderSettings.fogColor = new Color(0.05f, 0.07f, 0.11f);
            DynamicGI.UpdateEnvironment();
            Debug.Log("[TowerLookTuner] lighting fixed (directional=" + hasDirectional + ")");
        }

        static MatTable LoadTable()
        {
            TextAsset asset = Resources.Load<TextAsset>(MaterialsResourcePath);
            if (asset == null) asset = Resources.Load<TextAsset>(MaterialsResourcePath + ".json");
            if (asset == null)
            {
                if (!s_LoggedMissingTable) { s_LoggedMissingTable = true; Debug.LogWarning("[TowerLookTuner] materials.json 未导入（TowerKit/materials）"); }
                return null;
            }
            try { return JsonUtility.FromJson<MatTable>(asset.text); }
            catch (Exception e) { Debug.LogWarning("[TowerLookTuner] materials.json 解析失败：" + e.Message); return null; }
        }

        static string NormalizeMaterialName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string n = raw;
            int idx = n.IndexOf(" (Instance)", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) n = n.Substring(0, idx);
            return n.Trim();
        }

        static Color ResolveColor(MatEntry e)
        {
            // Unity 为 Linear 色彩空间，材质 _BaseColor 期望线性值；优先用 JSON 的 linear，其次 sRGB hex 并转线性。
            if (e.linear != null && e.linear.Length >= 3) return new Color(e.linear[0], e.linear[1], e.linear[2], 1f);
            if (!string.IsNullOrEmpty(e.unity_srgb_hex) && ColorUtility.TryParseHtmlString(e.unity_srgb_hex, out Color hex))
                return QualitySettings.activeColorSpace == ColorSpace.Linear ? hex.linear : hex;
            return Color.white;
        }

        static bool NoLightNamed(string lightName)
        {
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l != null && l.name == lightName) return false;
            }
            return true;
        }

        // ===== 房间可读性装扮：给墙/地/门/柱 4 种基础色 + 结构构件（灰盒展示用） =====
        static void ApplyRoomDressing()
        {
            if (s_DressingApplied) return;
            s_DressingApplied = true;

            var stone = MakeMat("TowerMat_Stone", new Color(0.34f, 0.34f, 0.36f), 0.10f, 0f);
            var stoneDark = MakeMat("TowerMat_StoneDark", new Color(0.22f, 0.22f, 0.24f), 0.10f, 0f);
            var floor = MakeMat("TowerMat_Floor", new Color(0.44f, 0.38f, 0.30f), 0.18f, 0f);
            var wood = MakeMat("TowerMat_Wood", new Color(0.30f, 0.19f, 0.10f), 0.25f, 0f);
            var gold = MakeMat("TowerMat_Gold", new Color(0.52f, 0.40f, 0.15f), 0.55f, 0.7f);
            var navy = MakeMat("TowerMat_Rug", new Color(0.10f, 0.13f, 0.24f), 0.20f, 0f);
            var ceiling = MakeMat("TowerMat_Ceiling", new Color(0.12f, 0.12f, 0.14f), 0.05f, 0f);
            var flame = MakeMat("TowerMat_Flame", new Color(1.0f, 0.45f, 0.10f), 0.2f, 0f);
            flame.EnableKeyword("_EMISSION");
            flame.SetColor("_EmissionColor", new Color(1.0f, 0.35f, 0.05f) * 4f);

            // 关闭 kit 原始 shell（单材质、含暗色大面，读不出空间），改用自建可读性房间
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null) continue;
                string n = r.name.ToLowerInvariant();
                // 隐藏 kit 原始 shell/rug/banner 与全部 prop_ 灰盒道具（用自建房间+道具替代，避免悬空白模干扰构图）
                if (n.Contains("roomshell") || n.Contains("rug") || n.Contains("banner") || n.StartsWith("prop_")) { r.gameObject.SetActive(false); continue; }
                if (r.sharedMaterial == null) continue;
                string m = r.sharedMaterial.name.ToLowerInvariant();
                if (r.sharedMaterial.name.ToLowerInvariant() == "m_env_fabric" || r.sharedMaterial.name.ToLowerInvariant().StartsWith("m_env_fabric ")) { r.gameObject.SetActive(false); continue; } // 只隐藏悬空的深蓝布幔(P16_05)
                if (m.StartsWith("m_env_stone")) r.sharedMaterial = stone;
                else if (n.Contains("banner")) { r.gameObject.SetActive(false); Debug.Log("[TowerLookTuner] hide kit banner: " + r.name); }
                else if (n.Contains("door")) r.sharedMaterial = wood;
            }

            Transform root = new GameObject("TowerRoomDressing").transform;

            // 地面 / 天花板
            MakeBox(root, "Floor", new Vector3(0f, 0f, 0f), new Vector3(12.4f, 0.1f, 16.4f), floor);
            MakeBox(root, "Ceiling", new Vector3(0f, 4.2f, 0f), new Vector3(12.4f, 0.1f, 16.4f), ceiling);

            // 四面石墙（相机朝 +Z，正面/左右三面入画）
            MakeBox(root, "Wall_North", new Vector3(0f, 2.1f, 8.3f), new Vector3(12.4f, 4.2f, 0.3f), stone);
            MakeBox(root, "Wall_South", new Vector3(0f, 2.1f, -8.3f), new Vector3(12.4f, 4.2f, 0.3f), stoneDark);
            MakeBox(root, "Wall_West", new Vector3(-6.2f, 2.1f, 0f), new Vector3(0.3f, 4.2f, 16.4f), stoneDark);
            MakeBox(root, "Wall_East", new Vector3(6.2f, 2.1f, 0f), new Vector3(0.3f, 4.2f, 16.4f), stoneDark);

            // 北墙木门 + 暗金门框
            MakeBox(root, "Door_Wood", new Vector3(0f, 1.3f, 8.1f), new Vector3(2.4f, 2.6f, 0.22f), wood);
            MakeBox(root, "DoorFrame_L", new Vector3(-1.35f, 1.45f, 8.08f), new Vector3(0.22f, 2.9f, 0.26f), gold);
            MakeBox(root, "DoorFrame_R", new Vector3(1.35f, 1.45f, 8.08f), new Vector3(0.22f, 2.9f, 0.26f), gold);
            MakeBox(root, "DoorFrame_T", new Vector3(0f, 2.95f, 8.08f), new Vector3(2.92f, 0.22f, 0.26f), gold);

            // 四角暗金石柱
            float[,] px = { { -5.7f, -6.7f }, { 5.7f, -6.7f }, { -5.7f, 6.7f }, { 5.7f, 6.7f } };
            for (int i = 0; i < 4; i++)
                MakeBox(root, "Pillar" + i, new Vector3(px[i, 0], 2.1f, px[i, 1]), new Vector3(0.55f, 4.2f, 0.55f), gold);

            // 地摊（平铺）
            var rug = MakeBox(root, "Rug", new Vector3(0f, 0.06f, -1.6f), new Vector3(4.2f, 0.04f, 5.6f), navy);
            UnityEngine.Object.Destroy(rug.GetComponent<Collider>());

            // 道具：板条箱 x2 / 长凳 / 火盆 x2（保证道具入画）
            MakeBox(root, "Crate_A", new Vector3(3.2f, 0.4f, 0.4f), new Vector3(0.8f, 0.8f, 0.8f), wood);
            MakeBox(root, "Crate_B", new Vector3(2.5f, 0.3f, 1.3f), new Vector3(0.6f, 0.6f, 0.6f), wood);
            MakeBox(root, "Bench", new Vector3(-3.1f, 0.3f, 0.3f), new Vector3(2.0f, 0.55f, 0.6f), wood);
            for (int s = -1; s <= 1; s += 2)
            {
                var brazier = MakeBox(root, "Brazier" + (s > 0 ? "R" : "L"), new Vector3(3.6f * s, 0.55f, -3.6f), new Vector3(0.55f, 1.1f, 0.55f), gold);
                UnityEngine.Object.Destroy(brazier.GetComponent<Collider>());
                MakeBox(root, "Flame" + (s > 0 ? "R" : "L"), new Vector3(3.6f * s, 1.28f, -3.6f), new Vector3(0.28f, 0.42f, 0.28f), flame);
                var pl = new GameObject("BrazierLight" + (s > 0 ? "R" : "L")).AddComponent<Light>();
                pl.type = LightType.Point;
                pl.intensity = 5f;
                pl.range = 9f;
                pl.color = new Color(1f, 0.62f, 0.28f);
                pl.shadows = LightShadows.None;
                pl.transform.position = new Vector3(3.6f * s, 1.7f, -3.6f);
            }

            Debug.Log("[TowerLookTuner] room dressing applied: walls/floor/door/pillars/props/braziers");
        }

        static GameObject MakeBox(Transform root, string name, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        static Material MakeMat(string name, Color color, float smooth, float metal)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            return m;
        }

        static bool s_DressingApplied;

    }
}
