using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30】信息栏自绘的缩放拖角。
    /// 基类的缩放手柄在这个窗口上不生效（内容挂在 ScaleRoot、尺寸又被归一化），
    /// 所以自己放四个透明拖角：只负责把拖动事件转给窗口，窗口按"左上角为锚"算等比缩放。
    /// </summary>
    internal sealed class InfoBarScaler : MonoBehaviour, IDragHandler, IPointerDownHandler
    {
        internal CabinetV6Window Target;

        public void OnPointerDown(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData)
        {
            try { if (Target != null) Target.DragScale(eventData.position); } catch (Exception) { }
        }
    }
}
