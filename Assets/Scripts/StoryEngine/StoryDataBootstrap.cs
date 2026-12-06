using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

//剧情数据启动引导：解决打包后读不到剧情 JSON 的问题（P0-1）
//- 编辑器：直接读 Assets/Scripts/StoryEngine 源目录（策划改了 F5 就能读到）
//- 打包后：读 StreamingAssets/StoryEngine 里随包携带的副本；首次启动/版本变化时
//  整目录拷贝到 Application.persistentDataPath/StoryEngine，之后都读持久化目录（幂等）
//- StreamingAssets 里的副本由编辑器菜单 / 打包前自动同步（IPreprocessBuildWithReport）
public static class StoryDataBootstrap
{
    //编辑器里的剧情源目录（相对工程根目录，与 storyEngine.STORY_DIR 保持一致）
    public const string EDITOR_STORY_DIR = "Assets/Scripts/StoryEngine";

    //StreamingAssets 下的子目录名（打包后原样进包）
    public const string STREAMING_FOLDER = "StoryEngine";

    //持久化目录里的版本标记文件：内容 = 数据签名，签名一致就跳过拷贝
    private const string VERSION_FILE_NAME = ".storydata_version";

    //拷贝失败等异常只报一次，避免每帧刷屏
    private static bool warnedCopyFailure;

    //本次运行读到的数据签名（存档诊断用）
    private static string cachedDataVersion = "";

    //编辑器里直接读源目录
    public static string StorySourceDir => EDITOR_STORY_DIR;

    //持久化目录：Application.persistentDataPath/StoryEngine
    public static string PersistentDir =>
        Path.Combine(Application.persistentDataPath, STREAMING_FOLDER);

    //随包携带的目录：Application.streamingAssetsPath/StoryEngine
    public static string StreamingDir =>
        Path.Combine(Application.streamingAssetsPath, STREAMING_FOLDER);

    //当前剧情数据签名（文件名+长度+写入时间哈希）：编辑器取源目录，玩家取随包目录
    public static string CurrentDataVersion
    {
        get
        {
            if (!string.IsNullOrEmpty(cachedDataVersion)) return cachedDataVersion;

            string dir = Application.isEditor && Directory.Exists(EDITOR_STORY_DIR)
                ? EDITOR_STORY_DIR
                : StreamingDir;
            cachedDataVersion = Directory.Exists(dir) ? ComputeDirectorySignature(dir) : "";
            return cachedDataVersion;
        }
    }

    //剧情 JSON 实际读取目录：
    //编辑器 -> 源目录；玩家 -> 持久化目录（缺失/版本更新时先从 StreamingAssets 拷一份）
    public static string ResolveStoryDir()
    {
        if (Application.isEditor && Directory.Exists(EDITOR_STORY_DIR))
        {
            return EDITOR_STORY_DIR;
        }

        return EnsureRuntimeCopy(out _, out _);
    }

    //flag登记表路径：与剧情目录同规则
    public static string ResolveFlagLibraryPath()
    {
        string dir = ResolveStoryDir();
        string path = Path.Combine(dir, "flagLibrary.json");

        //兜底：持久化目录里没有但随包目录里有，直接从随包目录读（只读不写）
        if (!File.Exists(path) && !Application.isEditor)
        {
            string streamingPath = Path.Combine(StreamingDir, "flagLibrary.json");
            if (File.Exists(streamingPath)) return streamingPath;
        }

        return path;
    }

    //确保持久化目录里有一份可读的剧情副本，返回实际读取目录
    //copied=true 表示这次真的执行了拷贝；reason 给日志用
    public static string EnsureRuntimeCopy(out bool copied, out string reason)
    {
        copied = false;
        reason = "";

        string sourceDir = StreamingDir;
        string targetDir = PersistentDir;
        string versionPath = Path.Combine(targetDir, VERSION_FILE_NAME);

        //随包目录不存在：正式包里属于打包错误，但编辑器自检/热更场景允许直接读持久化目录
        if (!Directory.Exists(sourceDir))
        {
            reason = $"StreamingAssets 剧情目录不存在:{sourceDir}";
            if (!warnedCopyFailure)
            {
                Debug.LogWarning($"[storyData] {reason}，改为直接读持久化目录（若也没有剧情就会读取失败）");
                warnedCopyFailure = true;
            }

            return targetDir;
        }

        string sourceSignature = ComputeDirectorySignature(sourceDir);
        if (string.IsNullOrEmpty(sourceSignature))
        {
            reason = "StreamingAssets 剧情目录里没有 json 文件";
            Debug.LogError($"[storyData] {reason}，检查打包前同步是否执行");
            return targetDir;
        }

        string existing = File.Exists(versionPath) ? ReadAllTextSafe(versionPath) : "";
        bool hasAllFiles = Directory.Exists(targetDir) && Directory.GetFiles(targetDir, "*.json").Length > 0;
        if (hasAllFiles && existing == sourceSignature)
        {
            reason = $"版本一致（{sourceSignature}），跳过拷贝";
            cachedDataVersion = sourceSignature;
            return targetDir;
        }

        //拷贝可能因为刚构建/杀软扫描等瞬时文件占用失败：自动重试一次，避免首启日志出现异常
        const int copyAttempts = 2;
        for (int attempt = 1; attempt <= copyAttempts; attempt++)
        {
            try
            {
                int copiedCount = CopyStoryFiles(sourceDir, targetDir);
                copied = true;
                Directory.CreateDirectory(targetDir);
                WriteAllTextSafe(versionPath, sourceSignature);
                cachedDataVersion = sourceSignature;
                reason = hasAllFiles
                    ? $"检测到版本更新，重新拷贝 {copiedCount} 个文件"
                    : $"首次启动，从 StreamingAssets 拷贝 {copiedCount} 个文件";
                if (attempt > 1) reason += "（第 2 次尝试成功）";
                Debug.Log($"[storyData] {reason} -> {targetDir}");
                break;
            }
            catch (Exception e)
            {
                reason = $"拷贝剧情失败:{e.GetType().Name} {e.Message}";
                if (attempt < copyAttempts)
                {
                    Debug.LogWarning($"[storyData] {reason}，150ms 后重试（瞬时文件占用/杀软扫描等）");
                    System.Threading.Thread.Sleep(150);
                }
                else
                {
                    Debug.LogError($"[storyData] {reason}（已重试 {copyAttempts} 次）");
                }
            }
        }

        return targetDir;
    }

    //把源目录里的剧情 json 覆盖拷贝到目标目录；返回拷贝的文件数
    //同时清掉源目录里已经没有的旧 json，避免重复 storyID 之类的残留数据
    private static int CopyStoryFiles(string sourceDir, string targetDir)
    {
        Directory.CreateDirectory(targetDir);

        string[] sourceFiles = Directory.GetFiles(sourceDir, "*.json", SearchOption.AllDirectories);
        int copied = 0;
        HashSet<string> sourceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string sourceFile in sourceFiles)
        {
            string relative = Path.GetRelativePath(sourceDir, sourceFile);
            //_legacy 是已下线的旧剧情（sampleStory 等）：不拷进包，避免旧 storyID 被加载
            if (isExcludedRelative(relative)) continue;
            sourceNames.Add(relative);

            string targetFile = Path.Combine(targetDir, relative);
            string targetParent = Path.GetDirectoryName(targetFile);
            if (!string.IsNullOrEmpty(targetParent)) Directory.CreateDirectory(targetParent);

            //先写临时文件再替换，拷贝到一半崩了也不会留半截 JSON
            string tempFile = targetFile + ".tmp";
            File.Copy(sourceFile, tempFile, true);
            if (File.Exists(targetFile)) File.Delete(targetFile);
            File.Move(tempFile, targetFile);
            copied++;
        }

        //清理旧版本残留的 json
        foreach (string targetFile in Directory.GetFiles(targetDir, "*.json", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(targetDir, targetFile);
            if (!sourceNames.Contains(relative))
            {
                try { File.Delete(targetFile); }
                catch (Exception) { /* 残留文件删不掉不影响读档，忽略 */ }
            }
        }

        return copied;
    }

    //目录签名：把所有 json 的 相对路径+长度+最后写入时间 拼起来取 MD5
    //策划改内容 / 增删文件都会让签名变化，从而触发重新拷贝
    public static string ComputeDirectorySignature(string dir)
    {
        if (!Directory.Exists(dir)) return "";

        string[] files = Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories);
        if (files.Length == 0) return "";
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        StringBuilder builder = new StringBuilder();
        foreach (string file in files)
        {
            string relative = Path.GetRelativePath(dir, file);
            if (isExcludedRelative(relative)) continue;
            FileInfo info = new FileInfo(file);
            builder.Append(relative).Append('|')
                   .Append(info.Length).Append('|')
                   .Append(info.LastWriteTimeUtc.Ticks).Append('\n');
        }

        using MD5 md5 = MD5.Create();
        byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString()));
        StringBuilder hex = new StringBuilder(hash.Length * 2);
        foreach (byte b in hash) hex.Append(b.ToString("x2"));
        return hex.ToString();
    }

    //编辑器专用：把源目录剧情 json 同步到 Assets/StreamingAssets/StoryEngine
    //返回同步的文件数；打包前自动调用，也可以走菜单手动执行
    public static int SyncEditorDataToStreamingAssets()
    {
#if UNITY_EDITOR
        string sourceDir = EDITOR_STORY_DIR;
        string targetDir = Path.Combine(Application.dataPath, "StreamingAssets", STREAMING_FOLDER);

        if (!Directory.Exists(sourceDir))
        {
            Debug.LogError($"[storyData] 源目录不存在，无法同步:{sourceDir}");
            return 0;
        }

        int copied = 0;
        try
        {
            copied = CopyStoryFiles(sourceDir, targetDir);
            //同步后签名要重算
            cachedDataVersion = "";
            Debug.Log($"[storyData] 已同步 {copied} 个剧情 json 到 {targetDir}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[storyData] 同步 StreamingAssets 失败:{e.GetType().Name} {e.Message}");
        }

        return copied;
#else
        return 0;
#endif
    }

    //自检入口（编辑器菜单 / pipeline eval 都能调）：返回多行报告，含 PASS/FAIL
    //重点模拟「非 Editor 路径」：从源目录拷到一个独立自检目录，再验证可读与幂等
    public static string RunSelfTest()
    {
        StringBuilder report = new StringBuilder();
        report.AppendLine("[storyData] Build 剧情路径自检");

        string editorDir = EDITOR_STORY_DIR;
        report.AppendLine($"  编辑器源目录 : {Path.GetFullPath(editorDir)}（存在={Directory.Exists(editorDir)}）");
        report.AppendLine($"    源 json 数 : {CountJson(editorDir)}，签名={(Directory.Exists(editorDir) ? ComputeDirectorySignature(editorDir) : "无")}");

        report.AppendLine($"  StreamingAssets 目录 : {StreamingDir}（存在={Directory.Exists(StreamingDir)}）");
        report.AppendLine($"    随包 json 数 : {CountJson(StreamingDir)}，签名={(Directory.Exists(StreamingDir) ? ComputeDirectorySignature(StreamingDir) : "无")}");

        report.AppendLine($"  持久化目录 : {PersistentDir}（存在={Directory.Exists(PersistentDir)}）");
        report.AppendLine($"    已有版本标记 : {(File.Exists(Path.Combine(PersistentDir, VERSION_FILE_NAME)) ? ReadAllTextSafe(Path.Combine(PersistentDir, VERSION_FILE_NAME)) : "无")}");

        //模拟非 Editor：从源目录拷到独立自检目录，验证代码路径与幂等性
        bool simulatePass = true;
        string selfTestDir = Path.Combine(Application.persistentDataPath, "StoryEngine_selftest");
        try
        {
            if (Directory.Exists(selfTestDir)) Directory.Delete(selfTestDir, true);

            int firstCopy = CopyStoryFiles(editorDir, selfTestDir);
            string firstSig = ComputeDirectorySignature(selfTestDir);
            string sourceSig = ComputeDirectorySignature(editorDir);
            bool filesReadable = firstCopy > 0 &&
                                 File.Exists(Path.Combine(selfTestDir, "sampleIndex.json")) &&
                                 File.Exists(Path.Combine(selfTestDir, "flagLibrary.json"));
            bool signatureMatch = firstSig == sourceSig;

            int secondCopy = CopyStoryFiles(editorDir, selfTestDir);
            bool secondSigMatch = ComputeDirectorySignature(selfTestDir) == sourceSig;

            report.AppendLine($"  [模拟非Editor] 首次拷贝 {firstCopy} 个文件，可读关键文件={filesReadable}，目录签名一致={signatureMatch}");
            report.AppendLine($"  [模拟非Editor] 二次拷贝 {secondCopy} 个文件（幂等验证：文件可直接重写、无残留），签名仍一致={secondSigMatch}");

            if (!filesReadable || !signatureMatch || !secondSigMatch)
            {
                simulatePass = false;
            }
        }
        catch (Exception e)
        {
            simulatePass = false;
            report.AppendLine($"  [模拟非Editor] 异常:{e.GetType().Name} {e.Message}");
        }
        finally
        {
            try { if (Directory.Exists(selfTestDir)) Directory.Delete(selfTestDir, true); } catch (Exception) { /* 自检目录清理失败忽略 */ }
        }

        //真实运行时路径：非 Editor 会走这里
        bool runtimePass = false;
        try
        {
            string runtimeDir = EnsureRuntimeCopy(out bool copied, out string reason);
            int runtimeJson = CountJson(runtimeDir);
            runtimePass = runtimeJson > 0;
            report.AppendLine($"  [运行时路径] EnsureRuntimeCopy -> {runtimeDir}");
            report.AppendLine($"  [运行时路径] copied={copied}，json 数={runtimeJson}，原因={reason}");

            //幂等：紧接着再调一次，应该跳过拷贝
            EnsureRuntimeCopy(out bool copiedAgain, out string reasonAgain);
            report.AppendLine($"  [运行时路径] 二次调用 copied={copiedAgain}，原因={reasonAgain}");
            runtimePass = runtimePass && !copiedAgain;
        }
        catch (Exception e)
        {
            report.AppendLine($"  [运行时路径] 异常:{e.GetType().Name} {e.Message}");
        }

        bool pass = simulatePass && runtimePass;
        report.AppendLine(pass ? "[storyData] 自检结果：PASS" : "[storyData] 自检结果：FAIL（见上面日志）");
        Debug.Log(report.ToString());
        return report.ToString();
    }

    //_legacy 目录是已下线旧剧情：不拷贝、不计入签名/数量，避免旧 storyID 混进包
    private static bool isExcludedRelative(string relativePath)
    {
        string normalized = relativePath.Replace('\\', '/');
        return normalized.StartsWith("_legacy/", StringComparison.OrdinalIgnoreCase)
            || normalized.IndexOf("/_legacy/", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static int CountJson(string dir)
    {
        if (!Directory.Exists(dir)) return 0;

        int count = 0;
        foreach (string file in Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories))
        {
            if (isExcludedRelative(Path.GetRelativePath(dir, file))) continue;
            count++;
        }

        return count;
    }

    private static string ReadAllTextSafe(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception) { return ""; }
    }

    private static void WriteAllTextSafe(string path, string text)
    {
        string tempPath = path + ".tmp";
        File.WriteAllText(tempPath, text);
        if (File.Exists(path)) File.Delete(path);
        File.Move(tempPath, path);
    }
}

#if UNITY_EDITOR
//打包前自动把编辑器源目录的剧情 json 同步进 StreamingAssets
//只加文件不改场景，属于 Assets/Scripts 范围内的编辑器工具
public class StoryDataBuildSync : UnityEditor.Build.IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
    {
        int copied = StoryDataBootstrap.SyncEditorDataToStreamingAssets();
        Debug.Log($"[storyData] 打包前同步剧情数据完成：{copied} 个文件");
    }
}
#endif
