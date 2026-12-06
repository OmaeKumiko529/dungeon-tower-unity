using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

//================== 存档数据结构（JsonUtility 可序列化） ==================

[Serializable]
public class SaveData
{
    public int saveVersion; //存档格式版本
    public string savedAtUtc;
    public string savedAtLocal;
    public string gameVersion;
    public string unityVersion;
    public string storyDataVersion; //剧情数据签名，只做诊断不做拦截（策划改剧情不该让存档失效）

    public StoryProgressSave story = new StoryProgressSave();
    public PlayerSave player = new PlayerSave();
    public PackageSave package = new PackageSave();
    public NpcSave npc = new NpcSave();
}

//剧情进度：当前剧情文件 + 节点 + 投骰变量 + 开启的flag
[Serializable]
public class StoryProgressSave
{
    public string storyID;
    public int nodeID;
    public List<RollValueSave> rolls = new List<RollValueSave>();
    public List<string> trueFlags = new List<string>();
}

[Serializable]
public class RollValueSave
{
    public string name;
    public int value;
}

//玩家数值：金钱/诱惑临时修正/全部数值当前值/装备槽
[Serializable]
public class PlayerSave
{
    public int money;
    public int temptationExtra;
    public List<StatValueSave> stats = new List<StatValueSave>();
    public List<EquipSlotSave> equipped = new List<EquipSlotSave>();
}

[Serializable]
public class StatValueSave
{
    public string id;
    public int current;
    public int max;
}

[Serializable]
public class EquipSlotSave
{
    public string slot;
    public string equipID;
}

//背包：道具与装备统一按 id+数量（装备固定 1）
[Serializable]
public class PackageSave
{
    public List<ItemStackSave> bag = new List<ItemStackSave>();
}

[Serializable]
public class ItemStackSave
{
    public string id;
    public int count;
}

//NPC 全部下属数值
[Serializable]
public class NpcSave
{
    public List<NpcValueSave> values = new List<NpcValueSave>();
}

[Serializable]
public class NpcValueSave
{
    public string npcID;
    public string valueID;
    public int value;
}

//================== 单存档自动保存系统（P0-2） ==================

//单存档槽自动保存：
//- 路径：Application.persistentDataPath/Save/save_slot0.json
//- 触发：节点推进（去抖 1.5s）、场景切换/销毁、OnApplicationQuit、OnApplicationPause
//- 加载：storyEngine.Start 里由 SaveSystem.PrepareBeforeStart/AfterStoryStarted 接管
//- 损坏/版本不符：改名为 .corrupt 备份后回退新游戏并打日志
public class SaveSystem : MonoBehaviour
{
    public const int SAVE_VERSION = 1;
    public const string SAVE_FILE_NAME = "save_slot0.json";

    //节点推进后延迟多久真正落盘：连点回车时只在停下的节点上存一次
    private const float SAVE_DEBOUNCE_SECONDS = 1.5f;

    private static SaveSystem instance;

    //存档路径
    public static string SaveDir => Path.Combine(Application.persistentDataPath, "Save");
    public static string SavePath => Path.Combine(SaveDir, SAVE_FILE_NAME);

    public static bool HasSave()
    {
        try { return File.Exists(SavePath); }
        catch (Exception) { return false; }
    }

    //删除存档（调试/验收/新游戏用）
    public static void ClearSave()
    {
        try
        {
            if (instance != null)
            {
                instance.pendingLoad = null;
                instance.dirty = false;
            }

            if (File.Exists(SavePath))
            {
                File.Delete(SavePath);
                Debug.Log($"[save] 已删除存档:{SavePath}");
            }
            else
            {
                Debug.Log("[save] 没有可删除的存档");
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[save] 删除存档失败:{e.GetType().Name} {e.Message}");
        }
    }

    private storyEngine engine;
    private playerStats stats;
    private packageSystem package;
    private npcSystem npc;

    private SaveData pendingLoad; //启动时读出的存档，等剧情表建好后恢复
    private bool pendingLoadValid;
    private bool ready; //剧情启动/读档完成前不写盘
    private bool dirty;
    private float dirtyTime;
    private int saveCount;

    //最近一次成功抓到的玩家数据：退出 Play/销毁期 playerStats 可能先被 Unity 销毁（fake-null），此时用它兜底
    private PlayerSave cachedPlayer;

    //storyEngine.Start 里、startStory() 之前调用：建单例并预读存档
    public static void PrepareBeforeStart(storyEngine targetEngine)
    {
        if (targetEngine == null) return;

        if (instance == null)
        {
            instance = targetEngine.gameObject.AddComponent<SaveSystem>();
        }

        instance.engine = targetEngine;
        instance.bindRuntimeRefs();
        instance.pendingLoad = null;
        instance.pendingLoadValid = false;
        instance.ready = false;
        instance.dirty = false;

        if (!HasSave())
        {
            Debug.Log("[save] 没有存档，开始新游戏");
            return;
        }

        if (instance.tryRead(out SaveData data, out string error))
        {
            instance.pendingLoad = data;
            instance.pendingLoadValid = isSaveUsable(data);
            Debug.Log($"[save] 找到存档：{describe(data)}（路径 {SavePath}）");
        }
        else
        {
            Debug.LogWarning($"[save] 存档不可用，回退新游戏：{error}");
            instance.backupBrokenSave();
        }
    }

    //storyEngine.Start 里、startStory() 之后调用：有存档就恢复玩家状态与剧情进度
    public static void AfterStoryStarted(storyEngine targetEngine)
    {
        if (instance == null) return;

        if (instance.pendingLoad != null && instance.pendingLoadValid)
        {
            instance.restorePending();
        }

        //剧情启动后所有运行时对象已就绪：再补绑一次，避免 PrepareBeforeStart 时漏绑
        instance.rebindMissingRefs();

        instance.ready = true;
        instance.dirty = false;
    }

    //强制立即写盘（OnApplicationQuit/场景切换/验收用），返回是否真的写了
    public static bool SaveNowForTest()
    {
        if (instance == null)
        {
            Debug.LogWarning("[save] SaveSystem 还没创建，无法立即保存");
            return false;
        }

        return instance.saveNow();
    }

    //验收/调试用状态报告
    public static string GetDebugReport()
    {
        if (instance == null) return $"[save] 未初始化 hasSave={HasSave()} path={SavePath}";

        string pending = instance.pendingLoad != null ? describe(instance.pendingLoad) : "无";
        return $"[save] hasSave={HasSave()} ready={instance.ready} dirty={instance.dirty} saveCount={instance.saveCount} " +
               $"path={SavePath} pendingLoad={pending}";
    }

    //读档失败时把坏档改名备份，避免每次启动都报同一份错的
    private void backupBrokenSave()
    {
        try
        {
            if (!File.Exists(SavePath)) return;
            string backupPath = SavePath + ".corrupt";
            if (File.Exists(backupPath)) File.Delete(backupPath);
            File.Move(SavePath, backupPath);
            Debug.LogWarning($"[save] 坏档已备份到 {backupPath}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[save] 备份坏档失败:{e.GetType().Name} {e.Message}");
        }
    }

    //只补绑缺失的引用：已有引用不覆盖，避免抓取时绑到刚创建的临时对象上
    private void rebindMissingRefs()
    {
        if (engine == null) engine = FindAnyObjectByType<storyEngine>();
        if (stats == null) stats = FindAnyObjectByType<playerStats>();
        if (package == null) package = FindAnyObjectByType<packageSystem>();
        if (npc == null) npc = FindAnyObjectByType<npcSystem>();
    }

    private void bindRuntimeRefs()
    {
        rebindMissingRefs();

        if (engine != null)
        {
            engine.NodeShown -= onNodeShown;
            engine.NodeShown += onNodeShown;
        }

        if (stats == null) Debug.LogWarning("[save] 没找到 playerStats，存档里不会包含玩家数值");
        if (package == null) Debug.LogWarning("[save] 没找到 packageSystem，存档里不会包含背包");
        if (npc == null) Debug.LogWarning("[save] 没找到 npcSystem，存档里不会包含 NPC 数值");
    }

    //节点显示出来：标记脏，去抖后再落盘
    private void onNodeShown(string storyID, int nodeID)
    {
        if (!ready) return;
        dirty = true;
        dirtyTime = Time.unscaledTime;
    }

    private void restorePending()
    {
        SaveData data = pendingLoad;
        if (data == null) return;

        try
        {
            //读档时可能比某些组件晚初始化，先补绑再恢复
            rebindMissingRefs();
            if (stats == null) Debug.LogWarning("[save] 读档时找不到 playerStats，玩家数值未恢复");
            if (package == null) Debug.LogWarning("[save] 读档时找不到 packageSystem，背包未恢复");
            if (npc == null) Debug.LogWarning("[save] 读档时找不到 npcSystem，NPC 数值未恢复");

            //先恢复玩家数值/背包/NPC：读档后正文里的数值条件、装备条件要用恢复后的值求值
            if (stats != null && data.player != null)
            {
                stats.RestoreSave(data.player);
                cachedPlayer = data.player;
            }
            if (package != null && data.package != null) package.RestoreSave(data.package);
            if (npc != null && data.npc != null) npc.RestoreSave(data.npc);

            bool ok = engine != null && engine.RestoreProgress(data.story);
            if (ok)
            {
                Debug.Log($"[save] 读档成功：{describe(data)}");
            }
            else
            {
                Debug.LogWarning("[save] 剧情进度恢复失败（节点/剧情文件可能被改过），保留新游戏进度");
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[save] 恢复存档异常，保留新游戏进度:{e.GetType().Name} {e.Message}");
        }
        finally
        {
            pendingLoad = null;
        }
    }

    private bool saveNow()
    {
        if (!ready)
        {
            Debug.Log("[save] 剧情还没启动完成，跳过这次保存");
            return false;
        }

        try
        {
            SaveData data = capture();
            if (data == null) return false;

            Directory.CreateDirectory(SaveDir);
            string json = JsonUtility.ToJson(data, true);

            //先写临时文件再替换，写到一半退出也不会留下半截存档
            string tempPath = SavePath + ".tmp";
            File.WriteAllText(tempPath, json);
            if (File.Exists(SavePath)) File.Delete(SavePath);
            File.Move(tempPath, SavePath);

            dirty = false;
            saveCount++;
            Debug.Log($"[save] 已保存（第{saveCount}次）：{describe(data)} -> {SavePath}");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[save] 保存失败:{e.GetType().Name} {e.Message}");
            return false;
        }
    }

    //抓当前运行时状态；任何一部分抓不到就跳过对应部分（不让整次保存失败）
    private SaveData capture()
    {
        SaveData data = new SaveData
        {
            saveVersion = SAVE_VERSION,
            savedAtUtc = DateTime.UtcNow.ToString("o"),
            savedAtLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            gameVersion = Application.version,
            unityVersion = Application.unityVersion,
            storyDataVersion = StoryDataBootstrap.CurrentDataVersion,
        };

        //退出/销毁期引用可能已失效（Unity fake-null），先补绑；仍缺玩家数据则用最近快照兜底
        rebindMissingRefs();

        if (engine != null) data.story = engine.CaptureProgress();
        else Debug.LogWarning("[save] 抓取时找不到 storyEngine，本次不保存");

        if (stats != null)
        {
            data.player = stats.CaptureSave();
            if (data.player != null) cachedPlayer = data.player;
        }
        else if (cachedPlayer != null)
        {
            data.player = cachedPlayer;
            Debug.LogWarning("[save] 抓取时找不到 playerStats，改用最近一次玩家数据快照");
        }
        else
        {
            Debug.LogWarning("[save] 抓取时找不到 playerStats 且无快照：本次存档不含玩家数值");
        }

        if (package != null) data.package = package.CaptureSave();
        else Debug.LogWarning("[save] 抓取时找不到 packageSystem：本次存档不含背包");

        if (npc != null) data.npc = npc.CaptureSave();
        else Debug.LogWarning("[save] 抓取时找不到 npcSystem：本次存档不含 NPC 数值");

        if (data.story == null || string.IsNullOrEmpty(data.story.storyID))
        {
            Debug.LogWarning("[save] 没有正在播放的剧情节点，这次不保存");
            return null;
        }

        return data;
    }

    private bool tryRead(out SaveData data, out string error)
    {
        data = null;
        error = "";
        try
        {
            if (!File.Exists(SavePath))
            {
                error = "存档文件不存在";
                return false;
            }

            string json = File.ReadAllText(SavePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "存档文件为空";
                return false;
            }

            data = JsonUtility.FromJson<SaveData>(json);
            if (data == null)
            {
                error = "存档 JSON 解析失败";
                return false;
            }

            return true;
        }
        catch (Exception e)
        {
            error = $"{e.GetType().Name} {e.Message}";
            return false;
        }
    }

    private static bool isSaveUsable(SaveData data)
    {
        if (data == null) return false;
        if (data.saveVersion != SAVE_VERSION)
        {
            Debug.LogWarning($"[save] 存档格式版本不符：存档={data.saveVersion}，当前={SAVE_VERSION}，回退新游戏");
            return false;
        }
        if (data.story == null || string.IsNullOrWhiteSpace(data.story.storyID))
        {
            Debug.LogWarning("[save] 存档缺少剧情进度，回退新游戏");
            return false;
        }
        return true;
    }

    private static string describe(SaveData data)
    {
        if (data == null) return "无";
        string node = data.story != null ? $"{data.story.storyID}:{data.story.nodeID}" : "?";
        int equipped = data.player != null && data.player.equipped != null ? data.player.equipped.Count : 0;
        int statCount = data.player != null && data.player.stats != null ? data.player.stats.Count : 0;
        int bag = data.package != null && data.package.bag != null ? data.package.bag.Count : 0;
        int npcCount = data.npc != null && data.npc.values != null ? data.npc.values.Count : 0;
        return $"节点={node} 金钱={data.player?.money} 数值条目={statCount} 装备槽={equipped} 背包条目={bag} NPC数值={npcCount} 存档时间={data.savedAtLocal}";
    }

    private void Update()
    {
        if (!ready || !dirty) return;
        if (Time.unscaledTime - dirtyTime < SAVE_DEBOUNCE_SECONDS) return;

        saveNow();
    }

    //场景切换：本组件挂在 storyEngine 所在 GameObject 上，随场景一起销毁，销毁前存一次
    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (engine != null) engine.NodeShown -= onNodeShown;
        if (ready) saveNow();
    }

    private void OnApplicationQuit()
    {
        if (ready) saveNow();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused && ready) saveNow();
    }

    //场景切换兜底：新场景加载时旧场景已经销毁，这里只更新引擎引用，避免旧引用被误用
    private void OnEnable()
    {
        SceneManager.sceneLoaded -= onSceneLoaded;
        SceneManager.sceneLoaded += onSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= onSceneLoaded;
    }

    private void onSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (engine == null) engine = FindAnyObjectByType<storyEngine>();
    }
}
