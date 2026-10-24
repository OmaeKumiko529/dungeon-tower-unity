using UnityEngine;

using UnityEngine.EventSystems; //事件系统

public class eventSystem : MonoBehaviour
{

    //通过静态属性获取场景唯一EventSystem
    public EventSystem eventSystem1 = EventSystem.current;
    //EventSystem.current是属性不是方法

    void Start()
    {

        //先判断eventSystem是否成功获取
        if(eventSystem1 != null){
            Debug.Log("事件系统: " + eventSystem1.name);
        }
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
