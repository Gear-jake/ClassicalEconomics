using System.Globalization;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【W3.2】存档键单一真源：本模组写进游戏存档的**全部键位**集中定义在此，
    /// 其它文件一律不得再写 `"rb_*"` 字面量（由 `tools/Test-SaveSchema.ps1` 强制）。
    ///
    /// 为什么必须收敛（改前实况）：
    ///   同一批键散落在 `NationSave` / `DecisionEvents` / `WorldIdentity`
    ///   五个文件、共 41 处字面量，**写侧与读侧各写一遍**。任何一次手滑（少个下划线、大小写变化）
    ///   都不会报错，只会静默表现为"读档后某些数据没了"——最难查的一类 bug。
    ///
    /// 兼容性铁律（**改键值 = 玩家旧存档数据丢失**）：
    ///   1. 已发布键的**字符串值不可修改**，只能新增；
    ///   2. 废弃键保留常量（并在注释里标注废弃版本），不得删除；
    ///   3. 参数化键（下标/序号）必须走本类的构造函数，不要自己拼字符串；
    ///   4. 存档格式变更请递增 <see cref="Version"/> 并写进 `rb_schema_ver`，读档侧据此迁移。
    /// </summary>
    public static class SaveSchema
    {
        /// <summary>全部键的统一前缀（本模组的键都带它，便于在存档里辨认归属）。</summary>
        public const string Prefix = "rb_";

        /// <summary>存档结构版本：新增/改变键语义时递增。旧档缺该键 = 0（legacy）。
        /// v2（R0 经济重构）：新增 rb_king_treasury / rb_city_specialty —— 纯追加键，
        /// 缺失 = 默认 0/空，旧档无损（读档侧无需迁移）。
        /// <para>v3（1-B 国库并轨）：<b>W1 玩家国库（<see cref="NationTreasury"/>）退役</b>，
        /// 余额在读档时一次性并入 W2 王国金库（<see cref="KingTreasury"/>）。
        /// ⚠️ 版本的"读档迁移"**不靠这个数字**：它只在有认领国时才写（见 NationSave.SavePrefix），
        /// 而且旧档读到的是 0/2，无法区分"迁移过没迁移过"。真正的一次性凭据是同宿主的显式标记键
        /// <see cref="W1TreasuryMigrated"/>（缺失 = 未迁移）。version 只作为档龄诊断。</para></summary>
        public const int Version = 3;

        /// <summary>版本键（v3.0 新增；写入是纯追加，旧版本读到时忽略，不影响旧档）。</summary>
        public const string SchemaVersion = "rb_schema_ver";

        // ===== 世界身份（双通道之二：王国 data 键；另一通道是 MapStats.custom_data 的 ce_world_id）=====
        public const string WorldId = "rb_world_id";

        // ===== 历史 / 事件流（全局数据，挂认领国或第一个王国的 data）=====
        public const string History = "rb_hist";
        public const string EventStream = "rb_ev_stream";

        // ===== 认领国（中央银行家）=====
        public const string NationKingdom = "rb_nat_kingdom";

        /// <summary>【已废弃 · 1-B 国库并轨】W1「玩家国库」余额（字符串存的 long）。
        /// <para><b>键值禁止复用</b>：它被 <c>Test-SaveSchema</c> 逐字冻结；删除或改值 = 老玩家档里的钱读不到。</para>
        /// <para>现状：**只读一次**——读档时若 <see cref="W1TreasuryMigrated"/> 未置位，把它并入 W2
        /// （<see cref="KingTreasury"/>）后立刻清零，此后不再写入。
        /// 新键位语义请另起名字（例如逐城税用 <see cref="CityTaxPrefix"/>），绝不改这个键的含义。</para></summary>
        public const string NationTreasury = "rb_nat_treasury";

        public const string NationSlotPrefix = "rb_nat_slot_";
        public const string NationBuildings = "rb_nat_buildings";
        public const string NationRecords = "rb_nat_records";
        public const string NationPacts = "rb_nat_pacts";
        public const string NationGoodwill = "rb_nat_goodwill";
        // ── 【R5.1 国债】内阁经济线：债务 / 单城持债 / 欠息年数 / 民怨压力 ──
        /// <summary>【已废弃 · 1-B】王国债务余额（nation_debt_enabled 已由 1-D 下线）。
        /// <b>键值禁止复用</b>；常量保留只为冻结键值与老档清理，见 <c>NationSave.CleanupRetiredKeys</c>。</summary>
        public const string NationDebt = "rb_nat_debt";

        /// <summary>【已废弃 · 1-B】单城持债（前缀 + 城市 id）。<b>键值禁止复用</b>。
        /// 这类参数化键在城市灭亡后会永久残留（城市 id 单调递增），读档后会由清理代码按前缀整批删除。</summary>
        public const string NationDebtCityPrefix = "rb_nat_debt_city_";

        /// <summary>【已废弃 · 1-B】连续欠息年数。<b>键值禁止复用</b>。</summary>
        public const string NationDebtArrears = "rb_nat_debt_arrears";

        /// <summary>民怨压力（专营 / 皇店 / 国债违约的共同后果通道）。**未废弃**：随专营/皇店下线后再评估。</summary>
        public const string NationPressure = "rb_nat_pressure";

        /// <summary>【R5.2】专营令：该国被专营的特产 id（空/缺省 = 未启用）。</summary>
        public const string NationMonopoly = "rb_nat_monopoly";

        /// <summary>【已废弃 · 1-B】王室专营：皇店库存（单位数，非金币）。<b>键值禁止复用</b>。</summary>
        public const string NationRoyalStock = "rb_nat_royal_stock";

        /// <summary>【已废弃 · 1-B】王室专营：皇店经营的货种（特产序号 + 1；0 = 无）。<b>键值禁止复用</b>。</summary>
        public const string NationRoyalGood = "rb_nat_royal_good";

        // ===== 抉择事件 =====
        public const string EventPending = "rb_ev_pending";
        public const string EventCooldown = "rb_ev_cooldown";
        public const string EventLastGlobal = "rb_ev_lastGlobal";
        public const string EventChains = "rb_ev_chains";

        // ===== 银行与商业（【已废弃 · W3-A 2026-11-12】银行系统整体删除）=====
        //   常量必须保留：键值被 tools\Test-SaveSchema.ps1 逐字冻结（历史键清单只增不改），
        //   且老档清理要按这些键整批删。**键值禁止复用**。
        public const string BankSettings = "rb_bank_set";
        public const string BankLedger = "rb_bank_ledger";
        public const string BankAi = "rb_bank_ai";

        // ===== 法典（【已废弃 · W3-A 2026-11-12】法典系统整体删除）=====
        //   同上：常量保留、键值禁止复用。
        public const string LawLevelPrefix = "rb_law_law_";
        public const string LawPolicyPrefix = "rb_law_policy_";
        public const string LawStyle = "rb_law_style";

        // ===== 经济重构 R0：金库与数据层（kingdom/city 的 custom_data 容器）=====

        /// <summary>王国金库余额（`kingdom.data.custom_data_long`，long，缺失 = 0）。</summary>
        public const string KingTreasury = "rb_king_treasury";

        /// <summary>城市特产 id（`city.data.custom_data_string`，R4 用；R0 仅占位，不写入）。</summary>
        public const string CitySpecialty = "rb_city_specialty";

        // ===== 科技线路（Wave6）=====

        /// <summary>王国科技档位（0 中世纪 / 1 文艺复兴 / 2 资本主义萌芽；缺失 = 0）。纯追加键。</summary>

        /// <summary>未花的研究点（研发制）。纯追加键。</summary>

        /// <summary>已解锁科技节点位掩码（bit = 节点序号，12 位）。纯追加键。</summary>

        /// <summary>【2026-11-27】城邦公债（city.data.custom_data_string：本金;年息;剩余年;已付息;违约）。</summary>
        public const string CityBond = "rb_city_bond";

        // ===== 实业工厂（Wave6 · 抽象工厂，city.data.custom_data_long，1 = 已建）=====
        public const string FactoryMetal = "rb_factory_metal";

        /// <summary>【M2】航海法案位掩码（kingdom.data.custom_data_long，bit0 = 航海法案）。</summary>
        public const string SeaTradePolicy = "rb_seatrade_policy";

        /// <summary>【M3】宗教政策位掩码（bit0 宽容 / bit1 迫害）。</summary>
        public const string ReligionPolicy = "rb_relig_policy";
        public const string FactoryArmory = "rb_factory_armory";
        public const string FactoryFood = "rb_factory_food";



        /// <summary>
        /// 【2026-10-17】城市特产**分配规则版本**（`city.data.custom_data_int`）。
        /// 旧规则（biome 关键词包含匹配 + 只看城市中心一格）在实机上把整张图的城市判成同一种特产，
        /// 因此新规则（周边直方图 + 王国多样性上限）落地后需要**一次性重算**已有存档：
        /// 版本号 < 当前值 ⇒ 重算并覆写；这样"规则再改一次"只要把常量 +1 即可。
        /// </summary>
        public const string CitySpecialtyVersion = "rb_city_specialty_v";

        /// <summary>
        /// 【2026-10-26 · 财政走势】该国的四条钱流**年度采样**历史（`kingdom.data` 字符串，
        /// 格式 `年:税,贡,饷,它;年:...`，环形保留最近 120 年）。
        /// 为什么我们自己存：外交大修的账本只有「今年/去年」两格，没有跨年历史（见 FlowTrendService）。
        /// </summary>
        public const string FlowTrend = "rb_flow_trend";

        // ===== 【1-B】旧档迁移 / 换国冷却（v3 新增键；纯追加，缺失即默认，老档无损）=====

        /// <summary>
        /// W1 玩家国库（<see cref="NationTreasury"/>）并入 W2 王国金库（<see cref="KingTreasury"/>）的
        /// **一次性迁移标记**：写 1 = 已迁移，缺失/0 = 未迁移。
        /// <para>为什么不用 <see cref="SchemaVersion"/> 判：版本号只在"有认领国"时才落盘，
        /// 而迁移恰好发生在"有认领国"的分支里 —— 但老档读到的是 0/2、无法区分"迁移过/没迁移过"，
        /// 用它判会在"迁移后未存档又重进"时重复加钱。显式标记与旧键**同宿主**（同一个王国 data），
        /// 「并入 → 清旧键 → 写标记」在同一个方法里连续完成 ⇒ 天然幂等。</para>
        /// </summary>
        public const string W1TreasuryMigrated = "rb_mig_w1_treasury";

        /// <summary>
        /// 换国冷却基准年（0-B 的 `NationEngine._lastSwitchYear`）：存 int 值，用 long 容器保存。
        /// 哨兵 <c>int.MinValue</c> = 从未认领，原样往返不丢语义。缺失 = <c>int.MinValue</c>（老档等价"从未换过国"）。
        /// </summary>
        public const string NationSwitchYear = "rb_nat_switch_year";

        // ===== 逐城税制（第 1 波留键位，第 2 波 2-D 接线：持久化由 Core\Treasury\CityTreasury 负责）=====

        /// <summary>
        /// 逐城四阶层税率键前缀（`city.data.custom_data_long`）。
        /// 完整键 = <see cref="CityTaxPrefix"/> + 四个后缀之一，**必须**用
        /// <see cref="CityTax(string)"/> 构造，不要在调用点自己拼字符串
        /// （与 <see cref="NationSlot"/> / <see cref="LawLevel"/> 同纪律）。
        /// <para><b>值格式（2-D 定案）</b>：<c>custom_data_long</c> 存**千分比** 0..600
        /// （= 税率 × 1000，即 0.1% 精度；上限 60%）。用 long 不存字符串：无解析、无 CultureInfo、
        /// 无每次读写的字符串分配。**只写非默认值**：税率等于 <c>UnrestConfig.EstateRate*</c>
        /// 全局默认（或未设置）时删键 ⇒ 不会出现"100 城 × 4 键"膨胀；缺键即默认 ⇒ 老档零迁移。</para>
        /// </summary>
        public const string CityTaxPrefix = "rb_city_tax_";

        /// <summary>贵族（阶层下标 0，见 EstateProfile.Noble）。</summary>
        public const string CityTaxNoble = "noble";

        /// <summary>士兵（阶层下标 1，见 EstateProfile.Soldier）。</summary>
        public const string CityTaxSoldier = "soldier";

        /// <summary>市民（阶层下标 2，见 EstateProfile.Burgher）。</summary>
        public const string CityTaxBurgher = "burgher";

        /// <summary>平民（阶层下标 3，见 EstateProfile.Commoner）。</summary>
        public const string CityTaxCommoner = "commoner";

        /// <summary>
        /// 四个后缀，**下标 == EstateProfile 阶层下标**（0 贵族 / 1 士兵 / 2 市民 / 3 平民）。
        /// 唯一的遍历真源：读写两侧都必须用它配 <see cref="CityTax(string)"/> 拼键，
        /// 不要再手写第二份顺序（写错顺序 = 把贵族的税率读到平民头上，且不会有任何报错）。
        /// </summary>
        public static readonly string[] CityTaxSuffixes =
        {
            CityTaxNoble,
            CityTaxSoldier,
            CityTaxBurgher,
            CityTaxCommoner,
        };

        // ===== 参数化键构造（禁止在调用点自己拼字符串）=====

        /// <summary>政策槽键（下标 0..MaxSlotKeys-1；历史格式：满槽位写空串覆盖旧值）。</summary>
        public static string NationSlot(int index)
        {
            return NationSlotPrefix + index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>法典条目档位键（下标 = 法条序号）。</summary>
        public static string LawLevel(int index)
        {
            return LawLevelPrefix + index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>国策条目档位键（下标 = 国策序号）。</summary>
        public static string LawPolicy(int index)
        {
            return LawPolicyPrefix + index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 逐城税键：`rb_city_tax_` + 后缀。
        /// 后缀只接受 <see cref="CityTaxNoble"/> / <see cref="CityTaxSoldier"/> /
        /// <see cref="CityTaxBurgher"/> / <see cref="CityTaxCommoner"/> 四个常量
        /// （拒绝空后缀，避免拼出裸前缀键）。**调用方请传 <see cref="CityTaxSuffixes"/>[estate]**。
        /// 读写实现在 <c>Core\Treasury\CityTreasury.cs</c>（SaveCityTax / LoadCityTax / TaxRateOf）。
        /// </summary>
        public static string CityTax(string suffix)
        {
            if (string.IsNullOrEmpty(suffix)) return CityTaxPrefix;
            return CityTaxPrefix + suffix;
        }

        // ===== 宰相信任度 / 经济史序列（2026-11-30 接线收口）=====

        /// <summary>国家经济史年度序列（<c>Core.Nation.EconHistory.SaveSection</c>）。
        /// <para>此前该键以字面量写在自己的引擎里，Test-SaveSchema 的"字面量收口"因此常红；
        /// 收口过来后**键值冻结**（它是纯追加键，老档里已有数据，改值 = 折线静默丢历史）。</para></summary>
        public const string EconHistory = "rb_econ_hist";

        /// <summary>宰相信任度（<c>Core.Trust.TrustEngine.SaveSection</c>；分号串，节版本 1）。
        /// <para>纯追加键：老档缺它就是"还没有信任数据"，读侧回落到初值 50，无迁移成本。</para></summary>
        public const string RoyalTrust = "rb_trust";

        /// <summary>律条施行位掩码（<c>Core.Nation.LawEngine.SaveSection</c>；整数位掩码串，bit = 律条序号）。
        /// <para>纯追加键；此前以字面量写在 LawEngine 里（门禁"字面量收口"因此常红）。</para></summary>
        public const string LawSet = "rb_laws";

        // ===== 【2026-12-07 · 军事页】动员与列装（纯追加键；缺失 = 未动员 / 本年没列装过）=====

        /// <summary>
        /// 军队动员状态（<c>kingdom.data</c> 字符串，格式 "起始年;结束年;上浮已结年;征集人数"）。
        /// <para>写读实现：<c>Core\Military\ArmyMobilization.cs</c>。空串 = 未动员/已解除。
        /// 为什么要落盘：动员期军饷上浮 30% 与到期复原都靠它，只放内存时"存档→读档"会把
        /// 多收的饷金和系数一起丢掉，玩家看到的是"动员了好几年，账上一分没多"。</para>
        /// </summary>
        public const string MilitaryMobilization = "rb_mil_mob";

        /// <summary>
        /// 本年已列装的单位 id 名单（<c>kingdom.data</c> 字符串，格式 "年;id,id,..."）。
        /// <para>写读实现：<c>Core\Military\EquipProcurement.cs</c>。年份不符即视为空
        /// （跨年自动作废，不需要清理逻辑）。为什么要落盘：不落盘时玩家「存档→读档」
        /// 就能把同一批军人再收一遍钱，而且界面上完全看不出来。</para>
        /// </summary>
        public const string MilitaryEquipYear = "rb_mil_equip";

        /// <summary>存档 envelope 自己的结构版本（<c>Core.Save.SaveEnvelope</c> 写进王国 data 的那个键）。
        /// <para>与 <see cref="SchemaVersion"/>（rb_schema_ver，本模组整体档龄诊断）**不是同一个键**，别合并：
        /// 合并会同时破坏"档龄判定"与老档里已有的节版本号。之所以另起名字而不是也叫 SchemaVersion —— 
        /// 同名会与上面那个既有常量直接冲突（CS0102），且 `rb_schema_ver` 的值已被门禁逐字冻结、不能改。</para></summary>
        public const string EnvelopeSchemaVersion = "rb_schema_version";

        // ===== 键清单（供门禁/审计：新增键必须同时登记，否则门禁 RED）=====

        /// <summary>全部**固定键**。</summary>
        public static readonly string[] FixedKeys =
        {
            SchemaVersion,
            WorldId,
            History,
            EventStream,
            NationKingdom,
            NationTreasury,
            NationBuildings,
            NationRecords,
            NationPacts,
            NationGoodwill,
            EventPending,
            EventCooldown,
            EventLastGlobal,
            EventChains,
            BankSettings,
            BankLedger,
            BankAi,
            LawStyle,
            KingTreasury,
            CitySpecialty,
            CitySpecialtyVersion,
            FactoryMetal,
            FactoryArmory,
            FactoryFood,
            SeaTradePolicy,
            ReligionPolicy,
            // 【2026-11-18 code-review】两个仍在写入的键此前没登记（门禁自带白名单所以照不出）：
            NationPressure,
            NationMonopoly,
            FlowTrend,
            // 【1-B】v3 新增：迁移标记 + 换国冷却基准年（纯追加键）
            W1TreasuryMigrated,
            NationSwitchYear,
            CityBond,
            // 【2026-11-30 收口】经济史 + 宰相信任：此前以字面量散在各自引擎（门禁常红），现在纳入固定键清单
            EconHistory,
            RoyalTrust,
            // 【2026-11-30 收口】律条位掩码 + envelope 节版本：同样是散落在引擎里的字面量
            LawSet,
            EnvelopeSchemaVersion,
            // 【2026-12-07 军事页】动员状态 + 本年列装名单（纯追加键）
            MilitaryMobilization,
            MilitaryEquipYear,
        };

        /// <summary>全部**参数化键前缀**。</summary>
        public static readonly string[] KeyPrefixes =
        {
            NationSlotPrefix,
            LawLevelPrefix,
            LawPolicyPrefix,
            // 【已废弃 · 1-B】仍在清单里：老档清理要按它整批删键，删清单项会让"清不干净"变成静默 bug
            NationDebtCityPrefix,
            // 【第 2 波预留】逐城税键前缀（rb_city_tax_ + 4 个后缀）
            CityTaxPrefix,
        };
    }
}
