using UnityEngine;
using UnityEngine.InputSystem;

public class testUI : MonoBehaviour
{

    [SerializeField] private playerStats playerStats;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (Keyboard.current.spaceKey.wasPressedThisFrame) playerStats.Adjust(StatType.HP, -1);
    }
}
