
import io
p = r"E:/code/new/工程/wb/ClassicalEconomics/UI/KingdomPanelWindow.cs"
s = io.open(p, encoding="utf-8").read()
if "class CeHint" not in s:
    s += '''
namespace EconomyMod.UI
{
    /// <summary>近代战争 UiTheme.UiHint 同款：悬停调原版 Tooltip.show 显示标题与说明。</summary>
    public class CeHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string Title;
        public string Body;

        public void OnPointerEnter(PointerEventData e)
        {
            try
            {
                Tooltip.show(gameObject, KingdomPanelWindow.HintType,
                    new TooltipData { tip_name = Title ?? "", tip_description = Body ?? "" });
            }
            catch (System.Exception) { }
        }

        public void OnPointerExit(PointerEventData e)
        {
            try { Tooltip.hideTooltip(); } catch (System.Exception) { }
        }

        private void OnDisable()
        {
            try { if (Tooltip.isShowingFor(gameObject)) Tooltip.hideTooltip(); } catch (System.Exception) { }
        }
    }

    internal static class UiHint
    {
        internal static void SetText(object target, string value)
        {
            try
            {
                var t = target as UnityEngine.UI.Text;
                if (t != null) { t.text = value ?? ""; return; }
                var go = target as GameObject;
                if (go != null)
                {
                    var tt = go.GetComponent<UnityEngine.UI.Text>();
                    if (tt != null) tt.text = value ?? "";
                }
            }
            catch (System.Exception) { }
        }
    }
}
'''
    io.open(p, "w", encoding="utf-8", newline="\n").write(s)
    print("APPENDED")
else:
    print("EXISTS")
