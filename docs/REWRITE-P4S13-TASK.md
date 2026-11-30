# P4 切片 13 任务书：把三语从「外壳一圈」推进到页面内部

> 只改 `desktop/**` 与 `scripts/i18n-pairs.json`（字典由 `desktop/tools/gen_i18n.py` 生成）。
> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），本机只做 `dotnet build -c Release`、`dotnet run --project desktop/XMatrix.Desktop.Tests`、`gen_i18n.py`。

## 一、现状

P3 切片 4 只做了：侧栏 11 项、页面标题与副标题、底部状态栏、常用按钮、设置页四张卡标题、
语言下拉。**页面正文、卡片说明、空态、表格列名、对话框内的标签、托盘菜单**仍全是硬编码中文。

## 二、要做的事

1. **摸清底数**：把 `desktop/XMatrix.Desktop/` 下所有用户可见的中文硬编码列一遍（按文件、按行），
   产出一张表写进报告（`文件:行 → 文案 → 新 key 或「保持中文」+ 理由`）。
2. **翻译并落地**：除下面第二节列出的「不翻译」项，所有用户可见文案都改走 `Loc.T("key")`：
   - 11 个页面的正文、卡片副标题、空态、表格列名、行内按钮 tooltip（`ToolTip.Tip` 也算可见文案）。
   - 对话框/模态里的标签、占位符（`Watermark`）、确认按钮。
   - 托盘菜单全部文案（含「显示」「隐藏」「启动内核」「停止内核」「退出」「节点」「还有 N 个…」、
     「切换节点失败：…」「拿不到节点列表：…」这些模板的前半句；`<core 原话>` 部分不翻译）。
   - 设置页每张卡的字段标签与提示（`hotkey-*-hint`、`elevation-*`、`proxy-*`、`stale-*`、`kernel-*`、
     `service-*`、`accent-*` 等）。
3. **不翻译（明确写进报告）**：
   - core 返回的原话（错误、notice 里拼接的 `…：<core 原话>`）。
   - 节点名、订阅名、规则名、组名、域名、路径、进程名、协议名（`VLESS`/`Shadowsocks` 等）。
   - 数字与单位（`ms`、`B/KiB/MiB`、`Mbps`）。
   - 日志正文。
   - 「以 Core 原话为准」的调试串（`core 端点文件`、`POST /engine/engine_start` 这类）。
4. **key 命名**：沿用现有 `面.区块.字段` 风格（如 `settings.proxy.mode.global`、`nodes.empty.title`）。
   `scripts/i18n-pairs.json` 里新增条目必须是 `[key, zh, en, tw]` 四元组，三语都要写，
   **不许只写中英**；繁体按台湾用词（設定檔、連線、節點、延遲、內核）。
5. **不允许为了过检查把文案删掉**：空态/说明宁可长，也不许变成空字符串。

## 三、验收判据

本机（你交给我之前必须全过）：

1. `dotnet build desktop/XMatrix.Desktop/XMatrix.Desktop.csproj -c Release` 0 警告 0 错误。
2. `dotnet run --project desktop/XMatrix.Desktop.Tests` 全绿（新增：一条「每个 key 三语非空」的
   数据驱动测试，扫 `Resources/i18n/*.json`；一条「XAML 里没有直接写死的中文 `Text=`」的检查
   尽量做（允许白名单：节点名占位、单位、core 原话模板），做不到就说明为什么）。
3. `python desktop/tools/gen_i18n.py --check` 干净；`npm run check` 全绿。

真机（Lead 做，机器回来之后）：切 English / 繁體中文 → 首页、节点、路由、设置、关于五页正文
与托盘菜单文案跟着变；重启仍是上次语言；`ProxyEnable` 不变。

## 四、边界

- 只改 `desktop/**` 与 `scripts/i18n-pairs.json`；不改 `docs/**`、`src-tauri/**`；不加 NuGet；不 commit。
- 交付 `D:/tmp/shots/P4S13-REPORT.md`：硬编码清单表（文件:行 → 文案 → 处理方式）、新增 key 数量
  与三语样例、**明确列出仍保持中文的部分和理由**、build/test 原始输出尾部、做不到的地方。