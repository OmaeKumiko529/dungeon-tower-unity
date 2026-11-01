using UnityEngine;
using UnityEngine.InputSystem;

public class testUI : MonoBehaviour
{

    [SerializeField] private playerStats playerStats;
    [SerializeField] private heroChanges heroChanges;
    [SerializeField] private conversationWrite conversationWrite;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (Keyboard.current.spaceKey.wasPressedThisFrame) playerStats.Adjust(StatType.HP, -1);

        if (Keyboard.current.aKey.wasPressedThisFrame) playerStats.Adjust(StatType.MP, -1);

        if (Keyboard.current.sKey.wasPressedThisFrame) playerStats.Adjust(StatType.SD, +1);

        if (Keyboard.current.dKey.wasPressedThisFrame) heroChanges.heroChange("seletrea_normal");

        if (Keyboard.current.fKey.wasPressedThisFrame) heroChanges.heroChange("seletrea_shy");

        if (Keyboard.current.gKey.wasPressedThisFrame) conversationWrite.WriteConv("塞莱特蕾雅","还是回教堂吧。基拉神父和威廉牧师还在礼拜堂等我们。我想吃神父的酿肉卷了。");

        //测试穿装备/脱装备
        if (Keyboard.current.hKey.wasPressedThisFrame) playerStats.SetEquip(new string[]{"drunk-coat"});

        if (Keyboard.current.jKey.wasPressedThisFrame) playerStats.SetEquip(new string[0]);
    }
}
