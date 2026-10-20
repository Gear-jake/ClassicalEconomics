# 取证通道：从 HEAD 干净副本部署（不被他人 in-flight 挡住）

## 为什么需要它
`tools/deploy_source.ps1` 部署的是**脚本所在仓库的工作树**（`$root = Split-Path -Parent $PSScriptRoot`），
而游戏 Mods 目录是**共享的**。所以在多人并行开发时：
* 别人有未提交改动 ⇒ 部署会**混入他的半成品** ⇒ 你截的图**无法归因到自己的提交**；
* 这个死结在本项目已出现两次（一次被 `sidebar-scroll`、一次被 task-7 挡住）⇒ 属**结构性问题**，
  不是偶发。

## 通道做法（一次性建好，之后每轮都能用）
```powershell
# 1) 在仓库外建一个 HEAD 的干净副本（分离 HEAD，不影响主工作树）
cd "E:\code\new\工程\ClassicalEconomics"
git worktree add "E:\code\new\工程\_verify-head\ce" HEAD

# 2) 确认副本是干净的（脏文件数应为 0）
git -C "E:\code\new\工程\_verify-head\ce" status --porcelain

# 3) 从**副本**跑部署脚本 ⇒ 源=HEAD，目标仍是共享的 Mods\古典经济学\
& powershell -NoProfile -ExecutionPolicy Bypass -File "E:\code\new\工程\_verify-head\ce\tools\deploy_source.ps1"

# 4) 整局重启 + 三信号 + 截图取证（照常）
```
* **解耦的是"源"**：部署内容 = `git worktree` 那个提交的**已提交**文件，与任何人的工作树无关 ✓
* **目标仍是 `D:\...\worldbox\Mods\古典经济学\`** ⇒ **"一次只部署一件事"这条纪律仍然成立** ✓
  （部署目标目录共享，同时部署会互相覆盖 ⇒ 部署前与 Lead/队友错开）
* 验完想换版本：`git -C <副本> checkout <其它提交>` 即可（副本是分离 HEAD，随便切）
* 用完删掉：`git worktree remove "E:\code\new\工程\_verify-head\ce" --force`

## 用这条通道取到的第一份证据（本通道的首次使用）
* 场景：`f4e7994`（回退了"窗口标题走 LocalizedText 组件"那个实机回归）
* 结果：整局重启后 `Compile Mod 古典经济学 = 2.6715`（未被 precompiled 跳过）· `error CS` **0** ·
  `Crash!!!` **0** · `补丁安装完成: 成功 13 / 失败 0 / 共 13`
* 切到**俄语**：HUD 窗口标题 = **`Классическая экономика`** ✓（正文 `Обзор / График / Цикл #1 / Бум /
  Фаза 0 · Рост +0.0% · Пузырь 0` ✓）⇒ **回退后标题恢复正常** ✓
  （对照回归时的 `E1-half.png`：切德语后标题卡在中文 `古典经济学`）
* 日志一致性：`setLanguage Postfix 命中 lang=ru 已登记键=14` —— 键数从组件化时的 **21** 回到 **14**
  ⇒ 与"标题/图例两处已回退"完全吻合 ✓（这条数字本身就是一个回归/回退的旁证）
* 证据文件：`evidence/gdp-nameplate/F0-ru.png`、`F0-hud.png`

## 附：`已登记键` 基线（回归/回退的指示器）
切语言时 Postfix 会打一条
`[ClassicalEconomics] 本地化刷新：setLanguage Postfix 命中 lang=<语言> 已登记键=<N>`。
`N` 是**当前挂到 `LocalizedText` 组件上的键数**，因此它就是一个廉价的"组件化范围"指示器：

| 状态 | `N` | 含义 |
|---|---|---|
| **当前基线** | **14** | 13 个侧栏条目 + 1 个折叠按钮（`sidebar_collapse`）—— 唯一接上组件的站点 |
| 曾达到 | 21 | 侧栏 14 + 控制力地图图例 4（`controlmap_title/low/mid/high`）+ 窗口标题 3 ⇒ 那次**实验已回退**（实机回归，见 §13 与提交 `f4e7994`）|

**用法**：任何人改动本地化架构后跑一次切语言，`N` 若与预期不符 ⇒ 立即察觉组件化范围被改动
（多挂/漏挂/回退遗留）。改动这个数时请同步更新本表。
## 纪律：回退**只回退自己的 hunk**（2026-10-19 的实测教训）

**事故**：回退"窗口标题走 LocalizedText 组件"这次改动时，用了
`git checkout <旧提交> -- Services/ConfigCallbacks.cs`（**整文件**恢复）⇒
把**同文件里别人（滚动线 task-6）的两处 `ui_scale` 钳制 `0.8f..3.0f` 一起吞掉**，
回退成了 `0.8f..1.6f`。症状很隐蔽：**UI 能滑到 3.0，但存回配置时被钳回 1.6**。
最后是对方的门禁断言 `Test-ConfigDocs.ps1 → CONFIG_DOCS_RED: ui-scale-sync-cap-must-be-3.0`
抓到的（对方已在 `c023658` 复原）。

**此后一律照此**：
1. **回退只回退自己的 hunk** —— 用 `git checkout -p <file>` 交互式挑 hunk，或手工把动过的那几行改回去。
   **禁止** `git checkout -- <file>` / `git checkout <commit> -- <file>` 这种**整文件覆盖**，
   **除非**已确认该文件当前只有你一个人在改。
2. **回退前先 `git diff <file>`**，看清这个文件里还有没有别人的改动（已提交的 + 工作树里未提交的都算）。
3. **回退后立刻跑相关门禁**（例如动过 `Services/ConfigCallbacks.cs` 就跑 `-Layer Consistency`）——
   这次若跑了 `-Layer Consistency`，当场就会发现那个 RED。
4. 这与"把共享文件整体提交"是**同一类错误**（都是把别人的改动一起卷进来），提交与回退**两个方向**都要防。

---

## ⚠️ 通道缺陷（2026-10-19 实测）：副本里跑门禁会出 **2 个假 RED**

**任何人用这条通道跑全量门禁都会踩** ✗ —— 首次使用只做"部署取证"（不跑门禁）⇒ 没暴露；
跑"发布凭证（96 门禁分批）"时才暴露。

| 门禁 | 副本里的假 RED | 真因 |
|---|---|---|
| `Test-AbandonedBuildMutex` | `ABANDONED_BUILD_MUTEX_RED: build exit 2` | 副本的 `..\共用游戏源码\libs` **不存在** ⇒ `build_local.ps1` 找不到依赖（`DEPENDENCY_CHECK_FAILED`）|
| `Test-NameplateGdp` | `NAMEPLATE_GDP_RED: suffix-for-must-never-throw` | 副本文件是 **CRLF**，而该断言是 `(?m)^[ \t]*catch \(Exception\) \{ return null; \}[ \t]*$` ⇒ `\r` 让**行尾锚点失配** |

**根因是结构性的**：`git worktree` 默认继承 `core.autocrlf=true` ⇒ **检出即 CRLF**。

### 修复（在副本上执行一次，之后可复用）
```powershell
$copy = "E:\code\new\工程\_verify-head\ce"
git -C $copy config core.autocrlf false
git -C $copy rm --cached -r . -q
git -C $copy reset --hard -q          # ⇒ 例：NameplateGdp.cs 变 bareLF=456 / CRLF=0

# 会真的调 build_local.ps1 的门禁（Test-AbandonedBuildMutex / Test-ConcurrentBuild 等）还需：
$env:CLASSICALECONOMICS_LIBS = 'E:\code\new\工程\共用游戏源码\libs'
```
（`build_local.ps1` 的依赖库自动定位按"脚本上级目录"找；副本在 `_verify-head\ce` 下 ⇒ 找不到 ⇒ 用环境变量指到真库。）

## 副本 RED 的判定纪律（防两种错）

> **副本里的 RED 必须先在【主仓库干净工作树】复现一次**：
> · 主仓库 **GREEN** ⇒ 是**通道问题**，不是代码回归 ✗；
> · 主仓库也 **RED** ⇒ 才是真回归 ✓。
> **不要为消噪音去改别人的门禁断言** ✗。

同时防了两种错：① 把**环境噪音**当**代码回归** ⇒ 白改代码 / 白报阻塞；② 为消噪音去**改别人的断言** ⇒ 门禁被削弱（本项目已发生过"整文件回退吞掉他人改动"的同类事故）。
## 编译判据（2026-10-20 变更，重要）

**新 NML 不再在游戏目录附带 `Assembly-CSharp-Publicized.dll`** ✗（它很可能在**内存里** publicize）。
后果：`build_local.ps1` 会回退到 `libs` 里的**旧 publicized 副本**，并在 `build_diag.txt` 记
`PUBLICIZED_FALLBACK`。

⇒ **本地编译从此不再等价于游戏内编译** ✗：
* 本地 `BUILD_OK` 只是**必要条件**，**不是充分条件** ✓；
* **"游戏内编译通过"是唯一权威判据** ✓ —— 判据就是 `Player.log` 里的
  `Compile Mod 古典经济学 = <秒>` + **`error CS` 0** 行；
* 因此：**任何涉及 internal 成员**（`Zones.*` / `MetaObject<T>` / `NameplateText.*` / `DebugConfig.isOn` 等）
  的改动，**必须靠实机重启**来判定能不能编 ✓。最近一例：新 publicize 不再公开 `Zones.getForcedMapMode()`
  ⇒ 本地（旧 publicized）能过、新 NML 下 `error CS0117` ✗，最后改成**静态缓存反射 + 回退 public 方法** ✓。

**纪律**：`build_diag.txt` 出现 `PUBLICIZED_FALLBACK` 时，**不得**据此宣称"能在新 NML 下编译" ✗；
必须写"实机重启后确认"或"未验证" ✓。