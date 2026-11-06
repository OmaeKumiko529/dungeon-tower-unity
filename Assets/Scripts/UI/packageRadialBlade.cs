using UnityEngine;
using UnityEngine.EventSystems;

//放射菜单刀片的鼠标交互
public class packageRadialBlade : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public packageGridUI owner;
    public RadialAction action;
    public RectTransform rect;
    public Vector2 home; //展开后停留的位置
    public Vector2 tuckFrom; //开始收起时所在的位置
    public float tuckFromScale = 1f; //开始收起时的缩放
    public float tuckFromAlpha = 1f; //开始收起时的透明度
    public CanvasGroup group; //收起和展开时渐变用
    public float scale = 1f;
    public float punch; //点中时鼓一下
    public bool hover;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (owner != null) owner.hoverBlade(this, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (owner != null) owner.hoverBlade(this, false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner != null) owner.doAction(action);
    }
}
