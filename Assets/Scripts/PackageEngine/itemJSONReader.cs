using System;
using UnityEngine;

[Serializable]
//用来存储物品表数据的对象
public class itemLibraryFile
{
    public packageEntry[] index; //背包可登记的条目：type + 引用ID
    public itemData[] items; //道具的静态定义
}

//维护物品类型表，加新类型先加这里
public enum ItemType
{
    Consumable, //消耗品
    Quest, //任务物品
    Material, //素材
    Equipment, //装备
}

[Serializable]
//背包可登记条目，index只负责寻址和分类，不存展示数据
public class packageEntry
{
    public string type; //ItemType，决定去item表还是equip表查
    public string id; //道具填itemID，装备填equipID
}

[Serializable]
//道具的静态定义，类型以index为准，这里不重复存
public class itemData
{
    public string itemID; //和index里的id对应
    public string itemName; //名称
    public string itemDescription; //描述
    public int maxStack; //堆叠上限，<=0表示不限
    public int icon; //图标：Gui_icons里切出来的精灵序号
}

public class itemJSONReader : MonoBehaviour
{
    //这个脚本专门处理物品表的读取
    [SerializeField] private TextAsset itemListJson; //sampleItems.json

    public itemLibraryFile ReadItemLibrary()
    {
        //先做所传入对象的初步类型判断
        if (itemListJson == null)
        {
            Debug.LogError("itemJSONReader.itemListJson还没有在Inspector里指定");
            return null;
        }
        //然后读JSON内容，实例化存储并返回参数
        string json = itemListJson.text;
        itemLibraryFile file = JsonUtility.FromJson<itemLibraryFile>(json);

        //最后返回物品表对象
        if (file == null) Debug.LogError($"sampleItems.json解析失败:{json}");
        return file;
    }
}
