using System;
using System.Collections.Generic;
using UnityEngine;

//背包里的一条记录：道具按ID叠加成一条，装备一件一条
public class packageSlot
{
    public string id; //itemID或equipID
    public int count; //道具是数量，装备固定1
}

public class packageSystem : MonoBehaviour
{
    //这个脚本维护背包

    [SerializeField] private itemJSONReader reader; //物品表读取器
    [SerializeField] private equipLibrary equipLib; //装备库，按ID取装备定义用

    //item和equip共用一个命名空间
    private readonly Dictionary<string, ItemType> indexTable = new();

    //道具定义
    private readonly Dictionary<string, itemData> itemTable = new();

    //背包
    private readonly List<packageSlot> bag = new();

    void Awake()
    {
        if (reader == null)
        {
            Debug.LogError("packageSystem.reader还没有在Inspector里指定");
            return;
        }
        Load(reader.ReadItemLibrary());
    }

    //注册index和道具表，顺便把写错的ID先报出来
    private void Load(itemLibraryFile file)
    {
        if (file == null) return;

        indexTable.Clear();
        itemTable.Clear();

        //先注册道具定义，index里的道具条目要用它校验
        if (file.items != null)
        {
            foreach (var item in file.items)
            {
                if (string.IsNullOrWhiteSpace(item.itemID))
                {
                    Debug.LogError("packageSystem.Load()里有道具没有itemID");
                    continue;
                }
                if (itemTable.ContainsKey(item.itemID))
                {
                    Debug.LogError($"packageSystem.Load()里道具ID重复:{item.itemID}");
                    continue;
                }
                itemTable[item.itemID] = item;
            }
        }

        //再注册index，类型字符串只在这一处转成枚举
        if (file.index == null) return;
        foreach (var entry in file.index)
        {
            if (string.IsNullOrWhiteSpace(entry.id))
            {
                Debug.LogError("packageSystem.Load()里有index条目没有id");
                continue;
            }
            if (indexTable.ContainsKey(entry.id))
            {
                Debug.LogError($"packageSystem.Load()里index的ID重复:{entry.id}");
                continue;
            }
            if (!Enum.TryParse(entry.type, true, out ItemType type))
            {
                Debug.LogError($"packageSystem.Load()里条目{entry.id}的类型无法识别:{entry.type}");
                continue;
            }

            //道具条目必须能在同文件的items表里找到；装备要等equipLibrary加载完才好校验
            if (type != ItemType.Equipment && !itemTable.ContainsKey(entry.id))
            {
                Debug.LogError($"packageSystem.Load()里道具条目{entry.id}在items表里不存在");
                continue;
            }

            indexTable[entry.id] = type;
        }
    }

    //对外添加道具，返回实际放进背包的数量；itemID必须是index里登记过的道具
    public int AddItem(string itemID, int itemCount)
    {
        if (itemCount <= 0) return 0;

        if (!TryGetType(itemID, out ItemType type))
        {
            Debug.LogError($"packageSystem.AddItem()未配置的道具ID:{itemID}");
            return 0;
        }
        if (type == ItemType.Equipment)
        {
            Debug.LogError($"packageSystem.AddItem()里{itemID}是装备，请用AddEquip()添加");
            return 0;
        }

        //找到已有记录就叠加，上限从道具表取
        packageSlot slot = FindSlot(itemID);
        int oldCount = slot == null ? 0 : slot.count;
        int maxStack = GetMaxStack(itemID);
        long total = (long)oldCount + itemCount;
        int newCount = (int)Math.Min(total, maxStack);
        long overflow = total - maxStack;

        //装不下的部分报出来，不静默丢掉
        if (overflow > 0)
        {
            Debug.LogWarning($"背包里的{itemID}到达堆叠上限{maxStack}，溢出的{overflow}个没有放进背包");
        }

        if (slot == null)
        {
            if (newCount <= 0) return 0;
            slot = new packageSlot { id = itemID };
            bag.Add(slot);
        }
        slot.count = newCount;

        int added = newCount - oldCount;
        Debug.Log($"为背包添加{added}个物品{itemID}，当前{newCount}");
        return added;
    }

    //对外添加装备，count代表件数（同名装备也各占一条记录），返回实际放进背包的件数
    public int AddEquip(string equipID, int equipCount = 1)
    {
        if (equipCount <= 0) return 0;

        if (!TryGetType(equipID, out ItemType type))
        {
            Debug.LogError($"packageSystem.AddEquip()未配置的装备ID:{equipID}");
            return 0;
        }
        if (type != ItemType.Equipment)
        {
            Debug.LogError($"packageSystem.AddEquip()里{equipID}不是装备，请用AddItem()添加");
            return 0;
        }

        //每件装备单独一条记录，方便以后加instanceID
        for (int i = 0; i < equipCount; i++)
        {
            bag.Add(new packageSlot { id = equipID, count = 1 });
        }
        Debug.Log($"为背包添加{equipCount}件装备{equipID}，当前{GetCount(equipID)}件");
        return equipCount;
    }

    //对外移除道具，返回实际移除的数量；装备一件一条，移除一件就整条删掉
    public int RemoveItem(string id, int itemCount)
    {
        if (itemCount <= 0) return 0;

        int removed = 0;
        for (int i = bag.Count - 1; i >= 0 && removed < itemCount; i--)
        {
            if (bag[i].id != id) continue;

            int take = Math.Min(itemCount - removed, bag[i].count);
            bag[i].count -= take;
            removed += take;
            if (bag[i].count <= 0) bag.RemoveAt(i);
        }

        if (removed <= 0)
        {
            Debug.LogWarning($"packageSystem.RemoveItem()背包里没有{id}可以移除");
            return 0;
        }

        Debug.Log($"从背包移除{removed}个物品{id}，当前{GetCount(id)}");
        return removed;
    }

    //外部查数量用，道具返回堆叠数，装备返回件数
    public int GetCount(string id)
    {
        int total = 0;
        foreach (var slot in bag)
        {
            if (slot.id == id) total += slot.count;
        }
        return total;
    }

    //按ID取类型，index里没登记就报错
    public bool TryGetType(string id, out ItemType type)
    {
        if (indexTable.TryGetValue(id, out type)) return true;

        Debug.LogError($"packageSystem.TryGetType()未登记的ID:{id}");
        return false;
    }

    //面板要显示道具名称/描述时按ID回表查，不复制字段
    public itemData GetItemData(string itemID)
    {
        if (itemTable.TryGetValue(itemID, out itemData data)) return data;

        Debug.LogError($"packageSystem.GetItemData()未配置的道具ID:{itemID}");
        return null;
    }

    //装备数据统一从equipLibrary取，这里只做转发；注意别在Awake阶段跨组件调用
    public equipData GetEquipData(string equipID)
    {
        if (equipLib == null)
        {
            Debug.LogError("packageSystem.equipLib还没有在Inspector里指定");
            return null;
        }
        return equipLib.GetEquip(equipID);
    }

    //面板排列背包用的快照，复制一份，避免外部改到真背包
    public List<packageSlot> GetBagSnapshot()
    {
        return new List<packageSlot>(bag);
    }

    //================== 存档（SaveSystem 用） ==================

    //抓背包全部条目（道具+装备），装备 count 固定 1
    public PackageSave CaptureSave()
    {
        PackageSave save = new PackageSave();
        foreach (packageSlot slot in bag)
        {
            if (slot == null || string.IsNullOrWhiteSpace(slot.id) || slot.count <= 0) continue;
            save.bag.Add(new ItemStackSave { id = slot.id, count = slot.count });
        }

        return save;
    }

    //恢复背包：清空后按存档条目重建（保留原有叠放数量），非法条目跳过
    public void RestoreSave(PackageSave save)
    {
        if (save == null) return;

        bag.Clear();
        if (save.bag != null)
        {
            foreach (ItemStackSave entry in save.bag)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) || entry.count <= 0) continue;
                bag.Add(new packageSlot { id = entry.id, count = entry.count });
            }
        }

        Debug.Log($"[save] 背包已恢复：{bag.Count} 条");
    }

    //面板取图标序号：道具查itemTable，装备查equipLibrary；没配图标的返回-1
    public int GetIconIndex(string id)
    {
        if (!indexTable.TryGetValue(id, out ItemType type))
        {
            Debug.LogWarning($"packageSystem.GetIconIndex()未登记的ID:{id}");
            return -1;
        }

        if (type == ItemType.Equipment)
        {
            equipData equip = GetEquipData(id);
            return equip == null ? -1 : equip.icon;
        }

        itemData data = GetItemData(id);
        return data == null ? -1 : data.icon;
    }

    //面板显示装备位置名，如“武器”；取不到返回空串
    public string GetEquipSlotName(string equipID)
    {
        if (equipLib == null)
        {
            Debug.LogError("packageSystem.equipLib还没有在Inspector里指定");
            return string.Empty;
        }

        equipData equip = equipLib.GetEquip(equipID);
        if (equip == null) return string.Empty;

        equipSlotData slot = equipLib.GetSlot(equip.slot);
        return slot == null ? string.Empty : slot.slotName;
    }

    //面板显示装备的词条标签（holy/physical/charm），没配返回空串
    public string GetEquipProp(string equipID)
    {
        if (equipLib == null)
        {
            Debug.LogError("packageSystem.equipLib还没有在Inspector里指定");
            return string.Empty;
        }

        equipData equip = equipLib.GetEquip(equipID);
        return equip == null || equip.prop == null ? string.Empty : equip.prop;
    }

    //面板显示一条装备效果：词条模板里的{value}/{damageType}填好，伤害类型换成中文
    public string DescribeEquipEffect(equipEffectRef reference)
    {
        if (equipLib == null || reference == null) return string.Empty;

        equipEffectRef shown = new()
        {
            effectID = reference.effectID,
            value = reference.value,
            damageType = DamageTypeName(reference.damageType)
        };
        return equipLib.Describe(shown);
    }

    //伤害类型转面板文字
    private static string DamageTypeName(string damageType)
    {
        switch (damageType)
        {
            case "physical": return "物理";
            case "magic": return "魔法";
            case "holy": return "神圣";
            case "charm": return "魅惑";
            default: return damageType ?? string.Empty;
        }
    }

    //面板显示名：道具查itemTable，装备查equipLibrary，取不到就退回ID
    public string GetDisplayName(string id)
    {
        if (!indexTable.TryGetValue(id, out ItemType type)) return id;

        if (type == ItemType.Equipment)
        {
            equipData equip = GetEquipData(id);
            return equip == null ? id : equip.equipName;
        }

        itemData data = GetItemData(id);
        return data == null ? id : data.itemName;
    }

    //背包里是否已有这条记录（装备用来避免重复放入）
    public bool HasItem(string id)
    {
        return FindSlot(id) != null;
    }

    //找背包里已有的记录
    private packageSlot FindSlot(string id)
    {
        foreach (var slot in bag)
        {
            if (slot.id == id) return slot;
        }
        return null;
    }

    //堆叠上限 maxStack<=0表示不限
    private int GetMaxStack(string itemID)
    {
        itemData data = GetItemData(itemID);
        return data == null || data.maxStack <= 0 ? int.MaxValue : data.maxStack;
    }
}
