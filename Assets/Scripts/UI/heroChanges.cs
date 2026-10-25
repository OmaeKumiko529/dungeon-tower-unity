using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class heroChanges : MonoBehaviour
{
    [Header("差分精灵图")]
    [SerializeField] private Sprite normal;
    [SerializeField] private Sprite shy;

    Dictionary<string, Sprite> characterArtList = new();
    //维护立绘差分表


    [Header("立绘对象")]
    [SerializeField] private Image hero; //hero立绘对象


    private void Awake()
    {
        //注册立绘
        characterArtList.Add("normal",normal);
        characterArtList.Add("shy",shy);

        heroChange("normal");
    }

    public void heroChange(string type)
    {
        if(characterArtList.TryGetValue(type, out Sprite sprite)) hero.sprite = sprite;
        else Debug.LogWarning($"未配置的立绘类型:{type}");
    }
}
