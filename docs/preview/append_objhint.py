
import io
p = r"E:/code/new/工程/wb/ClassicalEconomics/UI/KingdomPanelWindow.cs"
s = io.open(p, encoding="utf-8").read()
if "class CeObjHint" not in s:
    s += '''
namespace EconomyMod.UI
{
    /// <summary>对象提示：调原版 Tooltip.show(type, TooltipData) 显示对象卡片（与近代战争/本体一致，不自绘）。</summary>
    public class CeObjHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public object Target;
        public string Kind;

        public void OnPointerEnter(PointerEventData e)
        {
            try
            {
                var data = new TooltipData();
                switch (Kind)
                {
                    case "city": data.city = Target as City; break;
                    case "kingdom": data.kingdom = Target as Kingdom; break;
                    case "culture": data.culture = Target as Culture; break;
                    case "religion": data.religion = Target as Religion; break;
                    case "language": data.language = Target as Language; break;
                    case "clan": data.clan = Target as Clan; break;
                    case "alliance": data.alliance = Target as Alliance; break;
                    case "unit": data.actor = Target as Actor; break;
                    case "subspecies": data.subspecies = Target as Subspecies; break;
                }
                if (AssetManager.tooltips != null && AssetManager.tooltips.has(Kind))
                {
                    Tooltip.show(gameObject, Kind, data);
                }
                else
                {
                    Tooltip.show(gameObject, KingdomPanelWindow.HintType,
                        new TooltipData { tip_name = Kind, tip_description = "点击可打开该对象" });
                }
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
}
'''
    io.open(p, "w", encoding="utf-8", newline="\n").write(s)
    print("APPENDED")
else:
    print("EXISTS")
