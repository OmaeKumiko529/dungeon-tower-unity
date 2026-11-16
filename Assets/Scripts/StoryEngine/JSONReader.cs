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
    public StoryRoll roll; //投骰，不配就不投
    public StoryCheck check; //判定，不配就不判定
    public string jumpStoryID; //非空时进入本节点立即跳到该storyID的剧情，从它的nodeID 0开始
    public string jumpNodeID; //非空时进入本节点立即跳走。节点引用写法：7/#7=本文件nodeID 7，home:7=剧情home的nodeID 7，home=剧情home的nodeID 0。和jumpStoryID同时配时认它
    public string nextStoryID; //非空时本节点正文播完、玩家按回车后跳到该storyID的剧情，从它的nodeID 0开始
    public string nextNodeID; //非空时本节点正文播完、玩家按回车后跳走。节点引用写法同jumpNodeID。和nextStoryID同时配时认它
    public bool isEnd; //true表示正文播完就停住，不再顺读下一个节点
    public StoryLink[] links; //条件出边，按顺序取第一条条件满足的走，都不满足就停住
    public StoryOption[] options; //选项列表，正文播完按回车弹出，最多显示3个
    public StoryStatAdjust[] adjust; //数值变化列表
    public int money; //金钱增减：正数加钱，负数扣钱，0 不处理
    public StoryItemAdd[] addItem; //发放物品列表，道具和装备都走这里
    public StoryNpcAdjust[] npcAdjust; //NPC数值变化列表，和物品/金钱合并进同一个获得提示窗
    public StoryCondition[] adjustConditions; //调整条件：全部满足才结算 adjust/money/addItem/npcAdjust；不填=无条件结算
    public bool isMask; //是否显示立绘遮罩
    public bool drawCard; //true 时本节点正文播完按回车触发抽牌动画，抽完按 isEnd/next*/顺序继续
    public int quality; //抽牌张数，<=0 或不写按 1 张处理
    public string[] drawCards; //指定抽牌结果：按 cardTable 的 cardName（或 displayName）依次固定，留空/写错的位随机；张数取 quality 与数组长度的较大值
    public StoryTextRule[] textRules; //按数值切换文案
    public string[] setFlags; //进入本节点时把这些全局flag置为true（flagID要在flagLibrary.json里登记）
    public string[] clearFlags; //进入本节点时把这些全局flag置为false
}

[Serializable]
//单条数值变化
public class StoryStatAdjust
{
    public string stat; //HP/MP/SD
    public int value; //增减量
    public int min; //调整后的下限
    public string equipID; //非空时改成穿上/替换这件装备，忽略 stat/value/min
}

[Serializable]
//单条物品发放
public class StoryItemAdd
{
    public string id; //道具填itemID，装备填equipID，类型以packageSystem的index为准
    public int count; //数量，<=0或不写按1处理
    public string flag; //可选flag条件：填flagID则只有该flag判定通过时才发放；留空=无条件发放（flagID要在flagLibrary.json里登记）
    public bool flagNot; //配合flag：不写=false，要求flag为true才发；填true则要求flag为false才发
}

[Serializable]
//单条NPC数值变化
public class StoryNpcAdjust
{
    public string npcID; //NPC的ID，如 basil
    public string valueID; //该NPC下属数值的标识，如 favor
    public int value; //增减量，结果夹在 0~100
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
    //两种用法：
    //1) 普通数值：stat 填 statTable.json 里的数值ID（HP/MP/SD/…，含 Temptation），和 value 比
    //2) 装备：stat 填槽位ID（如 chest.shirt），equipID 非空时判断该槽位穿的是不是这件装备；
    //   equipID 留空则判断该槽位有没有穿东西（左值 1=有 0=无），配合 value/op 使用
    public string stat; //数值ID，或装备条件的槽位ID
    public string op; //gte/lte/gt/lt/eq/neq
    public int value; //比较阈值；装备条件里左值只有 1/0
    public bool percent; //按百分比比较（仅普通数值条件有效）
    public bool useMax; //按上限比较（仅普通数值条件有效）
    public string equipID; //非空时改成「该槽位是否穿着这件装备」
}

[Serializable]
//节点上的投骰
public class StoryRoll
{
    public int q; //骰子个数
    public int d; //骰子面数
    public string ans; //结果存进变量表的变量名，正文里写{变量名}就能取到
}

[Serializable]
//判定：骰值除以被比较的值得到比例，引擎按固定比例分五档，每档跳一个目标
//每档都按节点引用写：3/#3=当前文件nodeID 3，home:7=剧情home的nodeID 7，home=剧情home的nodeID 0
public class StoryCheck
{
    public string against; //被比较的值：HP/MP/SD/投骰变量名/数字，是数值名时取上限
    public string critSuccess; //大成功：成功并给一个有利局面
    public string success; //成功：普通成功
    public string hard; //艰难：成功但给一个劣势局面
    public string fail; //失败：普通失败
    public string critFail; //大失败：失败并给一个劣势局面
}

[Serializable]
//一条条件出边：条件满足就跳到目标，一条都不满足剧情停在本节点
public class StoryLink
{
    public StoryCondition condition; //不配就是无条件边
    public string jumpStoryID; //非空时跳到该storyID的剧情，从它的nodeID 0开始
    public string jumpNodeID; //非空时跳走。节点引用写法：7/#7=本文件nodeID 7，home:7=剧情home的nodeID 7，home=剧情home的nodeID 0。和jumpStoryID同时配时认它
}

[Serializable]
//单个选项：玩家选了就按目标跳走
public class StoryOption
{
    public string optionText; //选项文字，能写正文里的关键字
    public string jumpStoryID; //非空时跳到该storyID的剧情，从它的nodeID 0开始
    public string jumpNodeID; //非空时跳走。节点引用写法：9/#9=本文件nodeID 9，home:7=剧情home的nodeID 7，home=剧情home的nodeID 0。和jumpStoryID同时配时认它
}

[Serializable]
//出边条件：左边 op 右边，两边都能填数值名/投骰变量名/数字
public class StoryCondition
{
    public string left; //HP/MP/SD、投骰变量名或数字
    public string op; //gte/lte/gt/lt/eq/neq
    public string right; //HP/MP/SD、投骰变量名或数字
}

[Serializable]
//全局flag登记表（flagLibrary.json）：游戏开始时全部注册成false，节点进入时再改写
public class StoryFlagFile
{
    public StoryFlag[] flags;
}

[Serializable]
//一个全局标记：flagID 全局唯一，desc 只给编辑器看
public class StoryFlag
{
    public string flagID;
    public string desc;
}

[Serializable]
//一个随机语料（每个语料一个文件，正文里写 {corpus.corpusID} 随机取一条）
public class StoryCorpus
{
    public string corpusID;
    public string[] corpus;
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
