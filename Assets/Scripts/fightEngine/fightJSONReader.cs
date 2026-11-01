using System;
using System.IO;
using Unity.VisualScripting.Antlr3.Runtime.Misc;
using UnityEngine;

[Serializable]
//用来存储战斗数据的对象
public class FightFile
{
    public string fightID;
    public fightNode[] nodes; //每个节点的信息
}

[Serializable]
public class fightNode
{
    public string nodeID; //节点ID
    public enemiesList[] enemies; //敌人列表对象
    public alliesList[] allies; //友方列表对象
}

[Serializable]
public class enemiesList
{
    public string enemiesID; //敌人在表中的ID
    public string enemiesName; //名称
    public StatEntry[] stats; //基本数值（复用playerStats的StatEntry）
    public string[] equipIDs; //穿戴装备（只存ID，装备在equipLibrary里）
}


[Serializable]
public class alliesList
{
    public string alliesID; //友方在表中的ID
    public string alliesName; //名称
    public StatEntry[] stats; //基本数值（复用playerStats的StatEntry）
    public string[] equipIDs; //穿戴装备（只存ID，装备在equipLibrary里）
}


public class fightJSONReader : MonoBehaviour
{
    //这个脚本专门处理战斗数据的读取

    public enemiesList ReadEnemiesList(string filePath)
    {
        //先做所传入对象的初步类型判断
        if(string.IsNullOrWhiteSpace(filePath))
        {
            Debug.LogError($"传入ReadEnemiesList()的文件{filePath}为NULL");
            return null;
        }
        else if(!filePath.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogError($"传入ReadEnemiesList()的文件{filePath}不是.JSON");
            return null;
        }
        //然后读JSON内容，实例化存储并返回参数
        string json = File.ReadAllText(filePath);
        enemiesList enemiesList = JsonUtility.FromJson<enemiesList>(json);

        //最后返回敌人列表对象
        return enemiesList;
    }

    public alliesList ReadAlliesList(string filePath)
    {
        //先做所传入对象的初步类型判断
        if(string.IsNullOrWhiteSpace(filePath))
        {
            Debug.LogError($"传入ReadAlliesList()的文件{filePath}为NULL");
            return null;
        }
        else if(!filePath.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogError($"传入ReadAlliesList()的文件{filePath}不是.JSON");
            return null;
        }
        //然后读JSON内容，实例化存储并返回参数
        string json = File.ReadAllText(filePath);
        alliesList alliesList = JsonUtility.FromJson<alliesList>(json);

        //最后返回友方列表对象
        return alliesList;
    }
}
