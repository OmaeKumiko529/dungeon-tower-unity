using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class conversationWrite : MonoBehaviour
{

    [Header("对话框对象")]
    [SerializeField] private TextMeshProUGUI characterName;
    [SerializeField] private TextMeshProUGUI text;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public void WriteConv(string name, string texts)
    {
        characterName.text = name;
        text.text = texts;
    }
}
