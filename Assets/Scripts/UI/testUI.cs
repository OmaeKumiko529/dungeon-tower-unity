using UnityEngine;
using UnityEngine.InputSystem;

public class testUI : MonoBehaviour
{

    [SerializeField] private playerStats playerStats;
    [SerializeField] private heroChanges heroChanges;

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

        if (Keyboard.current.dKey.wasPressedThisFrame) heroChanges.heroChange("normal");

        if (Keyboard.current.fKey.wasPressedThisFrame) heroChanges.heroChange("shy");
    }
}
