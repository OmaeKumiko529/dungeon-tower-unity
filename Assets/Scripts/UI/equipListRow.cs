using UnityEngine;
using UnityEngine.EventSystems;

//装备栏一行的鼠标交互
public class equipListRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public equipListUI owner;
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
        //只有左键才算选中
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (owner != null) owner.clickRow(index);
    }
}
