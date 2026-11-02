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

        //数值条表现测试：1/2/3扣10 4/5/6回10 7全满
        if (Keyboard.current.digit1Key.wasPressedThisFrame) playerStats.Adjust(StatType.HP, -10);

        if (Keyboard.current.digit2Key.wasPressedThisFrame) playerStats.Adjust(StatType.MP, -10);

        if (Keyboard.current.digit3Key.wasPressedThisFrame) playerStats.Adjust(StatType.SD, -10);

        if (Keyboard.current.digit4Key.wasPressedThisFrame) playerStats.Adjust(StatType.HP, +10);

        if (Keyboard.current.digit5Key.wasPressedThisFrame) playerStats.Adjust(StatType.MP, +10);

        if (Keyboard.current.digit6Key.wasPressedThisFrame) playerStats.Adjust(StatType.SD, +10);

        if (Keyboard.current.digit7Key.wasPressedThisFrame) playerStats.FillUp();

        //测试穿装备/脱装备：h内衬 j外甲 k武器 l全脱
        if (Keyboard.current.hKey.wasPressedThisFrame) playerStats.Equip("drunk-coat");

        if (Keyboard.current.jKey.wasPressedThisFrame) playerStats.Equip("white-knight-armor");

        if (Keyboard.current.kKey.wasPressedThisFrame) playerStats.Equip("holy-sword");

        if (Keyboard.current.lKey.wasPressedThisFrame) playerStats.SetEquip(new string[0]);
    }
}
