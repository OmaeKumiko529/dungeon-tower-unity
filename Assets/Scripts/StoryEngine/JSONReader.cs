using System;
using UnityEngine;

using System.IO;


[Serializable]
public class StoryFile
{
    public string storyID;
    public StoryNode[] nodes;
}

[Serializable]
public class StoryNode
{
    public int nodeID;
    public string characterName;
    public string text;
    public string artChanges;
    public bool fight;
    public string fightID;
}

public class JSONReader : MonoBehaviour
{
    //这个脚本专门用来处理剧情JSON文件的读入

    public StoryFile ReadStoryJSON(string filePath)
    {
        //先做所传入对象的初步类型判断
        if(string.IsNullOrWhiteSpace(filePath))
        {
            Debug.LogError($"传入ReadStoryJSON()的文件{filePath}为NULL");
            return null;
        }
        else if(!filePath.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogError($"传入ReadStoryJSON()的文件{filePath}不是.JSON");
            return null;
        }
        
        //然后读JSON内容，实例化存储并返回参数，让引擎构建场景
        string json = File.ReadAllText(filePath);
        StoryFile story = JsonUtility.FromJson<StoryFile>(json);

        //最后返回剧情对象
        return story;
    }
}
