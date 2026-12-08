using System;
using EconomyMod.Core.Treasury;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-05 · 外交大修账本桥 + 双抽止血】只读地看一眼外交大修（Diplomacy Overhaul）的**自有国库**，
    /// 并给出一个"我方 F5 让位"的开关。
    ///
    /// ## 为什么需要这一层
    /// 它有一套**自建国库**：`kingdom.data` 里的 int 键 `vd_treasury`（对方源码 `Code/Economy/Treasury.cs:15`
    /// 的 `const string Key = "vd_treasury";`，`Treasury.Get/Add/Take` 全走这一个键），它的政策、议会、军饷、
    /// 军械、营建、国库页六处都绑在它上面。那本账与我们的 <see cref="KingdomTreasury"/>、与原版 `gold`
    /// **三方互不可见**，所以谁都看不见谁在抽同一笔钱：
    ///   · 它的上缴 `Patch_PayTribute` 直接 prefix 掉原版 `BehActorGiveTax.payTributeToKing` 并返回 false
    ///     （钱只进它的 `vd_treasury`），原版国库与我们的金库都收不到；
    ///   · 我们的 F5 进贡（<c>TreasuryEngine</c>：城库 → 我方金库，基数是本年市民税入城额）吃的是同一笔税基。
    /// 两条上行流同时在场 ⇒ **同一笔税被抽两遍**，玩家盘面上的钱就少一截。
    /// 本文件只做两件事：把"它那本账现在多少"读出来做年度对照（纯诊断，**不结算**），
    /// 以及给出 <see cref="SuppressOurF5"/> 让接线处把 F5 停掉（我方让位、只让它抽一次）。
    ///
    /// ## 为什么读法有两级（先确认真实读法，再决定写多少反射）
    /// 0.14.0 的 `public static int Treasury.Get(Kingdom)` 逐字就是
    /// `pKingdom.data.get("vd_treasury", out int v, 0)` —— 所谓"它的国库"就是原版
    /// `BaseSystemData.custom_data_int` 里的一个 int 键，既不是 `gold` 也不是别的新容器。于是：
    ///   ① 先走它自己的入口（<see cref="DujMetrics.TryTreasury"/>，反射句柄 DujMetrics 早已缓存），
    ///      这样它以后若在 Get 里加折算（现在没有），我们跟着它变，不自己另造口径；
    ///   ② 入口解析不到（它改版/改名）时退回**存储层**：键名 + int 容器是存档格式，比方法签名稳。
    /// 两级都取不到返回 <see cref="long.MinValue"/> —— **绝不用 0 冒充"取不到"**：0 是合法的国库余额，
    /// 拿它顶替会让对账行凭空多出一整个国库的差额，这类"看起来对"的假数据最难查。
    ///
    /// ## 纪律
    /// · **纯只读**：不写 `vd_*`、不调 `LedgerTransfer`、不碰它任何写入口（本文件唯一的写是我们自己的日志）；
    /// · 缺模组只打一行日志，<see cref="Tick"/> 连帧开销都不付；
    /// · 反射沿用本仓兼容层口径：只扫 `AppDomain.CurrentDomain.GetAssemblies()`，不 `Assembly.Load`、
    ///   不 `Type.GetType("第三方类型")`（门禁 `Test-DujYield` / `Test-CompatYield` 锁死这两条）；
    /// · 本文件**不出现任何第三方类型名**（连 `DiplomacyOverhaul.` 都没有）：类型解析全交给
    ///   <see cref="DujMetrics"/>，这里只认数据键。
    ///
    /// ## 已知边界
    /// "差额"只是同一个国王两本互不可见的账之差，**不是守恒证明**：它只用来回答"我方是不是还在被抽第二遍"。
    /// 两国/多国世界里只对**玩家认领国**（无认领国则取第一个还有城的文明国）每年打一行，不逐国铺开。
    /// </summary>
    internal static class DujLedgerBridge
    {
        /// <summary>它的国库键（对方源码 `Code/Economy/Treasury.cs:15`：`const string Key = "vd_treasury";`）。</summary>
        private const string Key = "vd_treasury";

        /// <summary>轮询间隔（现实秒）：对账是诊断不是结算，攒够一分钟查一次就够，不必每帧读存档容器。</summary>
        private const float PollSeconds = 60f;

        /// <summary>首条对照行提前到 5 秒：验收要的是"进游戏不久就能看到一行"，不是干等满一分钟。</summary>
        private const float FirstLogDelay = 5f;

        /// <summary>装配顺序兜底：模组程序集可能晚于我们加载，"没装"的结论每 2 秒重探一次（ModFlags 内部有缓存，代价可忽略）。</summary>
        private const float RetrySeconds = 2f;

        private static bool _installed;      // 接上过：读路径可用（SuppressOurF5 刻意不依赖它，见该属性注释）
        private static bool _absentLogged;   // "未检测到"只报一次，重探不再刷屏
        private static bool _failLogged;     // 安装异常只报一次
        private static bool _crashLogged;    // Tick 异常只报一次
        private static bool _readMissLogged; // "读不到 vd_treasury"只报一次（与异常分开记，否则先报的那条会把后一条吃掉）
        private static float _accum;         // 距上次对账攒了多久（现实秒）
        private static float _retryAccum;    // 距上次重探"模组在不在"攒了多久（现实秒）
        private static bool _logged;         // 打过对照行没有（决定首条延迟与日志去向）
        private static int _lastYear = int.MinValue;

        /// <summary>账本桥是否已接上（诊断用；<see cref="SuppressOurF5"/> 不看它）。</summary>
        internal static bool Installed { get { return _installed; } }

        /// <summary>外交大修是否在场：口径只认 <see cref="ModFlags.Diplomacy"/>，不另造一份探测。</summary>
        private static bool Present
        {
            get { try { return ModFlags.Diplomacy; } catch (System.Exception) { return false; } }
        }

        /// <summary>
        /// 我方是否让位、不再走那条上行流（F5 进贡）。**本属性只表态，消费点由接线处决定。**
        ///
        /// 判据用"它程序集在不在"而不是兼容模式位 `CompatMode.DujActive`：它的上缴是
        /// `Patch_PayTribute` 无条件 prefix 掉的，只受**它自己设置里的经济总开关**（`Safety.On(Sys.Economy)`）约束，
        /// 那个开关我们读不到 —— 所以只能**只要它在场就让位**。
        /// 取舍写明白：万一玩家在它设置里关掉了经济（它的上缴交回原版），我方 F5 仍让位，那段税只会进原版
        /// `gold`、不进我方金库，等于我方少记一笔；但反过来"双抽"是玩家直接看到钱变少。两害相权取轻：
        /// 少记一笔可解释，少一半钱不可。
        /// </summary>
        internal static bool SuppressOurF5
        {
            get { try { return ModFlags.Diplomacy; } catch (System.Exception) { return false; } }
        }

        /// <summary>
        /// 首帧调用一次：确认它的国库可读，并把结论写成一行日志。**幂等**（接上后直接返回），**不抛**。
        ///
        /// 为什么不在这里要求"已经读到过非零值"才算成功：真实的 `vd_treasury` 键要等它自己那套年度结算
        /// 走过一次才会被写出来，开局时**键不存在是正常状态**。所以"能不能读"由口径决定（模组在场即成立），
        /// 日志里如实写出"现读到了什么"，不把"还没写过键"误判成"不可读"。
        /// </summary>
        internal static void TryInstall()
        {
            if (_installed) return;   // 幂等：接上过一次就不再探
            try
            {
                if (!Present)
                {
                    if (!_absentLogged)
                    {
                        _absentLogged = true;
                        Report("[外交] 账本桥跳过：未检测到外交大修（程序集扫描未命中）");
                    }
                    return;
                }

                // 读路径只依赖原版 data 容器（编译期可见），模组在场即可用；下面的探值只影响日志措辞。
                _installed = true;

                Kingdom probe = PickKingdom();
                if (probe == null)
                {
                    Report("[外交] 账本桥已接入：vd_treasury 可读（键=vd_treasury/int；世界尚无王国，首条对照行延后）");
                    return;
                }

                long value = VdTreasuryOf(probe);
                if (value == long.MinValue)
                {
                    Report("[外交] 账本桥已接入：vd_treasury 可读（键=vd_treasury/int；该王国还没写过这个键——它首个年度结算后才出现）");
                    return;
                }
                Report("[外交] 账本桥已接入：vd_treasury 可读（键=vd_treasury/int，现读=" + value + "）");
            }
            catch (System.Exception e)
            {
                if (!_failLogged)
                {
                    _failLogged = true;
                    Report("[外交] 账本桥跳过：安装过程异常（" + e.GetType().Name + ": " + e.Message + "）");
                }
            }
        }

        /// <summary>
        /// 读它的国库余额（int 进 long，与我们的 <see cref="KingdomTreasury"/> 同量纲）。
        /// **取不到返回 <see cref="long.MinValue"/>**，调用方必须先判哨兵再算差额。
        /// </summary>
        internal static long VdTreasuryOf(Kingdom pKingdom)
        {
            if (pKingdom == null) return long.MinValue;
            try
            {
                if (pKingdom.data == null) return long.MinValue;

                // ① 它自己的入口：值与它界面/政策/军饷读到的完全同源。
                int viaApi;
                if (DujMetrics.TryTreasury(pKingdom, out viaApi)) return viaApi;

                // ② 入口失效（它改版/改名）时退回存储层：0.14.0 的 Get 逐字就是这条 data.get。
                //    容器为 null / 键缺失 ⇒ 视为"取不到"，不冒充 0。
                var container = pKingdom.data.custom_data_int;   // CustomDataContainer<int>（原版全局命名空间）
                if (container == null) return long.MinValue;
                int raw;
                return container.TryGetValue(Key, out raw) ? raw : long.MinValue;
            }
            catch (System.Exception) { return long.MinValue; }
        }

        /// <summary>
        /// 逐帧调用（接线处给 delta）。每年最多打**一条**对照行，同一国王同一年也只可能一条，不刷屏。
        ///
        /// 两级闸：① 现实秒攒够 <see cref="PollSeconds"/> 才查一次（首条提前到 <see cref="FirstLogDelay"/>）；
        /// ② 年份变了才允许再打。所以哪怕 Tick 每帧调用、哪怕游戏内一年只有几秒，输出也很安静。
        /// </summary>
        internal static void Tick(float pDelta)
        {
            // 没接上就不付帧开销；期间每 2 秒重探一次"模组到底在不在"（装配顺序兜底）。
            if (!_installed)
            {
                float retryDelta = pDelta;
                if (float.IsNaN(retryDelta) || float.IsInfinity(retryDelta) || retryDelta < 0f) retryDelta = 0f;
                _retryAccum += retryDelta;
                if (_retryAccum < RetrySeconds) return;
                _retryAccum = 0f;
                TryInstall();
                if (!_installed) return;
            }

            try
            {
                float delta = pDelta;
                if (float.IsNaN(delta) || float.IsInfinity(delta) || delta < 0f) delta = 0f;
                _accum += delta;
                if (_accum < (_logged ? PollSeconds : FirstLogDelay)) return;
                _accum = 0f;

                // 年度锚：同一自然年只打一条。全局留一条/年 ⇒ 同一国王自然也 ≤1 条/年。
                int year = Date.getCurrentYear();
                if (_logged && year == _lastYear) return;

                Kingdom k = PickKingdom();
                if (k == null) return;   // 世界里还没有王国 / 正在读档：不打空行

                long ours = KingdomTreasury.Get(k);
                long theirs = VdTreasuryOf(k);
                if (theirs == long.MinValue)
                {
                    // 读不到就报一次原因，之后静默 —— 那一行"差额"必须是真差额，不能拿哨兵值硬算。
                    if (!_readMissLogged)
                    {
                        _readMissLogged = true;
                        Report("[外交] 账本对照跳过：读不到 " + Key + "（键还没写出来，或它的存储改了名）");
                    }
                    return;
                }

                string line = "[外交] 账本对照：我方国库=" + ours + " 它方 vd_treasury=" + theirs + " 差额=" + (ours - theirs);
                // 首条同时进 Unity 日志（排查时最常看的位置），之后只进 runtime.log（验收文件），
                // 免得每年一行把控制台刷满。
                if (_logged) { try { RuntimeLog.Debug(line); } catch (System.Exception) { } }
                else Report(line);

                _logged = true;
                _lastYear = year;
            }
            catch (System.Exception e)
            {
                if (!_crashLogged)
                {
                    _crashLogged = true;
                    Report("[外交] 账本对照异常：" + e.GetType().Name + "（之后静默）");
                }
                _accum = 0f;
            }
        }

        /// <summary>
        /// 挑一个国王来对照：先认玩家认领的那一家（我方金库只有它有意义），否则取第一个还有城的文明国。
        /// 取不到返回 null（新世界/读档中很正常），调用方当作"这轮不打"。
        /// </summary>
        private static Kingdom PickKingdom()
        {
            try
            {
                Kingdom claimed = GameHelpers.FindKingdom(NationEngine.NationKingdomId);
                if (claimed != null && !claimed.isRekt()) return claimed;
            }
            catch (System.Exception) { }

            try
            {
                var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (list == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    Kingdom k = list[i];
                    if (k == null || k.isRekt()) continue;
                    try { if (k.countCities() <= 0) continue; } catch (System.Exception) { }
                    return k;
                }
            }
            catch (System.Exception) { }
            return null;
        }

        /// <summary>
        /// 同一条结论同时写 runtime.log 与 Unity 日志：验收读的是 Mods/古典经济学/runtime.log，
        /// 而排查时最常看的是 Player.log —— 两边都写，省得怀疑"到底打没打"。
        /// </summary>
        private static void Report(string pLine)
        {
            try { RuntimeLog.Log(pLine); } catch (System.Exception) { }
            try { Debug.Log(pLine); } catch (System.Exception) { }
        }
    }
}
