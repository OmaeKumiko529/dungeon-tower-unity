using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class heroChanges : MonoBehaviour
{
    //这个脚本专门维护立绘差分表

    //立绘差分表
    private readonly Dictionary<string, Sprite> characterArtList = new();

    [Header("立绘对象")]
    [SerializeField] private Image hero; //hero立绘对象
    [SerializeField] private Image heroMask; //英雄遮罩


    private void Awake()
    {
        if (hero == null)
        {
            Debug.LogError("heroChanges.hero还没有在Inspector里指定");
            return;
        }

        //遮罩不能指向立绘自己
        if (heroMask == hero)
        {
            Debug.LogError("heroChanges.heroMask不能指向hero自己");
            heroMask = null;
        }

        //按文件名建立差分表
        buildArtTable();

        //遮罩跟随立绘显示设置，默认先隐藏
        if (heroMask != null)
        {
            heroMask.preserveAspect = hero.preserveAspect;
            heroMask.enabled = false;
        }

        heroChange("seletrea_normal");
    }

    //扫描Resources/Characters，文件名即id
    private void buildArtTable()
    {
        Sprite[] sprites = Resources.LoadAll<Sprite>("Characters");
        if (sprites.Length == 0)
        {
            Debug.LogError("Resources/Characters里没有可用的Sprite立绘");
            return;
        }

        foreach (Sprite sprite in sprites)
        {
            string id = sprite.texture.name;
            if (characterArtList.ContainsKey(id))
            {
                Debug.LogWarning($"立绘文件名重复:{id}");
                continue;
            }
            characterArtList[id] = sprite;
        }
    }

    public void heroChange(string type)
    {
        //空值不切图
        if (string.IsNullOrWhiteSpace(type)) return;

        if (characterArtList.TryGetValue(type, out Sprite sprite))
        {
            hero.sprite = sprite;
            //遮罩同步同一张图
            if (heroMask != null) heroMask.sprite = sprite;
            return;
        }
        Debug.LogWarning($"未配置的立绘:{type} 期望路径Resources/Characters/{type}");
    }

    //剧情节点控制遮罩
    public void setMask(bool isMask)
    {
        //没连线就跳过
        if (heroMask == null)
        {
            if (isMask) Debug.LogError("heroChanges.heroMask还没有在Inspector里指定");
            return;
        }

        heroMask.enabled = isMask;
    }
}
