
using UnityEngine;
using System;
using UnityEngine.InputSystem;

[Serializable]
public class IndexFile
{
    public string story;
}

public class storyEngine : MonoBehaviour
{
    [Header("JSON解析器")]
    [SerializeField] private JSONReader jsonReader;

    [Header("剧情索引")]
    [SerializeField] private TextAsset indexJson;

    [Header("UI变化")]
    [SerializeField] private conversationWrite conversationWrite;
    [SerializeField] private heroChanges heroChanges;

    //当前加载的剧情
    private StoryFile currentStory;

    //当前显示的节点索引
    private int currentNodeIndex = 0;

    //剧情是否已经开始
    private bool isStoryStarted = false;

    public void startStory()
    {
        //检查索引文件
        if (indexJson == null)
        {
            Debug.LogError("TextAsset(indexJson)所指定的索引为空");
            return;
        }
        if (jsonReader == null)
        {
            Debug.LogError("尚未指定JSONReader");
            return;
        }

        //读索引
        IndexFile index = JsonUtility.FromJson<IndexFile>(indexJson.text);
        if (index == null || string.IsNullOrWhiteSpace(index.story))
        {
            Debug.LogError("剧情索引错误或缺少story字段");
            return;
        }

        //读剧情
        currentStory = jsonReader.ReadStoryJSON($"Assets/Scripts/StoryEngine/{index.story}");
        if (currentStory == null ||
            currentStory.nodes == null ||
            currentStory.nodes.Length == 0)
        {
            Debug.LogError($"{index.story}剧情读取失败或剧情没有节点");
            return;
        }

        //初始化剧情状态
        currentNodeIndex = 0;
        isStoryStarted = true;
        writeStory();
    }

    public void writeStory()
    {
        if (currentStory == null ||
            currentNodeIndex < 0 ||
            currentNodeIndex >= currentStory.nodes.Length)
        {
            isStoryStarted = false;
            return;
        }

        StoryNode node = currentStory.nodes[currentNodeIndex];
        
        //优先做fight值判断
        if(node.fight == true)
        {
            //传入给fightJSONReader
        }
        else
        {
            //正常写剧情
            conversationWrite.WriteConv(node.characterName, node.text);
            heroChanges.heroChange(node.artChanges);
        }
        
    }

    void Start()
    {
        startStory();
    }

    void Update()
    {
        if (!isStoryStarted)
            return;

        if (Keyboard.current != null &&
            Keyboard.current.enterKey.wasPressedThisFrame)
        {
            currentNodeIndex++;
            writeStory();
        }
    }
}
