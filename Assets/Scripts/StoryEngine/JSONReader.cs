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
    public StoryStatAdjust[] adjust; //数值变化列表
    public StoryItemAdd[] addItem; //发放物品列表，道具和装备都走这里
    public bool isMask; //是否显示立绘遮罩
    public StoryTextRule[] textRules; //按数值切换文案
}

[Serializable]
//单条数值变化
public class StoryStatAdjust
{
    public string stat; //HP/MP/SD
    public int value; //增减量
    public int min; //调整后的下限
}

[Serializable]
//单条物品发放
public class StoryItemAdd
{
    public string id; //道具填itemID，装备填equipID，类型以packageSystem的index为准
    public int count; //数量，<=0或不写按1处理
}

[Serializable]
//节点的文案规则
public class StoryTextRule
{
    public StoryTextCondition[] conditions; //全部满足才命中
    public string characterName; //命中后覆盖说话人
    public string text; //命中后显示的文本
}

[Serializable]
//单条文案判定
public class StoryTextCondition
{
    public string stat; //HP/MP/SD
    public string op; //gte/lte/gt/lt/eq/neq
    public int value; //比较阈值
    public bool percent; //按百分比比较
    public bool useMax; //按上限比较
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
