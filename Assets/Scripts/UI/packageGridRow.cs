using UnityEngine;
using UnityEngine.EventSystems;

//列表行的鼠标交互
public class packageGridRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public packageGridUI owner;
    public int index;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (owner != null) owner.hoverRow(index);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (owner != null) owner.leaveRow();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        //只有左键才算确认，右键/中键不选
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (owner != null) owner.clickRow(index);
    }
}
