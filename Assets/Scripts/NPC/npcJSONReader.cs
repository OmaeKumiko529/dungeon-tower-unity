using System;
using UnityEngine;

[Serializable]
//用来存储NPC表数据的对象
public class npcLibraryFile
{
    public npcData[] npcs; //NPC表
}

[Serializable]
//NPC本体
public class npcData
{
    public string npcID; //NPC的ID
    public string npcName; //名字
    public string impression; //对主角的印象
    public string relationship; //关系描述
    public npcValueData[] values; //下属数值，每个NPC各不相同
}

[Serializable]
//一条NPC下属数值（0~100）
public class npcValueData
{
    public string valueID; //数值标识，如respect
    public string valueName; //显示名，如尊敬
    public int value; //当前值，0~100
}

public class npcJSONReader : MonoBehaviour
{
    //这个脚本专门处理NPC表的读取
    [SerializeField] private TextAsset npcLibraryJson; //npcLibrary.json

    public npcLibraryFile ReadNpcLibrary()
    {
        //先做所传入对象的初步类型判断
        if (npcLibraryJson == null)
        {
            Debug.LogError("npcJSONReader.npcLibraryJson还没有在Inspector里指定");
            return null;
        }
        //然后读JSON内容，实例化存储并返回参数
        string json = npcLibraryJson.text;
        npcLibraryFile file = JsonUtility.FromJson<npcLibraryFile>(json);

        //最后返回NPC表对象
        if (file == null) Debug.LogError($"npcLibrary.json解析失败:{json}");
        return file;
    }
}
