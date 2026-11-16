using System;
using UnityEngine;

[Serializable]
//用来存储装备库数据的对象
public class equipLibraryFile
{
    public equipSlotData[] slots; //槽位表
    public equipEffectData[] effects; //词条表
    public equipData[] equips; //装备表
}

[Serializable]
//槽位本体（适用位置）
public class equipSlotData
{
    public string slotID; //槽位ID，如chest.shirt
    public string slotName; //面板显示名
}

[Serializable]
//词条本体（模板），装备只引用ID
public class equipEffectData
{
    public string effectID; //词条ID
    public string trigger; //触发时机 equip/unequip/takeDamage/dealDamage/turnStart/turnEnd
    public string op; //作用方式 heal/damage/reduce/boost/special
    public string handler; //op=special时填方法名
    public string text; //面板显示的模板，{value}/{damageType}会被替换
}

[Serializable]
//装备本体
public class equipData
{
    public string equipID; //装备在表中的ID
    public string equipName; //名称
    public string slot; //适用位置
    public string desc; //描述
    public int icon; //图标：Gui_icons里切出来的精灵序号
    public string prop; //词条标签：holy/physical/charm，对应Resources/UI/equipProp里的三张图
    public statModData[] mods; //静态数值修正，只改上限
    public equipEffectRef[] effects; //效果
}

[Serializable]
//一条数值修正
public class statModData
{
    public string stat; //数值ID，对应statTable.json，如HP/MP/SD/Temptation
    public string mode; //修正方式：max=加上限，current=加当前值
    public int value; //加减值
}

[Serializable]
//词条实例
public class equipEffectRef
{
    public string effectID; //引用effects表
    public int value;
    public string damageType; //这次用的伤害类型，可空
}

public class equipJSONReader : MonoBehaviour
{
    //这个脚本专门处理装备库的读取
    [SerializeField] private TextAsset equipLibraryJson; //equipLibrary.json

    public equipLibraryFile ReadEquipLibrary()
    {
        //先做所传入对象的初步类型判断
        if (equipLibraryJson == null)
        {
            Debug.LogError("equipJSONReader.equipLibraryJson还没有在Inspector里指定");
            return null;
        }
        //然后读JSON内容，实例化存储并返回参数
        string json = equipLibraryJson.text;
        equipLibraryFile file = JsonUtility.FromJson<equipLibraryFile>(json);

        //最后返回装备库对象
        if (file == null) Debug.LogError($"equipLibrary.json解析失败:{json}");
        return file;
    }
}
