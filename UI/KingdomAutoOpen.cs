using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-26】单击一个国家就出面板。
    ///
    /// 之前要单击两次：第一次只是把王国设为选中，原版窗口并不会自己打开，
    /// 而我们的面板宿主挂在原版窗口的 onShow 上，所以第二次点才弹出来。
    /// 这里盯着 SelectedMetas.selected_kingdom：**选中的王国变了**就主动把原版窗口拉起来，
    /// 于是面板和原版窗口一起出来（关闭仍走原版关闭键，景深一起收）。
    /// 关掉面板后不会自己再弹（同一个王国不会重复触发），必须换一个国家或重新点开。
    /// </summary>
    internal sealed class KingdomAutoOpen : MonoBehaviour
    {
        private static long _openedFor;
        private float _next;

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.2f;
            try
            {
                var k = SelectedMetas.selected_kingdom;
                long id = k != null ? k.id : 0L;
                if (id == 0L) { _openedFor = 0L; return; }
                if (id == _openedFor) return;
                _openedFor = id;
                if (!ScrollWindow.isCurrentWindow("kingdom")) ScrollWindow.showWindow("kingdom");
            }
            catch (System.Exception) { }
        }
    }
}
