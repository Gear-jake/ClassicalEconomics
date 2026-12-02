import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
if 'DisplayName' not in s:
    helper = '''
        /// <summary>【2026-11-20 学原版】名字有两种显示模式，跟随原版开关 map_modes_nameplates：
        ///   true  = 全名（原样显示，如「邬国」「轸国渤海国条约」）；
        ///   false = 简化名（去掉末尾的国/王国/帝国/联邦等后缀，只留核心词）。</summary>
        internal static string DisplayName(string full)
        {
            if (string.IsNullOrEmpty(full)) return full;
            bool fullMode = true;
            try { fullMode = PlayerConfig.optionBoolEnabled("map_modes_nameplates"); } catch (Exception) { }
            if (fullMode) return full;
            string[] tails = { "王国", "帝国", "联邦", "共和国", "大公国", "公国", "汗国", "盟约", "条约", "联盟" };
            for (int i = 0; i < tails.Length; i++)
                if (full.EndsWith(tails[i]) && full.Length > tails[i].Length + 1) return full.Substring(0, full.Length - tails[i].Length);
            if (full.EndsWith("国") && full.Length > 2) return full.Substring(0, full.Length - 1);
            return full;
        }

'''
    idx = s.find('        private static void SyncKingdoms(')
    if idx > 0:
        s = s[:idx] + helper + s[idx:]
    # 应用到 K/C/A 三类名字
    s = s.replace('CollectClusters(items, "K" + k.id, name, SafeColor(k), k.cities);', 'CollectClusters(items, "K" + k.id, DisplayName(name), SafeColor(k), k.cities);')
    print('MODE OK')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)