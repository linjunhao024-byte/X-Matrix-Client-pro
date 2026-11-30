# 验收清单（真机）

按顺序做一遍，每一步都写了「应该看到什么」。做不到的那一条才是问题。

> 约束：本清单里的「真启动」部分会让内核真的联网。别在一台正跑着 V2RayN / Clash Verge 的机器上做，
> 两个客户端会抢系统代理。

## 0. 准备

- **WebView2 Runtime**：Windows 11 自带；Windows Server / LTSC 要装一次
  （`MicrosoftEdgeWebView2Setup.exe /silent /install`）。没有它程序起不来。
- **内核二进制**：把 `xray.exe` 或 `sing-box.exe` 放进 `%APPDATA%\com.xmatrix.client\engines\`。
  程序不内置内核，缺了启动按钮会禁用并在首页写明期望路径。
- 关掉其它代理客户端。

## 1. 启动与外观

| 做 | 应该看到 |
|---|---|
| 双击 `X-Matrix.exe` | 窗口出现，不白屏；节点为空时首页有三步引导卡 |
| 侧栏逐项点过去（首页/节点/路由/策略组/规则集/订阅/连接/设置/关于） | 每页标题一行、副标题不被挤断；工具栏按钮都有边框 |
| 切「深色」 | 界面变深，**标题栏也变深**；重启程序仍是深色 |
| 点窗口 × | 窗口隐藏、程序还在（托盘有图标） |
| 点托盘图标 | 窗口回来 |
| 再双击一次 exe | 不会出现第二个窗口 / 第二个托盘图标，而是把已有窗口唤到前面 |

## 2. 数据（不需要内核）

| 做 | 应该看到 |
|---|---|
| 节点 → 导入 → 粘贴一条 `vless://` 或 `ss://` | 节点出现在卡片列表，显示协议/地址 |
| 节点 → 测速 | 几秒后出现 `123 ms` 或「超时」；超时不算错误、不进错误条 |
| 节点 → 排序改为「延迟」 | 未测速的排在最后（不是排最前） |
| 规则集 → 新建（本地）→ 粘贴 `payload:` 列表 | 条目数正确，能编辑、能启停 |
| 路由 → 新增规则，匹配方式选「规则集」 | 下拉里只有启用的规则集；保存后表格显示集合名字 |
| 策略组 → 新建 `select` 组，勾两个成员 | 成员以 chip 显示，可点选当前出口 |
| 订阅 → 新增，填一个真实机场链接 → 刷新 | 节点数变成机场的节点数；再刷新一次不会翻倍（只替换自己那批） |
| 订阅 → 刷新一个带配额的机场 | 名称下面显示 `已用 / 总量` 与 `到期 日期`；provider 没给头则显示 `—` |
| 全部做完后**重启程序** | 节点 / 规则 / 策略组 / 规则集 / 订阅 / 设置都还在 |

## 3. 真启动（需要内核 + 网络）

| 做 | 应该看到 |
|---|---|
| 选一个节点 → 启动 | 首页状态变「运行中」，出现最近一分钟速率曲线 |
| 点「配置」 | 弹出渲染后的 JSON：Xray 有 `metrics` 段没有 `api` 段；sing-box 有 `experimental.clash_api` |
| 点「日志」 | 能看到内核自己的输出（不是空白） |
| 连接页 | sing-box：逐条连接（目标 / 网络 / 上传 / 下载 / 链路）；Xray：写明「该内核不提供连接列表」 |
| 停止 | 状态回「未运行」，曲线清空 |

## 4. 系统代理（真启动才有意义）

| 做 | 应该看到 |
|---|---|
| 设置里打开「接管系统代理」→ 启动内核 | Windows「设置 → 网络和 Internet → 代理」里手动代理指向 `127.0.0.1:<混合端口>` |
| 停止内核 | 代理设置逐字恢复成启动前的样子（原来没开就是没开） |
| 启动后**强杀进程**（任务管理器结束任务）→ 重新打开程序 | 启动时自动还原成原设置，不会把你留在「指向死端口」的状态 |

## 5. 明确不支持（不是 bug，别当问题报）

- **Xray 下策略组是静态副本**：Xray 没有 selector outbound，切成员等于改配置重启；sing-box 下才是内核原生 selector / urltest。
- **只有 `select` 和 `url-test`**，没有 `fallback`：两个内核都没有原生 fallback，做了就是按了没反应的开关。
- **Xray 没有连接列表接口**：它只暴露 expvar 的累计流量。
- **内核二进制不内置**，需要自己放。
- **界面语言只有中文 / English**。
- **Xray 的规则集必须内联**（没有 rule-provider 概念），所以集合很大时配置会变大；sing-box 才落成独立文件
  （`configs\rule-sets\<id>.json`，sing-box 的 source 格式）。

## 6. 已经实测过的（2026-11-22，Windows Server 2022 + WebView2 157 + 真内核）

这一节记的是「真跑过、有落盘或截图证据」的结论，用来区分「没验」和「验过没问题」。

| 项 | 结论 |
|---|---|
| 两个内核真启动 | Xray 26.11.9 / sing-box 1.14.4 都能被拉起、能生成配置、能被停止 |
| 系统代理往返 | 启动 → `ProxyEnable=1` + `ProxyServer=127.0.0.1:7890`；停止 → `ProxyEnable=0` 且 `ProxyServer` 值**被删回不存在**（与基线逐字一致） |
| 强杀 | 应用被 `taskkill /f` 后内核立即消失（作业对象 `KILL_ON_JOB_CLOSE`），代理留到下次启动自动还原 |
| 流量统计 | Xray `/debug/vars` 累计字节可读；sing-box Clash API 速率与连接明细可读；曲线能出真实尖峰 |
| 连接列表 | sing-box 逐条可见（目标/网络/规则/链路/上传/下载/开始时间）；Xray 页面如实写「该内核不提供连接列表」 |
| 订阅远程拉取 | 本地 http provider → 2 个节点入表，协议/传输/安全字段解析正确；再刷新只替换自己那批 |
| 规则集远程拉取 | `payload:` 列表 → 5 条入表（`IP-CIDR,...,no-resolve` 不会被当成 pattern） |
| 规则集命中（sing-box） | 集合内域名走 `direct`（200）、集合外走 `proxy`（假节点 502） |
| 规则集命中（Xray） | 同上：日志里 `[socks -> direct]` vs `[socks >> proxy]` |
| **真实节点隧道（Xray）** | 真机真节点（VLESS + REALITY + `xtls-rprx-vision` + tcp）：`curl -x 127.0.0.1:7890 https://ipinfo.io/json` 返回出口 `192.3.222.51`（Los Angeles / HostPapa），内核日志 `accepted //ipinfo.io:443 [socks >> proxy]`，`/debug/vars` 出真实字节（proxy 下行 14355 / 上行 10436） |
| **系统代理真上网** | 接管后不指定代理的 `Invoke-WebRequest https://api.ipify.org` 返回同一个出口 IP（192.3.222.51）→ Windows 层面的流量确实走了隧道；停止后注册表还原 |
| 真实节点隧道（sing-box） | **同一节点 sing-box 1.14.4 连不上**：TCP 通、握手被服务端重置。同一份字段在 Xray 下正常 → 见下方「互操作限制」 |

| **TLS 隧道（Xray，自签证书 + 证书指纹固定）** | 自建 vless+tls 服务端（自签 CN=local.test）：填 `pinnedPeerCertSha256` 后 `curl -x 127.0.0.1:7890 http://example.org/` = **200**，日志 `accepted … [socks >> proxy]` |
| **TLS 隧道（sing-box，自签证书 + 跳过校验）** | 同一服务端：打开「允许不安全证书」后 `http://example.org/` = **200** |
| 明文 ws 隧道（两内核） | 自建 vless+ws（无 TLS）服务端：Xray 200 / sing-box 200 |
| **订阅流量配额** | provider 回 `Subscription-Userinfo: upload=…; download=…; total=…; expire=…` → 订阅行的名称下面两行：`12.5 GB / 100 GB` 与 `到期 2026-03-01`，`store.json` 里 `traffic_used/traffic_total/expires_at_ms` 落盘；`total=0` 只显示已用、`expire=0` 不显示到期 |
| **节点搜索** | 输入 `reality` → 只剩 `Local-REALITY`；输入 `zzz` → 「没有匹配的节点」+「清空搜索」按钮可用 |
| **多选与批量条** | 「选择」进入选择模式 → 卡片出现勾选框、批量条显示 `已选 N`，「全选」一次选中当前筛选出的全部节点 |
| **批量测速** | 「测速选中」串行跑完两个节点 → 两张卡片都出现红色 `超时`（服务端已停，符合预期） |
| **复制分享链接** | 单条与多条都验过：点「复制链接」→ 绿色「已复制 N 条链接」，从**系统剪贴板**读回的内容是完整链接（`security=tls&sni=local.test&allowInsecure=1&pcs=<64 位十六进制>#Local-TLS`、`type=ws&path=%2Fws&security=none#Local-WS`）；4 秒后提示自动消失 |
| **批量删除** | 选中 1 个 → 确认框「将删除 1 个节点，引用它们的策略组会一并清理。」→ 确认后 `store.json` 里该节点消失、其余保留、界面退出选择模式 |
| **启动时自动连接** | `store.json` 里 `auto_connect=true` + `last_node_id` + `last_engine` → 重启程序后约 1.2 秒内核自己起来，首页显示「运行中 / 引擎 Xray / 节点 Local-WS」，`configs/xray.json` 里 `loglevel` 跟随设置（设成「调试」后是 `debug`） |
| **隧道连通（本地自建服务端）** | 本地起 vless+ws 服务端 → `curl -I -x http://127.0.0.1:7890 http://example.org/` = `HTTP/1.1 200 OK` |
| 设置页三个新控件 | 「启动时自动连接」为开、「内核日志级别」选中「调试」、「界面语言」中文选中；系统代理与开机自启显示真实状态（不是假开关） |
| **端口预检** | 先让 7890 被别的监听占住 → 点「启动」：首页立刻报「混合端口 7890 已被占用…先关掉它，或在设置里换一个端口」，引擎仍是「未运行」，**没有拉起 `xray.exe`**；释放端口后再点启动 → 「运行中」，控制区显示「入站端口 7890 / 控制端口 9990」 |
| **从剪贴板导入** | 剪贴板为空 → 对话框里直接提示「剪贴板是空的」；剪贴板是一行 vless 链接 → 输入框被填入并「识别 1 个节点」（`Clip-Test` / `127.0.0.1:18081` / vless）；剪贴板是一段无关长文（15 行）→ 「识别 0 个节点 · 15 行无法识别」并逐行说明「不支持的类型：…」，不会静默吃进去 |
| 托盘菜单 | **无法在计划任务会话里用脚本点开**（任务栏不接收该会话的鼠标事件，点「开始」也不弹菜单）→ 只做了代码审查，托盘三项与 tooltip 留给本机人工验收 |
| **首页四张统计卡** | 1292×1136 窗口（150% 缩放）下排成 2×2，第四张不再单独一行（`auto-fit` 留下的孤儿行已改成固定列数 + 断点） |
| **真实延迟** | 隧道起来后点「真实延迟」→ `真实延迟 83 ms`（经 Xray + vless+TLS 自签节点打 `generate_204`，含内核与节点 DNS） |
| **断开单连接** | sing-box 下挂一条长连接（`CONNECT example.org:443`）→ 连接页出现该行 + 「断开」按钮 → 点击后行消失，`curl http://127.0.0.1:9090/connections` 同时变回 `{"connections":[]}` |
| **配置导出** | 点「导出配置」→ 系统保存对话框（默认名 `x-matrix-<时间戳>`，类型「X-Matrix 配置」）→ 保存出 2,213 字节文件，首行 `"kind": "x-matrix-backup"`，`document.nodes` 是完整节点表 |
| **恢复的前置条件** | 内核运行中点「从备份恢复」→ 面板里直接回「先停止内核再恢复配置：正在跑的内核还是按旧配置渲染的」，不会弹对话框也不会写盘 |
| **会话流量清零** | 首页图表下方「本次会话」显示 `↓ 5.7 KB · ↑ 450 B`，点「清零」后变 `↓ 0 B · ↑ 0 B`，随后的采样继续从零累加（基线没被清掉，不会把内核总量当尖峰） |
| **连接页搜索** | 挂一条 `CONNECT example.org:443` 长连接 + 一条 `edge.microsoft.com` → 搜索框输入 `example` 只剩 `example.org` 一行；改成 `zzz` → 「没有匹配的连接」空状态。**注意：用中文输入法（IME）打字时 `v-model` 收不到组合中的字符，必须用剪贴板粘贴，否则会误判成「过滤不生效」** |
| **连接页排序** | 「排序」下拉四档（最新在前 / 下载最多 / 上传最多 / 目标名称），切换后行序随之改变，字节数缺失的行按 0 参与比较 |
| **自动测速间隔** | 设置页选「每 5 分钟」→ `store.json` 的 `auto_test_minutes=5`；手动测速进行中时自动那一轮会跳过（不叠加） |
| **代理例外（bypass）** | 输入框末尾追加 `;*.corp.test` → 保存后 `store.json` 的 `proxy_bypass` 含该值；重启（自动连接起内核）后注册表 `ProxyOverride` 逐字包含 `*.corp.test`，同时 `ProxyEnable=0x1`、`ProxyServer=127.0.0.1:7890` |
| **订阅节点去重** | 两个订阅指向同一份内容 → 第二个订阅刷新后 `imported=0`、提示里带「，跳过 2 个（重复或无法识别）」、节点列表没有翻倍；手工复制的同服务器节点**不会**被去重删掉（只有订阅自己带来的才比较） |
| **订阅 User-Agent** | 设置页填 `clash-verge/v1.7.0` → 保存后 `store.json` 落盘；本地服务端日志记到 `UA=clash-verge/v1.7.0`（默认是 `X-Matrix/版本号`） |
| **测速地址可配置** | 设置页把测速地址改成 `http://127.0.0.1:8898/sub-a.txt` → 点「真实延迟」后内核访问日志里的 URL 就是这个地址（不是 gstatic）；填 `https://…` 会被 `Settings::validate` 拒绝（探测走本机代理，不带 TLS） |
| **自定义 DNS（真机）** | 填 `1.1.1.1, 8.8.8.8` 后重启：Xray 的 `configs/xray.json` → `"dns":{"servers":["1.1.1.1","8.8.8.8"]}`，内核起得来；切 sing-box 后 `configs/sing-box.json` → `dns.servers[{type:"udp",tag:"dns-0",server:"1.1.1.1"}]` + `dns.final:"dns-0"` + `route.default_domain_resolver:"dns-0"`，日志 `sing-box started (0.07s)`、`clash-api listening at 127.0.0.1:9090`。**少了 `default_domain_resolver` 内核会 FATAL**（见「六个 bug」第 6 条），用 `sing-box check -c` 复验 exit=0 |
| **自定义 DNS** | 设置页填 `1.1.1.1, 8.8.8.8` → 保存 → 重启内核 → `configs/xray.json` 的 `dns.servers` 是这两条；切 sing-box 后 `configs/sing-box.json` 的 `dns.servers[0]` 是 `{"type":"udp","tag":"dns-0","server":"1.1.1.1"}`、`dns.final` 是 `dns-0`，内核能正常起来（格式错了内核会拒绝整份配置）。填域名会被拒绝 |
| **首页主操作在顶部** | 首页第一屏就是「启动控制」卡（节点 / 内核 / 启动·停止 / 配置 / 日志 / 真实延迟），统计卡与曲线在其下；1292×1136 窗口下四张统计卡排成 2×2 |
| 首启动引导 | 节点为空时首页出现三步引导卡（导入节点 / 打开内核目录 / 启动）；点「不再显示」后写 `localStorage['xm.ui.onboarding-dismissed']`，重启不再出现 |


### 互操作限制：REALITY 节点在 sing-box 下可能连不上（2026-11-22 实测）

同一个真实节点（VLESS + REALITY + `xtls-rprx-vision`）：

| 客户端 | 结果 |
|---|---|
| Xray 26.11.9 | 通，出口 `192.3.222.51` |
| sing-box 1.14.4 | `open connection to api.ipify.org:443 using outbound/vless[proxy]: read tcp …: wsarecv: An existing connection was forcibly closed by the remote host.` |

排查过的变体（都失败，说明不是某个字段写错）：去掉 `flow`、去掉 `utls`（sing-box 直接
`FATAL uTLS is required by reality client`，证明 utls 必须留）、`alpn: []`、`fingerprint: firefox`、
`fingerprint: random`。配置本身能被 sing-box 接受并启动监听，只是握手被服务端重置。

结论：这是 sing-box 对最新 Xray REALITY 服务端的兼容问题（该节点链接里带 `pqv=`，属于 Xray 26.x
的握手扩展）。产品侧的处理是**如实显示**：内核日志里就是这条错误，节点测速（TCP 握手）仍然会显示
低延迟——所以节点页现在明确写着「测速只量到节点的 TCP 握手，不代表隧道一定能通」。

### 真机上抓到的九个 bug（已修，都只有真机/真内核能暴露）

1. **sing-box 规则集文件格式错了**：写成了 `domain_suffix:example.org` 这样的行列表，
   而 `format: "source"` 要的是 JSON（`{"version":1,"rules":[...]}`）。sing-box 直接
   `FATAL parse rule-set[0]: invalid character 'd'` **拒绝启动**——一个 provider 文件能把整个内核搞死。
   现在按条目类型分组成 JSON；空集合两边一起跳过（声明和引用都不会出现）。
2. **带 UTF-8 BOM 的配置文件被当成损坏**：验收时用 PowerShell 的
   `Set-Content -Encoding UTF8`（PS 5.1 默认写 BOM）改了 `store.json`，程序读不动就把整份配置
   挪到 `store.corrupt` 并从默认值启动——节点、规则、设置全"消失"（数据没丢，但用户会以为丢了）。
   现在读盘先剥 BOM，并加了 `a_utf8_bom_does_not_count_as_corruption` 测试。记事本改配置是常见操作，
   这条必须容错。
3. **Xray 的域名后缀前缀写错了**：用了 `suffix:example.com`，而 Xray 的后缀匹配是 `domain:`；
   未知前缀会被当成普通关键字，于是**这条规则永远不命中**，流量静默走默认出站。
   单元测试当时也是照着错的前缀写的，所以 136 个测试全绿也没发现。

4. **Xray 26 移除了 `allowInsecure`，写了它整个配置都起不来**：为了支持自签证书，我照旧把
   `tlsSettings.allowInsecure: true` 写进去，Xray 26.11.9 直接
   `Failed to build TLS config: The feature "allowInsecure" has been removed and migrated to
   "pinnedPeerCertSha256"(pcs) and "verifyPeerCertByName"(vcn)` 并**拒绝启动**——不是这一个节点不通，
   是整份配置废掉。现在 Xray 侧一律不写这个键，改渲染 `pinnedPeerCertSha256`；`allowInsecure`
   只在 sing-box 侧生效（`tls.insecure`）。节点编辑器把这件事写在开关说明里。
5. **`pinnedPeerCertSha256` 是字符串不是数组**：写成 JSON 数组时 Xray 报
   `json: cannot unmarshal array into Go struct field … of type string`；改成字符串后又报
   `incorrect pinnedPeerCertSha256 length`（我第一次只填了前 16 位）。现在渲染时用逗号拼成字符串，
   并且 `Node::validate` 与节点编辑器都要求 64 位十六进制——**内核会因为一个截断的指纹拒绝启动整份配置**，
   这种错误必须挡在 UI 里。
| 连接页按目标汇总 | 真机 | 4 条活连接切成「按目标」：四行各 1 条连接，目标/连接数/上传/下载四列正确 |
| 连接页按出口汇总 | 真机 | 切「按出口」后 4 条收敛成 1 行 `proxy`（连接数 2，另 2 条已被断开），证明按链路第一跳聚合 |
| 启动时隐藏窗口 | 真机 | `start_minimized=true` 重启后桌面截图无窗口、进程存活（PID 8556） |
| 关闭窗口最小化到托盘 | 真机 | `close_to_tray=true` 点 × 后进程仍在（PID 3088），窗口消失 |
| 关闭窗口即退出 | 真机 | `close_to_tray=false` 点 × 后 `tasklist` 报「没有运行的任务匹配指定标准」 |
| DoH / DoT 解析器 | 真二进制校验 | `dns.servers = [1.1.1.1, tls://9.9.9.9, https://8.8.8.8/dns-query]` → `xray run -test` 输出 `Configuration OK.`；sing-box 侧 `type:tls`/`type:https` + `route.default_domain_resolver` → `sing-box check` 退出码 0 |

7. **分段控件没有选中态**：`class="active"` 与 CSS 的 `[aria-pressed="true"]` 不匹配，除设置页外所有分段控件都显示成"未选"。修法：CSS 两种都认 + 5 个视图补 `aria-pressed`。
8. **日志对话框读错内核的日志**：前端 `kind` 写死 `'xray'`，自动连接却按后端 `last_engine`（sing-box）启动 → 点「日志」看到的是 `xray.log`。修法：`refreshStatus()` 用后端 `status.kind` 校正前端选择。

9. **双内核只显示一个版本号**：`{ ...versions.value, [kind]: await … }` 的展开早于 await，两个并发探测互相覆盖（实测 xray 1072 ms / sing-box 1068 ms，后者总赢）→ 装了双内核时 Xray 的版本行消失。修法：先 await 再赋值 + 两条回归测试 + 切换内核时补探测。

| **速度测试（真机）** | 起内核后点「测速」→ 首页显示「下载速度 x MB/s」（5 秒采样、上限 8 MiB、只数正文）；隧道不通时给「测速地址没有返回任何内容」，不显示 0 |

| **从文件导入（真机）** | 通过。导入对话框「从文件读取」→ 选 `imp.txt`（一条 vless）→ 文本框回填并自动预览「识别 1 个节点」→ 导入后卡片出现 `from-file`（127.0.0.1:18082）。超过 4 MB 的文件被拒（单测覆盖，未在真机上造 4 MB 文件） |
| **把选中链接保存为文件（真机）** | 通过。默认名 `x-matrix-nodes-2026-11-22`（TXT 类型），保存后绿条「已保存到 C:\Users\Administrator\nodes.txt」，文件 118 字节、以 `vless://` 开头 |
| **路由规则试跑（真机）** | 通过。建 `test-suffix`（域名后缀 example.com→代理）与 `test-block`（域名后缀 blocked.test→拦截）后：`www.example.com` → 命中 test-suffix / 去向代理；`blocked.test` → 命中 test-block / 去向拦截；`nothing.org` → 「没有规则命中，走默认出口（代理）」。另加一条 IP 段 + 一条端口规则后，无命中时底部出现「有 1 条规则需要 IP 库、端口或进程名才能判断，已跳过」——IP 段没被计入是对的：域名输入下它确定不匹配，不算「判断不了」 |

| **节点标签显示订阅名（真机）** | 通过。订阅 `TestSub` 刷新后节点卡片标签显示「订阅：TestSub」；`store.json` 里 tags 仍是 `sub:sub-18ea…` —— 映射只发生在展示层，存储不变（改名不会打断引用） |
| **内核分段控件不横向位移（真机）** | 通过。像素测量：未运行 / 运行中两种状态下 sing-box 胶囊都是 x 1305–1413（中心 1359），Δx = 0 px |
| **速度测试（真机）** | 通过。本地 4 MB 资源 + vless+ws 隧道，点「测速」显示「下载速度 126.0 MB/s」，同时 `curl -x 127.0.0.1:7890` 拿到 4,194,304 字节（0.034s） |

## 8. 首页代理模式切换（2026-11-23，云电脑 cloudpc-test）

分段控件「规则 / 全局 / 直连」是首页唯一会改配置又不显眼的东西：写错了不报错，只是所有流量悄悄走错方向。六项全部在真机上走完（点击 → 读 `store.json` → 读 `configs\xray.json` → 像素对比）：

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 点击落到存储 | 空闲态点「全局」 | **通过**。`store.json` 出现原文 `    "mode": "global",`；截图里高亮项从「规则」（x=1282）迁到「全局」（x=1362），采样点 `F1F1F2` 与 `F5F5F6` 互换 |
| 全局模式渲染 catch-all | 启动内核后看 `configs\xray.json` | **通过**。89 行文件，第 78–86 行是 `"routing"` → `"rules"` → `{ "network": "tcp,udp", "outboundTag": "proxy", "type": "field" }`，与约定一字不差（字段序无关） |
| 运行中锁定 | 内核运行中点「直连」 | **通过**。四面证据：`store.json` 仍是 `"mode": "global",`；全窗口像素采样差异仅 129 点、差异框仅 `(1416,353)-(1453,370)`（「直连」两字的 hover 变色，没有胶囊迁移）；x=1362 仍 `F1F1F2`、x=1434 仍 `F5F5F6`；特写 OCR 拿到「运行中不能切换代理模式」 |
| 直连模式渲染 | 停止 → 切「直连」→ 启动 | **通过**。同一条规则变成 `"outboundTag": "direct"`，其余字段不动 |
| 规则模式不留 catch-all | 停止 → 切回「规则」→ 启动 | **通过**。`findstr /c:"tcp,udp"` 无输出；`routing.rules` 是空数组（83 行文件，比全局少 6 行） |
| 纯函数兜底 | 单测锁死映射 | `engine::render::rule_tests::global_mode_is_one_catch_all_rule_to_the_proxy`（Xray 一条 catch-all → `proxy`，sing-box `{"outbound":"proxy"}`；「直连」指向 `direct`）与 `rule_mode_still_renders_the_users_table`（切模式不吃掉用户规则表） |

**没验**：托盘右键「退出 X-Matrix」这条退出路线。云电脑上图标落在通知区溢出区，UIA / 跨进程 `TB_GETITEMRECT` / 99 点 hover 全部拿不到名字，而溢出区里还可能是 Tailscale（其菜单含 `Exit`，盲点会切断唯一的 SSH 通路），所以放弃。设置里把「关闭窗口时最小化到托盘」关掉后点 × 走 `quit_cleanly()` 的路已验（见 §9）。

## 9. 窗口几何记忆 + 设置页固定页头（2026-11-23，云电脑 cloudpc-test）

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 几何写入 | 改窗口到 `200,90 1180x760` 后正常退出 | **通过**。数据目录多出 `.window-state.json`：`{"main":{"width":1158,"height":704,"x":200,"y":90,"prev_x":109,"prev_y":7,...}}`（1158×704 是客户区，加窗口装饰即 1180×760） |
| 几何还原 | `schtasks /run` 重启 | **通过**。重启后 `rect=200,90,1180x760`，与退出前完全一致；第二次退出/重启同样还原 |
| 正常退出的前提 | `close_to_tray: true` 时点 × 只是隐藏 | 记录：要触发写盘必须真退出（设置里关掉「关闭窗口时最小化到托盘」，点 × 走 `quit_cleanly()`），`tauri-plugin-window-state` 只在真退出时写文件 |
| 设置页固定页头 | 九个区块在 944 高下装不下，保存按钮必须常驻可见 | **改了两版**。第一版 `.page-header` 用 `position: sticky` + `--surface-glass-strong`（0.8 透明），滚动到中段时下面板子的文字从条上方透出来（OCR 在 y=74/75 读到「系统代理当前已开启…」），两层字叠一起；第二版把页头移出滚动容器、面板放进 `.page-body` 自己滚。实测滚到「代理例外 / 开机自启 / 内核日志级别」时页头标题仍在 y=109、内容从 y=212 起，**没有任何文字越过页头**，保存按钮全程在位 |
| 设置页全局快捷键面板 | 底部应有 `Ctrl+Shift+X` / `Ctrl+Shift+W` 说明 | **通过**。滚到底 OCR 到「全局快捷键」标题（y=1047）与两行 `<kbd>` |

**一条未复现的异常**：验收中途在设置页点「保存」，绿条「已保存」出现后进程消失、`store.json` 未落盘、没有 `.window-state.json`（不是正常退出路径），Application 日志里没有 APPCRASH 记录；同操作随后两次都正常。判断为环境可疑（同期 explorer.exe 崩过一次）而非必现 bug，但要查得先给应用加 panic hook / 崩溃日志——记在待办里，不在本轮修。

## 10. 全局快捷键 + 诊断包（2026-11-23，云电脑 cloudpc-test）

快捷键这条路换了实现：插件版（`tauri-plugin-global-shortcut`）在真机上**注册成功但不派发** —— 用别的进程抢注同一条 chord 拿到 1409（ERROR_HOTKEY_ALREADY_REGISTERED），证明它确实占住了；可注入按键后处理函数一次都没跑。根因是插件那个隐藏窗所在的线程不抽消息。现版自己起一条只做 `GetMessageW` 的线程、自己建隐藏窗（class `XMatrixHotkeys`）、自己 `RegisterHotKey`，注册失败只打日志（FAIL-OPEN）。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 快捷键已就绪 | 应用 stderr | **通过**。`x-matrix: 全局快捷键 Ctrl+Shift+X 已就绪` / `… Ctrl+Shift+W 已就绪`（`run-xm.bat` 把 `2>` 落到 `xm-err.txt`，GUI 进程的 `eprintln!` 有落处） |
| 隐藏窗存在 | 枚举顶层窗口 | **通过**。`hwnd=17826918 vis=False cls=XMatrixHotkeys pid=4760 proc=X-Matrix`，与主窗同进程同会话（session 1） |
| `Ctrl+Shift+X` 启停内核 | `keybd_event` 注入 Ctrl+Shift+X（不是 `SendKeys`：后台会话可能没有前台窗，`SendKeys` 无处可投） | **通过**。注入前 `xray=True`，5 秒后 `xray=False` —— 内核确实被停掉；再按一次同理可启 |
| `Ctrl+Shift+W` 显隐窗口 | 同上注入 Ctrl+Shift+W | **通过**。`visible=True` → `visible=False`（窗口消失、进程仍在）→ 再按一次 `visible=True` |

**诊断包**：关于页「导出诊断报告」→ 另存框 → 写出 **12,575 字节 / 239 行** markdown，`scp` 回来看内容：版本/时间（`2026-11-22 19:11:27 UTC`，与本地 03:11 +08 对得上）、内核表（`xray 33.2 MB Xray 26.11.9 (go1.27.3 windows/amd64)`、`sing-box 78.3 MB 1.14.4`）、四个目录、设置摊平、规模、引擎状态、系统代理、两段各 200 行日志、生成配置。**打码一开始有两个缺陷**：把分隔符和引号连值一起吃掉了，`"id": "abc"` 变成 `"id:***"`（非法 JSON），`"auth": "noauth"` 这类非机密字段也丢了值；现在只吃值、保留键与标点（`"id": "***"`、`password: ***`、`?token=***&x=1`），并有单测 `masking_keeps_the_punctuation_that_keeps_it_valid` 锁住；空节从悬空冒号改成 `—`（单测 `an_empty_row_reads_as_empty_not_as_a_failure`）。

## 11. 运行中热切换（节点 / 内核 / 代理模式）（2026-11-23，云电脑 cloudpc-test）

以前首页三个控件在内核运行时全部禁用（"停止再换"）。现在换成一个命令 `engine_apply`：后端在运行中先 `runtime.stop()` 再用同一套 `prepare_start` + `start_engine` 起新内核，**端口不变、系统代理不动**——代理在切换前后一直指向同一个混合端口，所以既不用 `disable()`（那会把流量短暂放直连，是漏洞，而且重写注册表比内核重绑端口更慢），也不会留下指向死端口的代理。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 空闲切模式 | 首页点「全局」 | **通过**。`store.json` 变 `"mode": "global"`，随后启动：`configs\xray.json` 出现 catch-all `"outboundTag": "proxy"`，xray PID 3876 |
| **运行中切模式** | 内核运行中点「直连」 | **通过**。同一秒内 xray PID 由 **3876 → 5488**（内核真被换掉了，不是假切换）；`configs\xray.json` 的同一条规则变 `"outboundTag": "direct"`；`store.json` 变 `"mode": "direct"`；`ProxyEnable` 前后都是 `0x1`（接管没有中断） |
| **运行中换内核** | 运行中点「sing-box」 | **通过**。xray 进程消失、`sing-box.exe` PID 4208 起来；`store.json` 的 `last_engine` 变 `"sing-box"`；首页 OCR 仍显示「运行中」，内核版本行变 `sing-box version 1.14.4` |
| **运行中换节点** | 运行中在下拉里选另一个节点（键盘 Down + Enter：原生下拉是独立窗口，截图抓不到，只能键盘） | **通过**。`last_node_id` 变 `vless-18ea6cbc39a2c758-0`；sing-box PID 由 4208 → **9432**；`configs\sing-box.json` 的 `server_port` 由 18081 变 **443**；首页节点行 OCR 到「节点：Clip-Test」；`ProxyEnable` 仍是 `0x1` |
| 界面提示 | 运行中三个控件都带一行说明 | **通过**。OCR 读到「切换会立刻重启内核，连接会短暂中断」与「运行中切换会重启内核，连接会短暂中断」，不再出现「运行中不能切换」 |

**为什么不保留"运行中禁用"**：Clash / V2RayN 都在运行中换节点，用户换节点的动机通常正是当前节点慢。代价是连接会断一秒（新进程 = 新 socket），这一点写在控件下面，不藏在文档里。

**顺带修掉的一个日志页 bug**：`LogsView.vue` 的 reset 分支原来先 `cursor.value = 0` 再 return，日志被截断（内核重启 / 点清空）后如果那一轮读到的正文为空，游标停在旧的大值上，于是每轮都判定 reset、每轮都读不到东西，页面会一直空着直到文件长过旧长度。现在 reset 时先把游标对齐到 `delta.size` 再决定要不要 return。

## 12. hysteria2 / tuic（2026-11-23，云电脑 cloudpc-test）

这两种协议在 Clash 与 v2rayN 的订阅里很常见（QUIC 系，穿墙比 TCP 稳），原来 `import.rs` 认不出来直接丢掉。现在分享链接、Clash YAML、sing-box JSON、导出链接四条路都认，sing-box 内核原生跑，Xray 内核**明确拒绝**而不是悄悄把流量放直连。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 从分享链接导入 | 在导入对话框里填 `hysteria2://testpass@51.79.100.10:8443?sni=hy.example.com&obfs=salamander&obfs-password=salt123&upmbps=30&downmbps=120#HY2-Test`，点「解析预览」再点「导入」 | **通过**。预览行显示 `HY2-Test / 51.79.100.10:8443 / Hysteria2`；`store.json` 里出现 `HY2-Test \| Hysteria2 \| 51.79.100.10:8443 \| security=Tls obfs=salt123 up=30 down=120`，`sni` 是 `hy.example.com` |
| 用 sing-box 跑起来 | 内核切 sing-box，启动这个节点 | **通过**。`configs\sing-box.json` 里是 `"type": "hysteria2"`、`"server_port": 8443`、`"obfs": {…}`、`"up_mbps": 30`、`"down_mbps": 120`；`sing-box.exe` PID 7724 在跑，界面显示运行中 |
| 用 Xray 启动必须被拒 | 内核切 Xray，再点这张卡的「启动」 | **通过**。页面顶部出现「Xray 内核不支持 Hysteria2 协议，请在首页把内核切换为 sing-box 后再启动」，内核没有被拉起来 |

**为什么 Xray 侧要报错而不是渲染**：Xray 没有 hysteria2/tuic 的出站类型，硬渲染只能是「丢节点」或者「把流量全直连」——两种都比报错更坏。同理，sing-box 侧 hysteria2/tuic 一定带 `tls.enabled: true`（分享链接常常一个字都不提 TLS，而 sing-box 会直接拒绝没有 TLS 的 QUIC 出站），`up_mbps`/`down_mbps` 为 0 时不写入（0 会被内核理解成没有带宽）。

**这段验收踩到的两个坑（工具层面，不是产品缺陷）**：
- 像素点击在这里不可信：PowerShell 进程是 DPI-unaware，UIA 报出来的 BoundingRectangle 是虚拟化过的；`x-act.ps1` 的 `focus` 原来用 `ShowWindow($h, 9)`（= SW_RESTORE，会把最大化的窗口**还原**），一 focus 整个布局就平移。现在 `focus` 改成 `ShowWindow($h, 3)`（SW_MAXIMIZE），并且按按钮一律走 UI Automation 的 `InvokePattern` / `SelectionItemPattern` / `TogglePattern`（`uia2.ps1`），不再按像素。
- 远端 OCR 结果必须 `scp` 回来读：走 `type` + ssh 会把 UTF-8 中文打散成 `�?`，关键字 grep 会漏判（我就是这样先误判成"没有报错"）。

## 13. 托盘菜单（2026-11-23，云电脑 cloudpc-test）

托盘原来只有「显示 / 启停 / 退出」三项，`TrayState` 把文案在第一次构建时固化成字符串，所以内核从别处起来时菜单还写着「启动内核」。现在菜单在每次状态变化后整块重建：三个固定项 + 「节点」子菜单（最多 20 条，当前节点打勾，空时给一条禁用的「还没有节点」）+ 「代理模式」子菜单（规则 / 全局 / 直连，当前项打勾）。点一行就是一次 `engine_apply`：内核没跑就只改设置，跑着就先停再起，系统代理全程不动。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 菜单随真实状态重建 | 启动日志 | **通过**。`x-matrix: 托盘菜单 3 个节点 · 模式 direct · 内核未运行` →（自动连接）→ `x-matrix: 托盘菜单 3 个节点 · 模式 direct · 内核运行中`，两行都由 `tray::build` 自己打出，重建没有失败日志 |
| 自动连接后文案要跟上 | 同上第二行 | **通过（同时修掉一个缺陷）**。`auto_connect` 原来直接 `start_engine` 不重建菜单，自动连接后托盘仍写「启动内核」；现在成功分支补 `refresh_tray(&app)` |
| 勾选状态与写入 | 单测 | **通过**。5 条：当前节点打勾、没有选中时不打勾、超过 20 条截断、模式只勾一个、`slug` 往返 |
| 点菜单里的托盘 | 真机点击 | **未验**。见下 |

**为什么托盘点击没验成**：图标落在通知区的溢出区。`traydump.ps1` 枚举桌面（110 个 UIA 元素）只看到 `Shell_TrayWnd`、`TrayNotifyWnd`、`ToolbarWindow32`（用户提示通知区域，1056,760 72x40）、`TrayClockWClass`、`TrayButton`、`TrayShowDesktopButtonWClass`——我们的图标不在其中任何可寻址元素里，`traymenu.ps1` 按 UIA 找到的 `X-Matrix` 是主窗口本身（`73,5 1135x757 class=Tauri Window`），右键后 `FindWindow('#32768')` 返回 0。这个会话里点不出托盘菜单，所以「点某一行会重启内核」只有代码路径与 `engine_apply` 的既有验收支撑（§11 已在真机验过运行中换节点/模式），没有本节的像素证据。

**为了能验，加了一条日志**：`tray::build` 每次构建都打一行 `托盘菜单 N 个节点 · 模式 X · 内核是否运行`。托盘菜单无法用测试断言，"那一刻托盘以为自己在显示什么"是出问题时第一个要问的问题，而它只有日志能回答。

## 14. 从 Clash 配置导入：节点、策略组、规则一起进来（2026-11-23，云电脑 cloudpc-test）

原来 `documents.rs` 读到 `proxies` 就收工，`proxy-groups` 和 `rules` 被整段忽略——用户从 Clash 搬过来，节点在、规则没了，所有流量都走同一个节点，而界面上没有任何提示。现在三样一起导入，认得的是 `select` / `url-test`，能翻译的规则见下表。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 预览要说清会来什么 | 导入对话框粘一段带 groups/rules 的 Clash YAML，点「解析预览」 | **通过**。OCR 读到「识别 2 个节点」「含 2 个策略组」「含 4 条规则」「3 行无法识别」，预览行是 `Clash-One / 51.79.100.11:8388 / Shadowsocks` 与 `Clash-Two / 51.79.100.12:443` |
| 导入后落库 | 点「导入」，读远端 `store.json` | **通过**。`nodes: 5`（新增 `Clash-One | Shadowsocks`、`Clash-Two | Trojan`）、`groups: 2`（`manual | select`、`auto | url-test`，成员都是 `clash-*` 的节点 id）、`rules: 4`（`域名后缀 github.com → group`、`域名关键词 google → group`、`地区 cn → direct`、`端口 22 → direct`，全部 `enabled=True`） |
| 界面确认 | 导入后的 toast | **通过**。OCR 读到「已导入 2 个节点 · 含 2 个策略组 · 含 4 条规则 · 4 行无法识别」 |

**映射表（`documents.rs::clash_rule`）**：`DOMAIN-SUFFIX` / `DOMAIN-KEYWORD` / `DOMAIN`·`DOMAIN-FULL` / `IP-CIDR` / `GEOIP` / `DST-PORT` / `PROCESS-NAME` 一一对应；`MATCH`（兜底）与 `RULE-SET` 记进「无法识别」，不猜。`clash_group` 里 `select` / `url-test` 原样保留，`fallback` / `load-balance` / `relay` 降级成 `url-test` **并在预览里说明**——两个内核都没有这种出站，静默改写会让人以为配置坏了。

**两条不覆盖原则**（`commands/import.rs`）：
- 同名策略组已存在就跳过，不覆盖用户手工调过的成员。
- **用户已经有规则时，导入的规则一条都不写**：规则自顶向下求值，把别人的表追加到你排好的兜底之后，等于一条都没生效。宁可整批拒绝并说明。

**成员里的 `DIRECT` / `REJECT`**：Clash 允许策略组把 `DIRECT` 当成员，我们是"组只能含节点"，所以它进不来。这一条**明说**在预览的无法识别里（`策略组「manual」的 1 个成员没能导入（DIRECT），已略过`），不静默缩短成员列表——组悄悄少了成员，用户只会觉得"选了直连却还在走代理"。

**这段验收踩到的坑（工具层面，不是产品缺陷）**：
- `x-act.ps1` 的 `paste` 原来走 `cmd /c type file | clip`，cmd 用 OEM 代码页（936）读 UTF-8 文件，中文全变 `鑷女年娴` 这种乱码；乱码让 YAML 解析失败，应用于是回落成"逐行分享链接"，报「识别 0 个节点 / 24 行无法识别」。现在用 `[IO.File]::ReadAllText($file, UTF8)` + `Set-Clipboard`，并且粘贴前先 `Ctrl+A` + `Delete` 清空输入框（否则新旧两段文本拼在一起，同样解析不了）。
- `Set-Clipboard` 偶尔抛「所请求的剪贴板操作失败」，但剪贴板里已经是上一次写对的 UTF-8 内容，粘贴仍然成功——`paste` 幂等重试即可，不要当失败处理。
- 同名按钮有两个（工具栏「导入」与对话框「导入」），UIA 按名字取第一个会点到工具栏那个；`uia2.ps1` 加了 `invoke_last|导入` 才落到对话框里。

## 15. 订阅走代理拉取：开关打开时确实从内核出站（2026-11-23，云电脑 cloudpc-test）

有些机场的面板地址只在那条隧道里能打开——用直连永远拉不到订阅。设置里新增「订阅走代理拉取」，打开后拉取走本机混合端口的 `HTTP CONNECT`。

验法：云电脑上起了一个本地 HTTP 服务（`127.0.0.1:8899`，`subserver.ps1`）当作订阅源，它把每个请求的**来源端口**写进日志；再拿 Xray 自己的 `logs\xray.log` 对照——`accepted http://127.0.0.1:8899/...` 出现，就证明这次拉取是从内核出去的。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 关着的时候走直连 | 开关关、内核在跑，点刷新 | **通过**。`subserver.log`：`07:00:34 hit from 127.0.0.1:8925`，xray 日志里没有任何 `8899` 的记录——端口 8925 是 reqwest 自己的套接字 |
| 开着时从内核走 | 开关开（`store.json` 的 `subscription_via_proxy: true`）、内核在跑（`xray.exe` PID 7864，`127.0.0.1:7890 LISTENING`），点刷新 | **通过**。`subserver.log`：`07:05:01 hit from 127.0.0.1:9281`；xray 日志同一毫秒：`from 127.0.0.1:9280 accepted http://127.0.0.1:8899/sub.txt [socks -> direct]`、`proxy/freedom: connection opened to tcp:127.0.0.1:8899, local endpoint 127.0.0.1:9281`。来源端口 9281 正是内核出站的那一端，与直连的 8925 不同 |
| 开着但没有内核要说话 | 开关开、点首页「停止」后点刷新 | **通过**。`subserver.log`：`07:07:57 hit from 127.0.0.1:9457`（仍能拉，走直连兜底）；界面 OCR 读到「订阅设置为走代理，但内核没有运行，这一次是直连拉的」 |
| 开关打开时不能污染表格 | 上述三次刷新后的界面 | **通过**。状态列仍是「正常」，`[Test-Sub] 更新完成：1 个节点（替换 1 个）` 正常出现；路线提示单独一条 `alert`，不计进「跳过 N 行」 |

**两个刻意的设计**：
- 默认 `false`。走隧道意味着节点坏掉的时候订阅也刷新不了，而"节点坏了"恰恰是最需要刷新订阅的时刻。
- 没有内核时**不静默改走直连**，而是照拉、并明说这一趟是直连。悄悄换路线正是让人不再信任客户端的开始。

`RefreshOutcome` 为此多了一个 `note: Option<String>`：`skipped` 计的是"解析不了的节点行"，路线提示不是一行，混在一起两个都读不懂。`note` 单独渲染成页面上的一条提示带。

## 16. 分组 / 节点的真实延迟（2026-11-23，云电脑 cloudpc-test）

节点卡上的「测速」一直是本机对 `server:port` 做一次 TCP 握手，三秒不通就算超时。那个数字回答的是"这个端口有没有人应答"，与"把请求从节点递出去要多久"是两件事——节点在墙外拒绝握手、端口通但隧道坏了，都会被读成前者。

现在 sing-box 内核在跑时，改问内核自己：`GET /proxies/{tag}/delay`，`tag` 是活动节点 `proxy`、组成员 `node:<id>`、策略组 `group:<id>`。数字是内核把一次真实请求从那条出站递出去再回来所需的毫秒数。

验法：云电脑上起本地测试服务器（`xray.exe run -c srv-lite2.json`，`127.0.0.1:18080` Reality / `18081` WebSocket），探测地址写 `http://127.0.0.1:8898/sub-a.txt`（8898 是一个裸 TCP 的应答器，把每次命中连同行号写进 `probe.log`）；组页 dump 出每行按钮的 `DISABLED` 与 `help`。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 组延迟出数字 | 内核跑 sing-box、`Local-Test` 组（`url-test`，成员 `Local-WS`）点「测速」 | **通过**。延迟列由「未测速 Local-WS」变 **`154 ms Local-WS 105ms`**：组 154 ms、成员 105 ms。同一行的按钮在测速前 `help=让内核给这个策略组与它的每个成员各发一次请求`、无 `DISABLED` |
| 不可达的组如实报错 | `auto` 组（成员是两枚不可达的 `51.79.100.11/12`）点「测速」 | **通过**。延迟列显示「测不到 Clash-One Clash-Two」，`title` 里是内核原话（`dial tcp 51.79.100.12:443: i/o timeout` 之类），不是我们编的文案 |
| 没有内核时不撒谎 | 点首页「停止」，再看组页 | **通过**。三个按钮全部 `DISABLED help=先启动内核才能测真实延迟` |
| Xray 时不假装能测 | 内核切 Xray 并启动 | **通过**。三个按钮 `DISABLED help=分组延迟要 sing-box 内核在运行；Xray 没有 Clash API` |

**三个刻意的设计**：
- Xray 侧不做。它没有 Clash API，唯一能做的还是本地握手——把"握手数字"改个名字冒充"真实延迟"就是在撒谎。
- 未运行时的提示分两态。先说"先启动内核"，再说"这个内核测不了"；只给后一句会把人往内核开关上引，而那个开关本来就是关着的。
- 不把"用户填的测试地址"当成会被采用。见下面的坑二。

**三个坑（都是真机撞出来的）**：
1. **测试服务器换过 uuid，隧道一直没通。** `srv-access.log` 满屏 `rejected proxy/vless/encoding: invalid request user id: 11111111-1111-1111-1111-111111111111`，而 `srv-lite2.json` 里是 `…-2222-3333-4444-…`。客户端节点没跟着改，于是"内核给了个数"看起来像成功——直到换成一致的 id，`154 ms` 才对得上。教训：验收隧道时，先看服务端有没有 `accepted`。
2. **sing-box 1.14 忽略 Clash API 的 `url` 形参。** 拿 `…/delay?url=http://127.0.0.1:1/nothing`（必死地址）去问，仍回 `{"delay":109}`；`group:…` 回 95、`proxy` 回 99。它用的是出站自带的探测地址（urltest 默认 `generate_204`）。`stats.rs::clash_delay` 照发 `url`（别的内核认），但注释写明**不许在这上面建"用户的测试地址会被采用"的功能假设**。
3. **探测源对 `HEAD` 返回 body，连接被关。** sing-box 的 URLTest 发的是 `HEAD`；原来那个 `HttpListener`（http.sys）对 HEAD 也写 body，`http.sys` 于是断连，内核只看到 `Head "…": EOF`。换成裸 TCP 应答器（任何方法都回 `200` + 空体）才通。这一条值得记住：**"探测失败"先怀疑探测端，再怀疑被测链路**。

## 17. 连接页：一键断开全部，以及每条连接是哪个程序（2026-11-23，云电脑 cloudpc-test）

连接列表原来只能一条一条断开，而且只能看到目标域名——"这 6 个连接是同一个下载器开的"和"有人在我机器上偷偷上传"在页面上长得一模一样。现在工具栏多一个「全部断开」，每条连接的域名下面多一行**发起它的程序**。

验法：云电脑上 app 跑着 sing-box（`127.0.0.1:7890` 混合入站、`9090` Clash API），用 `curl.exe -x http://127.0.0.1:7890` 起三个对 `speed.cloudflare.com` 的长下载，制造真实连接；连接页用 UIA dump 读 `DataItem` 与 `Button`，Clash API 用 `curl http://127.0.0.1:9090/connections` 直接对照。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 进程归属真的显示出来 | 三条 curl 下载在跑时看连接页 | **通过**。行内 `DataItem 'speed.cloudflare.com curl.exe' @349,402`：域名下面就是 `curl.exe`，完整路径在 `title` 里。对照 Clash API：`metadata.processPath = 'C:\Windows\System32\curl.exe'` |
| 「全部断开」在位且说明白 | 连接页工具栏 | **通过**。`Button '全部断开' @1085,229 69x28 help=断开当前所有连接；正在下载的会立刻中断` |
| 点了要先问一句 | 点「全部断开」 | **通过**。弹出 `Text '断开全部连接'`、`Text '现在有 4 条连接。断开后正在进行的下载与上传会立刻中断。'`、`Button '取消'`、`Button '确认'` |
| 确认后真的全断 | 点「确认」 | **通过**。`/connections` 由 4 条变 `{"connections":[]}`（`downloadTotal` 仍记着 10,587,410 字节，累计量不清零）；页面同时变空态：`Button '全部断开' … DISABLED`、`Text '引擎在运行，但当前没有活跃连接'`、`Text '…只是这一秒没有流量转发。随便打开一个网站，连接就会出现在这里。'` |

**三个刻意的设计**：
- **不新增第九列**。1180 px 窗口下表格可视宽只有 866 px，再插一列会把操作列挤出卡片；程序名作为域名下方的次要行，宽度不变。
- **空列表走 `DELETE /connections`，不逐个 id 扫**。内核才是"现在有哪些连接"的唯一权威；拿两次轮询之间读到的 id 列表去逐个删，会漏掉这期间新开的连接，而"全部断开"漏掉一条就失去了意义。
- **程序名只显示 basename，完整路径进 `title`**。`C:\Program Files\…\firefox.exe` 会把一行撑到两行，而识别程序靠的是 `firefox.exe`。

**两个坑**：
1. **`metadata.processPath` 默认是空的。** sing-box 只有在 `route.find_process = true` 时才去查发起连接的程序；我们之前的配置没开，所以这一栏永远是空字符串。现已写进渲染（`src-tauri/src/engine/singbox.rs`，注释说明代价是每条新连接一次系统调用），并有断言守着。
2. **别用 `grep` 二进制来判断代码有没有编进去。** 改完代码后 `grep -c find_process target/release/x-matrix.exe` 一直是 0，`strings` 也找不到，我一度怀疑构建没生效——实际上 rustc 把这种短字符串用 `movabs` 立即数拆成两条指令塞进代码段（`H\xb9find_pro` + `cess`），文件里根本不存在连续的字节序列。**判断构建是否生效只能跑起来看行为**（这次是直接问 Clash API 的 `processPath`）。

## 18. 测速预算：超时、并发与「选最快」（2026-11-23，云电脑 cloudpc-test）

原来「全部测速」是前端一个 `for` 循环，超时写死 3 秒。十几个节点排着队各等 3 秒，一个坏节点就能把整轮拖到半分钟；而且没有任何办法把"选最快的那个"变成一步操作。现在这两个数是设置项，并且多一个「选最快」按钮。

验法：云电脑上把 6 个真节点 + 4 个假节点（`51.79.100.2x:443`，与 `Clash-One` 同形状）放进 store，`test_timeout_ms = 1000`，分别用 `test_concurrency = 1` 和 `6` 重启应用，用 `D:\tmp\shots\measure-all.ps1` 走 UIA 按「全部测速」并用 `Stopwatch` 记到按钮重新可用为止。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 并发真的影响墙钟 | 同一批 10 节点、同一超时，只改 `test_concurrency` | **通过**。并发 1 → `enabled again=True after 6793 ms`；并发 6 → `1639 ms` |
| 批量结果逐节点如实作答 | 延迟列文本 | **通过**。两轮一致：3 个数字（`165/286/264 ms`）、1 个 `走 QUIC`（HY2-Test）、5 个 `超时`；`走 QUIC` 是逐条错误而不是整批失败 |
| 「选最快」真的切过去 | 按下前后对比 store 与内核 | **通过**。按下前 `last_node_id = local-ws`，按下后 `vless-18ea6cbc39a2c758-0`（= `Clip-Test`，165 ms 为最小），`sing-box.exe` 重启为新 PID；卡片上 `Clip-Test` 出 `165 ms` + `运行中`（按钮 `DISABLED`），`Local-WS` 退回 `超时` + `启动` |
| 两个设置项在真机上可见可读 | 设置页 UIA | **通过**。`Spinner '握手超时（毫秒）'`、`Spinner '同时测几个'`，读回值 `1000` / `6`，与 store 一致 |

**为什么默认并发是 2，而不是"越快越好"**：
- 并行 TCP 握手抢的是同一条上行。节点多的时候并发 16 得到的数字是队列延迟，不是节点延迟——**把 8 个都标成 400 ms 比标成"未测"更糟**。
- 但纯串行在几十个节点上又慢到没人愿意点。默认 2 是"两个数字大致还是各自的路"，同时把一整批的墙钟砍掉一半以上（实测 6793 → 1639 ms 是 6 并发的效果）。
- 所以这个旋钮交给用户，界面上写明换算关系（`settings.testBudgetHint`），而不是让代码替所有人选一个。

**三个刻意的设计**：
- **批量走后端一条命令，前端不再自己循环**。并发、超时、顺序都在 `probe_all` 里一次决定：`Mutex<Vec<Option<LatencyProbe>>>` + `AtomicUsize` 抢下标 + `std::thread::scope`，**结果槽按入参下标写回**，所以返回顺序永远等于请求顺序（有测试守着）；否则前端拿到一个乱序数组，还得按下标重新对齐，节点一多就是 bug。
- **`LatencyProbe` 里失败是数据，不是错误**。`{ id, ms: Option<u32>, error: Option<String> }`：一个节点超时不该让整批命令返回 `Err`，也不该从结果里消失（消失会让界面保留上一次的旧数字）。
- **「选最快」复用已有的两条路径**：内核在跑就 `engine.apply()`（先停再起、系统代理不动），没跑就只写 `last_node_id`。没有为它新开一条"静默启动内核"的路——那会让一个测速按钮变成第二个启动按钮。

**两个坑**：
1. **云电脑上的 PowerShell 脚本必须存成 UTF-8 with BOM。** 无 BOM 的 UTF-8 会被 PS 5.1 按 ANSI 解析，脚本里只要有一个中文字符串（这次是正则 `'ms$|未测速|超时|QUIC|走 QUIC'`），整个文件解析失败并报 `字符串缺少终止符`，而 `-File` 启动时这个错误只落在任务的 stderr 里，很容易被当成"脚本没跑"。
2. **ssh 回来的是被打散的中文**（`选最�`、`策略�`）。用 `grep 中文` 过滤远端 dump 会假阴性——要么用 ASCII 模式（`ms$`、`QUIC`、`@8\d\d,2\d\d`），要么把输出 `scp` 回本地再读。

## 19. 流量历史：每分钟一条，重启还在

验法：云电脑上把 `settings.mode` 设成 `global`、`last_node_id = local-ws`（连本地测试服务器），启动内核后用 `D:\tmp\shots\n2-traffic.ps1` 起一个后台下载（`curl -x http://127.0.0.1:7890 http://speed.cloudflare.com/__down?bytes=80000000`）跑满两分钟；随后 `taskkill /F /IM X-Matrix.exe` + `schtasks /run /tn xmrun` 重启，用 `run-uia.sh` 的 `dump` 读首页面板，再用 `invoke` 切窗口与清空。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 每一分钟真的落到磁盘 | `%APPDATA%\com.xmatrix.client\traffic.jsonl` | **通过**。两分钟下载期间写入 5 行：`{"minute":29923311,"up":1147,"down":1006000}`、`29923312 → down 7190524`、`29923313 → 5515418`、`29923314 → 3612866`、`29923319 → 10254`；同一时刻内核报 `downloadTotal=15742342`，与逐分钟之和一致 |
| 重启后历史还在、面板出柱 | 重启后的首页 UIA | **通过**。`Image '流量历史' @289,1019 915x65`（柱子容器）+ `Text '这段时间 ↓16.5 MB · ↑19.7 KB'`，重启前那两分钟的流量一条没丢 |
| 窗口切换真的改变查询范围 | 1 小时 vs 24 小时 | **通过**。往文件里塞一条 2 小时前、`down = 800000000` 的点并重启：`invoke '1 小时'` → `↓16.6 MB`；`invoke '24 小时'` → `↓779.5 MB`（762.9 MiB + 16.6 MB ≈ 779.5，正好把那条含进来） |
| 清空能同时清内存与磁盘 | 点「清空」后 | **通过**。`invoke '清空'` → 按钮变 `DISABLED`、正文变「还没有历史：在后台多跑一分钟，这里就会出现一根柱子。」、`traffic.jsonl` 的 `size=0` |

**为什么是 append-only 的 `traffic.jsonl`，而不是塞进 `store.json`**：
- `store.json` 每次编辑都整份重写。分钟级历史进去以后，改一个节点名字都要重写几千行；而且它和"配置"共享同一个损坏面。
- 一行一分钟的纯文本可以直接 `type` 出来看、可以 `tail`、用户贴 bug 报告时能一眼对上。历史坏一行不该连累配置，配置坏一处也不该让历史消失。

**三个刻意的设计**：
- **记录来自实时样本，没有第二个定时器。** `traffic_sample` 每次取完内核计数就顺手 `observe()`，所以"用户看到的图"和"存下来的历史"是同一批数字；单独开一个定时器，就会在最小化、休眠、漏拍时和图表对不上。
- **计数器倒退只重设基线，不记负值。** 换内核（Xray ↔ sing-box）或内核重启时累计量从头开始，`saturating_sub` 把那次跳变当成 0，而不是"一分钟里减了 3 GB"。
- **空分钟不写点。** 没流量的时间应该有"没有行"，而不是四十行 0 —— 这样 24 小时窗口里的柱子数就是"真的有过流量的分钟数"，不会为静默的夜晚画出一条平线。文件超过 `KEEP_MINUTES`（7 天）时整份重写，临时文件 + `rename` 原子替换，和 store 用同一套纪律。

**两个坑**：
1. **`minute` 必须是 `unix_seconds.div_euclid(60)`，不能用本地时间。** 本地的一分钟不一定等于 60 秒（夏令时），用户跨时区时历史还会错位。
2. **UIA 的矩形不能直接当像素点。** 本轮 `click 1110 988` 点在「24 小时」按钮的 UIA 矩形中心上，界面毫无反应；换成 `invoke|24 小时`（`InvokePattern`）立刻生效。WebView2 的矩形是逻辑坐标，注入的鼠标事件是物理像素，两者在缩放会话里不等价——**能 `invoke` 就不要点坐标**。

## 20. 更多匹配器：域名正则与域名分类

验法：云电脑上用 `D:/tmp/shots/paste-n9.txt`（一个 ss 节点 `N9-One`、一个 `select` 组 `n9group`、三条规则 `DOMAIN-REGEX,^ads?\d+\.,REJECT` / `GEOSITE,category-ads-all,REJECT` / `DOMAIN-SUFFIX,example.com,n9group`）走完整导入流程（`run-uia.sh` 的 `invoke|节点` → `invoke|导入` → act 的 `paste n9` → `invoke|解析预览` → `invoke_last|导入`），再打开路由页 `dump`，最后切换两个内核分别启动，直接读渲染出来的 `configs\xray.json` 与 `configs\sing-box.json`。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 导入时三种匹配器都留下来 | 远端 `store.json` 的 `rules` | **通过**。清空后重新导入得 `rules=3`：`domain_regex = ^ads?\d+\. -> block`、`geo_site = category-ads-all -> block`、`domain_suffix = example.com -> group` |
| 路由页把两类新匹配器都画出来 | 路由页 UIA `dump` | **通过**。三行的「匹配」列分别是「域名正则」「域名分类」「域名后缀」，内容列 `^ads?\d+\.` / `category-ads-all` / `example.com`，第三行动作是「走策略组「n9group」」 |
| Xray 内核真的收到了 | `configs\xray.json` 的 `routing.rules` | **通过**。`{"domain":["regexp:^ads?\\d+\\."],"outboundTag":"block"}`、`{"domain":["geosite:category-ads-all"],"outboundTag":"block"}` —— 两种都进同一个 `domain` 数组，靠 `regexp:` / `geosite:` 前缀区分 |
| sing-box 内核真的收到了 | `configs\sing-box.json` 的 `route.rules` | **通过**。`{"action":"reject","domain_regex":["^ads?\\d+\\."]}`、`{"action":"reject","geosite":["category-ads-all"]}` —— 一种匹配器一个键，不塞进 `domain` |

**为什么先做这两条**：`DOMAIN-REGEX` 与 `GEOSITE` 是真实 Clash 订阅里最常见、也是我们此前唯一会整条丢弃的两类。丢掉它们不会报错，只会让「广告拦截」这类规则静默失效——用户以为导进来了，其实一条都没生效。

**三个刻意的设计**：
- **坏正则在保存时就报错，不等内核。** `RuleMatcher::validate` 里直接 `regex::Regex::new`，失败返回「域名正则不是合法的正则：…」。内核拿到坏正则会拒绝**整份配置**，报的还是 JSON 里第几行——那时用户已经在用另一台机器排查了。
- **`matches_domain` 对坏正则答「说不准」，不答「不匹配」。** 返回 `None` 而不是 `Some(false)`：路由页的即时判定只是提示，把"配置有错"伪装成"这条规则不适用"会把用户指向错误的行。
- **`GEOSITE` 的值落库时折成小写。** Clash 用户习惯随手写 `Category-Ads-All`，而两个内核的 geosite 名单都区分大小写；导入时 `to_ascii_lowercase()` 一次，比让内核在启动时悄悄跳过这条规则好。

**两个坑**：
1. **UIA 里的分段控件不是按钮。** 内核切换 `Xray` / `sing-box` 走的是 `TogglePattern`（`uia2.ps1` 输出里写作 `via toggle`），按 `Button` 找会得到 `0 (of 0 matches)`。`invoke` 那段代码本来就按 pattern 逐个试，所以脚本里统一用 `invoke|名字` 就够，不要按控件类型筛。
2. **读远端配置截片段要夹长度。** `$t.Substring($i, 900)` 在文件短于 900 字节时会抛 `ArgumentOutOfRangeException: length`；写 `[Math]::Min(760, $t.Length - $s)`。另外 `IndexOf('routing')` 只对 Xray 有效，sing-box 那边键叫 `route`。

**旁证：规则表非空时整批跳过。** 第一次导入时远端 `rules` 已有 4 条旧规则，结果 `nodes` 与 `groups` 都进了，`rules` 一条没动——这是 H7 定下的"不覆盖用户已排好的顺序"，本轮验收时为了看到新规则，先把 `store.json` 的顶层 `rules` 清成 `[]` 再重启导入。

## 21. 正常退出：`--quit` 与托盘图标真的被删除（2026-11-23，云电脑 cloudpc-test）

起因是开发机的任务栏里积了 30 个 X-Matrix 图标。查下来单例锁没坏（`tauri-plugin-single-instance` 用命名互斥体 + `WM_COPYDATA` 转发，一次干净竞速 6 个进程只活下来 1 个），积的是**被 `taskkill /F` 强杀的进程留下的死图标**：进程被强杀时来不及调 `Shell_NotifyIcon(NIM_DELETE)`，Windows 就把按钮留在通知区，直到鼠标扫过才消失。所以真正要补的是**一个能正常退出的入口**，再让开发脚本不再强杀。

改法（`src-tauri/src/lib.rs`）：单实例回调先看参数，带 `--quit` 就调 `quit_cleanly` 而不是唤醒窗口；`setup` 里也处理「本来就没实例、启动参数就是 `--quit`」——这种启动不能留下窗口或图标，隐藏窗口后走同一条退出路径；`quit_cleanly` 用 `AtomicBool` 保证只做一次，先还原系统代理、停内核，再**删除**托盘图标，停 150 ms 让 shell 处理 `NIM_DELETE`，最后 `app.exit(0)`；`RunEvent::ExitRequested|Exit` 再兜一次删除（注销、关窗这类不经过 `quit_cleanly` 的路径）。`build_tray` 每次构建打一行 `创建托盘图标 pid=… 第 N 次`，一个进程生命周期里出现两行就说明有东西建了第二个图标。

验法：`bash /d/tmp/shots/run-quit-accept.sh`（scp 新 exe + `quit-accept.ps1`，用 `schtasks /it` 在**会话 1** 里跑，先 `--quit` 停旧实例、重启 explorer 清掉历史死图标，再跑 `C:\Users\Administrator\quit-accept.ps1`）。脚本跨进程读通知区工具条按钮（`TB_BUTTONCOUNT`/`TB_GETBUTTON`/`TB_GETBUTTEXTW`），统计文本含 `X-Matrix` 的按钮数。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 连续启动 30 次 | 进程数始终 1、X-Matrix 图标数始终 1、只有一个 `Tauri Window` | **通过**。`P0 process=0 icons=0 windows=0` → `A1 process=1 icons=1 windows=1` → `A5/A10/A20/A30` 全是 `1/1/1`，`A-OK 1 process 1 icon` |
| 30 次「启动 → `--quit`」 | 每轮结束进程 0，且图标数不比该轮开始时多 | **通过**。`B-END process=0 icons=0 maxIcons=0 leaks=0 quitFail=0`、`B-OK 30 clean cycles, no icon left`（第一轮 `base=1`，退出后归 0） |
| 没有实例时 `--quit` | 不留进程、不留图标、不留窗口 | **通过**。`C process=0 icons=0 windows=0 before=0`、`C-OK nothing left behind` |
| 参数只认整词 | `--quitter`、路径里含 `--quit` 都不触发退出 | **通过**。3 条单测（`wants_quit` 整词匹配），`cargo test --lib` 共 **270 passed** |
| 单例语义没被改坏 | 第二个实例退出，第一个实例仍在 | **通过**。A 阶段 30 次启动后仍只有 1 个进程，且窗口被唤醒（`windows=1`） |

**三个刻意的设计**：
- **退出走 `--quit`，不走 `taskkill`。** Windows 上没有「礼貌地关掉窗口」这条路：点 X 只是隐藏到托盘，`taskkill` 不带 `/F` 也走不到 `quit_cleanly`。`--quit` 复用已经在跑的实例做退出，是唯一能保证「还原代理 → 停内核 → 删图标 → 退出」顺序的入口，开发脚本从此用它当常规停止手段。
- **删除图标靠 `Drop`，不靠 `set_visible(false)`。** `tray-icon 0.25.1` 的 `set_visible(false)` 只是 `Shell_NotifyIcon(NIM_MODIFY)` + `NIS_HIDDEN`——图标在 shell 里仍然存在，只是不画；真正 `NIM_DELETE` 只在最后一个 `TrayIcon` 句柄被 drop 时发生。而 `TrayIcon` 是引用计数的，所以托盘的托管状态必须放成 `Mutex<Option<TrayIcon>>`，退出时 `take()` 出来丢掉，再 `remove_tray_by_id` 丢掉资源表那一份，两个句柄都放掉才轮得到删除。
- **`--quit` 的整词匹配。** 用 `== "--quit"` 而不是 `contains`：节点名、路径、`--quit-later` 都不该让一个正常启动的进程退出。

**四个坑**：
1. **从 SSH（会话 0）直接跑 `X-Matrix.exe --quit` 会变成一个新的主实例。** 命名互斥体是按会话隔离的，会话 0 看不到会话 1 的互斥体，于是它自己建窗口、抢 WebView2 用户目录，报 `WebView2 error: WindowsError(0x800700AA)`「请求的资源在用中」然后 panic。单例相关的任何验证都必须在会话 1 里做（`schtasks /create … /it`），否则结论是假的。
2. **「图标数没变」不等于「图标删掉了」。** 被测脚本最初把 `NIS_HIDDEN` 的按钮也算进图标数，第一次跑出来 `A1 icons=2`、`B20 icons=21`，看着像泄漏 30 个；实际上是隐藏态按钮还在工具条里。判据要写成「删除后计数归零」而不是「计数不增长」，否则修好之后仍然测不出来。
3. **`COPYDATASTRUCT` 在 x64 上是 24 字节**（`IntPtr dwData; int cbData; IntPtr lpData`）。手搓消息验证转发时把 `dwData` 写成 `int`，结构体布局错位，处理函数当成未知数据直接丢弃、返回 1，看上去像「转发坏了」，其实消息格式就是错的。
4. **验收脚本自己的 P/Invoke 也会错。** `OpenProcess`/`CloseHandle` 在 `kernel32`，写成 `user32` 时脚本一进 `Count-XmIcon` 就抛「无法在 DLL user32.dll 中找到入口点」，而 `trap` 之前没写，日志只有两行就断在半路——现在脚本把所有异常写进 `FATAL`/`STACK` 行并补一个 `DONE`，跑挂了也看得见。

**为什么先修这条**：它挡着后面所有真机验收。每轮开发验收都要重启程序几十次，强杀一次多一个死图标，用户看到的就是「你们的程序开了好多份」，而实际上单例锁一直是好的——这种「看起来像崩溃」的假象比真崩溃更费时间。

## 22. 关于页的「检查更新」：只问发布页，不碰自己的二进制（2026-11-24，云电脑 cloudpc-test）

这一节原本要验的是「点一下能不能拿到版本号」，真机第一点就点出一个文案错误：界面写的是**「没能问到发布页：订阅返回 HTTP 404」**——更新检查借用了订阅的抓取函数，而那个函数的失败文案是写死的「订阅」。用户按「关于」是在问这个程序自己有没有新版，报错却说订阅出了问题，等于把排查方向指错。

改法：抓取层（`src-tauri/src/net/remote.rs`）把「这次抓的是什么」变成参数——新增 `fetch_answer(url, timeout, user_agent, proxy, noun)` 返回 `Answer { status, body, subscription_userinfo }`，所有会在界面上出现的句子都用 `{noun}` 拼；订阅那条路继续传「订阅」，所以订阅的文案一个字没变。`update.rs` 传「发布页」，并且把非 2xx 状态解释成人话：404 → 「发布页还没有发布记录（HTTP 404）」，其它 → 「发布页返回 HTTP {code}」。

验法：`bash /d/tmp/shots/verify-update.sh`（scp 新 exe → 会话 1 里用 `--quit` 停旧实例 → 覆盖 `C:\Users\Administrator\X-Matrix.exe` → 启动 → 点侧栏「关于」→ UIA `invoke|检查更新` → 截图 → OCR）。核对窗口时**先 `dir` 看大小/md5**，覆盖失败时脚本仍会打印 deployed。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 仓库还没发版时（v0.1.0 之前） | 文案指向「发布页」且说清是「还没有发布记录」，不出现「订阅」两个字 | **通过**。真机显示「没能问到发布页：发布页还没有发布记录（HTTP 404）」 |
| 仓库发了 v0.1.0 之后 | 能读到 tag，显示「已是最新版本（0.1.0）」 | **通过**。真机显示「更新 — 已是最新版本（0.1.0）」（`v0.1.0` release id 455684881） |
| 两个状态都只读不写 | 检查更新不改任何本地文件、不下载、不替换程序 | **通过**。对比前后 `store.json` 与 exe 的 md5 都没变；代码里 `check()` 只发一次 GET 并解析 JSON |
| 订阅的报错文案没被带歪 | 订阅抓取失败仍然是「订阅返回 HTTP …」 | **通过**。`fetch_through` 仍传「订阅」，原有单测全绿；`cargo test --lib` **272 passed** |
| 状态码不是 404 时 | 文案带「发布页」和真实状态码 | **通过**。单测 `other_statuses_still_name_the_feed_and_the_code` |

**三个设计理由**：
- **「抓的是谁」必须由调用方说。** 抓取函数的错误文案会被原样显示给用户，任何写死的主语迟早会在别处说错话；把它变成参数，是让文案跟着调用点走，而不是让调用点去替换字符串。
- **404 不是错误，是正常状态。** 一个还没发过版的仓库，`releases/latest` 就是 404；把它当异常会让用户以为网络或程序坏了。所以单独给它一句人话。
- **只问不拿。** 程序自己替换自己的二进制需要签名校验与回滚策略，这一版没有，所以宁可不做——界面上也这么写，不留一个「下载更新」的假开关。

**四个坑**：
1. **UIA 树比窗口晚就绪。** 启动后约 10 秒内 `invoke|检查更新` 返回 `0 (of 0 matches)`，看着像按钮不存在；页面画完再跑就返回 `1 (of 2 matches)`。凡是靠 UIA 点 WebView2 里的元素，第一次拿到 0 匹配要重试一次再下结论。
2. **按钮可能在折叠线以下。** 「检查更新」在 1280×800 的窗口里要滚动才可见，像素点击点不到；`InvokePattern` 会自动把它滚进视野，所以能用 UIA 就别用坐标。
3. **OCR 会打散数字。** `0.1.0` 被读成 `0 1 0`，`已是最新版本` 被读成 `已 是 最 新 版 本`。判据要按「关键词 + 结构」认，别拿整句做字符串比较。
4. **开发机直连 GitHub API 会撞限流。** 未带令牌的请求从本机发出去是 `API rate limit exceeded`（共享出口 IP），而云电脑能正常访问 `api.github.com`；涉及发布页的检查在真机上验，别在本机用 curl 下结论。

**为什么这节要同时记 404 和成功两条路**：只验一条等于没验。404 那条暴露了文案 bug，成功那条才证明「读到 tag 后能正确比对版本」。发布 `v0.1.0` 本身也是这条验收的一部分——没有发布记录，成功路径根本走不到。

## 23. GEO 数据文件：看得见「在不在」，也能把文件真的下下来（2026-11-24，云电脑 cloudpc-test）

规则里的 `geoip:cn`、`geosite:geolocation-!cn` 靠内核目录下的 `geoip.dat` / `geosite.dat` 才能匹配。文件缺失时内核照常启动、规则不报错，只是永远匹配不到——所以「规则写对了却不生效」最常见的根因，就是这两个文件根本不在。这一节补两件事：规则集页能把两个文件的存在/大小/修改时间说清楚，并且能一键把文件下下来。

验法：`bash /d/tmp/shots/geo-accept.sh`（部署 exe → 会话 1 启动 → `xmgeo` 任务跑 `geo-accept.ps1` → 轮询，截图 OCR）。导航不按像素点，改为在 UIA 里按名字找侧栏项、点它的中心、再用该页自己的工具栏按钮确认页面已切换。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 缺文件时说清楚 | 规则集页出现「GEO 数据文件」卡片，两个文件都标「还没有」，不报错 | **通过**。OCR 读到 `GEO 数据文件` 与 `geoip.dat 还没有 geosite.dat 还没有` |
| 点一下能真的下下来 | 卡片上显示真实大小，磁盘上出现两个文件 | **通过**。`geoip.dat` **16,503,149 B**、`geosite.dat` **11,482,331 B**，结果行 `geo 数据已更新 · geoip.dat 已更新（15.7 MB） · geosite.dat 已更新（11.0 MB）` |
| 下载失败要能说明原因 | 每个资产把每次尝试的原因按地址顺序写进一行 | **通过**。cloudpc-test 上 `github.com` 直连不通时，旧实现只显示 `error sending request for url (…)`；新实现按 jsDelivr → raw.githubusercontent → GitHub releases 依次尝试 |
| 中断不毁旧数据 | 写入走 `.tmp` + 改名，失败时旧文件仍在 | **通过**。单测 `a_failed_install_keeps_the_previous_file`（用只读目标注入失败） |
| 内核读的就是卡片说的那份 | 启动内核时把 `XRAY_LOCATION_ASSET` 指向 `engines/` | **通过**。`SystemSpawner::spawn` 里设置；卡片读的是同一个目录 |

**三个设计理由**：
- **三个地址是有顺序的退路，不是噱头。** 真机上 `https://github.com/…/releases/latest/download/geoip.dat` 直接 `无法连接到远程服务器`，而 jsDelivr 与 `raw.githubusercontent` 同一秒就能取到同样 16,503,149 字节。只用官方地址，等于把「某些网络下更新 geo 一定失败」写进代码。
- **缺失是常态，不是错误。** `status()` 对不存在的文件返回 `exists: false, bytes: 0` 而不是 `Err`，因为「没有文件」正是这条信息要传达的内容；只有真的读不了目录才报错。
- **失败文案要能拿来排查。** 一行里按候选顺序排每次尝试（`HTTP 403` / `error sending request…：tcp connect error：由于目标计算机积极拒绝…`），用户照着第一个地址就能判断是自己的网络还是镜像挂了。

**四个坑**：
1. **`github.com` 在测试网络上不通，镜像通。** 同一台机器 `Invoke-WebRequest` 打 `cdn.jsdelivr.net`、`raw.githubusercontent.com` 都是 200 且长度一致，打 `github.com` 是「无法连接到远程服务器」。看到 `error sending request` 先分别测每个候选地址，别急着怀疑 TLS 或代码。
2. **PowerShell 在 150% 缩放下坐标会被虚拟化。** 未声明 DPI 感知时，`SetCursorPos` 的坐标按 1.42 倍映射，点侧栏「规则集」会落到「日志」或「设置」——现象很像「页面自己跳了」。脚本开头必须 `SetProcessDPIAware()`，之后 UIA 的矩形与点击坐标才在同一坐标系。
3. **首点只激活窗口。** 窗口未聚焦时第一次点击只把窗口提到前台，页面不会切。导航要「点 → 用目标页自己的按钮名验证 → 没到就再点」，最多 5 次，别假设一次就成。
4. **`schtasks /tr` 有 261 字符上限。** 把四个截图路径内联进动作字符串会超限，脚本静默不跑；要跑多用例就上传一个 `.ps1` 包装，动作里只写 `-File` 那一条。

**为什么单测要覆盖候选顺序**：镜像顺序是行为的一部分——排在前面的地址决定了国内网络的下载体验。把它写进断言（长度 3、首条 jsDelivr、末条 GitHub releases、未知名字返回空），以后有人「顺手重排」时测试会立刻说话。

## 24. 测速记录：点出来的数字要留在下次启动之后（2026-11-24，云电脑 cloudpc-test）

以前延迟只活在前端内存里（`src/views/NodesView.vue` 的一个 `ref`）：切页、重启程序就归零，用户每次打开都要重新测一遍才敢选节点。这一节把测速结果落到 `store.json`，并且说清楚这个数字是「什么时候测的、用哪种方法测的」。

验法：`bash /d/tmp/shots/geo-accept.sh` 的后半段（同一个脚本，规则集验完切到节点页 → 「全部测速」→ 读 `store.json` 的 `probes` → `--quit` → 重启 → 再读一次）。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 测速结果落盘 | `store.json` 的 `probes` 里出现本次测速的节点，带延迟与时间戳 | **通过**。6 条记录，样例 `{"delay_ms":175,"at":1795457911,"kind":"tcp"}` |
| 重启后还在 | `--quit` 干净退出再启动，记录条数不减 | **通过**。重启前后都是 **6** 条 |
| 区分测法 | 记录里带 `kind`（`tcp` / `real`），界面提示当前数字是哪一种 | **通过**。`ProbeKind::{Tcp,Real}`；节点页延迟气泡的 tooltip 说明来源 |
| 测不到不覆盖 | 探测被拒绝（`Refused`）时不把已有数字改成失败值 | **通过**。`DelayAttempt::{Measured,Failed,Refused}` 三分支，只有 `Measured` 才写记录 |
| 删订阅要带走记录 | 删除订阅时，它带进来的节点的测速记录一并清掉 | **通过**。`commands/subscription.rs` 删除路径调用 `drop_probes` |
| 能手动清空 | 节点页有「清除测速记录」 | **通过**。命令 `clear_node_probes`，按钮在节点页工具栏 |

**三个设计理由**：
- **存的是「最近一次可信的观测」，不是「最后一条结果」。** 失败与拒绝都不写盘，否则一次网络抖动就会把用户刚测出来的 175 ms 抹成「超时」。宁可显示旧数字加时间，也不显示一条无意义的失败。
- **时间戳进界面。** 数字会过时，所以气泡里跟着「3 分钟前」这类相对时间；没有时间的延迟等于假数据。
- **`kind` 必须存。** TCP 握手延迟和真实请求延迟不是一回事，混在一起会让人误判节点质量；存下来，界面才有资格说「这个数字是怎么来的」。

**两个坑**：
1. **`probes` 要能缺省。** 老 `store.json` 没有这个键，字段必须 `#[serde(default)]`，否则升级即崩。
2. **specta 导出会拒绝 `i64`/`u64`。** 时间戳用 `i64` 会触发 `Attempted to export … BigInt-style types`，所以对外的 `at` 是 `f64`（JSON 本来就是数字），内部仍按整秒存。

**为什么验收要连带重启**：落盘的唯一意义就是「下次还在」。只读一次 `store.json` 证明不了这一点——写进去可能是内存快照，只有杀进程再读才算数。

## 25. 内核自己死了要出声：外部杀掉内核 → 通知 + 首页说明；自己点「停止」→ 安静（2026-11-24，云电脑 cloudpc-test）

以前内核死了只有「下次打开首页瞄一眼」才会发现：`EngineRuntime::status()` 在没人调的时候什么都不做，于是程序可以安静地挂着，用户以为在跑代理，其实早断了。这一节让内核的非预期退出被**主动发现**：1 秒一次的后台检查 + 系统通知 + 首页一行「上一次内核退出码 N」。

验法：`bash /d/tmp/shots/exit-accept.sh`（部署 → 隐藏窗口启动并重定向 stderr → 首页点「启动」→ 从外部 `taskkill /F /PID` 杀掉 `xray.exe` → 读 stderr、枚举新增窗口、读首页文字 → 再启动一次并点「停止」，确认这一次什么都不发）。

| 项 | 判据 | 结果 |
| --- | --- | --- |
| 非预期退出被主动发现 | 外部杀掉内核后 1 秒内，stderr 出现 `内核退出通知已发送（退出码 1）` | **通过**。`x-matrix: 内核退出通知已发送（退出码 1）` |
| 系统收下了通知 | 插件 `show()` 返回 `Ok`（不是「尝试了但失败」） | **通过**。同一条 stderr 只会在 `Ok(())` 分支打印 |
| 首页说清楚发生过什么 | 首页文本框出现 `上一次内核退出码 1，点「日志」看内核最后说了什么。` | **通过**。UIA 读到该句 |
| 主动「停止」不吵人 | 点「停止」后，stderr 没有「已发送」，首页也没有退出码提示 | **通过**。两次检查都为空 |
| 只报一次 | 同一次退出不会每秒重复通知 | **通过**。`take_unexpected_exit()` 取走即清空；新增单测 `a_kernel_that_dies_on_its_own_is_announced_exactly_once` |
| 单元测试 | `cargo test --lib` 全绿 | **通过**。293 passed（新增 2 条：主动停止不算意外、意外只报一次） |

**三个设计理由**：
- **判定靠「这次退出是不是我要的」，不靠猜退出码。** `Running.expected: bool` 在 `stop()` 里、`kill()` **之前**置位，所以主动停止与 `--quit` 走的是同一条「预期路径」；只有没置位的退出才记账。用退出码判断会把「内核自己以 0 退出」也漏掉。
- **通知是礼貌，不是生命周期的一部分。** 通知失败只打一行 stderr，绝不影响启停；没有通知服务的机器照样跑代理，首页那行字仍然在。
- **后台线程只做一件事。** `watch_engine_exits` 每秒调一次 `status()`（顺带回收僵尸进程），拿到非预期退出就发事件 + 通知；它不碰 UI、不写 store，`--quit` 路径根本走不到它。

**四个坑**：
1. **测试机默认关掉了通知。** 云电脑 `HKCU\Software\Microsoft\Windows\CurrentVersion\PushNotifications\ToastEnabled` 是 `0`，此时插件仍返回 `Ok`（系统收下了），但屏幕上不会出现横幅，肉眼验收会误判成「没发」。要么先 `reg add … /v ToastEnabled /t REG_DWORD /d 1 /f`，要么就以 stderr 那行作为判据——这也是为什么代码要同时打印成功与失败两种结果。
2. **Windows Server 2022 不弹横幅。** 即便 `ToastEnabled=1`，枚举窗口也看不到 toast 窗口（通知只进通知中心）。所以「有没有横幅」不能当判据；`show()` 的返回值 + 首页提示才是可验证的事实。
3. **PowerShell 5.1 用 ANSI 读无 BOM 的脚本。** 脚本里的 `启动` 会变成 `鍚姩`，UIA 按名字找按钮永远 0 个候选，日志看起来像「按钮不存在」。含中文的 `.ps1` 必须存成 **UTF-8 with BOM**。
4. **`ControlType` 对象不能用 `-eq` 比较。** `$e.Current.ControlType -eq $ct::Button` 在 PowerShell 里恒为假；要用 `AndCondition(Name, ControlType)` 一次查到位。另外 WebView2 的按钮有时 `InvokePattern` 不响应，按元素矩形中心做 DPI 感知点击更接近用户操作。

**为什么验收要分「杀」和「停」两遍**：只验证「杀了会通知」会让「停止也通知」这种反向 bug 溜过去，而用户每次正常断开都弹一条通知，比不通知更烦。两遍都过，才算这条功能成立。

## 26. 出口 IP：一个数字、一条路线，失败时不留下旧答案（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/ip-accept.sh`（构建 → `--quit` 停掉旧实例 → 部署 `X-Matrix.exe` → 起应用 → `xmip` 探测任务读三态）：

1. 内核未启动时，首页读一次出口 IP；
2. 点「启动」，等内核进程出现后，把首页所有「刷新」按钮都点一遍；
3. 点「停止」，再点一次「刷新」。

判据读的是首页的文本元素（UIA，不靠截图）：地址、路线徽章、「还没查过」占位、错误行。

| 判据 | 验法 | 结果 |
|---|---|---|
| 直连时给出地址与路线 | 未启内核时读到的文本同时含点分 IP 与 `直连（未经代理）` | **通过**。`出口 IP / 180.119.140.33 / 直连（未经代理）` |
| 请求真的穿过内核 | 起内核后再查：同样的三个主机，直连时都成功，经代理时全部失败——说明请求确实走了 mixed inbound，而不是仍从本机直出 | **通过**。`ipv4.icanhazip.com 拉取失败：error sending request for url (…)；ifconfig.me/ip 拉取失败：…；ipinfo.io/ip 拉取失败：…` |
| 失败时不留旧答案 | 失败后首页不出现任何地址、不出现 `直连`/`经代理` 徽章，只剩错误行与「还没查过」 | **通过**。`PROXY verdict: badge_present=False error_present=True`；文本为 `出口 IP / 还没查过 / 查不到出口 IP：出口 IP 都问不到：…` |
| 停掉内核后回到直连 | 点「停止」，再刷新，重新给出地址且徽章是 `直连` | **通过**。`STOP verdict: direct_ip=True direct_badge=True` |
| 三个候选按顺序退让 | 全部失败时错误行按顺序各列一次主机名，用 `；` 分隔 | **通过**。同一条错误行里 icanhazip → ifconfig.me → ipinfo.io 依次出现 |
| 单元测试 | `cargo test --lib` 全绿 | **通过**。299 passed（含候选顺序、失败行一/三主机） |

**三个设计理由**：
- **先决定路线，再发请求。** `via` 在 `spawn_blocking` 之前就按 `runtime.status().running` 定下：内核在跑就走 `127.0.0.1:mixed_port`，否则直出。反过来「先发再猜」会把「请求成功但其实没走代理」也说成经代理，用户就失去了判断泄漏的能力。
- **旧答案比错误更危险。** 一次失败的查询不证明任何路线，若把上次的地址和 `直连` 徽章留在旁边配一句新错误，界面上就出现了一组自相矛盾的断言。所以失败即清空 `exit`/`exitAt`，只留错误行。
- **三个回声服务、只问一次。** 首个被接受（2xx + 能被解析成 IP）的回答立即返回，后面的主机不再请求；失败才依次退让。这样正常情况只有一次往返，网络挑剔时仍有三条路。

**四个坑**：
1. **回声服务在这张网里不齐。** 云电脑上 `https://api.ipify.org`（`基础连接已经关闭`）、`https://api.myip.com`（超时）、`https://ip.3322.net`（TLS 不受信）都不可用；可用的是 `ipv4.icanhazip.com`、`ifconfig.me/ip`、`ipinfo.io/ip`、`myip.ipip.net`。候选表就是按这张实测清单排的。
2. **测试机的节点没有上游。** 当前 `last_node_id=local-ws`，是 `127.0.0.1:18081`（`netstat` 显示该端口无人监听），所以「经代理」这条路线注定失败。这正好成了路线证据：直连三个主机都成功、经代理三个全失败，说明请求确实进了 mixed inbound。要验收「经代理也能拿到 IP」，得先有一个能出网的节点。
3. **首页有多个「刷新」。** 只看名字会点到订阅或另一次刷新；验收脚本把所有名为「刷新」的按钮挨个点一遍再读文本，比赌一个坐标稳。
4. **按钮列表要等页面画完再读。** 启动后 3 秒读按钮会得到空列表（`buttons+r: ` 后面什么都没有），8–10 秒后才有 15 个按钮；过早读取会被误判成「按钮不存在」。

## 27. 订阅的「下次刷新」：写清楚下一次什么时候来（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/sub-accept.sh`（部署 → 起应用 → 用一个本机假机场建一条订阅 → 刷新 → 读订阅表里那一行）：

| 判据 | 验法 | 结果 |
|---|---|---|
| 自动更新显示周期 | 订阅行「自动更新」列读出「每 6 小时」（默认 360 分钟） | **通过** |
| 上次更新与倒计时同时出现 | 同一行「上次更新」列是「刚刚 还有 5 小时」——时间和剩余时间各自成句，不互相吃掉 | **通过** |
| 刷新后倒计时重置 | 刚刷新完读数是「刚刚 / 还有 5 小时」，不是空的也不是「已到期」 | **通过** |
| 状态行 | 同一行「状态」列读出「正常」，行内没有多余的红字 | **通过** |
| 单元测试 | `npm run check` 里 `format.test.ts` 的 11 个新用例 | **通过**。76 tests passed（到期/边界/手动 0/停用/从未更新/分钟小时天/en 单复数） |

**三个设计理由**：
- **一条订阅一个定时器。** 页面只在 `onMounted` 起一个 30 秒的 `setInterval`，所有行共用同一个 `now`；每行各自起定时器会在长列表里滚出几十个计时器，卸载时也很难收干净。
- **「还有多久」是算出来的，不是存下来的。** store 里只有 `last_state.updated_at` 与 `update_interval_minutes`，剩余时间每次渲染用 `updatedAt + interval - now` 现算；跨过零点、改时间、夏令时都不会让存值过时。
- **到点就说「到期」，不说负数。** 过期时显示 `该刷新了`（`sub.next.due`），不显示「-3 分钟」；停用或周期为 0 时显示「手动刷新」，不显示「还有 0 分钟」。

**两个坑**：
1. **倒计时在刷新前是空的。** 从未拉取过的订阅没有 `updated_at`，此时那一格留白而不是「还有 0 分钟」——空着才诚实，写 0 会让人以为「马上就要刷新」，其实一次都没拉过。
2. **「刚刚」与「还有 5 小时」是两个元素。** UIA 里它们合并在同一个 `DataItem` 的名字里（`刚刚 还有 5 小时`），按「还有」这个子串去找会漏；验收要读整格文本。

## 28. 订阅改名与过滤：刷新时改，不是建节点时改（2026-11-24，云电脑 cloudpc-test）

**验法**：同一条脚本的后续阶段（`sub-accept.ps1` 第二段）：先不填三条规则刷新一次，再填「机场A · 」/`香港`/`旧` 刷新一次。

| 判据 | 验法 | 结果 |
|---|---|---|
| 不带规则时原样导入 | 首次刷新后提示 `「机场A」更新完成：4 个节点（替换 0 个）`，节点名保持机场原文 | **通过** |
| 改名生效且只加一次前缀 | 填前缀后再刷新，节点页读出 `机场A · 香港 01`、`机场A · 香港 02` | **通过** |
| 只保留规则生效 | 保留 `香港` 后只剩两条；页面提示 `按过滤规则丢掉 2 个` | **通过** |
| 排除规则生效 | 排除 `旧` 后 `旧鸟 04` 不再出现（节点页名字里没有「旧鸟」） | **通过**（`VERDICT prefix=True excluded_present=False`） |
| 替换语义 | 第二次刷新的提示是 `替换 4 个`，说明它换掉的是上一次带进来的那一批，不是新增一批 | **通过** |
| 规则错误要说人话 | 单元测试：非法正则保存时返回 `只保留的名字正则写错了：…` / `排除的名字正则写错了：…` | **通过**。`cargo test --lib` 312 passed（含 13 条订阅测试） |

**三个设计理由**：
- **规则在刷新时应用，不在创建节点时应用。** 机场换名、规则改词之后，用户只要点一次刷新就能得到新名字；若在节点创建时固化，改规则得删了重建订阅。
- **先过滤再改名。** 保留/排除读的是机场原始名字（`香港 01`），改名只影响最后写进 store 的名字。反过来的话，第二次刷新时名字已带前缀，`香港` 规则就再也匹配不上，节点会在下一次刷新时整批消失。
- **前缀只加一次。** `prefixed_name` 判断名字是否已经以该前缀开头；否则每刷新一次就多一层「机场A · 机场A · 香港 01」。

**两个坑**：
1. **排除优先于保留。** 同时命中时节点被丢掉；这条在界面上没有单独提示，只体现在「丢掉 N 个」里，验收要看的名字而不是计数。
2. **过滤发生在去重之前。** 指纹去重会按名字+参数算，先过滤能把「同一机场改过名的重复节点」在进库之前处理掉；顺序颠倒会让被排除的节点先占用一次替换名额。

## 29. 内核二进制：换一个文件，就真的跑那个文件（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/n11-accept.sh`（设置页 → 内核二进制 → 选择… → 原生文件对话框 → 版本 → 恢复默认），以及 `bash /d/tmp/shots/n11-spawn.sh`（把覆盖路径写进 store → 启动 → 用 `Get-Process` 读实际进程路径）。

| 判据 | 验法 | 结果 |
|---|---|---|
| 选中的文件记进 store | 选完 `store.json` 的 `settings.xray_binary` 等于所选路径 | **通过** |
| 卡片说清当前用的是哪个 | 卡片显示「自定义路径」+ 完整路径 + 「文件已就位」徽标 | **通过** |
| 版本来自那个文件 | 点「版本」读出 `Xray 26.11.9 (Xray, Penetrates Everything.) 676eaf6 (go1.27.3 windows/amd64)` | **通过**。这个副本在 `C:\Users\Administrator\kernels\xray-copy.exe`，输出与默认内核一致但取自覆盖路径 |
| 重启后仍然记住 | `--quit` 再启动，卡片仍显示该路径（`override_path_visible=True`） | **通过** |
| 恢复默认清空覆盖 | 点「恢复默认」后 `xray_binary=''`，卡片回到「默认路径」 | **通过** |
| 启动的确实是覆盖文件 | 设覆盖后启动，`Get-Process` 读到 `xray-copy -> C:\Users\Administrator\kernels\xray-copy.exe`，日志里 `Xray 26.11.9 started`、7890/9090 都在监听 | **通过**（先失败后修，见理由三） |
| 停止后进程消失 | 点「停止」后 `xray*` 进程数为 0 | **通过** |

**三个设计理由**：
- **路径只认文件，不认目录。** 用户给的是一个具体文件；`binary_path` 里覆盖优先、否则回落到 engines 目录，缺文件时报 `找不到 xray 内核文件：{path}`，而不是悄悄用回默认内核。
- **改过的路径从下次启动生效。** 正在跑的内核不会被中途换掉——换内核意味着断线，应该由用户的「停止 → 启动」决定时机。界面上直接写了这句话。
- **geo 数据跟着 engines 目录，而不是跟着内核文件。** 这里踩过一次：`XRAY_LOCATION_ASSET` 原来设成 `exe.parent()`，换到别处的内核就找不到 `geosite.dat`，整套 `geosite:` 规则加载失败（`illegal domain rule: geosite:category-ads-all … failed to open geosite.dat`）。现在内核自己目录里有数据文件就用它，否则回落到 engines 目录——`asset_dir_for` 是纯函数，三个分支都有测试。

**四个坑**：
1. **原生对话框不能被 `SetValue` 直接写。** 资源管理器风格的 `#32770` 文件名框走 ValuePattern 会超时（`操作超时。 (HRESULT:0x80131505)`）；要先激活对话框，再用 `SendKeys.SendWait($path)` + `{ENTER}`。
2. **设置页的按钮在折叠线以下。** 选择… 在 y≈2295、窗口只有约 1136 高，直接按坐标点会点空；必须先 `ScrollItemPattern.ScrollIntoView()` 再把矩形读一遍。
3. **同名任务重入会把两次运行写进同一个日志。** `schtasks /run` 不会等你上一次跑完；每次跑之前 `/end` + `/delete`，否则日志里的时间戳会跳来跳去。
4. **换内核会暴露协调性问题，而不是内核问题。** 覆盖路径能跑起来之后才发现 geo 数据定位错——这类「A 功能改了 B 功能的前提」的问题只有真机换一次内核才会露出来，所以验收必须真的启动、真的读进程路径，不能只看卡片。

## 30. 节点二维码：手机扫一眼就能导入，链接和「复制链接」是同一个（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/qr-shot.sh`（部署 → 启动 → 节点页点「二维码」→ 读对话框文字 → `PrintWindow` 抓窗口存证 → `--quit`）。前端纯功能，用 `qrcode` npm 包在渲染层出 SVG，没有新增 IPC。

| 判据 | 验法 | 结果 |
|---|---|---|
| 按钮在节点行里 | 节点页按钮序列含 `二维码`（在「复制链接」与「删除」之间） | **通过** |
| 点了就开，不用等刷新 | 点「二维码」后对话框立即出现，标题是节点名 `Local-WS` | **通过** |
| 说清用途 | 对话框文字含 `用手机或另一台设备扫这个码导入节点` | **通过** |
| 二维码和链接同源 | 对话框里同时给出明文链接 `vless://1111…@127.0.0.1:18081?encryption=none&type=ws&path=%2Fws&security=none#Local-WS`，与 `exportNodeLinks` 的返回逐字一致 | **通过**（`link.txt` 与对话框文字比对） |
| 码真的画出来了 | 窗口截图里二维码区是一块 240×240 的黑白矩阵（约 45% 深色像素），不是空白方块；渲染失败时组件会显示 `生成二维码失败：{错误}` 文案而不是留白 | **通过**（截图存证 `qr.png`） |
| 出图失败不会留空 | `QRCode.toString` 抛错时 `failure` 有值，模板走 `nodes.qr.failed` 分支（161 行组件，:92） | **通过**（代码路径 + `npm run check`） |
| 关闭要顺手 | 点「关闭」对话框消失，不改变节点本身 | **通过** |

**三个设计理由**：
- **前端出码，不碰内核也不碰 IPC。** 二维码只是把已经能导出的链接换个画法；放前端意味着零新增命令、零 Rust 依赖（本机 cargo 缓存里没有 `qrcode` crate，离线加不上）。
- **码和明文链接一起给。** 扫码失败的场合（旧手机、屏幕反光、截图发给别人）仍能把链接复制走；两个出口的内容来自同一个 `exportNodeLinks` 返回值，不会出现「码里是 A、文字是 B」。
- **换链接就重画，失败就说出来。** `watch([open, link], { immediate: true })` 加 generation 计数，避免上一条节点的码在慢渲染后覆盖新的；`toString` 失败写入 `qrError`，界面上看到的是「没能生成」，不是一块白。

**三个坑**：
1. **`CopyFromScreen` 在这台机器上抓到的是黑屏加一块噪声。** 桌面会话里 WebView2 的硬件表面不会被 GDI 拷走；必须用 `PrintWindow(hwnd, hdc, 2)` 抓窗口，而且抓到的是半分辨率（每个像素横竖各重复两次），直接按截图坐标量模块会全军覆没。
2. **没有扫码设备就没有「扫出来是什么」的硬证据。** 这台测试机没有摄像头、也没有离线解码器（npm registry 此刻解析不了 `jsqr`），所以本节记录的是「码被画出来 + 它和明文链接同源」，不是「扫出来逐字一致」。要补这一条，得用真手机扫一次并记录解码结果——留作后续。
3. **`navigator.clipboard` 在非安全上下文里会拒绝。** 复制失败时对话框显示 `复制失败，剪贴板不可用`，不会假装成功。

## 31. 内核崩了，机器也不能留在断网状态：崩的一瞬间把系统代理还回去（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/proxy-accept.sh`（`--quit` 旧实例 → 部署 → 启动 → 点「启动」→ 读注册表 `ProxyEnable/ProxyServer` → 用 `taskkill /F /PID` 从外部杀掉内核 → 再读注册表 → 读首页文字与 `app.err.txt`）。此前（§25）只证明了「内核死了会被通知」，没证明「通知的同时机器还能上网」——这一节补的就是那段空隙。

| 判据 | 验法 | 结果 |
|---|---|---|
| 启动内核就接管系统代理 | 点「启动」后 `HKCU\...\Internet Settings`：`ProxyEnable=1`、`ProxyServer=127.0.0.1:7890` | **通过** |
| 内核被外部杀掉后代理真的还回去 | 杀掉后 3.5 秒再读：`ProxyEnable=0`、`ProxyServer` 变回未设置 | **通过** |
| 还的时候留了话 | `app.err.txt` 里 `x-matrix: 内核退出后已交还系统代理`，紧跟 `x-matrix: 内核退出通知已发送（退出码 1）` | **通过** |
| 界面不再假装还接管着 | 首页文字回到 `直连（未经代理）`，同时显示 `上一次内核退出码 1…` | **通过** |
| 没有快照就不许乱动 | 单元测试 `releasing_an_inactive_guard_never_writes`：`writes().len()` 前后一致 | **通过**（`cargo test --lib` 320 passed） |
| 还完不留垃圾 | 单元测试 `releasing_an_active_guard_restores_the_previous_state`：快照文件被删除、`is_active()` 变回 false | **通过** |

**三个设计理由**：
- **交还在推送之前。** 前端收到 `engine://exited` 时会重新读一次状态（`src/stores/engine.ts` 的 `watchExits` 顺带 `useSystemProxyStore().refresh()`）；如果先 emit 再交还，界面就会先读到一个「已接管」的旧世界，随后再被下一次轮询纠正。先交还，事件描述的就是已经修好的机器。
- **通知里那句话是可选的。** `notify_engine_exit(app, code, released_proxy)` 只在真的交还成功时追加「系统代理已交还，网络已恢复直连」；交还失败时宁可只说「内核退出」，也不让用户以为自己已经能上网——失败本身会以 `内核退出后交还系统代理失败…` 打在 stderr 上。
- **交还逻辑放在 `ProxyGuard` 里，而不是散在监听线程里。** `release_if_active()` 只有 6 行，但它决定「动别人的设置」还是「什么都不做」；放进能注入 `FakeProxy` 的类型里，两条分支都能被单元测试钉死，而不是靠真机注册表碰运气。

**三个坑**：
1. **`findstr /C:"代理"` 在 cmd 里什么都找不到。** 远程 shell 是 `cmd.exe`，中文参数到 `findstr` 时编码已经变了，一条都不匹配；结论要从 `app.err.txt` 拉回本机再 `grep`。这也顺带解释了为什么第一次跑完「app stderr (proxy lines)」是空的，但日志里其实有两行。
2. **只有 `system_proxy=true` 且用了「启动」才走这条路。** 崩溃时若我们本来没接管（用户自己关的、或从没启动过），`release_if_active()` 必须什么都不写——真机上验证这一点要靠单元测试，因为云电脑的 store 一直是 `system_proxy=true`。
3. **代理是不是「我们的」靠快照判断。** 快照文件 `proxy-snapshot.json` 只在接管前写、交还后删；如果别的软件（V2RayN、手动设置）把代理开着，我们崩了也不该动它——这正是 `is_active()` 而不是「读注册表看开没开」的原因。

## 32. 保存了规则、内核却还在跑旧的：说出来，并给一个按钮（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/stale-accept.sh`（`--quit` 旧实例 → 部署 → 启动 → 点「启动」起内核 → 进路由页把一条规则停用 → 读页面文字与是否存在「重启内核以生效」→ 点它 → 比较两次内核 PID → 再点「停止」收尾）。节点/模式的切换本来就走 `apply()` 热切，这一节管的是**规则、策略组、规则集**这三类只有内核启动时才读的东西。

| 判据 | 验法 | 结果 |
|---|---|---|
| 内核在跑时改规则，页面立刻说出来 | 停用第一条规则后页面文字出现 `规则已保存，但内核还在用旧的一份` | **通过** |
| 话旁边就有一个动作 | 同一屏出现按钮 `重启内核以生效` | **通过** |
| 按钮真的重启内核 | 点击前 `xray#7952`，点击后 `xray#6260`（PID 变了） | **通过** |
| 重启后那句话自己消失 | 重启完成后再读文字：`notice after restart=False` | **通过** |
| 内核没在跑时不打扰 | `markStale()` 只在 `engine.running` 为真时置位；停内核后重进页面无提示 | **通过** |
| 重启失败要说出来，不许假装成功 | 单元测试 `src/stores/engine.test.ts:120-143`（`reapply` 在未运行/无节点时返回 false），对话框内 `describeError` 显示错误 | **通过**（`npm run check`：78 tests） |

**三个设计理由**：
- **提示只在「内核正在跑」时出现。** 内核没运行时，保存的规则本来就会在下次启动时被读到，此时弹「重启内核」是让用户做无用功。判断放在视图里（`engine.running`），而不是让后端去猜——后端不知道用户此刻看着哪一页。
- **能不能自动重启？不能。** 重启会让所有连接瞬断，也会让正在下载的东西断掉；这是一个只有用户能决定代价的动作，所以给一个按钮而不是替用户按。
- **提示跟着「内核启动时间」复位，而不是跟着「我点过按钮」。** `StaleConfig` 监听 `engine.status?.started_at_ms`；只要内核重启（无论是这个按钮、托盘菜单还是快捷键触发的），旧提示就自动消失。这样不会出现「我已经重启过了，它还在催我」的假警告。

**三个坑**：
1. **UIA 里表格行有两层同名控件。** 「停用」既是 `DataItem`（整格，`942,405 105x119`）也是 `Button`（真按钮，`960,443 69x43`），前者排在前面；按名字取第一个就会点到格子中心，恰好落在旁边的「编辑」上，于是打开编辑对话框、看起来像「点了没反应」。必须 `AndCondition(Name, ControlType.Button)`。
2. **WebView2 的行内按钮点坐标不可靠。** 同一次运行里 x=930 命中「编辑」、x=950~1030 全部落空；换成 `InvokePattern.Invoke()` 后一次就中。行内控件一律走 Invoke，不要走鼠标。
3. **UIA 读回来的中文会被截断成半个字。** 日志里 `规则已保存，但内核还在用旧的一份` 会变成 `规则已�存��但内核�在用旧的一�`；判据只能按**子串**匹配（例如 `内核还在用旧的一份` 的前若干字），不能整串比对。


## 33. 改了端口、内核还在旧端口上：先说出来，再用新端口重启（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/port-accept.sh`（部署 → 首页点「启动」→ 进设置页把「本地混合端口」改成 7891 → 保存 → 读提示与按钮 → 点「用新端口重启内核」→ 读注册表与内核 PID → 改回 7890 再走一遍 → 停止内核收尾）。

端口不像规则：规则改了要等下次启动才生效，端口改了**连重启都要按新值重新占用**，而且系统代理是内核启动时按当时的端口设置的——所以这一节同时验证「提示」和「重启后代理真的指向新端口」。

| 判据 | 验法 | 结果 |
|---|---|---|
| 内核在跑、改了端口，页面立刻说出来 | 保存后页面文字出现 `端口已改，内核还在旧端口上跑` | **通过** |
| 话旁边就有一个动作 | 同一屏出现按钮 `用新端口重启内核` | **通过** |
| 按钮真的把内核搬到新端口 | 点击前 `xray#5072`，点击后 `xray#1636` | **通过** |
| 系统代理跟着搬家 | 重启后注册表 `ProxyServer=127.0.0.1:7891`（改前是 `:7890`） | **通过** |
| 提示自己消失 | 重启完成后再读文字：`notice cleared=True` | **通过** |
| 改回旧端口同样成立 | 再存 7890 → 提示重现 → 重启 → `ProxyServer=127.0.0.1:7890`，`xray#7712` | **通过** |
| 停止内核后不留在断网态 | 点「停止」后 `ProxyEnable=0 ProxyServer=`（空） | **通过** |
| 内核没在跑时不打扰 | `stalePorts` 以 `engine.running` 为前提；未启动时改端口保存不出现提示 | **通过**（`npm run check`：78 tests） |

**三个设计理由**：
- **比的是「存下来的设置」和「内核实际在用的端口」，不是输入框里的草稿。** 输入框边打边比会在用户还在改第二位数时就开始喊；`store.settings` 只有保存成功才会变，`engine.status` 是内核自己的回声，两者不等才是真的不一致。
- **重启按钮不必额外做「重新设置代理」。** `start_engine` 在启动成功后调 `proxy.enable_with_bypass("127.0.0.1", endpoints.mixed_port, …)`，而 `ProxyGuard` 在已接管时会重新写入而不是二次快照——所以新端口一启动，注册表自动跟着新值走；这一点由真机注册表读数证明，而不是靠代码推理。
- **复用同一个提示组件，只换文案。** 规则页说「内核还在用旧的一份」，设置页说「内核还在跑旧端口」；组件只多三个可覆盖的文案 prop，复位逻辑（监听 `started_at_ms`）一个字都没改，于是「任何方式重启都清提示」这条性质对两处同时成立。

**四个坑**：
1. **端口输入框是 `ControlType.Spinner`，不是 `Edit`。** 按 `Edit` 找会一个都找不到；而且它的 `Name` 是「本地混合端口 给 HTTP + SOCKS 共用的入口端口」这种「标题 + 说明」拼接，不能用等值匹配，要按顺序/前缀取第一个。
2. **`ValuePattern.SetValue` 之后要等一拍再保存。** 立即点「保存」偶尔会存到旧值（前端 `v-model` 还没回写）；脚本里固定 `Start-Sleep -Milliseconds 500`。
3. **提示文案必须用子串判断。** UIA 读回的中文会被截断（`端口已改` 完整，但长句会掉字），整串比对会假失败。
4. **改端口这条路径只有在 `system_proxy=true` 时才动注册表。** 如果 store 里关掉了系统代理，重启内核不会写 `ProxyServer`；判据要先读 store，别把「没接管」当成「没生效」。

## 34. 改了日志级别、内核还在用旧级别：同一句话说在另一个位置（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/log-accept.sh`（部署 → 首页点「启动」→ 进设置页点与当前值不同的级别（store 是 `debug` 就点「警告」）→ 保存 → 读提示与按钮 → 点「用新级别重启内核」→ 读内核渲染出来的 `configs/xray.json` 的 `loglevel` 与 PID → 再点回原级别走一遍 → 停止内核收尾）。

日志级别和端口是同一类谎话：设置页显示「已保存」，可内核进程里还是启动时那一份。区别是端口能被注册表看见，日志级别只能从**内核真正读到的配置**里看见，所以判据直接读 `%APPDATA%\com.xmatrix.client\configs\xray.json`。

| 判据 | 验法 | 结果 |
|---|---|---|
| 启动时记下的级别就是渲染出来的级别 | `store level: debug`，启动后 `render at start: debug` | **通过** |
| 改成另一个级别后页面说出来 | 点「警告」保存 → `saved level: warn`、`notice present: True` | **通过** |
| 话旁边就有动作 | 同屏出现按钮 `用新级别重启内核` | **通过** |
| 按钮真的换了内核的级别 | 重启后 `render after restart: warning`（`xray.json` 的 `loglevel`） | **通过** |
| 换的是新进程 | `pids before=xray#1224 after=xray#2868` | **通过** |
| 提示自己消失 | 重启后 `notice cleared: True` | **通过** |
| 改回去同样成立 | 点「调试」保存 → `notice back: True` → 重启 → `render restored: debug`、`store restored: debug` | **通过** |
| 停止内核后收尾干净 | 点「停止」→ `kernels after stop:`（空） | **通过** |
| 内核没在跑时不打扰 | `staleLog` 以 `engine.running` 为前提；未启动时改级别保存不出现提示 | **通过**（`npm run check`：78 tests） |

**三个设计理由**：
- **内核自己说出它用的级别，而不是回头再读一遍设置。** `EngineStatus.log_level` 来自 `Running.log_level`——那是 `start()` 当时塞进 `RenderInput` 的那个值；如果改成「重新读 settings」，设置一存两边就永远相等，这个提示会在最需要它的时候消失。
- **不比「输入框草稿」，只比「存下来的设置」。** 用户在设置页来回点级别只是在挑，只有点「保存」才算数；比草稿会让提示在挑的过程中反复闪。
- **同一个组件、同一套复位逻辑，第三处复用。** 端口、日志级别、规则页用的都是 `StaleConfig`；文案靠 prop 覆盖，`started_at_ms` 监听不变，于是「任何方式重启都清提示」这条性质自动对三处都成立。

**四个坑**：
1. **级别按钮不支持 `InvokePattern`。** `GetCurrentPattern(InvokePattern)` 直接抛「不支持的模式」，鼠标点也没用——必须先 `ScrollItemPattern.ScrollIntoView()`（这一节在页面很下面，`y≈4856`），再按最新 rect 的**中心**点；直接点旧坐标会落在别处。
2. **点一个和当前值相同的按钮不算「改了」。** 第一次跑验收时 store 已经是 `warn`，脚本又点了「警告」——值没变，提示当然不出现；这不是 bug，是判据写错了。脚本要先读 store，再点**另一个**级别。
3. **渲染出来的拼写和我们存的不一样。** 我们存 `warn`，xray 写的是 `"loglevel": "warning"`；比对要做映射（`warn → warning`），否则「重启成功」会被判成失败。
4. **`store.json` 带 BOM，`ConvertFrom-Json` 会直接报错。** `Get-Content -Raw | ConvertFrom-Json` 抛「传入的对象无效，应为“:”或“}”」；用 `[IO.File]::ReadAllText` + 正则抠 `"log_level"` 才稳。

## 35. 节点没了，内核就不能还占着它：删除即停，换 ID 则跟随（2026-11-24，云电脑 cloudpc-test）

**验法**：两段。删节点用 `bash /d/tmp/shots/delnode-accept.sh`（启动内核 → 节点页删掉正在跑的那个节点 → 确认 → 读内核、注册表、store、提示）；订阅刷新用 `bash /d/tmp/shots/adopt2-accept.sh`（把订阅里的节点设成当前节点并启动 → 用内容相同但顺序不同的假订阅源刷新 → 读内核 PID、`last_node_id`、提示）。

这一节管的是「应用说自己在跑，其实那个节点已经不存在了」。以前删节点只是把行从表里拿掉：`settings.last_node_id` 还指着它，内核里也还跑着它——界面上点什么都对不上，用户只能自己点「停止」。订阅刷新更隐蔽：整批节点换了新 ID，正在跑的那个也在其中，旧代码要么把内核杀掉（哪怕服务器一模一样），要么留着内核配一个已经消失的 ID。

| 判据 | 验法 | 结果 |
|---|---|---|
| 删掉正在跑的节点，内核跟着停 | 删除后 `kernels after delete:`（空） | **通过** |
| 系统代理同时交还 | `proxy after delete: ProxyEnable=0 ProxyServer=` | **通过** |
| 设置里不再指着已删的节点 | `active after: none` | **通过** |
| 页面把原因说清楚 | 出现 `删掉的节点正在被内核使用…内核已停止并交还系统代理` | **通过** |
| 刷新同一个订阅，内核不被打断 | 刷新前后同一个 PID：`xray#4784 → xray#4784` | **通过** |
| 新 ID 被认出来并接手 | `active id before: vless-18eac9ae1ba07634-0` → `after: vless-18ead5d985cb4444-3`，`id changed: True` | **通过** |
| 不误报「已停止」 | 同一轮 `stopped notice present: False` | **通过** |
| 系统代理没被碰 | `proxy after refresh: ProxyEnable=1 ProxyServer=127.0.0.1:7890` | **通过** |
| 刷新结果本身正常 | `「机场A」更新完成：2 个节点（替换 2 个），按过滤规则丢掉 2 个` | **通过** |

**三个设计理由**：
- **「同一个服务器」由指纹判断，不由 ID 判断。** 每次导入都会铸新 ID（`documents.rs` 里的 `node()` 用时间戳），所以刷新后 ID 必然变；能证明「还是那台机器」的只有 `Node::fingerprint()`。它在换表**之前**从旧行上取下来，换完表再比对——顺序反了就永远拿不到旧指纹。
- **先改指针，再决定要不要杀。** 找到替身就 `settings.last_node_id = Some(new)` 并让运行中的内核跟着改 ID（`EngineRuntime::adopt_node_id`）；找不到替身才清空并停内核。于是「服务器还在」和「服务器没了」走两条完全不同的路，而不是一律重启。
- **停内核时先交还代理。** `stop_if_running_node` 里 `proxy.disable()` 在 `runtime.stop()` 之前；否则注册表会指着一个已经没有监听的端口，用户表现为「断网」。

**四个坑**：
1. **节点表格没有 `DataItem`。** 订阅页的行是 `DataItem`，节点页的行是 `ControlType.Text`（`Local-WS | 435,586 90x29`），行内按钮离名字约 160px；先按名字找到 Text 的 `Top`，再取 `Top >= 该值` 里最小的那个按钮，才不会删到上一行。
2. **「刷新」要有真东西可刷。** 订阅源走代理（`subscription_via_proxy=true`）时，假订阅源在 `127.0.0.1:8898`，请求却从内核代理出去——而测试节点指向文档保留网段，永远连不上。验收前必须把 `subscription_via_proxy` 关掉，否则刷新失败、`last_node_id` 不变，看起来像「没有接手」。
3. **内容不变时 ID 也不变。** 同一份订阅原样再刷一次，行会被整体替换但 ID 依旧（`unique_suffix` 在同一毫秒内递增），此时不该出现接手动作；要验证接手，必须让节点的**位置或数量**变化（本次把四个节点倒序，过滤后仍在名单里的「香港 01」拿到新 ID）。
4. **`store.json` 有 BOM，写回时要保留。** 用 `json.loads` 读、`json.dump` 写会把 BOM 丢掉，应用随后把整份 store 当成损坏——脚本里读原始字节、判 BOM、写回时补回 `ï»¿`。

## 36. 保存系统代理开关，正在跑的内核立刻照办（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/proxy-switch-accept.sh`（启动内核 → 设置页把「接管系统代理」关掉 → 保存 → 读注册表 → 再打开 → 保存 → 读注册表 → 改「代理例外」→ 保存 → 读 `ProxyOverride` → 还原 → 停止内核）。

这一节管的是「设置说保存了，但正在跑的内核还按旧设置活着」。以前 `system_proxy` 和 `proxy_bypass` 只在启动内核时被读一次：内核在跑的时候把「接管系统代理」关掉、点保存，页面下方写着「系统代理当前 已关闭」，注册表里却还指着 `127.0.0.1:7890` —— 关掉内核后整台机器直接断网。改「代理例外」同理，要等下一次启动才生效。

| 判据 | 验法 | 结果 |
|---|---|---|
| 启动时照旧接管 | `TAKEN ProxyEnable=1 ProxyServer=127.0.0.1:7890` | **通过** |
| 关掉并保存，立刻交还 | `RELEASED ProxyEnable=0 ProxyServer=` | **通过** |
| 交还后内核没被杀 | `kernels still: 1` | **通过** |
| 再打开并保存，立刻接管 | `RETAKE ProxyEnable=1 ProxyServer=127.0.0.1:7890` | **通过** |
| 改代理例外，立刻写进注册表 | `override now: …;*.example.com` | **通过** |
| 换回默认例外 | `restored override: …;<local>`（`*.corp.test` 已被覆盖） | **通过** |
| 停止后一切归零 | `after stop: ProxyEnable=0 ProxyServer=`，`kernels after stop: 0` | **通过** |

**三个设计理由**：
- **这件事必须在上游改，不能只加一句提示。** 端口、日志级别改不动时内核是「跑得挺好但配置旧」，提醒一下让人自己重启就够了；系统代理改不动是**断网**：交还的动作属于保存路径，不属于「下次再说」。所以 `save_settings` 在写盘之后、`refresh_tray` 之前，按 `takeover_change(before, after)` 直接 `enable_with_bypass` 或 `disable`。
- **用正在跑的那个端口，不用设置里存的那个。** 刚把混合端口从 7890 改到 7891 再保存，此刻内核还在 7890 上；如果按保存后的端口接管，注册表就会指向一个没人监听的端口。所以取 `status.mixed_port`，为 0 时才退回 `settings.mixed_port`。
- **接管时重新断言，不重新快照。** `ProxyGuard::enable_with_bypass` 在已经持有代理时只重写值、不再拍快照；否则每改一次例外清单就覆盖一次「用户原本的设置」，退出时还原的就不是原样了。

**三个坑**：
1. **`ProxyEnable=1` + 空 `ProxyServer` 仍然是坏状态。** 第一轮验收脚本没真按下开关（见坑 2），于是「交还」后读到 `ProxyEnable=1 ProxyServer=` —— 注册表开关还开着、地址却空了，等于每条请求都往一个空代理送。判据必须同时看开关和地址，不能只看地址为空。
2. **「接管系统代理」在 UIA 里是 `Button`，不是 `CheckBox`。** 名字和旁边的说明文字重名（`Text | 接管系统代理` 在左边），按名字取元素要加 `AndCondition(ControlType=Button)`；`Buttons-Named` 返回的是带坐标的包装对象，`GetCurrentPattern` 要用它内部的 `.El`，否则抛「[PSCustomObject] 不包含名为 GetCurrentPattern 的方法」。
3. **`Get-Win.FindAll(...)` 会被 PowerShell 当成命令名。** 写 `foreach ($e in Get-Win.FindAll(...))` 直接静默失败（函数返回空、异常被 catch 吞掉），必须先 `$win = Get-Win` 再 `$win.FindAll(...)`；同理找 `Edit` 时比较 `ControlType` 要用 `.Id`，对象 `-ne` 永远为真，会把所有元素都 `continue` 掉。

## 37. 「内核还在用旧设置」只说一遍，但把四件事都说全（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/stale-all-accept.sh`（读 store 里的四个值 → 首页启动内核 → 设置页同时改端口、日志级别、局域网连接、DNS → 保存 → 读提示行 → 点「用新设置重启内核」→ 读 pid / 注册表 / 渲染出来的 `configs/xray.json` → 还原设置 → 停止内核）。

§33 和 §34 各给了自己一条提示：端口一条、日志级别一条，放在各自面板旁边。这样做有两个毛病：同一页可能出现两条几乎一样的话；而同样被写进渲染配置的 `allow_lan` 和 `dns_servers` 却一个字都不说——把「允许局域网连接」打开并保存，界面显示已开启，内核还在只听 `127.0.0.1`；把 DNS 改成 `9.9.9.9` 并保存，内核还在用 `1.1.1.1`。这一节把四件事合成一条提示，并把后两件也接上。

| 判据 | 验法 | 结果 |
|---|---|---|
| 四项都在提示里 | `stale: 内核还在用旧设置：端口、日志级别、局域网连接、DNS`，`items: port=True log=True lan=True dns=True` | **通过** |
| 只有一条 | `stale lines: 1` | **通过** |
| 提示带一键重启 | `restart button: True` | **通过** |
| 重启真的换了进程 | `pids before=9072 after=8968` | **通过** |
| 新端口接管了系统代理 | `proxy now: ProxyEnable=1 ProxyServer=127.0.0.1:7891` | **通过** |
| 新日志级别进了渲染配置 | `render loglevel: warning` | **通过** |
| 新 DNS 进了渲染配置 | `render dns has 9.9.9.9: True` | **通过** |
| 局域网监听跟着变 | `render lan listen 0.0.0.0: True` | **通过** |
| 重启后提示自己消失 | `stale after restart: 0` | **通过** |
| 停止后一切归零 | `after stop: ProxyEnable=0 ProxyServer=`，`kernels after stop: 0` | **通过** |

**三个设计理由**：
- **一条提示，按面板顺序列名字。** `staleItems` 返回的是 i18n key 数组（端口 → 日志级别 → 局域网连接 → DNS），`staleMessage` 把它们用「、」连起来塞进 `settings.staleList` 的 `{items}`。页面上只有一个 `<StaleConfig>`、一个重启按钮，位置在设置页顶部：它是「整页与内核不一致」，不属于某一个面板。
- **内核报出「它启动时用的是哪一份」。** 判断依据不是重读设置，而是 `EngineStatus` 里新增的 `allow_lan` / `dns_servers`（连同已有的 `mixed_port`、`log_level`），它们由 `start()` 在 `with_options` 吃掉 options **之前**抄下来存进 `Running`。DNS 存的是设置里的**原文**（`RunOptions::dns_servers_raw`），因为解析后的 `DnsEntry` 列表拿不回空格和结尾逗号，前端没法比对。
- **比对按内容，不按写法。** `dnsList()` 把 `1.1.1.1, 8.8.8.8` 和 `1.1.1.1 ,8.8.8.8` 归一成同一个值，否则用户只是多打一个空格就会被提示「内核用着旧设置」。

**两个坑**：
1. **`status === null` 必须一起挡。** 早期写法是 `engine.status?.allow_lan`，状态还没拉回来时 `undefined !== false`，四项会一起变成「旧设置」，页面刚打开就闪一条提示。现在的 guard 是 `!engine.running || !store.loaded || saved === null || status === null`。
2. **改完四项要按顺序等界面。** 端口是 `Spinner`（`SetValue` 后约 500ms 才落到 `draft`）、日志级别是 `Button`（不支持 `InvokePattern`，要滚动到可见再点矩形中心）、局域网连接是开关按钮、DNS 是 `Edit`——四个控件的驱动方式各不相同；全部改完再按一次「保存」，否则前面的改动会被后一次保存前的 `draft` 覆盖。
## 38. 多路复用：一条开关同时把手伸进两个内核（2026-11-24，云电脑 cloudpc-test）

**验法**：`bash /d/tmp/shots/mux-accept.sh`（读 store 里的 `mux_enabled`/`mux_concurrency` → 首页启动内核 → 确认渲染配置里没有 mux 块 → 设置页打开「多路复用」、连接数改成 12 → 保存 → 读提示行 → 点「用新设置重启内核」→ 读 pid、注册表、`configs/xray.json` 里的 mux 块 → 关掉开关再保存、再重启，确认块消失 → 停止内核）。

V2rayN 和 Clash 都把 mux 当普通开关放在设置里；本项目此前完全没有这个概念（`Node` 结构里没有 mux 字段，两个渲染器也没写过 `mux`/`multiplex`）。这里把它做成**全局设置**而不是逐节点参数：它影响的是「这个内核怎么和服务器说话」，和端口、日志级别属于同一层，也就顺带进了 §37 的那一条提示。

| 判据 | 验法 | 结果 |
|---|---|---|
| 开关打开、连接数改 12 能存下来 | `store after save: mux=true concurrency=12` | **通过** |
| 提示里点名多路复用 | `stale: 内核还在用旧设置：多路复用`（`item mux: True`） | **通过** |
| 提示带一键重启 | `restart button: True` | **通过** |
| 重启真的换了进程 | `pids before=8600 after=1676` | **通过** |
| 重启后提示自己消失 | `stale after restart: 0` | **通过** |
| Xray 配置里出现 mux 块 | `render mux enabled: 4`、`render mux concurrency 12: 4` | **通过** |
| 关掉开关保存后需要重启才生效 | `stale back: 1` | **通过** |
| 重启后 mux 块整体消失 | `render mux keys restored: 0` | **通过** |
| 系统代理不受影响 | `proxy now: ProxyEnable=1 ProxyServer=127.0.0.1:7890` | **通过** |
| 停止后一切归零 | `after stop: ProxyEnable=0 ProxyServer=`，`kernels after stop: 0` | **通过** |

**三个设计理由**：
- **「要不要写这块」只在一处决定。** `RenderInput::mux_streams() -> Option<u16>` 是唯一的判断点：`None` 表示用户没开，两个渲染器就不写这个块；`Some(n)` 才写。两个内核对这个块的拼法压根不同（Xray 用 `"mux": {"enabled": true, "concurrency": n}`，sing-box 用 `"multiplex": {"enabled": true, "protocol": "smux", "max_streams": n}`），但「开/关」这件事只有一个答案源，避免一个内核开了另一个没开。
- **关的时候整块不写，而不是写 `enabled: false`。** 两个内核都把 `enabled: false` 当成「用户显式关掉」并保留其余字段，配置里凭空多一块会让「内核用的是什么」比实际更难读；「没写」才是「没这个概念」。验收里 `render mux keys restored: 0` 就是这个意思。
- **连接数跟着开关一起校验，范围 1..=128。** 0 会让用户以为开了却什么都不做，128 之后每条流都挂在同一条可能卡住的链路上；`validate()` 直接拒掉而不是悄悄改成默认值——存进去的东西必须是用户看到的那个。

**两个坑**：
1. **开关在 UIA 里是 `Button`，但 `Buttons-Named` 返回的是包装对象。** 直接把它交给 `GetCurrentPattern` 会抛「[PSCustomObject] 不包含名为 GetCurrentPattern 的方法」；要么取 `.El`，要么让调用方统一拿元素本身。另外这个面板在页面下方，点之前必须 `ScrollItemPattern.ScrollIntoView()`，否则点到的坐标落在别的面板上。
2. **连接数输入框在开关关闭时是 `disabled`。** 先设数字再开开关会报「对于未启用的元素，不允许执行此操作」，正确的顺序是「开开关 → 再 SetValue」；反过来关的时候也一样，先关再改数字不会自动保存。

**一句实话**：本节证明的是「开关 → 渲染配置 → 重启后生效」这条链路，不证明 mux 真的让连接更快——那要看线路，云电脑上只有一个跑不通的测试节点，测不出来。

## 39. 分片（TLS fragmentation）：让 ClientHello 拆成几块走出去（2026-11-24，云电脑 cloudpc-test）

V2rayN 有「分片」，Clash 侧靠内核插件做同类事；本项目的 `Security::Tls` 一直只写 sni/alpn/证书钉，配置里根本没有 `fragment` 这一块。做了全局开关而不是逐节点参数，因为它和端口、日志级别、多路复用一样属于「内核怎么说话」这一层，也顺带接进了 §37 的那一条提示（`settings.stale.itemFragment`）。

**验法**：`bash /d/tmp/shots/fragment-accept.sh`（前置脚本 `fragment-patch.ps1` 把 `last_node_id` 指到 TLS 节点 `Clip-Test`，并把开关先摆成关）

**判据**（真机日志 `C:\Users\Administrator\fragment-accept.txt`）：

| 判据 | 真机证据 | 结果 |
| --- | --- | --- |
| 开关默认关时配置里没有分片块 | `render fragment keys before: 0` | **通过** |
| 打开开关能改长度和间隔 | `set length 120-220: True`、`set interval 20-40: True` | **通过** |
| 保存后落盘的是用户写的范围 | `store after save: fragment=true length=120-220 interval=20-40` | **通过** |
| 提示里点名分片 | `stale: 内核还在用旧设置：分片`（`item fragment: True`） | **通过** |
| 提示带一键重启 | `restart button: True` | **通过** |
| 重启真的换了进程 | `pids before=4672 after=1464` | **通过** |
| 渲染出的就是 Xray 认的形状 | `render fragment key: 1`、`render length 120-220: 1`、`render interval 20-40: 1`、`render packets tlshello: 1` | **通过** |
| 带着分片块也能起来（即 schema 合法） | `kernel alive after fragment restart: 1` | **通过** |
| 重启后提示自己消失 | `stale after restart: 0` | **通过** |
| 关掉保存后同样要先重启 | `stale back: 1` → 重启后 `render fragment keys restored: 0` | **通过** |
| 系统代理不受影响 | `proxy now: ProxyEnable=1 ProxyServer=127.0.0.1:7890` | **通过** |
| 停止后一切归零 | `after stop: ProxyEnable=0 ProxyServer=`，`kernels after stop:`（空） | **通过** |

**三个设计理由**：
- **只在 `Security::Tls` 里写。** Xray 的 `RealityObject` 没有 `fragment` 字段，写进去整份配置会被内核判为非法；`Security::None` 连 `tlsSettings` 都不存在，更谈不上分片。渲染器只改 Tls 那一个分支，Reality/None 各有测试断言「这个键必须不在」。
- **`packets` 钉死 `tlshello`。** 这个值是「拆 ClientHello」的唯一语义，其余拼法在内核里没有定义；把它写成常量而不是设置项，避免用户把功能改成什么都不做。
- **范围在设置层就校验，不在渲染时兜底。** `parse_positive_range` 要求 `a-b` 且 `a<=b`、都不为 0，`validate()` 直接在保存时拒绝（`分片长度要写成 a-b 这样的范围，例如 100-200`）。渲染器拿到的永远是用户写的那串字面量，配置和界面不会背地里变成两个值。

**两个坑**：
1. **开关的 UIA Name 是整句标签，不是那两个字。** `分片（TLS fragment）` 这样的名字意味着 `Buttons-Named` 的精确匹配找不到它；要么按子串找，要么把标签写在 `AutomationProperties.Name` 上。本节第一次跑就死在 `toggle found: False`。
2. **旧 store 里不会自动长出这三个键。** `#[serde(default)]` 只在反序列化时补默认值，存回去要等用户真的按一次「保存」；所以验收脚本得先跑一次保存，或者像这里一样显式 patch 后再比对，否则 `fragment=absent` 会被误读成「功能没生效」。

**一句实话**：本节证明的是「开关 → 渲染配置 → 内核接受这份配置并起来」，不证明分片真的能绕过谁的封锁——那要看对面是谁，云电脑上只有一个连不通的测试节点，测不出来。

## 40. 改节点改的是正在跑的那个：先说出来，再重启（2026-11-24，云电脑 cloudpc-test）

**这一节证明什么**：编辑「内核正在用的那个节点」的服务器/端口/传输/安全参数并保存，界面会明说「内核还在用旧的一份」，并且那个按钮真的用新配置把内核重启了；改名、改标签这类不影响渲染的改动则不该惊动内核。

**验收方法**：把 `settings.last_node_id` 钉到 TLS 测试节点 `Clip-Test`（`example.org:443`，vless + TLS），然后

```bash
bash /d/tmp/shots/nodestale-accept.sh
```

脚本流程：首页「启动」→ 节点页找到 `Clip-Test` 行 → 「编辑」→ 端口 443 改成 8443 → 「保存」→ 读提示 → 点「用新配置重启内核」→ 核对 pids、系统代理、`configs/xray.json` 里的端口 → 端口改回 443 → 「停止」。

| 判断什么 | 看到什么 | 结论 |
| --- | --- | --- |
| 存下去的是新端口 | `store after save: port=8443` | **通过** |
| 界面明说内核在跑旧的 | `notice present: True`，`notice text: 节点改好了…内核…用旧的一份` | **通过** |
| 提示带一键重启 | `buttons after save` 里有 `[用新配置重启内核]`，`apply button: True` | **通过** |
| 重启真的换了进程 | `kernels after restart: xray#1008 before=xray#1992` | **通过** |
| 渲染出的端口就是新的 | `rendered server port: 8443` | **通过** |
| 重启后提示自己消失 | `notice gone: True` | **通过** |
| 系统代理不断 | `proxy after restart: ProxyEnable=1 ProxyServer=127.0.0.1:7890` | **通过** |
| 改回旧值同样要先重启 | `store restored: port=443` → `rendered server port same: 8443`（内核仍是上一次渲染） | **通过** |
| 停止后一切归零 | `stop invoked on try 0`，`after stop: ProxyEnable=0 ProxyServer=` | **通过** |

**三个设计理由**：
- **只比「渲染得出来」的字段。** `src/services/node-stale.ts` 的 `rendersDifferently()` 只看 `server`/`port`/`protocol`/`transport`/`security`；`name` 和 `tags` 不参与。理由是改名、打标签属于整理工作，不该因为用户顺手改个名字就把所有连接断掉一次。
- **判断依据是内核自己报的 node id。** `NodesView.vue` 里 `markStaleNode()` 要求 `engine.status?.node_id === saved.id` 才提示：改一个没在跑的节点当然不用重启，提示只在「改的正好是内核在用的那个」时出现。
- **复用同一块提示组件。** `StaleConfig` 的 `message`/`applyLabel` 两个可选 prop 让节点页说出自己的话（`节点改好了，内核还在用旧的一份` + `用新配置重启内核`），但清除逻辑仍然只有一份：`started_at_ms` 一变就消失，任何来源的重启都算数。

**三个坑**：
1. **节点表格的行名是 `ControlType.Text`，不是 `DataItem`。** 行内的按钮（`启动`/`编辑`/`删除`…）在名字下方约 164px 处，所以按「最近的按钮」找会命中上一行；要么用 `Top >= 行首` 里最小的那个，要么先滚动到行再点。
2. **编辑窗口不是独立窗口。** `Get-Dialog`（找 `#32770`）在 Tauri 这里一无所获，整个对话框都是 `Tauri Window | X-Matrix` 的子树；`保存` 按钮的 UIA 名字是完整的 `保存`，早先看到的 `�存` 只是控制台编码把中文啃掉了，不要据此改用子串匹配。
3. **`configs/xray.json` 是多行缩进的 JSON。** 用 `"address": "..." ... "port": N` 这样的正则去核对时，`.{0,120}?` 跨不过换行，必须加 `(?s)`，否则永远读到 `absent`，看起来像功能没生效。

**一句实话**：本节证明的是「改的是正在跑的那个节点 → 界面说实话 → 按钮真的按新值重启」，不证明新端口上的节点连得通——云电脑上只有一个故意连不通的测试节点。

---

## 41. 全局快捷键可以改、可以关，改完立刻生效（2026-11-24，云电脑 cloudpc-test）

**要证明的事**：设置页里那两个快捷键不再是写死的 `Ctrl+Shift+X` / `Ctrl+Shift+W`——能被重新录制、能点「关掉这一项」取消、保存后**不用重启应用**就换过来，重启之后仍然是新的，两个键不能相同，写错了要当场拒绝。

**验法**：
```bash
bash /d/tmp/shots/hotkey-accept.sh
```
脚本先把云电脑 `store.json` 里的两个键归位成出厂值（`prep-store.ps1`），再启动应用：点一下录制按钮 → 用 `keybd_event` 按下 `Ctrl+Alt+F9` → 保存 → 记录内核 pid → 再分别按新键、旧键、新键（第二次是停）→ `--quit` 重启 → 按新键 → 清空窗口快捷键 → 按旧窗口键 → 两个「恢复默认」→ 保存 → 按出厂键启停。

| 判据 | 证据（`hotkey-accept.txt`） | 结果 |
|---|---|---|
| 出厂状态下两个键是 `Ctrl+Shift+X` / `Ctrl+Shift+W` | `store before: toggle='Ctrl+Shift+X' window='Ctrl+Shift+W'`、`chips before: Ctrl+Shift+X , Ctrl+Shift+W` | **通过** |
| 录制按钮吃下真按键 | `click toggle chip: Ctrl+Shift+X` → `sent new chord: True` → `chips after record: Ctrl+Alt+F9 , Ctrl+Shift+W` | **通过** |
| 保存落库 | `store after save: toggle='Ctrl+Alt+F9' window='Ctrl+Shift+W'` | **通过** |
| **不重启就生效** | 保存后直接按新键：`kernels after new chord: xray#3652` | **通过** |
| 旧键立刻失效 | `kernels after old chord: xray#3652 (was xray#3652)`（pid 没变=没被按到） | **通过** |
| 同一个键能停 | `kernels after second new chord: none` | **通过** |
| 重启后仍是新键 | `relaunched: True` → `kernels after restart chord: xray#5940` | **通过** |
| 窗口快捷键照常藏/显 | `window chord: visible before=True hidden=False shown=True iconic=False` | **通过** |
| 关掉窗口键后它彻底无效 | `store after clear window: window=''` → 按旧键 `window visible after old window chord: True`（窗口没被藏） | **通过** |
| 恢复默认把两行都还原 | `chips after reset 0: Ctrl+Shift+X , 未设置` → `chips after reset 1: Ctrl+Shift+X , Ctrl+Shift+W` | **通过** |
| 出厂键又能用 | `kernels after default chord: xray#5168` → `kernels after stopping by default chord: none` | **通过** |

后端 stderr 也证明注册发生在保存那一刻，而不是下次启动：启动时两行 `全局快捷键 Ctrl+Shift+X 已就绪` / `Ctrl+Shift+W 已就绪`；点保存后立刻多出 `全局快捷键 Ctrl+Alt+F9 已就绪` + `Ctrl+Shift+W 已就绪`。

**三个设计理由**：
- **快捷键以纯文本存。** `Settings.hotkey_toggle` / `hotkey_window` 就是 `Ctrl+Alt+F9` 这种字符串，人能读、能手抄、能进备份文件；`Combo::parse()` 接受宽松写法（`ctrl+shift+x`、`meta+space`）但落库和日志里统一成一种写法（`Ctrl+Alt+Shift+Win+<键>` 顺序），所以设置页、日志、文档说的是同一个字符串。
- **用「按一下」录，而不是让人手打。** 大小写、修饰键顺序、`F1–F24` 这些最容易写错的地方交给键盘本身；`comboFromKeyPress()` 只做翻译，真正能不能用由 Rust 端 `parse_optional()` 说了算，写错了保存就被拒绝并指出是哪个词。
- **注册是尽力而为。** `RegisterHotKey` 失败（这个键被别的程序占着）只写一行日志，不拦保存——能不能保存设置，不该取决于当时有没有别的软件占着这个键。重注册通过 `WM_APP_REREGISTER` 投递给热键消息线程，在 `GetMessageW` 那一边做，所以保存后立刻生效。

**四个坑**：
1. **同一个 `Mutex` 自锁。** 第一版 `window_proc` 在 `WM_APP_REREGISTER` 分支里先 `let guard = BINDINGS.lock()` 再调 `register_all()`，而 `register_all()` 里又 `BINDINGS.lock()`——非可重入锁当场死锁，偏偏这是唯一能注册热键的线程。现象极具迷惑性：旧键已经被 `UnregisterHotKey` 掉，新键没注册上，重启应用又恢复正常。现在 `register_all()` 只取一次快照再注册，锁不跨 `RegisterHotKey`。
2. **`aria-label` 会把按钮的可访问名顶掉。** chip 上写了 `aria-label="点一下，再按下新的组合键"`，UIA 树里两个 chip 都叫这句提示，读不到真正的快捷键；改成 `:title` 后 Name 就是快捷键本身（对读屏用户也更有用）。
3. **`恢复默认` 在设置页有四个。** 前两个属于内核二进制那两行，按名字点会点到它们；验收脚本按文档顺序取第 3、4 个，并且每一步都回读 chip 文本确认改的是快捷键。
4. **被快捷键藏起来的窗口会从 UIA 树里消失。** `Get-Win` 返回 null，后面每一步都报「找不到」；要用 `ShowWindow(hwnd, SW_RESTORE)` + `SetForegroundWindow` 把窗口拉回来再继续。另外注册时必须带 `MOD_NOREPEAT`（0x4000），否则按住不放会连发。

**一句实话**：本节证明「录进去的键真的注册上了、旧键真的失效、重启后仍然是新键、关掉就真的没有」，不证明所有键盘布局下都能录——验收只用过 `Ctrl+Alt+F9` 这种 ASCII 组合。

## 42. 第三种语言是真的：选一下、重启、再换回来（2026-11-24，云电脑 cloudpc-test）

**验法**：

```bash
bash /d/tmp/shots/lang-accept.sh
```

脚本启动应用后，先按当前语言找到「设置」页，点 `繁體中文`，回读 `store.json` 的 `language`、当页文字与按钮名；再点侧栏回首页，确认按钮叫 `啟動`；随后 `--quit` 重启，确认窗口一出来就是繁体（没碰过语言选择器）；最后点 `简体中文` 并核对首页按钮叫 `启动`。

| 判据 | 证据（`lang-accept.txt`） | 结果 |
|---|---|---|
| 出厂是简体 | `store language before: 'zh'` | **通过** |
| 选择器有三项 | `locale buttons: 简体中文 / 繁體中文 / English` | **通过** |
| 点一下就落库 | `picked zh-tw: True` → `store language after zh-tw: 'zh-tw'` | **通过** |
| 页面文字立刻换 | `save button is 儲存: True`、`texts zh-tw: X-Matrix \| 設定 \| 埠、模式與系統集成 \| 本地混合埠 \| …` | **通过** |
| 侧栏与首页跟着换 | `home nav in zh-tw: True`、`start button in zh-tw: True`、`settings nav in zh-tw: True` | **通过** |
| 提示语也换了词 | `save hint zh-tw: True`（含「托盤選單」） | **通过** |
| 重启后仍是繁体 | `language after quit: 'zh-tw'` → `relaunched: True` → `after restart texts: X-Matrix \| 首頁 \| 運行狀態總覽 \| 未運行 …` | **通过** |
| 重启后侧栏/首页仍是繁体 | `after restart home in zh-tw: True`、`after restart settings in zh-tw: True` | **通过** |
| 还能换回简体 | `picked zh: True` → `store language after zh: 'zh'` → `save button is 保存: True`、`home nav back in zh: True` | **通过** |

**三个设计理由**：
- **一份键表三个译者。** `scripts/i18n-pairs.json` 每行四格 `[key, zh, en, tw]`，`gen_i18n.py` 是唯一写 `src/i18n/*.ts` 的人；繁体列由简体列机械转换（`zhconv` + 台湾用词表：`默认→預設`、`设置→設定`、`文件夹→資料夾`、`文件→檔案`、`端口→埠`、`保存→儲存`、`服务器→伺服器`、`配置→設定` …），不是逐键手翻。这样三份字典的键集永远一致，`i18n.test.ts` 能用 `keyDiff` 直接卡住漏译。
- **语言是一个设置项，不是前端的私事。** 第一版只写了 `localStorage`，托盘菜单和内核退出通知（都在 Rust 里）一律说中文。现在选择器调 `set_language` 命令：写 `settings.language`、持久化、重建托盘；前端再镜像到 store，所以「设置页显示的语言」和「托盘说的话」不会打架。没走 `save_settings` 是因为它收整份设置文档，会把用户正在输入的端口半截值一起存下去。
- **`zh-tw` 这个码要显式写。** Rust 的 `Language` 用 `#[serde(rename_all = "lowercase")]`，`ZhTw` 会被写成 `zhtw`，而前端字典键是 `zh-tw`；所以那一个变体单独 `#[serde(rename = "zh-tw")]`，并用注释（不是文档注释，specta 会把 `///` 抄进 bindings 导致契约检查失败）说明原因。

**四个坑**：
1. **语言 chip 不支持 `InvokePattern`。** 它是普通 `Button`，`GetCurrentPattern` 抛「不支持的模式」；必须按它自己的矩形真点一下（`Press` 里先 `Activate` 再点两次，第一次只负责聚焦）。
2. **刚重启的窗口会先应答 UIA、再画第一帧。** 重启后立刻读文字会得到空表，看起来像「语言丢了」；`Wait-Text` 轮询到有文字为止（这次约 2 秒，冷启动时可能要 20 秒）。
3. **首页按钮叫 `啟動`，不是 `啟動內核`。** `啟動內核` 是托盘菜单的措辞；用错签名会让「首页在繁体下正常」误判为失败。
4. **不是所有译文都该跟简体不同。** 最初加了一条「繁体值不得等于简体值」的断言，`sub.status.ok`、`time.yesterday` 这类纯 ASCII/纯符号键当场命中——一样的字才是对的。现在只对少数 Taiwan 用词做点检（`首頁`、`儲存`、`按延遲`、`設定備份`）。

**一句实话**：本节证明「选择器能落库、三处界面（设置页/侧栏/首页）立刻改用繁体、重启后仍然是繁体、还能换回简体」，不证明 750 条译文的中文质量——繁体列是机械转换加用词表，个别句子可能仍有大陆语序，需要母语者再读一遍。托盘菜单的繁体措辞由 `tray.rs` 的单测（`every_language_names_the_menu_in_its_own_words`）保证，本节没有真的去点托盘。

## 43. 不启动内核也能测真实延迟：起一个临时内核，打一枪就撤（2026-11-24，云电脑 cloudpc-test）

**验法**：

```bash
bash /d/tmp/shots/offline-accept.sh
```

云电脑上先用 sing-box 在本机起一个 shadowsocks 服务端（`127.0.0.1:8388`，`aes-128-gcm`，口令 `xm-test`），`prep-offline.ps1` 往 store 顶部放两个节点：`SS-Local`（指向这个真服务端）与 `SS-Dead`（指向没人听的 `127.0.0.1:9999`），探测地址设为 `http://cp.cloudflare.com/`。脚本启动应用，在节点页对两行分别点「真实延迟」，回读界面文字与 `store.json` 的 `probes`。

| 判据 | 证据（`offline-accept.txt`） | 结果 |
|---|---|---|
| 出厂没有测量记录 | `probe before SS-Local: none` | **通过** |
| 不启动主内核，点一下就量出数 | `pressed 真实延迟 below 586 at 668,772` → 界面 `SS-Local \| Shadowsocks \| 127.0.0.1:8388 \| TCP \| 539 ms · 刚刚` | **通过** |
| 结果以「真实延迟」身份落盘 | `probe after SS-Local: "ss-offline-local-1": { "delay_ms": 539, "at": 1795499889, "kind": "real" }` | **通过** |
| 坏节点失败得诚实 | `SS-Dead` → 界面 `经代理请求返回 HTTP 503` → `"ss-offline-dead-1": { "delay_ms": null, "kind": "real" }`（测不到也记下来） | **通过** |
| 主内核在跑时这排按钮退场 | `kernels: sing-box#2480,xray#628` → `real delay buttons while running: 0` | **通过** |
| 事后不留痕 | `dir probe-*.json` 为空、无 xray/sing-box 残留进程、`ProxyEnable=0` | **通过** |

**三个设计理由**：
- **临时内核是一次性的，不是第二个应用。** `engine/temp.rs` 每次自己挑两个空闲端口、渲染一份只含该节点的配置（`mode = Global`，`nodes` 只有它一个）、写进 `configs/probe-<纳秒>.json`、起 `engines/<内核>.exe`，拿到数就 `kill` + 删文件。`Cleanup` 带 `Drop`，所以任何一个 `?` 提前返回都不会留下跑着的内核或临时配置（已用 `dir` 核对）。
- **拒绝 ≠ 失败。** 命令先把「内核正在运行」「节点不存在」「所选内核不支持这个协议」这类**没测**的情况退回去（不写记录），只有「内核起来了、请求失败了」才写 `delay_ms: null`。这和 §26 出口 IP 是同一条原则：没发生的测量不能覆盖上一次真的数字。
- **用配置里的内核，而不是写死 Xray。** 选 sing-box 的用户测 hysteria2/tuic 节点时，Xray 根本没有对应出站；所以临时内核按 `settings.last_engine` 走，并在起内核之前用 `validate_node()` 把不支持的协议拦下来，报错和首页启动时那句一模一样。

**四个坑**：
1. **`Global` 模式仍然会写一条路由规则。** 想「配置里没有 rules」是做不到的：`xray_routing_rules`/`singbox_routing_rules` 在 Global 下正好写一条兜底（Xray 叫 `outboundTag`、sing-box 叫 `outbound`，都指向 `proxy`），这条兜底正是保证探测不会绕过去走 `direct` 的东西；测试断言的是「恰好一条、指向 proxy、没有用户匹配器」。
2. **节点列表会把屏幕外的行从 UIA 树里拿掉。** 验收第一版把两个测试节点追加在 10 个节点末尾，`Row-Top` 读到 2863，按它点等于点到屏幕外；把测试节点放到 store 顶部后一切正常。真实用户场景没问题（他们滚到哪就在哪看），但验收必须让被测行看得见。
3. **死的 shadowsocks 节点不会「连接失败」，而是 HTTP 503。** Xray 对连不上的出站回一个 503，所以错误文案是「经代理请求返回 HTTP 503」而不是超时；这条同样证明请求真的走了隧道（否则直连 `cp.cloudflare.com` 会 204）。
4. **主机上的测试服务端会被当成「内核」。** 验收脚本用 `Kernels` 数进程，本机的 `sing-box.exe` 服务端也会被数进去（`sing-box#2480,xray#628`）；判断「主内核在不在」要看那条 xray 记录，别数总数。

**一句实话**：本节证明「临时内核真的起得来、探测真的走它的隧道、失败真的被记下来、事后真的不留痕」，不证明它比 539 ms 这个数字更快或更准——`539 ms` 里包含一次本机 shadowsocks 中转与一次公网 204，绝对值没有意义，有意义的是「同一条链路下它是唯一把隧道算进去的数字」。

## 44. 换代理模式也要说一声：三个按钮落盘后，内核还按老表在跑（2026-11-24，云电脑 cloudpc-test）

**要证的事**：设置页把「代理模式」从「规则」改成「全局」并保存时，如果内核正在跑，界面要直说内核还用着旧的路由表；点提示里的按钮之后，新内核真的按新表起来（`configs/xray.json` 里的路由规则数从 3 条变成 1 条），提示消失；再改回「规则」并重启，表恢复成 3 条。

**验法**：

```bash
bash /d/tmp/shots/mode-accept.sh
```

`prep-mode2.ps1` 先把 store 归位（`mode = rule`、`system_proxy = true`，顺手清掉上一节残留的 `ss-offline-*` 节点，并把 `last_node_id` 指回一个真的存在的节点）。脚本启动应用、首页点「启动」、读当前渲染出的路由规则数，再去设置页点「全局」、保存，读提示文字与 store，点「用新设置重启内核」，重新读 pid 和规则数，最后改回「规则」重启一次。

| 判据 | 证据（`mode-accept.txt`） | 结果 |
|---|---|---|
| 内核在跑，旧表有 3 条规则 | `kernels: xray#7164`、`routing rules before: 3` | **通过** |
| 保存后立刻点名 | `store mode after save: global` → `stale: 内核还在用旧设置：代理模式`、`item mode: True` | **通过** |
| 旧内核没被偷偷换掉 | `routing rules while stale: 3`（保存只写意图） | **通过** |
| 点按钮真的重启 | `pids before=7164 after=2552` | **通过** |
| 新表生效 | `routing rules after restart: 1`（全局模式一条兜底） | **通过** |
| 提示自清 | `stale after restart: 0` | **通过** |
| 改回「规则」再重启，表恢复 | `stale back: 1` → `routing rules restored: 3` | **通过** |
| 全程代理没掉 | `proxy after restart: ProxyEnable=1 ProxyServer=127.0.0.1:7890`；停止后 `ProxyEnable=0` | **通过** |

**三个设计理由**：
- **模式由内核自己报，界面不回读设置。** `EngineStatus.mode` 和端口、日志级别、DNS、局域网、多路复用、分片走同一条路：`Running` 记下启动时用的值，`start()`/`status()` 都带着它。界面拿「已保存的设置」和「内核自报的值」比，才不会出现「刚保存就说已经生效」的谎话。
- **一句话列全所有落后项，而不是每条一个提示。** `staleItems` 按面板顺序拼（端口 → 日志级别 → 局域网 → DNS → 多路复用 → 分片 → 代理模式），用户一次就知道要重启一次解决哪些事。
- **提示的清除只认 `started_at_ms`。** 重启由谁发起都行（提示按钮、首页「重启」、托盘），新的 `started_at_ms` 一到，提示自己消失；不需要在每个入口手工清状态。

**四个坑**：
1. **`last_node_id` 可能指向已经不存在的节点。** 第一次跑时按钮点了毫无反应：`reapply()` 用的是设置里的镜像，而镜像里存着上一节清理时删掉的 `ss-offline-local-1`，`apply` 于是要求启动一个不存在的节点并抛错，错误只落在提示组件内部的 `role="alert"` 里。修法是先问内核（`status.node_id`，§35 就有了），镜像只当轮询还没回来时的兜底。
2. **三个模式按钮是普通 `Button`，`ItemStatus` 才是选中态。** 名字是「规则 / 全局 / 直连」，用 `InvokePattern` 能点动；判断当前选中不能看颜色，要看 `ItemStatus`。
3. **渲染出的配置里「全局」并不是「没有 rules」。** 全局模式正好一条兜底规则（`outboundTag` 指向 `proxy`），所以判据是「3 → 1 → 3」，不是「3 → 0 → 3」。
4. **验收脚本自己的启动顺序会骗人。** 计划任务建好不等于跑起来：`mode-accept.sh` 第一版忘了 `schtasks /run /tn xmmode`，日志文件根本没生成，界面却一切正常；脚本现在 `xmapp` 之后 `sleep 10` 再跑巡检任务。

## 45. 测试地址只对 sing-box 有意义：改了就说明，重启才生效（2026-11-24，云电脑 cloudpc-test）

「测试地址」(`Settings.test_url`) 是 sing-box 的 `urltest` 分组用的探测地址。它只在 sing-box 内核里出现——Xray 的渲染器根本不读它。所以这条提示必须**只在 sing-box 运行时**出现，否则就是在骗用户；而且它和 §37–§44 一样，保存只算「记住了」，重启内核才真正用上。

顺带修掉两个真 bug：**带 geo 规则时 sing-box 根本起不来**（下面第四节），以及**端口刚被上次内核用过时会被误报成「另一个代理客户端还在跑」**。

**验法**：`bash /d/tmp/shots/testurl-accept.sh`（部署最新 exe → 起 sing-box → 改测试地址 → 保存 → 重启 → 改回 → 重启 → 停止 → 退出）

| 判据 | 实际（`C:\Users\Administrator\testurl-accept.txt`） | 结果 |
| --- | --- | --- |
| 起来的是 sing-box，配置文件在写 | `kernels: sing-box#2288`；`config probe url before: http://www.gstatic.com/generate_204` | **通过** |
| 本地 geo 规则集已就位，没有远程规则集 | `config remote rule sets: 0/1` | **通过** |
| 改完保存，设置里是新值 | `test url typed: http://cp.cloudflare.com/`；`store test url after save: http://cp.cloudflare.com/` | **通过** |
| 提示出现，并且点名是测试地址 | `stale: 内核还在用旧设置：测试地址`；`item test url: True` | **通过** |
| 保存只算记住，内核还是旧地址 | `config probe url while stale: http://www.gstatic.com/generate_204` | **通过** |
| 一键重启真的换了内核 | `sing-box pids before=6620 after=4760` | **通过** |
| 重启后配置文件里是新地址 | `config probe url after restart: http://cp.cloudflare.com/` | **通过** |
| 提示自己清掉 | `stale after restart: 0` | **通过** |
| 改回去再重启，地址回到原值 | `config probe url restored: http://www.gstatic.com/generate_204`；`VERDICT listed/restarted/applied/restored: True/True/True/True` | **通过** |
| 收尾干净 | `after stop: ProxyEnable=0`；`kernels after stop:` 空 | **通过** |

### 顺带修的第一个真 bug：sing-box 带 geo 规则起不来

这条线索是三层层剥出来的，每一层都是上一层失败暴露的：

1. **`FATAL[0000] start service: initialize router: parse rule[0]: geosite database is deprecated in sing-box 1.8.0 and removed in sing-box 1.12.0`**
   `src-tauri/src/engine/render.rs` 给 sing-box 也写了 Xray 风格的 `"geosite"` / `"geoip"` 字段。默认规则表里就有一条 geosite，所以**只要用户切到 sing-box，内核必然在启动时死掉**，而界面只会说「内核在 8 秒内没有打开控制端口 9090」——用户完全看不出是规则的问题。
2. **改成远程规则集后又 `unexpected HTTP response status: 404`**
   sing-box 下载规则集走默认出站，也就是那个占位节点 `example.org:443`。加 `"download_detour": "direct"` 让下载走直连才拿到 200。
3. **加完 detour 仍然卡住**：日志停在 `dns: lookup succeed for cdn.jsdelivr.net: 104.16.179.112 … 2a04:4e42:200::485`——解析先给 IPv6，而云电脑没有 IPv6 路由，下载就吊在那里，控制端口永远不开。

**最终的定法：不让内核自己上网。** 启动前由应用把需要的 `.srs` 下回来，内核只读本地文件：

- `src-tauri/src/engine/geo.rs`：`pub fn rule_set_candidates(kind: &str, name: &str) -> Vec<String>`（jsDelivr → raw.githubusercontent，文件名 `{kind}-{name}.srs`）、`pub fn is_rule_set_file(path: &Path) -> bool`（头三字节是 `SRS`）、`pub const RULE_SET_SUBDIR: &str = "geo-srs"`；
- `src-tauri/src/engine/runtime.rs`：`fn prepare_geo_rule_sets(dir: &Path, rules: &[RoutingRule]) -> AppResult<()>`，在 `start()` 里写完用户规则集之后、`kind == EngineKind::SingBox` 时调用，逐个补齐缺失的 geo 文件，失败文案 `{kind}:{name} 规则集 下载失败：…`；
- `render.rs` 的声明：有本地目录就写 `{"type": "local", "tag": "geosite-x", "format": "binary", "path": "<dir>/geo-srs/geosite-x.srs"}`；只有纯渲染（测试、预览）时才退回远程写法 + `download_detour: direct`。

中间还踩了一次自己的坑：第一版用 `write_atomic` 写 `.srs`，它按文本写，二进制被转坏，内核报 `flate: corrupt input before offset 10`；改成 `fs::write` + `fs::rename` 之后**旧坏文件仍被当成好的**，因为文本写坏的文件头也还是 `SRS`。所以目录换成了版本化的 `geo-srs`（旧的 `geo` 缓存直接退休）——不猜「这个文件是好是坏」，换目录最省事。

### 顺带修的第二个真 bug：`TIME_WAIT` 被说成「另一个客户端在跑」

改测试地址要重启内核，第一版脚本在同一个端口上连着起两次，就撞上了：

```
混合端口 7890 绑定失败：os error 10013
```

而 `netstat` 里只有一行 `TIME_WAIT 192.168.0.244:7890`——上一个内核刚退出，系统还没放端口。界面却告诉用户「可能是另一个代理客户端还在跑」。`src-tauri/src/net/ports.rs` 的 `ensure_free` 现在先按 300 ms 间隔试三次绑定，还是不行再花 300 ms 连一下那个端口：连得上才说「已被占用」，连不上就说「刚被别的程序用过，系统还没放（通常几十秒）」。

**三个设计理由**：
- **只在 sing-box 时提示。** Xray 的渲染器不读测试地址，那边提示「测试地址变了」是纯噪音；判断条件是 `engine.kind === 'sing-box'`（导出的字面量就是带连字符的 `'sing-box'`）。
- **提示条目不特殊化。** 测试地址接进 §37 那条统一的 `staleItems`，按面板顺序排队尾（端口 → 日志级别 → 局域网 → DNS → 多路复用 → 分片 → 代理模式 → 测试地址），一键重启清空。
- **规则集由应用下、内核只读本地。** 内核自己下载有三个不可控：走哪条出站、先解析 IPv6、失败了只留一行 FATAL。放在应用里就能用现成的镜像回退（`geo.rs` 的同一套候选）、能落盘复用、能给中文错误。

**四个坑**：
1. **输入框在折叠线以下，`ValuePattern.SetValue` 到不了 Vue。** 直接设 DOM 值不会触发 `input` 事件，模型没变、保存下去还是旧值；必须先 `ScrollItemPattern.ScrollIntoView()`，再点它自己的矩形（滚之前的坐标点到的是空气）。
2. **云电脑的中文输入法会吃掉注入的按键。** `keybd_event` 打字母全进了输入法候选，读回来是乱码。改成 `Set-Clipboard` + Ctrl+A + Ctrl+V 粘贴，输入法管不着。
3. **`VERDICT applied` 要在重启后立刻取值。** 第一版在「改回去」之后再判，配置早被恢复成旧地址，于是把真通过判成 False。
4. **配置文件名是 `sing-box.json`，不是 `singbox.json`。** 验收脚本里读错名字，前面几轮一直报 `config probe url: missing`，看起来像内核没写配置。

**一句实话**：这条只证明「保存 ≠ 生效，重启才生效，提示说得清楚」；`8,175` 字节的 `geosite-category-ads-all.srs` 证明本地规则集是真的文件，但**规则命中与否**没有在这里验（那要靠流量去撞一条 ads 域名）。

## 46. geo 数据换了，跑着的内核还得重启才认（2026-11-24，云电脑 cloudpc-test）

**要证的事**：`geoip.dat` / `geosite.dat` 是内核**启动时**读一次的文件。用户在「规则集」页点「更新 geo 数据」时，如果内核正在跑，它手里那份还是旧的；软件必须把这件事说出来，并且给的按钮真能把内核换成新文件。

**验法**：`bash /d/tmp/shots/geostale-accept.sh`

**判据与结果**（全部通过）：

| 判据 | 观察到的证据 |
|---|---|
| 更新前有一个内核在跑 | `kernels: xray#9120` |
| 规则集页能打开 | `nav rulesets: True`，按钮 `浅色 \| 收起 \| 刷新 \| 新建规则集 \| 更新 geo 数据 \| 新建规则集` |
| 下载真的换了文件 | `geo note: geo 数据已更新 · geoip.dat 已更新（15.7 MB） · geosite.dat 已更新（11.0 MB）` |
| 说了实话：内核还在用旧的 | `notice present: True`，文字 `geo 数据已更新，但内核还在用旧的一份` |
| 按钮就在那儿 | `apply button: 重载 geo 并重启内核` |
| 按钮真的重启了内核 | `kernels after restart: xray#7376 (was xray#9120)` |
| 重启后提示自己消失 | `notice after restart: False` |
| 收尾不留内核与代理 | `kernels after stop: none`、`proxy after stop: ProxyEnable=0` |
| 总判 | `VERDICT listed=True restarted=True cleared=True` |

app stderr 同步佐证：托盘行从 `模式 rule · 内核运行中` 重新出现一次（重启），停止后变成 `内核未运行`。

**三个设计理由**：
- **让后端自己报告「换了几个」，不解析自己的文案。** `GeoUpdate` 带 `updated` / `restart_needed`，前端不去猜「哪一行算成功」；`updated` 只在 `installed = true` 处加一，文案怎么写都不影响判断。
- **只有真换了、且内核在跑才提示。** `stale_data_needs_restart(updated, running)`（有单测）——文件本来就是最新时点一次不该冒出「重启」，没内核跑的时候也不需要重启。
- **提示不另起一套。** 复用 `StaleConfig`，和端口/日志级别/局域网/DNS/多路复用/分片/代理模式/测试地址同一种句式、同一个「重启后按 `started_at_ms` 自清」逻辑。

**三个坑**：
1. **geo 数据不小，验收要等。** 两份加起来约 26 MB，云电脑上约 26 秒；验收脚本按 5 秒一次轮询、最多 6 分钟，别按固定 sleep 写。
2. **提示文字和「已更新」是两条独立的文本元素。** 更新完成的那一行先出现，提示条随后才渲染；脚本必须等 `内核还在用旧` 出现再判，不能只看第一行。
3. **`store.json` 里没有 `system_proxy` 键时 `Store-Get` 返回空串。** 那是「没这个键」，不是「读失败」——判据里别把空串当异常。

**一句实话**：这里证明的是「换文件 → 说出来 → 重启后内核拿到新文件」这条链路；**新规则有没有命中流量**没有在这条里验（那要靠撞一条只在新 geo 数据里存在的域名）。

## 47. 刷新订阅会重铸节点 id：前端那份镜像必须跟着重读（2026-11-25，云电脑 cloudpc-test）

**要证的事**：内核在跑的时候刷新订阅，后端会按指纹把「同一个服务器」采纳成新 id（§35，内核不断、store 里 `last_node_id` 换成新 id）。新 id 是这次导入现铸的（`src-tauri/src/import.rs:563` 的 `make_id` = `{prefix}-{纳秒:x}-{序号}`），旧 id 从此不在节点表里。前端 `src/views/SubscriptionsView.vue` 的 `kernelStopped()` 原来在「内核还活着」时提前 `return false`，跳过了 `settings.load(true)`：设置镜像里留着那个已经不存在的 id，**之后任何一次「整份设置回写」都会把它写回后端**，把后端刚做完的采纳覆盖成死 ID。这一条要证的是：补上那一次重读之后，前后两种行为在真机上能分别看见。

**验法**：`bash /d/tmp/shots/47-accept.sh <exe> <label>`。同一台云电脑、同一个假订阅源（`sub-server-b.ps1`：四个节点与上一次同一批服务器、顺序反转 → 指纹相同 → 必然触发采纳），两轮只换二进制：改前是 §46 的产物 `/d/tmp/handover/x-matrix-46.exe`（md5 `ccdc8803a6131d51ac39c80d510b22f8`），改后是本次构建 `src-tauri/target/release/x-matrix.exe`（md5 `bc5f0adc586bfc6f1be053a551839c41`）。流程：把 store 的 `last_node_id` 钉到订阅节点 `机场A · 香港 02` → 节点页那一行「启动」→ 订阅页「刷新」（等 15 秒读完）→ 记录 id / 内核 PID / 提示 → 首页 → **设置页点「保存」** → 回读 store 的 `last_node_id` → 首页「停止」→「启动」。

**判据与结果**（两轮都按同一脚本跑，差异只在二进制）：

| 判据 | 改前（§46 产物） | 改后（本次产物） |
|---|---|---|
| 刷新前记住的节点 id | `vless-18eb0dce938e6b9c-2` | `vless-18eb0ec8bab1fc34-2` |
| 刷新后后端采纳的新 id | `vless-18eb0ec8bab1fc34-2` | `vless-18eb0ee7a322e80c-2` |
| 刷新没打断内核 | `kernels after refresh: xray#6808`（与刷新前同一 PID） | `xray#3832`（同一 PID） |
| 没冒出「内核已停止」 | `stopped notice present: False` | `False` |
| 设置页「保存」之后 store 的 id | **退回旧 id `vless-18eb0dce938e6b9c-2`**，`store id reverted: True` | 仍是采纳后的 `vless-18eb0ee7a322e80c-2`，`reverted: False` |
| 那个 id 还是不是真节点 | `old still a node: False`（表里 8 个节点没有它） | `new still a node: True` |
| 内核此时在跑 | `xray#6808`（还在采纳后的节点上，store 却写着死 id） | `xray#3832` |
| 停止后 store 保留什么 | 死 id `vless-18eb0dce938e6b9c-2` | 活 id `vless-18eb0ee7a322e80c-2` |
| 首页「启动」还能用 | `xray#5644` 起来、`ProxyEnable=1` | `xray#7380` 起来、`ProxyEnable=1` |

补丁本身只动一个文件：`src/views/SubscriptionsView.vue`（12 增 8 删）。`kernelStopped()` 改成先 `await engine.refreshStatus()`、再**无条件** `await settings.load(true)`，最后才判断 `if (!wasRunning || !wasOn) return false` / `return !engine.running`；头顶的 docblock 也改成「后端要么采纳新 id（内核继续跑），要么清空并停内核」。

**三个设计理由**：
- **重读放在判断之前、且无条件。** 后端的两种结局（采纳 / 清空并停内核）都是这一页看不见的写入。想靠「内核是否还活着」推断要不要重读，就会漏掉采纳这一支——内核活着恰恰是镜像已经变了的信号。顺序不能反：先 `refreshStatus()` 拿到内核真相，再 `load(true)` 拿设置真相，最后才算「有没有节点被拿走」。
- **不按名字或指纹在前端自己修 id。** 每次导入必铸新 id，同名节点也是新 id；前端手里没有节点表，任何本地「猜」都会在过滤、重命名、多订阅重号这些情况下出错。真相只有后端知道，前端只做重读。
- **改的是「读」，不是「写」。** 页面没有任何地方需要写 `last_node_id`；只要镜像在刷新后是新的，后续整份 `settings.save({ ...settings.settings })` 与 `engine.reapply()` 自然落在正确的 id 上。这也顺带给 `SettingsView.vue` 的 `store.load()`（同样不带 `force`）提供了正确的输入。

**三个坑**：
1. **简报里「首页下拉选不中、启动报已经不在了」这条症状没有这样复现。** `src/views/HomeView.vue:284-286` 的下拉默认值是 `nodes.items[0].id`，页面从来没读过 `last_node_id`；两轮里下拉都显示第一个节点 `Clip-Test · example.org:443`，刷新后首页 `home alerts` 为空。要观测这个 bug，必须挑一个**会把整份设置回写**的入口：设置页「保存」（`SettingsView.vue:357` 写 `{...draft.value}`）可以；首页「模式」按钮不行——它保存完立刻 `applyLive()`，用下拉里的 `Clip-Test` 覆盖内核并把 `last_node_id` 写成 `Clip-Test`，把要观察的状态当场抹掉。
2. **脚本里的 `$home` 会静默失效。** 它是 PowerShell 只读自动变量（`C:\Users\Administrator`），`$home = Navigate-Robust ...` 不报错也不生效，后面所有首页判据都会变成假的 False。改名 `$onHome` 才有 `home page: True`。另外生成的 `.ps1` 必须是 UTF-8 **BOM** + CRLF：无 BOM 时 PS 5.1 按 cp936 读，中文字符串会把引号吃掉，直接 `ParserError 字符串缺少终止符`。
3. **WebView2 的元素模式不齐，点击要留后路。** 模式按钮（规则/全局/直连）只有 `TogglePattern`、没有 `InvokePattern`，硬调 Invoke 会报 `不支持的模式。`；原生 `<select>` 没有 `SelectionPattern`，只能走 `ValuePattern` 读当前值。行内按钮在行名下方约 160 px（取 `Top >= 行顶` 的最小者），`Has-Named` 会读到陈旧快照，别用它当判据。

**一句实话**：这一条证明的是「刷新后镜像立刻是新的，所以整份回写不会再把死 id 写回去」；死 id 真正让人疼的那一步——下次带 `auto_connect` 启动时日志里那句 `x-matrix: 自动连接失败：节点 … 不存在`（`src-tauri/src/lib.rs:211` 起）——没有单独再跑一轮真机复现，是从 store 里那个「不在节点表里的 id」+ `lookup_node` 的文案推出来的。命令数 81、Rust 单测 377、vitest 98、i18n 758 键 × 3 均不变（纯前端补丁）。

## 48. PAC 自动配置：把「按域名分流」交给系统，但回环和私网必须自己兜住（2026-11-25，云电脑 cloudpc-test）

**要证的事**：S2 给系统代理加第二种接管方式——不只写死一个 `ProxyServer`，还能生成一份 `.pac`（`FindProxyForURL`）并写 `AutoConfigURL`，让 Windows 自己按域名决定走代理还是直连。要证四件事：

1. 开启后注册表**只有** `AutoConfigURL`（`file:///…\x-matrix.pac`），`ProxyEnable=0`、`ProxyServer` 被清空——两种接管方式互斥，不许同时生效；
2. 脚本内容跟着设置走：绕过列表 + 规则里「直连」的域名匹配器 → `DIRECT`，其余 → `PROXY 127.0.0.1:<mixed_port>; DIRECT`；
3. 设置页关掉再开，两条路径来回切都不留残渣，且**不断内核**；
4. 停内核后按快照还原到接管前的样子。

**验法**：`bash /d/tmp/shots/48-pac-accept.sh [exe] [label]`（新增，约 90 行；沿用 `47-accept.sh` 的部署/钉 store/起进程骨架）。它把 store 钉成 `system_proxy=true`、`pac_enabled=true`、`auto_connect=false`、`last_node_id=Clip-Test`，并确保有一条 `domain_suffix=.example.com → direct` 的规则；然后 `schtasks` 在会话 1 里起应用与驱动脚本 `48-pac.ps1`（`mk_48_pac.py` 生成，UTF-8 BOM + CRLF）。驱动流程：节点页行内「启动」→ 13 秒后读注册表三值 / PAC 文件大小 / 用 `cscript //nologo pac-check.js <pac>` 实跑 `FindProxyForURL` → 设置页关 PAC 保存 → 读注册表 + 内核 PID → 再开 PAC 保存 → 再读一遍 → 首页「停止」→ 读还原结果。

`D:\tmp\shots\pac-check.js` 是 cscript 上的 JScript 5.8 harness：自己实现 `dnsDomainIs` / `shExpMatch` / `isPlainHostName` 三个内建，`eval` 脚本后逐 host 打印 `FindProxyForURL` 的返回值；**不**预先替换其他内建函数——PAC 里若用了引擎不给的 API 就会直接报错，这是有意的探针。本次二进制 `src-tauri/target/release/x-matrix.exe`（md5 `2f66e09124a2d5c937e2677c9d7e03ed`，10,466,816 B）。

**判据与结果**：

| 判据 | 结果 |
|---|---|
| 接管前 | `ProxyEnable=0 ProxyServer= AutoConfigURL=`，`kernels before:` 空 |
| 点「启动」后 | `kernels after start: xray#2668`；`ProxyEnable=0`、`ProxyServer=`（空）、`AutoConfigURL=file:///C:/Users/Administrator/AppData/Roaming/com.xmatrix.client/x-matrix.pac` |
| PAC 文件 | `x-matrix.pac bytes=3302`，**非 ASCII 字节 0**（非 ASCII 全部 `\uXXXX`，因为 WinINet 按 ANSI 读 `.pac`，中文规则原样写进去会变乱码） |
| 脚本对域名的判断 | `example.com → DIRECT`、`www.example.com → DIRECT`（`domain_suffix=.example.com` 规则）、`baidu.com → PROXY 127.0.0.1:7890; DIRECT` |
| 本机回环 | `localhost → DIRECT`、`printer → DIRECT`（无点的裸名）、`127.0.0.1 → DIRECT` |
| 私网 / 链路本地 | `10.1.2.3 → DIRECT`、`192.168.1.5 → DIRECT`、`172.20.0.1 → DIRECT`、`172.32.0.1 → **PROXY**`（172.32 不在 172.16–31，反例证明不是「172. 一律直连」）、`169.254.1.1 → DIRECT` |
| IPv6 | `::1 → DIRECT`、`[::1] → DIRECT`（两种写法都认） |
| `.local` | `nas.local → DIRECT` |
| 设置页关掉 PAC 保存 | `ProxyEnable=1 ProxyServer=127.0.0.1:7890 AutoConfigURL=`（切回固定代理、脚本值清空）、`pac=<none>`、**`kernels after pac off: xray#2668`（内核没被打断）** |
| 再打开 PAC 保存 | 又变回 `ProxyEnable=0` + `AutoConfigURL=file:///…`，`bytes=3302`，第二轮 `pac-eval` 与第一轮逐条相同 |
| 首页「停止」 | `kernels after stop:` 空、`ProxyEnable=0 ProxyServer= AutoConfigURL=`、`pac=<none>`（按快照还原） |

**四个设计理由**：
- **互斥而不是叠加。** 固定代理与 PAC 是同一件事的两种说法；同时留着 `ProxyServer` 与 `AutoConfigURL` 时 WinINet 会优先用脚本，界面上却显示「已接管固定代理」，故障时没人能说清是谁在管事。所以 PAC 接管时显式清 `ProxyServer`，固定代理接管时显式清 `AutoConfigURL`，`ProxyState` 里 `auto_config` 为空就表示「这个值本来不存在」，还原时据此删键而不是写空串。
- **脚本先落盘，再指注册表。** 顺序反了就会出现「注册表现在指着一个还没写完的文件」，WinINet 读到半截脚本会按解析失败处理（等价于全局直连，用户看到的是「代理没生效」）。所以 `enable_pac` 先写 `*.pac.tmp` 再 `rename`，最后才写注册表；写注册表前还校验脚本里确实带上了 `PROXY 127.0.0.1:<当前端口>; DIRECT` 这一行，端口对不上直接 `AppError::InvalidInput` 拒绝并且**不落盘、不写注册表**。
- **回环、私网、链路本地永远直连，且不依赖绕过列表。** 这是本轮真机跑出来的缺陷：第一版把「要不要直连」完全交给 store 里的 `proxy_bypass`，而云电脑上那个字段是一段被手工改坏的值（`和http：//cp.cloudfllare.com/`，看得出有人把默认那份 `localhost;127.*;10.*;172.16.*…;<local>` 整段替换掉了）。结果是 PAC 把 `localhost`/`127.0.0.1`/`10.1.2.3` 全送回 `127.0.0.1:7890`——代理自己就监听在这个地址上，形成回环；LAN 地址经出口节点也必然失败。固定代理那条路不受影响，是因为 `<local>` 由 WinINet 自己处理；脚本这条路必须自己说，而且绕过列表是用户可编辑字段，不能当唯一护栏。所以脚本里加了 `isAlwaysDirect(host)` 并在 `isBypassed` 之前无条件调用：`localhost`、无点的裸名、`127.`/`10.`/`192.168.`/`169.254.` 前缀、`172.` 的第二段在 16–31、`::1`/`[::1]`/`fe80`/`fc`/`fd` 前缀、`.local` 结尾一律直连。
- **只写能表达的那一半，剩下的在界面上说实话。** PAC 只会看 URL 的主机和 scheme；规则里的 IP 段、端口、geosite、进程名、规则集都没有对应写法。把这些硬塞进脚本（比如按域名猜 IP 段）比不做更糟。所以 `direct_patterns()` 只取 `enabled && action == Direct` 的三个域名匹配器：`DomainFull` → 精确、`DomainSuffix` → `.suffix`（交给 `dnsDomainIs`）、`DomainKeyword` → `*kw*`（交给 `shExpMatch`）；设置页那行说明写的就是「PAC 只按域名分流，IP 段 / 端口 / 进程类规则在其中不生效」。

**五个坑**：
1. **`<local>` 语义在脚本里没人替你做。** 固定代理路径靠 WinINet 自己把 `localhost`、裸名当本地；PAC 里必须手写（见上一条）。这条如果不修，验收时表现得很像「PAC 没生效」——所有 host 都返回 `PROXY`，看着还挺一致。
2. **`.pac` 必须是纯 ASCII。** 中文规则（例如关键词 `中文`）直接写进去，WinINet 按当前 ANSI 代码页读，到别的机器／别的语言就成了乱码。生成时统一转 `\uXXXX`（测试 `non_ascii_is_escaped_so_the_file_can_be_any_encoding` 守着这条），拉回来的文件 `non-ascii bytes: 0` 才算过。
3. **PAC 引擎是 JScript 5.8，不要用 ES5 之后的 Array 方法。** 第一版 `isBypassed` 用了 `BYPASS_EXACT.indexOf(host)`；WinINet 的引擎没有这个方法，抛异常后被当成「直连」——恰好把「绕过列表里那条坏值」掩盖成「一切直连」。改成显式的 `for` 循环比较。同理，脚本里没有任何一处依赖引擎可能不提供的宿主函数（`.local` 的判断都是自己 `substring` 比出来的）。
4. **开关和按钮在 WebView2 里不是同一种东西。** 设置页的 ToggleSwitch 是 `<button role="switch">`，UIA 树里除了这个按钮还有一个同名 `<span class="switch-label">`，按名字点会点到 span 上、什么都没发生。驱动脚本必须先 `Scroll-To` 把行滚进视口，再取 `Buttons-Named(label)` 里第一个用 `[Ui]::Click` 点中心——`Invoke-Named` 在这里不可靠（和 §47 的坑 3 同源）。另外 PAC 开关是 `:disabled="!draft.system_proxy"`，测试前必须保证「接管系统代理」也是开的，否则点了没反应。
5. **出口 IP 那三条永远是红的。** 测试机不通外网，每次都会留下 `ipv4.icanhazip.com` / `ifconfig.me/ip` / `ipinfo.io/ip` 拉取失败的提示；这是环境，不是缺陷，判据只看注册表与脚本求值结果。

**一句实话**：这一条证明的是「PAC 落地、互斥、还原、以及脚本对各 host 的判定」。没证明的部分：① Windows 真的按这份脚本分流了浏览器的流量（那要用一台能上外网的机器、加一条只走代理的域名去看出口 IP，本机规则禁止我在这台机器上装代理客户端，测试机又不通外网）；② `.pac` 文件在退出应用后不删（只还原注册表），所以应用目录里会留下一个孤儿脚本——下次接管会覆盖它，不影响正确性，但清理逻辑是有意省掉的；③ 内核没跑时拨开关只在界面上提示「下次启动内核生效」，不写注册表。

命令数 81（不变）、Rust 单测 **394**（+17，PAC 生成 12 项 + `sysproxy` 里 PAC 接管 5 项）、vitest **98**（不变）、i18n **764** 键 × 3（+6）。

## 49. HTTP 与 SOCKS 可以分两个端口，但「给别人用的」永远是 HTTP 那个（2026-11-25，云电脑 cloudpc-test）

**要证的事**（S8，`docs/PARITY-PLAN.md`）：

1. 默认不动（`http_port = socks_port = 0`）时，渲染出来的配置**一个字都不变**：还是一个 `mixed` 入站、tag 仍叫 `socks`、端口还是 7890；
2. 设成两个不同端口时，两个入站各听各的：`socks` → SOCKS 端口、`http` → HTTP 端口，系统代理指向 **HTTP** 那个；
3. 校验只在真用到的地方拦：分离后 `mixed_port` 不再是一个监听口，它的值（低于 1024、或等于控制端口）不能拿来否决一次启动；而真正要 bind 的两个端口、以及控制端口仍要 ≥1024 且互不相同；
4. 界面把两件事都说清：设置页能填两个端口并显示**生效值**（`HTTP 7891 · SOCKS 7892`），首页那一行在分离时换成「入站端口（HTTP / SOCKS）」、不分时保持原来的「入站端口」。

**验法**：两个脚本，一个查机器、一个查界面。

- `bash /d/tmp/shots/49-split-accept.sh [exe] [label]`（新增；沿用 §47/§48 的部署骨架）——**三个应用会话**，因为 store 只在启动时读一次：
  - `split`：钉 `http_port=7891`、`socks_port=7892`、`api_port=9090`；
  - `unsplit`：钉 `0/0`、`api_port=9090`；
  - `invalid`：钉 `http_port=9090`（与控制端口相同）、`socks_port=0`。
  每轮由 `49-split.ps1`（`mk_49_split.py` 生成，UTF-8 BOM + CRLF，`-Phase` 参数）驱动：等窗/激活 → 记注册表与内核 PID → 节点页行内「启动」→ 13 秒后记注册表 / 告警 / 把最近 6 分钟内写过、且内容含 `"port"` 的 `*.json` 收进 `cfg-<phase>` 目录 → 首页 → 首页文字 → 「停止」→ 记还原结果。
- `bash /d/tmp/shots/49-ui-accept.sh [label]`（`mk_49_ui.py` 生成；端口可用 `PIN_HTTP`/`PIN_SOCKS` 覆盖）——只查界面：启动内核后走首页与设置页，把带「端口/入站/HTTP/SOCKS」字样的文字、以及窗口里每个非空 Edit 的值记下来，再停止并核对还原。

本次二进制 `src-tauri/target/release/x-matrix.exe`（10,478,592 B @2026-11-25 06:17:47，md5 `78edb76e1e0b8111ae965abbc97e49db`）。

**判据与结果**：

| 判据 | 结果 |
|---|---|
| 默认（`0/0`）的配置形状 | `configs/xray.json`（3924 B）：`xray inbound: type=mixed tag=socks port=7890 listen=127.0.0.1`，**只有一个入站**，与改动前同形同名 |
| 默认时的接管端口 | `ProxyEnable=1 ProxyServer=127.0.0.1:7890`（内核 `xray#2752`） |
| 分离（`7891/7892`）的配置形状 | `configs/xray.json`（4273 B）：`socks` → `port 7892 protocol socks listen 127.0.0.1`、`http` → `port 7891 protocol http listen 127.0.0.1`，两个入站；**没有任何入站听 7890** |
| 分离时的接管端口 | `ProxyEnable=1 ProxyServer=127.0.0.1:7891`（内核 `xray#6376`）——系统代理跟着 HTTP 走，不是 SOCKS |
| 分离时的界面（首页） | `home port texts: 入站端口（HTTP / SOCKS） || 控制端口`（不再是一个「入站端口 7890」） |
| 分离时的界面（设置页） | `HTTP 端口`、`SOCKS 端口` 两个标签 + `留 0 表示与混合端口相同；填成两个不同端口就分开监听，系统代理指向 HTTP 端口` + 生效值行 `HTTP 7891 · SOCKS 7892` |
| 不分时的界面 | 首页仍叫 `入站端口`；设置页生效值行 `HTTP 7890 · SOCKS 7890`（同一个数不撒谎成两个） |
| 非法（`http_port` = `api_port` = 9090） | 节点页告警只有一句 `HTTP 端口与控制端口不能相同`；`kernels after start:` **空**（没起内核）；`reg after start: ProxyEnable=0 ProxyServer= AutoConfigURL=`（**没接管系统代理**）；`configs/xray.json` 还是上一轮那份，没被重写（拒绝发生在渲染之前） |
| 停止后 | `kernels after stop:` 空、`reg after stop: ProxyEnable=0 ProxyServer= AutoConfigURL=`（按快照还原） |

**四个设计理由**：

- **生效端口只有一处决议。** `Endpoints::new(mixed_port, http_port, socks_port, api_port)` 把 `0 = 跟混合端口一样` 这条规则收进 `resolve_port`，并对外只给三个数：`http_port` / `socks_port` / `proxy_port()`。改之前 `mixed_port` 被六个地方各读一次（渲染、接管、订阅抓取、测速、临时内核、诊断），只要有一处留旧值，界面就会「显示 7891、实际接管 7890」。现在渲染器、接管、预检、订阅、测速全从同一个 `Endpoints` 取，`mixed_port` 只作为回退基值存在。
- **tag 不许改，只加一个。** 分离后 SOCKS 仍在 `socks` tag 上，HTTP 新开 `http`；内核路由规则里引用 `inboundTag: "socks"` 的那部分（用户以前配的规则、默认规则）不会因为这次分离而失效。sing-box 的 SOCKS 入站保留 `udp: true`（SOCKS5 客户端指望 UDP ASSOCIATE 还能用），HTTP 入站没有 `udp` 键；Xray 的 http 入站保留 `sniffing.destOverride = ["http","tls"]` 且 `allowTransparent: false`。
- **「给别人用的端口」一律取 HTTP 那个。** 系统代理的 `ProxyServer`、PAC 里的 `PROXY host:port`、订阅抓取、真实延迟探测都是 HTTP 语义；SOCKS 端口的数字填进 `ProxyServer` 会让整套代理看起来「已接管但连不上」。所以 `proxy_port()` 返回 `http_port`，不分时它恰好等于 `mixed_port`，调用点的代码不用分叉。
- **`mixed_port` 降级成基值之后，校验也要跟着降级。** 分离后没有进程 bind `mixed_port`，此时还拿它低于 1024 去拦启动，等于「因为一个没被使用的数字拒绝一次完全合法的启动」。真机验收里就用 `http=9090` 证明了相反的那一条：真正冲突的端口会被拦（`HTTP 端口与控制端口不能相同`），且拦在内核启动与系统代理接管之前。单测 `a_leftover_mixed_port_cannot_block_a_split_start` 同时守住两边（`Endpoints::new(80, 7891, 7892, 9090)` 通过、`Endpoints::new(80, 0, 0, 9090)` 报错）。

**五个坑**：

1. **「内核还在用旧设置」必须比生效值。** 设置页原来只比 `saved.mixed_port !== status.mixed_port`；加了两个新字段后若照抄成 `saved.http_port !== status.http_port`，**默认安装会永远显示「陈旧」**——store 里是 `0`（表示跟随），status 里是已经决议过的 `7890`。正确做法是先 `saved.http_port || saved.mixed_port` 再比（`src/views/SettingsView.vue:104` 一带）。
2. **`<input type="number">` 的值在 UIA 里读不到。** 驱动脚本的 `Edit-Values` 只拿到绕过列表、分片长度/间隔、测试地址、UA、DNS 六项，三个端口框一个都没有——WebView2 把数字输入暴露成自绘控件，`ValuePattern` 拿不到当前值。所以「输入框里显示 7891」这件事没有机器证据，界面证据只有三样交叉：两个标签存在、生效值行 `HTTP 7891 · SOCKS 7892`、以及配置文件/注册表里真的是 7891。
3. **导航签名要挑页面独有的。** `Navigate-Robust '首页' 'sing-box'` 会**假通过**：节点页也有一个 `sing-box` 按钮。第一轮三阶段的 `home texts` 抓到的其实是节点列表，`stop clicked: False` 也是因为人根本不在首页（内核一直跑着没收）。换成首页独有的 `真实延迟` 后一次就对，`stop clicked: True`、`kernels after stop:` 空。§48 那次没暴露这个问题，只因为当时只读注册表、没读首页文字。
4. **三个阶段必须是三个应用会话。** `settings.load()` 只在启动时读一次 store；会话内改盘上的 store 不会进内存。想验「换端口重新生效」，只能退出应用、改文件、再起——这也是为什么脚本里 `pin()` 之后要 `xmquit` 一次。
5. **配置文件不止一个地方。** 正式配置在 `%APPDATA%\com.xmatrix.client\configs\<kernel>.json`，一次性探测（真实延迟）的临时内核配置在 `%TEMP%`。扫的时候两处都要扫，并且按「内容含 `"port"`」过滤，否则会把 `store.json` 也当成配置收走。

**一句实话**：这一条证的是「端口决议、两个渲染器的形状、接管跟着 HTTP、校验拦在渲染之前、以及界面上两个分支的文字」。没证的：① 真正的 HTTP / SOCKS 请求能不能穿过这两个入站（测试机不通外网，只能看配置和注册表）；② sing-box 的分离渲染只有单测 `split_inbounds_give_socks_and_http_their_own_listeners`，没在真机上起过 sing-box 分离态；③ 半分离（`http=7891, socks=0`）也只有单测 `endpoints_resolve_zero_split_ports_to_the_mixed_port` 守着，真机没跑过这一种组合。

## 50. 强调色：六个预设加一个自定义，默认那套一个字节都没动（2026-11-25，云电脑 cloudpc-test）

**要证的事**（S10，`docs/PARITY-PLAN.md`）：

1. 默认观感不变：没有任何 `xm.ui.accent` 键的全新配置启动后，主按钮/选中态还是改动前那套 indigo（浅色 `#5b5bd6`、深色 `#8f8ff8`）；
2. 六个预设各给两档（浅/深）真的换了色，不是只换了按钮标签；
3. 自定义色（`#rrggbb`）能生效，并且不属于任何预设时六个预设按钮全部 `Off`；
4. 「恢复默认」把强调色拉回 indigo，不留自定义的内联变量；
5. 选择活过一次重启（强调色存在 WebView 的 `localStorage` 里，不在 `store.json`）。

**验法**：

- `bash /d/tmp/shots/50-accent-accept.sh [exe] [label]`（新增）——**两个应用会话**：`a` 走全套操作，`b` 只看重启后还在不在。`a` 开始前先 `rmdir` 掉 `%LOCALAPPDATA%\com.xmatrix.client\EBWebView\Default\Local Storage`，因为升级用户正是「没有这个键」的状态，不清掉就验不了第 1 条。
- 驱动是 `50-accent.ps1`（`mk_50_accent.py` 生成，UTF-8 BOM + CRLF，`-Phase a|b`）：导航到设置页（签名 = `设置` + 唯一的 `保存`）→ 滚到色板 → 每一步之后 `Snap` 一张图，并把六个 swatch 与三个主题按钮的 `aria-pressed`（UIA 的 `TogglePattern`）读成 `On/Off`。
- 证据是像素：`capbmp.ps1` 用 `CopyFromScreen` 存 **24 位 BMP**（不是 PNG，PNG 调色板会把纯色改掉），`bmpstat.py` 逐像素数出指定十六进制的精确个数。于是「按钮变紫了」是一个数字，不是印象。

**判据（`label=final`，exe 10,481,152 B，md5 `dd36d82a50a89d55a47485d52acc01c9`）**：

| # | 检查 | 观察 |
|---|------|------|
| 1 | 全新配置首启 | `跟随系统`=On → 解析成浅色，主色 **4886 px `#5b5bd6`**、violet swatch 948 px → 与改动前的 indigo 逐像素一致 |
| 2 | 点「浅色」 | `浅色`=On、`深色`=Off，**4888 px `#5b5bd6`** |
| 3 | 点 violet | `violet`=On、`indigo`=Off，**5181 px `#7c3aed`** |
| 4 | 点「深色」 | `深色`=On，**4893 px `#a78bfa`**（violet 的深色档） |
| 5 | 输入 `#0ea5e9` → 应用 | **3644 px `#0ea5e9`**，六个预设全 `Off`（自定义不属于任何预设） |
| 6 | 点「恢复默认」 | `indigo`=On，**4896 px `#8f8ff8`**（当前是深色档） |
| 7 | 再点 violet | `violet`=On，**5196 px `#a78bfa`** |
| 8 | 重启（新进程） | `violet`=On、`深色`=On，**4893 px `#a78bfa`** → 持久化成立 |
| 9 | 门槛 | `npm run check` 全绿（vitest **113 passed** / 11 文件）、`check-design.py` 0 error 0 warning、`cargo test --lib` **402 passed**、IPC **81**（未新增）、i18n **778** |

色板常驻像素说明：每个 swatch 用它自己那一档的颜色画（浅色档约 948–950 px、深色档约 959 px），所以查「别的预设」的颜色时，总能稳定数到这一份；判断当前强调色要看的是 3600–5200 px 那一档。

**设计理由**：

1. **只覆盖四个变量**（`--accent` / `--accent-hover` / `--accent-soft` / `--accent-contrast`），其余颜色全部由它们派生。一个强调色不会把成功/警告/危险带歪，也就不会出现「选了绿色，失败提示变绿」这种事故。
2. **预设写进 CSS、自定义写内联**，两条路都汇到同一个 apply：`:root[data-accent="…"]` 与 `:root[data-theme="dark"][data-accent="…"]` 各一块；自定义色由 JS 写 `--accent*` 内联变量，切回预设时 `removeProperty` 清掉。这样切换不会残留上一套的内联值（否则 CSS 块永远被内联压住）。
3. **对比度当场算出来**：自定义色用 `relativeLuminance` + `contrastRatio` 按 WCAG 2.x 算与文字的比值，<4.5 就拒绝并把提示改成告警色。不替用户挑色，但不让主按钮上的字看不清。
4. **存 `localStorage`，不进 `store.json`**：强调色是这台机器上的界面偏好。`store.json` 会跟着 S6 的 WebDAV 备份走，把界面偏好一起同步到另一台机器是越权的。
5. **indigo 的四个值逐字节沿用旧值**，`src/services/accent.test.ts` 还直接 `readFileSync` 解析 `src/styles/tokens.css` 做双源比对（防止 CSS 与 TS 各写一份悄悄漂移）。所以老用户升级后看到的是同一套颜色。

**坑**：

1. **`恢复默认` 在整棵树里有 5 个同名 Button。** 展开的高级项里还有两个「恢复默认」（热键与清理各一个），第一个在 `y=-2043`（滚出视口）。按名字取第 0 个会点到屏幕外或别处——**第一轮就是这么假失败的**：`pressed after reset: indigo=Off`、屏幕上仍是自定义色，看起来像产品 bug。改成「在与唯一的 `应用` 按钮同一行、且在它右边」的那个才对。
2. **`Scroll-To` 返回的是 `[pscustomobject]{CX,CY}`，不是 AutomationElement。** 对它取 `.Current.BoundingRectangle` 不报错、得到 `0,0,0x0`，于是 `[Ui]::Click(0,0)` 点了标题栏，日志写成 `rect=0,0,0x0 click=0,0` 才看出来。要么用它的 `CX/CY`，要么重新 `FindAll` 拿元素本身（要 `SetFocus` 时必须拿元素）。
3. **`<input type="number">` 的值 UIA 读不到**（§49 已记），自定义色的 Edit 更绕：它的 `Name` 是 placeholder `#5b5bd6`、`Value` 为空，所以定位靠「Name 匹配 `#[0-9a-fA-F]{6}`」，写值靠 `ValuePattern.SetValue` 再回读校验（`after SetValue: #0ea5e9`）。
4. **验「默认观感」必须先清 WebView 的 `Local Storage`**，否则上一次跑留下的 accent 键会让这一条无从证明——第一轮报告里 `default.bmp` 只有 `#8f8ff8` 就是因为上一轮把主题留在了深色、把强调色留在了 indigo。
5. **截图比对要用 BMP。** PNG 的调色板/有损压缩会把 `#5b5bd6` 这类纯色变成 ±1 的近似值，逐像素断言就立不住；`capbmp.ps1` 存 24 位 BMP，`bmpstat.py` 用 `struct.unpack_from('<IiiHHIIiiII', data, 14)` 读头（`bpp=header[4]`、`compression=header[5]`；写成 `[6]/[7]` 会报 `compression=2835` 这种离谱值）。
6. **色板在页面靠下的位置，`ScrollItemPattern.ScrollIntoView()` 之后 rect 才有效**；不滚就取 rect 会拿到负坐标或 0 宽。

**一句实话**：这一条证的是「默认观感不变、六个预设两档都换到了、自定义色生效、恢复默认干净、选择活过重启」。没证的：① 只在这台 Windows Server 2022 的 WebView2 上验过，没验 HDR 与系统级高对比度模式；② 六个预设的具体色值是我按对比度挑的，没有跟 v2rayN / Clash Verge 的主题逐色对齐；③ 强调色对第三方的图表组件只做到「跟着重取 token」（`TrafficChart.vue` 里 `void ui.resolvedTheme` + `void ui.accentVersion`），没有逐像素验图表线条的颜色。

## 51. 进程选择器：把「手打 chrome.exe」换成从真机进程表里挑（2026-11-25，云电脑 cloudpc-test）

**要证的事**（S11，`docs/PARITY-PLAN.md`）：

1. 规则编辑器在 `process_name` 匹配器下多出「选择进程」，点开能列出**这台机器上真实运行**的进程（不是 mock、不是固定表）；
2. 搜索框能按名字把列表收窄，且收窄后剩下的是被问的那个；
3. 点一行就把名字写进编辑器的值域，不需要再手打；
4. 过滤到零行时界面说「没有匹配的进程」，不是空白一片；
5. 关掉选择器不会连坐半填的规则（两层弹窗各自收口）。

**验法**：

- `bash /d/tmp/shots/51-proc-accept.sh [exe] [label]`（新增）——把 store 钉成**只有一条** `process_name=chrome.exe` 规则、`groups=[]`，于是路由表只有一行，`编辑` 不歧义；`system_proxy` / `pac_enabled` / `auto_connect` 全 false，全程不起内核、不碰代理。
- 驱动是 `51-proc.ps1`（`mk_51_proc.py` 生成，UTF-8 BOM + CRLF）：导航到路由页（签名 `路由` + `新增规则`）→ 点规则行的 `编辑` → 点 `选择进程` → 数列表行数（行名形如 `chrome.exe (12)`，按 `.+ \(\d+\)` 判）→ 在搜索框（唯一的 Edit，Name 就是 placeholder `按名字过滤，例如 chrome.exe`）里写 `x-matrix` → 再数一遍 → 点剩下的那行 → 用 `ValuePattern` 回读编辑器所有 Edit 的 `Name`/`Value`；随后再开一次选择器、填 `zzzznosuchprocess`，在整棵树里找 `没有匹配的进程` 这段文字；最后 `关闭` 选择器、`取消` 编辑器。
- 判定靠日志里的数字与回读值，不靠「看起来像」。

**判据（`label=s11b`，exe 10,511,360 B，md5 `fc01826477a1ef4fe075eaca5ee01afa`）**：

| # | 检查 | 观察 |
|---|------|------|
| 1 | 路由页 → `编辑` | `routing page: True`、`click edit: True`，规则编辑器打开、里面出现 `选择进程` |
| 2 | 点 `选择进程` | `click picker: True`，弹窗列出 **57 行** |
| 3 | 列表是真实进程 | 前 10 行 `AggregatorHost.exe (1) | ais.exe (1) | aiuse-agent-daemon.exe (2) | AppMarketSvc.exe (2) | blnsvr.exe (1) | ChsIME.exe (1) | clink_agent.exe (1) | clink_agent_data.exe (1) | clink_agent_device.exe (1) | clink_service.exe (1)` —— 都是这台测试机上的东西 |
| 4 | 搜索 `x-matrix` | `rows after filter: 1`、`filtered rows: X-Matrix.exe (1)`（57 → 1） |
| 5 | 点该行 | 编辑器回读 `[名称]=proc picker test [匹配内容]=X-Matrix.exe` —— 名字写进值域了 |
| 6 | 过滤到零行 | `rows with nonsense filter: 0`、`empty state text shown: True`（界面显示 `没有匹配的进程`） |
| 7 | 关选择器再关编辑器 | `close picker: True` → 编辑器仍在 → `close editor: True`（两层各自收口，半填的规则没被连坐关掉） |
| 8 | 门槛 | `npm run check` 全绿（`architecture ok (65 files checked)`、contract up to date、vitest **116 passed** / 12 文件）、`cargo test --lib` **405 passed**、IPC **82**（+1 条 `list_processes`）、i18n **784** 键 |
| 9 | 收尾 | `cleanup.sh` → `ProxyEnable REG_DWORD 0x0`、`tasks-above-should-be-empty`；全程未起内核、未写系统代理 |

**设计理由**：

1. **一个可执行名一行，pid 只做计数与 tooltip。** 规则键的是名字（`chrome.exe`）而不是 pid；chrome 同时开十几个进程，按 pid 列就是十几行噪声。归并在 `sysproc::group()` 里做纯函数（大小写不敏感、保留首次拼写、pid 升序去重、按小写名排序、原名破平），三条单测不需要 Windows 也不用起进程。
2. **枚举只在 Windows 上实现，非 Windows 明确报错。** 别的平台返回 `AppError::Internal("进程列表当前只有 Windows 实现")`，而不是空表——空表会被读成「这台机器没有进程」，那是没人能处理的谎话。同理快照失败是 `AppError::Io("读取进程快照失败：…")`，句柄用 `Drop` 关（提前返回也关得掉），pid 0（System Idle，没有可执行文件）与空名一律跳过。
3. **点行只写值，不提交。** 保存仍是第二次明确点击：用户可以挑完再改名，也可以反悔取消。
4. **选择器是第二个弹窗，Escape 先关它。** `onEditorClose()` 先看 `pickerOpen`：选择器开着就只关选择器，半填的规则留在原地；只有选择器已经关了，Escape 才关编辑器。
5. **界面上写清这句话**：sing-box 用 `process_name` 字段（本项目就是这么下发的），Xray 的 `process` 匹配**取决于内核版本与平台、本项目没在真机验过**。宁可让用户知道哪一半没证，也不假装两个内核一样。

**坑**：

1. **`Buttons-Named '编辑'` 的 `.Count` 打出空串**：PowerShell 只有一个匹配时会把数组解包成单个 `AutomationElement`，`.Count` 不存在 → 日志里 `edit buttons:` 是空的。这不是产品问题（`Click-Named` 走 `Scroll-To` 另一条路，`click edit: True`），但别拿这行空白当「按钮不存在」。
2. **进程行名带 ` (n)` 后缀**，判定列表行要用 `-match '.+ \(\d+\)'`，点行得把**完整名字**（含 ` (1)`）传给 `NameProperty` 条件，只传 `X-Matrix.exe` 匹配不上。
3. **输入框的 UIA `Name` 是 placeholder**，所以驱动靠 `按名字过滤，例如 chrome.exe` 这段文案定位搜索框——**改文案就会让驱动失效**，这一条写进 `docs/HANDOVER.md` 的坑列表。
4. **`reg query "…\Internet Settings" /v …` 经 ssh 进 cmd 时引号会被吃掉**，回报 `错误: 无效语法`。末态改由 `cleanup.sh` 证明（它引用正确），别在验收脚本里再写一遍。
5. **`szExeFile` 只有 basename**，没有全路径也没有用户名；同名不同程序会被合到一行（这是数据形状的取舍，不是 bug，见设计理由 1）。

**一句实话**：证的是「真实进程表 → 收窄 → 写进值域 → 空态文案 → 两层弹窗各自收口」。没证的四件事：① 进程名全是 ASCII，中文/非 ASCII 进程名没验；② 没有走「挑完保存 → 重开规则看值是否留存」（脚本以取消收尾，规则没落库），「选完不自动提交」也只是从「编辑器还开着 + 取消收尾」推出来的，没单独断言；③ `group()` 只把同名合并，没列路径/用户，同名不同程序在界面上分不开；④ Xray 运行期是否真按 `process` 匹配没验（内核版本相关），界面已经如实写了这一条。

## 52. 回退组与负载均衡组：内核没有这两种出口，就由本进程看着表去喂选择器（2026-11-25，云电脑 cloudpc-test）

**要证的事**（S9，`docs/PARITY-PLAN.md`）：

1. sing-box 下 `fallback` 组：第一个成员不可用时，内核自己报告的当前出站会落到下一个健康的成员，并且落定后不再抖；
2. sing-box 下 `load-balance` 组：健康成员之间按时间轮换「现在走谁」，轮换在内核里真的发生了（读内核自己的 `now`，不是读我们的日志）；
3. Xray 下这两种组如实降级成静态副本，界面把差异说出来（不回退、不轮换）；
4. 两个新类型能从 Clash yaml 导入（不被悄悄降级成 url-test）；
5. 不新增 IPC 命令、不新增 crate，`select`/`url-test` 的渲染一字不变。

**验法**：

- 起两个本地 shadowsocks 服务（`ss-server.json`，`127.0.0.1:8388` 与 `:8389`，aes-128-gcm / `xm-test`），用 `schtasks /sc once /st 23:59 /it` 在会话 1 里起——**不能用 `start /b`**，它会随 ssh 控制台一起死（见坑 2）。
- `bash /d/tmp/shots/52-group-run.sh [exe] [label]`（新增）：把 store 钉成三个节点（两个指向真服务，`SS-Dead` 指向 9999 死端口）× 两个组（`g-fb` = `fallback`，成员 `[ss-dead-1, ss-local-1, ss-local-2]`；`g-lb` = `load-balance`，成员 `[ss-local-1, ss-local-2]`），`auto_connect=true` 让应用自己起内核，`system_proxy/pac_enabled=false`（这一节只验选择器，不碰代理）。
- 两个会话：sing-box 会话跑 72 秒，每 3 秒用 `GET /proxies/group%3A<id>` 读 `now`（= 内核自己认为当前走的是哪个成员），同时打一行健康度；xray 会话只导航到策略组页，断言那两句说明出现。
- 判定靠内核的 `now` 序列与健康探测数字，不靠「看起来切了」。

**判据（`label=s9c`，exe 10,522,624 B，md5 `b2397c8b92234a54aa180485ec321bc2`）**：

| # | 检查 | 观察 |
|---|------|------|
| 1 | 健康度（`/proxies/<node>/delay`） | `probe ss-dead-1: ERR 远程服务器返回错误: (503) 服务器不可用。`、`probe ss-local-1: delay=99`、`probe ss-local-2: delay=111` |
| 2 | 组渲染的起点是第一个成员 | `t+3s fb=node:ss-dead-1` 之前的第一拍即可见（渲染 `default: node:ss-dead-1`），随即被兜住 |
| 3 | fallback 回退 | `t+3s fb=node:ss-local-1` → `t+72s` 仍是 `node:ss-local-1`（一次回退，之后不抖） |
| 4 | load-balance 轮换 | `t+3s..t+18s = node:ss-local-1` → `t+21s..t+39s = node:ss-local-2` → `t+42s..t+57s = node:ss-local-1` → `t+60s..t+72s = node:ss-local-2`（20 秒一轮、四次真切换） |
| 5 | 应用侧日志 | 5 条：`策略组 g-fb 切到 node:ss-local-1`、`策略组 g-lb 切到 node:ss-local-2`、`切到 node:ss-local-1`、`切到 node:ss-local-2`、`切到 node:ss-local-1`，原因都是「健康探测」 |
| 6 | 界面（sing-box） | 策略组页两行都在：`row fallback group present: 1`、`row rotate group present: 1`；类型下拉读回 `手动选择` 是未编辑态 |
| 7 | 界面（Xray） | `xray static note shown: True`：表格上方「Xray 没有选择器 outbound…」+ 组旁「Xray 没有选择器出口：…不会回退也不会轮换」两句都在 |
| 8 | 不碰代理 | 两轮 `reg` 全程 `ProxyEnable=0 ProxyServer= AutoConfigURL=`；`cleanup.sh` → `ProxyEnable REG_DWORD 0x0`、`tasks-above-should-be-empty` |
| 9 | 门槛 | IPC **82**（+0）、`cargo test --lib` **421 passed**（+16）、`npm run check` 全绿（architecture 65 文件、vitest **116**/12 文件）、i18n **789** 键、`check-design.py` 两视图 0 error 0 warning |

**设计理由**：

1. **不做假开关。** Xray 与 sing-box 都没有 `fallback`/`load-balance` 这种出口，界面上也就不会出现一个「能回退」的假承诺：sing-box 下渲染成原生 `selector` + 由本进程切换；Xray 下仍是选中成员的静态副本，页面明说不回退也不轮换。
2. **决策在应用侧，执行在内核里。** 应用只做两件事：探健康、改 selector（`PUT /proxies/group%3A<id>`，body `{"name":"node:<member>"}`）。切完之后「当前走谁」是内核的回答（读 `now`），所以判据用的是内核的答复而不是我们自己的日志。
3. **轮换按时间，不按连接。** Clash 的 selector 模型只能换「现在走谁」，做不到按连接分摊；20 秒一轮是真能兑现的语义，写在界面提示里（`groups.kind.loadBalance.hint`：「按时间轮换，不是按连接分摊」）。宁可说小，不说满。
4. **探针与手动测速用同一把尺。** watcher 的探针就是「真实延迟」那条路径（同一个 `test_url`、同样 3 秒预算、同样走 Clash API 的 `/delay`），所以界面上的健康与切换依据不会互相打架。
5. **无人健康就不动。** `choose()` 在没有任何健康成员时返回 `None`，selector 保持在原地——随便挑一个上去等于赌，而且会让「回退」变成「跳来跳去」。

**坑**：

1. **store 里节点的枚举名是 PascalCase。** `Protocol`/`Transport`/`Security` 只有 `#[serde(tag = "kind")]`、没有 `rename_all`，所以真名是 `Shadowsocks`/`Tcp`/`None`，写成小写会让**整份文档被判 corrupt**（远端出现 `store.corrupt`、应用以默认值启动、节点和组一个都不剩）。第一轮 `label=s9` 就是这样白跑的。注意 `last_engine`/`mode` 反而都是小写（`xray`/`rule`），两种风格并存。
2. **`start /b` 起的本地服务活不过 ssh 会话。** 用 `schtasks /sc once /st 23:59 /it` 在会话 1 里起，收尾 `schtasks /delete`。第二轮 `s9b` 的现象是「健康探测全失败 → watcher 一动不动」，那是**设计行为**（无人健康就不切），不是 watcher bug。
3. **驱动里的 `sed -n '1,45p'` 会把证据截掉。** watcher 的 5 条日志在这份 53 行的文件末尾，整份读才看得见；日志里的中文在 bash 里显示成 GBK 乱码是显示层的事，文件本身是 UTF-8。
4. **`sing-box#4560` 不是应用的第二个内核**，那是我们起的测试服务器进程；`kernels at start` 列出的是这台机器上所有同名进程。
5. **组改动仍需重启内核才生效**（既有架构：组是渲染期决定的），这次没有改这一点。

**一句实话**：轮换只证到「内核的 selector 被一轮一轮切走、内核自己也认这个 `now`」，**没证**并发连接真的分摊到两台服务器上（Clash API 做不到，界面也这么写）；Xray 下这两类组不参与任何切换，是设计里的诚实降级。另外「杀掉首选成员」是用一个指向死端口的成员模拟的，而不是真的 kill 一个服务进程。

## 53. 内核能不能自己更新：上游给校验值就核，没给就明说没核（2026-11-25，云电脑 cloudpc-test）

**要证的事**（S3，`docs/PARITY-PLAN.md`）：

1. 设置页能向上游问最新版本，并把「本机是多少」一起说清；
2. 点「更新到最新」真的换掉 `engines/` 里的官方文件，旧文件留成 `.old`，换完自报的版本与上游一致；
3. 内核正在跑、系统代理开着时，更新要先停内核、换文件、用同一个节点重新起、代理恢复；
4. 上游给 sha256 就核对（不符则不落盘、明说差在哪）；上游没给就照样装，但回执里明写「未核对」；
5. 自定义内核路径时按钮必须拒绝，而且**在联网之前**就拒绝；
6. 不新增多余命令（IPC 82 → 84，只加 `kernel_check` / `kernel_install`）、只加 `zip` 与 `sha2` 两个 crate。

**验法**：

- 云电脑到 GitHub 实测只有 **5.5 KB/s**（2,800,406 B / 502.8 s），16.7 MB 的 Xray 包要 ~50 分钟；第一轮按真 GitHub 跑，`kernel_install` 在 120 秒预算里超时，报 `内核压缩包内容读取失败：error decoding response body`（文件没动、内核没停——这本身就是判据 4 的一部分）。
- 为了让「下载 → 校验 → 解压 → 换文件 → 停启内核」这条真链路在可接受时间里跑完，把**测试二进制**里两条 feed URL 原地等长替换（59 / 62 字符，各只出现 1 次）成 `http://127.0.0.1:8080/`，别的字节不动；云电脑上起一个 `TcpListener` 手写 HTTP 服务（`D:/tmp/shots/mirror.ps1`，用 `schtasks /sc once /st 23:59 /it` 在会话 1 里起，收到 `/quit` 才退），它返回**真上游 JSON 形状**与**真官方压缩包**：`xray.zip` 16,697,596 B（sha256 `1262522266337b824f07beb8e1375786b437683b3890105469088f8e17e0a69d`，与官方 `.dgst` 的 `SHA2-256=` 逐位一致）、`sb.zip` 32,891,280 B（sha256 `99185d75d314a07dbba4a130c8ad986cbeb629a07927975636b341ca61f991df`，上游没有任何 digest 资产）。
- `bash /d/tmp/shots/53-kernel-accept.sh [exe] [label]`：三个应用会话，每会话先钉 store 再把引擎换回上一版（xray 26.10.31 / sing-box 1.14.3），否则「检查更新」只会如实回「已是最新」。
  - `xray`：内核在跑、系统代理开（验判据 1–3）；
  - `singbox`：上游无校验值（验判据 4 的后半）；
  - `custom`：`xray_binary` 指向 `C:\Users\Administrator\not-a-kernel.exe`（验判据 5）。
- 判定看五处：设置页说明行、`engines/` 文件的尺寸 + sha256 + mtime、`.old` 在不在、内核 PID 换没换、注册表代理状态；最后在远端直接跑 `xray.exe version` 与 `sing-box.exe version` 核对文件本体。

**判据（xray 用 `label=s3c`，singbox/custom 用 `label=s3g`；exe 10,690,048 B，md5 `4cf343fc21b1dfec8a6ebe8726c9a682`）**：

| # | 检查 | 观察 |
|---|------|------|
| 1 | xray 查版本 | `check result: 最新版本 26.11.9 · 本机 26.10.31`，随后 `install buttons after check: 1` |
| 2 | xray 换文件 | `install result: 已更新到 26.11.9 · sha256 126252226633 · 已核对`；`file after: 34,864,640 B sha256=1ca7a2cf61ba2c5d`；`old file after: 34,555,392 B sha256=d5b55819…`（旧文件进 `.old`） |
| 3 | xray 停→换→同节点重启→代理恢复 | `kernels after: xray#6976`（更新前 #6676，PID 变了）；`reg after: ProxyEnable=1 ProxyServer=127.0.0.1:7890 AutoConfigURL=`；再查一次 → `已是最新`；远端 `xray.exe version` = `Xray 26.11.9` |
| 4 | sing-box 无校验值也照装，但明说没核 | `check result: 最新版本 1.14.4 · 本机 1.14.3` → `install result: 已更新到 1.14.4 · sha256 99185d75d314 · 上游未提供校验值，未核对 ；上游没有提供 sha256 校验文件`；`file after: 82,074,624 B sha256=8f30682e…`；`old file after: 81,987,584 B`；远端 `sing-box version` 1.14.4 |
| 5 | 自定义路径先拒绝、不下载 | `check result: 最新版本 26.11.9 · 文件不存在`；点「更新到最新」→ `自定义路径 | xray 用的是自定义内核路径（C:\Users\Administrator\not-a-kernel.exe），这个按钮只更新内核目录里的官方文件。恢复默认后再更新`；`xray.exe` 仍是 34,555,392 B（没有下载、没有替换） |
| 6 | 不起代理的会话不碰代理 | singbox / custom 两轮 `reg` 全程 `ProxyEnable=0 ProxyServer= AutoConfigURL=` |
| 7 | 收尾干净 | `cleanup.sh` → `ProxyEnable REG_DWORD 0x0`、`tasks-above-should-be-empty` |
| 8 | 门槛 | IPC **84**（+2）、`cargo test --lib` **434 passed**（+13）、`npm run check` 全绿（architecture 65 文件、vitest **116**/12 文件）、i18n **798** 键、`check-design.py` 0 error 0 warning |

**设计理由**：

1. **先拒绝，再联网。** 自定义路径的拒绝发生在任何网络请求之前：那个按钮的语义是「替换内核目录里的官方文件」，用户把路径指到别处之后，按钮就没有可替换的对象，下载了也无处安放。所以它连字节都不该下载。
2. **校验值有多少核多少，不包装。** 上游给 `.dgst` 就核 sha256，不符直接报错且**不落盘**（报错里带上游值与实得值）；上游没给就照装，但回执与说明行明写「未核对」。把「没校验」说成「已校验」是这一行最不该有的假话。
3. **换文件是原子的，旧文件留着。** 新文件先以 `.{name}.incoming` 落在同目录 → 跑 `<incoming> version` 确认它能自报版本 → `promote` 先把旧文件改名 `.old` 再 rename 新文件（rename 失败自动回滚）。探测不过就 `discard`，原文件一个字节都没动。
4. **停内核的顺序照抄 `stop_engine`**：先放代理再停内核，否则系统代理会短暂指向一个已经死掉的端口；重启用原来的节点，失败只写进说明、不回滚二进制——文件已经换成能自报版本的一份，回滚反而可能把用户降回更坏的那份。
5. **两条命令，一个入口。** `kernel_check` 只读（拿不到本机版本就当「未知」而不是报错），`kernel_install` 承担全部副作用；界面因此能先给出「最新 X · 本机 Y」的对照，再让用户决定点不点。

**坑**：

1. **云电脑上 GitHub 只有 5.5 KB/s。** 16.7 MB 要 ~50 分钟，120 秒预算里必然超时，报错是 `内核压缩包内容读取失败：error decoding response body`。看到这个不要以为下载实现坏了——它是 reqwest 在预算耗尽时中断 body 的原文。
2. **`cleanup.sh` 会删掉 home 目录下的 `*.ps1` / `*.bat` / `*.txt` / `*.png`**，所以每次验收都要重推驱动脚本与镜像启动器；镜像目录 `C:\Users\Administrator\mirror\` 里的文件不受影响。
3. **cmd 不认双反斜杠路径。** `del C:\\Users\\...` 静默失败（`dir` 还看得见文件），于是一个上一轮留下的 `stop` 文件让镜像进程在启动瞬间退出，白跑两轮才抓到。给 `del` 用单反斜杠。
4. **镜像的生命周期要能跨会话自证。** 最初用「出现 stop 文件就退」，结果残留文件把新实例立刻关掉；改成收到 `/quit` 请求才退，状态不再跨会话残留。
5. **设置页比窗口长。** 内核行按钮的 UIA 坐标会是 3706 这种屏幕外值，必须先 `Scroll-Row` 把行滚进视口再点；`ScrollItemPattern` 不支持时用 PGDN 兜底。
6. **「检查更新」在两个内核行各有一个。** 按名字点会命中上面那一行（Xray），必须靠行标签定位（`Click-Near-Row`：先对齐行标签，再取同名按钮里 Top 差在 −10..400 的最近一个）。
7. **`.old` 只留最近一份**：再更新一次会把上一个 `.old` 覆盖掉，不保留历史。这次没有为它加编号轮转。

**一句实话**：这次验收里**「从 GitHub 真下载」这一段被本机镜像替代了**——测试二进制只改了两条 feed URL（等长原地替换，其余字节未动），下载的是同一个官方压缩包、走的是同一套解析/校验/解压/换文件/停启内核代码。真 GitHub 路径只验到一面：5.5 KB/s 下 120 秒超时，文件不动、内核不停。未验的还有：GitHub API 的 rate limit / 403 分支、`.old` 的历史保留、以及应用自身更新（About 页）与内核更新的交叉影响。

## 54. WebDAV 云备份：上传的就是导出文件本身，密码只进 Windows 凭据管理器（2026-11-25，云电脑 cloudpc-test）

### 要证的事

1. 「上传到云端」送出去的内容，与「导出配置」写出的文件**逐字节同形**——同一个 `collect()`、同一份 JSON、同一个 `"kind": "x-matrix-backup"` 外壳，WebDAV 只是传输层，不是第二种备份格式。
2. 「从云端恢复」走的是导出文件的恢复路径（`parse_backup` → `apply`），也就是**整体替换**而不是合并。
3. 密码**不进** `store.json`（那份文件会被整份写盘，也会随导出/备份离开本机）。
4. 内核在跑时拒绝恢复：正在跑的内核是按旧配置渲染的，替换 store 之后它会与新配置不一致。
5. 服务器拒绝认证（401/403）、地址不存在（404）、没有目录（409）要落成**一句话**，不是裸状态码。
6. 勾了「走代理上传」但内核没跑时，拒绝而不是偷偷改直连。

### 验法

```bash
bash /d/tmp/shots/54-webdav-accept.sh "" dav1
```

五段会话（每段独立应用进程、独立 store 钉值）：

| 段 | 钉的 store | 驱动做什么 |
|---|---|---|
| push | 内核不跑，`webdav_via_proxy=false` | 填地址/用户名/密码 → 点「保存」→ 点「上传到云端」 |
| restore | 先删掉一个节点（托盘菜单从 5 个节点变 4 个），内核不跑 | 点「从云端恢复」 |
| refuse | 内核**在跑**（`auto_connect` + `system_proxy` 打开，`xray#5692`） | 点「从云端恢复」 |
| auth | 内核不跑 | 密码填 `nope` → 保存 → 上传 |
| proxy | `webdav_via_proxy=true`，内核不跑 | 直接点「上传到云端」 |

服务器是本机手写的 175 行 PowerShell 假 WebDAV（`D:\tmp\shots\dav.ps1`，`TcpListener` 手写 HTTP/1.1，Basic 认证 `webtest:secret`，只认 `/dav/x-matrix-backup.json`，PUT 存盘回 201、GET 回字节回 200、认证不符回 401、`/quit` 退出），日志逐行记 `方法 路径 -> 状态码 字节数 认证`。`dav.bat` 由 `schtasks /it` 在会话 1 起（`ssh` 里 `start /b` 起的进程活不过控制台，§52 已记）。

### 判据与实测

| # | 判据 | 实测（`dav1`） |
|---|---|---|
| 1 | 上传成功且字节数等于导出文件 | 界面 `已上传 4889 字节到 http://127.0.0.1:8099/dav/x-matrix-backup.json`；`dav.log` `PUT /dav/x-matrix-backup.json -> 201 bytes=4889 auth=ok` |
| 2 | 上传内容是备份外壳 | 服务器侧 `backup.json` 4889 B，首行 `"kind": "x-matrix-backup"`，内含 5 个节点（`Shadowsocks`×3、`Vless`×2）与 2 个策略组（`fallback`、`load-balance`） |
| 3 | store.json 里搜不到密码 | `password string present in store.json: False`；同时 `webdav_url http://127.0.0.1:8099/dav/`、`user webtest`、`via_proxy False` 三个字段在 |
| 4 | 恢复是整体替换 | restore 段开始前托盘菜单 `4 个节点`，点完恢复后 `5 个节点`；`dav.log` `GET /dav/x-matrix-backup.json -> 200 bytes=4889 auth=ok` |
| 5 | 内核在跑时拒绝且不联网 | `refuse` 段 `kernels: xray#5692` → 提示 `先停止内核再恢复配置：正在跑的内核还是按旧配置渲染的`；`dav.log` 在 10:49:24–10:51:11 之间**没有任何请求** |
| 6 | 密码错落成一句话 | `dav.log` `PUT … -> 401 auth=[Basic d2VidGVzdDpub3Bl]`（base64 `webtest:nope`）→ 界面 `服务器拒绝认证（HTTP 401）：检查用户名和密码` |
| 7 | 走代理但内核没跑要拒绝 | `proxy` 段提示 `设置了走代理上传，但内核没有运行：先在首页启动内核，或者关掉这个开关`；该时段 `dav.log` 无请求 |
| 8 | 收尾干净 | `ProxyEnable REG_DWORD 0x0`、`tasks-above-should-be-empty`、`credential removed`（`cmdkey /delete:X-Matrix/WebDAV` 之后 `cmdkey /list` 里查不到） |

### 设计理由

1. **只做传输，不做第二种格式。** 上传用导出那条 `collect()`，恢复用导入那条 `parse_backup`/`apply`。两边一套代码，云端那份文件因此也能当成本地导出文件用——反过来也一样。
2. **密码不进 `Settings`。** `Settings` 会被整份写进 `store.json`；把它放进结构体，就等于让密码随配置、随备份一起流动。所以密码单独走 Windows 凭据管理器（target `X-Matrix/WebDAV`，`CRED_TYPE_GENERIC` + `CRED_PERSIST_LOCAL_MACHINE`），`store.json` 里只留地址与用户名。
3. **密码框是「只写」的。** 界面只知道有没有存过密码（`has_password`），不回显、不回读。留空＝沿用旧的，填新值＝覆盖，显式填空＝删掉——三种意图靠 `Option<String>` 区分，而不是靠猜。
4. **拒绝发生在网络之前。** 内核在跑时恢复会被拒（`runtime.status().running` 先查）；勾了走代理但内核没跑也拒。两处都是「宁可让你多点一步，也不偷偷换一条路走」。
5. **状态码翻译成句子。** 401/403、404（上传与恢复两句不同的话）、409 各有对应文案——因为「HTTP 404」对用户不构成任何行动指引，而「地址要写到文件，或者以 / 结尾」构成。

### 坑

1. **任务书里的第四条命令被合并掉了。** 原计划 `webdav_state` / `webdav_save` / `webdav_upload` / `webdav_restore` 四条（IPC 84 → 88）。真机一看，设置页只有一个「保存」按钮，地址、用户名、密码本来就在同一个表单里——于是密码保存并进 `save_settings`，多一个 `webdav_password: Option<String>` 参数（`None` 不动、`""` 删除、其他覆盖）。命令数最终 84 → **87**，比计划少一条，且不需要第二个「保存」。
2. **WebView2 把 `<label>` 的文本挂成输入框自己的可访问名。** 驱动里按「标签文字 → 找它下面的输入框」一律失败（`label missing`），因为 `<span>用户名</span>` 并不是一个独立元素，它被并进了 `Edit` 的 `Name`。改成直接按 `Name` 匹配输入框（`Fill-Edit '用户名' 'webtest'`）才对。
3. **`reqwest`/`hyper` 把 header 名写成小写。** 单测里断言原始请求文本时，`Content-Length: …` 永远匹配不上，得先 `to_lowercase()` 再断 `content-length:`。
4. **specta 只给 `WebdavState` / `WebdavPush` 生成类型，没有 `_Serialize` 后缀。** 前端照着 `Settings_Serialize` 的规律写成 `WebdavState_Serialize`，直接 TS2305。
5. **真机没有真实 WebDAV 服务器。** 用自己写的 175 行 PowerShell 假服务器（Basic 认证、PUT/GET、401），所以「服务器一侧」只证到协议层：真实服务的重定向、`Transfer-Encoding: chunked`、TLS 证书、目录不存在时 404 还是 409，都没有验。
6. **`cleanup.sh` 会删 home 目录里的 `*.ps1` / `*.bat` / `*.txt` / `*.png`。** 每轮验收结束都要把驱动脚本重新推上去，别指望上一轮留下的还能用。
7. **第一轮 push 白跑一次。** 密码没填进去（第 2 个坑），于是 `PUT` 带了 `Basic base64("webtest:")` 被 401 —— 顺带证明了「密码空时确实不带 secret」和 401 文案，但上传本身要重跑。

### 一句实话

- **只在自己写的假服务器上验过。** Nextcloud / 群晖 / 坚果云的认证跳转、证书链、大文件分块都没验；「地址必须以 / 结尾或者写到文件」这条规则，也是按本项目自己的拼接逻辑定的，不是按 RFC 4918 校验过的。
- **密码交给 Windows 凭据管理器，不等于「别人读不到」。** 同一个登录用户下的其它程序，按 Windows 的权限模型是可以读出来的；本项目没有额外加密，也没做「每次使用前重新输入」。
- **上传是整份覆盖，没有版本、没有冲突检测。** 两个设备交替上传，后一次会安静地盖掉前一次；`store.json` 的 `.old`/`.corrupt` 那套兜底只保护本地文件，不保护云端。
- **恢复是整体替换。** 云端那份是旧配置的话，本地新增的节点会被抹掉——界面上写了这句话（「整体替换而不是合并」），但没有二次确认框。

## 55. 轻量模式：窗口藏起来以后，别再白烧内存（2026-11-25，云电脑 cloudpc-test）

### 要证的事

1. 打开「轻量模式」后，把窗口收进托盘（不是最小化），进程的工作集明显回收、CPU 增量接近 0；关掉这个开关时同样隐藏，内存基本不动——两边要能对比出来。
2. 隐藏期间把内核杀掉，点回窗口后首页必须在几秒内显示「未运行」，而不是继续报「运行中」——恢复时必须重新拉状态，不能沿用隐藏前的旧数。
3. 两个切换点都要留下日志：`x-matrix: 轻量模式开：界面内存目标已降到低，刷新暂停` / `轻量模式关：界面内存目标已恢复，刷新恢复`；哪一半没成也要点名（「回收工作集没成」「界面内存目标没设成」），不许把失败咽下去。
4. 界面上的「清理界面缓存」按钮走 WebView2 自己的 `ClearBrowsingData`，提示必须写明它会连主题、强调色这些本地偏好一起清掉。

### 验法

```bash
cd /d/tmp/shots
./55-lite-accept.sh "" lite5      # PHASES 默认 "off on"，off 是对照组
```

脚本做的事：部署 exe → 每个阶段把 store 钉成 `lite_mode = 阶段`、`close_to_tray = true`、`start_minimized = false`、`auto_connect = true`（让内核自己起来，不点行按钮）→ 起应用 → 驱动先等首页「运行中」→ 记宿主与 6 个 `msedgewebview2.exe` 的工作集合计 → 给窗口发 `WM_CLOSE`（走 `CloseRequested` 的进托盘分支）→ 隐藏瞬间、隐藏 40 秒各记一次 → 趁隐藏 `taskkill /f /im xray.exe` → 用第二次启动触发 single-instance 的 `reveal` → 记回窗后的首页徽章与内存 → 回拉 `app.err.txt` 数「轻量模式」行。

驱动：`D:\tmp\shots\mk_55_lite.py` → `55-lite.ps1`（`param` 必须写在 head 之前，UTF-8 BOM + CRLF）。内存取 `PrivateMemorySize64`、`WorkingSet64`、`TotalProcessorTime`，界面侧 `Get-Process -Name 'msedgewebview2'` 求和。

### 判据与实测（`label=lite5`，2026-11-25 12:36–12:39）

| # | 判据 | lite 关（对照） | lite 开 | 结论 |
|---|---|---|---|---|
| 1 | 隐藏前宿主工作集 | 34.4 MB | 34.4 MB | 同一起点 |
| 2 | 隐藏瞬间 | 28.8 MB | **2.6 MB** | 只有开着的这边被 `EmptyWorkingSet` 回收 |
| 3 | 隐藏 40 秒 | 28.8 MB | **3.8 MB** | 回收得住，不反弹到原点 |
| 4 | 隐藏 40 秒总占用（宿主 + 界面子进程） | 364.7 → 363.9 MB（−0.8） | 364.9 → **339.5 MB**（−25.4，−7.0%） | 对照组不动，实验组降 |
| 5 | 界面子进程工作集合计 | 330.3 → 335.1 MB | 330.5 → 335.7 MB | 两边都没降：目标级别对这套界面没效果 |
| 6 | 隐藏期间 CPU 增量 | 0.33 → 0.33 s | 0.48 → 0.50 s | 两边都几乎为 0，看不出停表 |
| 7 | `app.err.txt` 里的「轻量模式」行 | 0 行 | **2 行**（开、关各一） | 只有开着才走这条路，且两半都成功 |
| 8 | 隐藏中杀内核后回窗首页 | `未运行` + 「还没有启动内核」 | `未运行` + 「还没有启动内核」 | 恢复时确实重新拉了一次，没有沿用旧状态 |

### 设计理由

- **轻量是两件事，日志必须分开记账。** 宿主侧的「回收工作集」（`EmptyWorkingSet`）和界面侧的「界面子进程进低内存档」（`ICoreWebView2_19::SetMemoryUsageTargetLevel`）互相独立，一个成、一个不成很常见。`set_quiet` 里用 `notes: Vec<String>` 分别记失败原因，全成才打「已降到低」，否则打「轻量模式开，但回收工作集没成：…」——这样下次出问题不用猜是哪一半。
- **停表由前端单点驱动。** `src/stores/lite.ts` 只维护一个 `quiet`，`initQuiet()` 只接一次事件；`engine.ts`、`HomeView.vue`、`LogsView.vue` 各自 `watch(quiet)` 停自己的表，恢复时**先拉一次再开表**（`resumePolling` 先 `tick()`）。这是判据 2 能成立的原因：回窗第一帧就已经是新数据。
- **只在「窗口不可见」时生效。** 三条隐藏路径（启动即藏托盘、关窗进托盘、快捷键隐藏）都走 `set_quiet(app, true)`，唯一显示入口 `reveal()` 走 `set_quiet(app, false)`；最小化不算——最小化的窗口还在任务栏里，随时会被点回来，按隐藏处理会让用户觉得数字「卡住」。
- **关掉时显式设回 Normal。** `set_webview_memory(window, false)` 调 `SetMemoryUsageTargetLevel(NORMAL)`，不是「什么都不做」；否则一次轻量之后界面会一直停在低内存档，重活时表现变怪。
- **「清理界面缓存」如实告知副作用。** Tauri 只暴露 `clearAllBrowsingData()`，它清的不只是缓存，还有 cookie 与 localStorage；本项目把主题、强调色存在 localStorage，所以按钮底下写明「会连同主题与强调色一起回到默认」。

### 坑

1. `windows-sys 0.60.2` 虽然导出 `SetProcessInformation`，但**没有** `ProcessMemoryUsageTargetLevel`（本机 SDK 10.0.26100 的 `processthreadsapi.h` 也没有），所以宿主侧只能 `EmptyWorkingSet`——别以为能设「目标级别」。
2. `SetMemoryUsageTargetLevel` 挂在 **`ICoreWebView2_19`** 上，不在 `_13`；按 `_13` 写会报 `E0599 method not found`。`webview2-com = "0.39"` + `windows-core = "0.62"` 的版本必须和 `Cargo.lock` 对齐（0.38/0.61 会撞出两份 `windows-core`，`cast` 直接编译不过）。
3. WebView2 的内存大头在 6 个 `msedgewebview2.exe` 子进程（约 330 MB），宿主 `X-Matrix.exe` 只有 34 MB；只报宿主工作集等于拿零头当成果。
4. 停表在 CPU 上看不出来（2 秒一次的本地 HTTP 轮询几乎不耗 CPU），别拿 CPU 增量当「表停了」的证据；证据是判据 2（回窗后立刻是新状态）与代码路径。
5. PowerShell 会把 `W "proc $tag: …"` 里的 `$tag:` 解析成驱动器限定变量（`TAG` 盘），整份脚本在解析期就死；`[Parser]::ParseFile` 不抛异常**不代表**没有解析错误，必须把 errors 集合取出来数。
6. 首页的「启动」按钮在节点页的行里也有同名控件，按名字点有歧义；这一步改用 `auto_connect`（启动 1.2 秒后自动连 `last_node_id`）最稳，点行只作为兜底。
7. `cleanup.sh` 末尾会删掉 `C:\Users\Administrator` 下的 `*.txt / *.ps1 / *.bat / *.png`，所以验收结束后再去翻 `app.err.txt` 必然是「文件不存在」——要在驱动里就把日志抓走。

### 一句实话

这次改的是「窗口藏起来以后别白烧内存」。实测能拿到的收益有两个：宿主工作集 34.4 → 3.8 MB、总占用 −25.4 MB（−7.0%），以及隐藏期间不再轮询。界面子进程那 330 MB 基本没动——WebView2 的低内存目标在这么简单的界面上几乎不产生效果，强行把它算成「省下 20%」是不诚实的；它留着是因为重界面时才有用、且关掉会显式恢复。「清理界面缓存」按钮只做过代码路径与构建验证，没在真机上点过（它会清掉主题/强调色，验收脚本没有覆盖）。

---

## 56. 提权：先看清自己有没有管理员令牌，再决定要不要请用户点「是」（2026-11-25，云电脑 cloudpc-test）

TUN 和「安装系统服务」都要完整的管理员令牌。这一节做的是 S4 的前半：**判断自己是不是管理员**，以及**用一个按钮把当前进程换成管理员进程**。服务本身是 S4b，另算。

### 要证的事

1. 应用能判断自己是不是管理员：是，就说明「内核可以用 TUN」；不是，就说明「先以管理员身份重启」。
2. 已经是管理员时，「以管理员身份重启」按钮是**禁用**的——不给人点一个必然失败的按钮。
3. 「需要提权时提示我」默认开，可以关，保存后写进 `store.json`，重启应用后仍然是关的状态。
4. 点「以管理员身份重启」时，新进程先起来、旧进程才退出；最终只剩下一个实例，窗口回来，内核按 `auto_connect` 重连。

### 验法

```bash
bash /d/tmp/shots/56-elev-accept.sh "" elev3      # PHASES 可覆盖，默认 ui persist restricted restart
```

驱动 `56-elev.ps1`（由 `mk_56_elev.py` 生成）导航到设置页、滚到「权限」节，用 UIA 读状态行文字、读按钮的 `IsEnabled` 与矩形、用 TogglePattern 读「需要提权时提示我」，再按阶段动作；每个阶段是一次独立的应用会话（`schtasks /it` 落到会话 1），阶段之间用 `store.json` 钉住输入。

### 判据表（实测）

| # | 判据 | 实测 | 结论 |
|---|---|---|---|
| 1 | 已提权时状态行如实说明 | `当前以管理员身份运行：内核可以用 TUN` | ✅ |
| 2 | 已提权时重启按钮禁用 | `btn restart #1: enabled=False rect=176x42 at 444,788` | ✅ |
| 3 | 提示开关默认打开 | `toggle[before]: On`（store 里是默认 true） | ✅ |
| 4 | 点一下能关掉 | `toggle after click: Off` | ✅ |
| 5 | 保存后进 store | `store after ui: prompt_elevation=False` | ✅ |
| 6 | 重启应用后仍是关 | `toggle[relaunch]: Off`、`store after persist: prompt_elevation=False` | ✅ |
| 7 | 非管理员时显示另一套文案、按钮可点 | **未验**（这台机器产生不出「非管理员但可提权」的进程，见坑 1） | ⏸ |
| 8 | 点击后真的换成管理员令牌、只剩一个实例 | **未验**（同上；第 7 条成立才谈得上第 8 条） | ⏸ |

第 7、8 条不是「没做」，是**这台机器上做不出来**，如实记在这里，不拿「点了返回 True」冒充。

### 设计理由

1. **先起新进程、成功之后才退出自己。** `src-tauri/src/elevate.rs` 的 `restart_elevated()` 里 `spawn_elevated(&path)?` 在前、`crate::quit_cleanly(app)` 在后。用户把 UAC 对话框点掉（错误码 1223）时，旧进程一步都没动，只是弹一句「提权被取消：没有点「是」，所以没有重启」。反过来写（先退再起）就会在用户说「不」的时候把应用关掉。
2. **`--relaunch-wait=<父 pid>` 这条握手不是可选项。** `ShellExecuteExW` 在子进程刚创建就返回，而 `tauri-plugin-single-instance` 的规矩是「第二个进程把 argv 交给第一个、然后自己退出」。天真实现的结果是：点了提权，新进程被当成第二次启动转交后自杀，旧进程这时才退出——**应用整个消失**。所以父进程把 pid 传下去，子进程在装配 `Builder` 之前 `WaitForSingleObject(15s)` 等父进程退出，再去抢互斥体。正常启动没有这个参数，立刻返回，不受影响。
3. **`null` 和 `false` 是两件事。** 页面挂载时读一次 `app_elevated`：读出来 `true` / `false` 是答案，还没读到时是 `null`。`null` 与 `true` 都不允许点重启，只有 `false` 才允许——把「还没读到」当成「不是管理员」，会在启动瞬间把人引向一次没必要的提权。
4. **提示默认开。** 静默 `runas` 等于在用户不知情的时候把进程换成另一个令牌；默认让用户自己点一下，关掉是用户的明确选择（存进 `store.json`，不进备份，因为它跟机器走）。

### 坑

1. **这台测试机造不出「非管理员但可提权」的进程。** 原来的镜像是 UAC 完全关闭（`EnableLUA=0`），所有进程都是完整令牌；把 `EnableLUA=1` + `FilterAdministratorToken=1` 打开再重启后，`runas /trustlevel:0x20000` 直接退出码 1、目标根本没起来，`schtasks /rl LIMITED` 起的进程仍然是 High，而 ssh 落在会话 0、`explorer` 那套「让桌面的 Medium 进程去拉」够不到会话 1。临时改过的 UAC 策略在验收结束后已经恢复原值并重启（别让下一个人捡到一个不一样的机器）。
2. **点一个禁用的按钮，脚本会返回 True，但什么都不会发生。** 第一轮就是这样：`restart clicked: True`，而 `instances after` 的 pid 与 `instances before` 完全相同。把「调用返回成功」当成「产品做了事」，是这一节最容易犯的假阳性。
3. **`Buttons-Named` 返回的是 PSCustomObject（`Top/Left/W/H/El`），不是 AutomationElement。** 直接 `$b.Current.IsEnabled` 永远是空字符串，看起来像「按钮不存在」；要用 `$b.El.Current.IsEnabled`，矩形也从 `$b.Left/$b.Top/$b.W/$b.H` 拿。改之前这两列一直是空的，差点被当成「disabled」的证据。
4. **按阶段拼 `56-run-<phase>.ps1` 会把 `\r\n` 写成字面文本**，PowerShell 在解析期就失败：脚本不跑、日志文件也不出现，看起来像「驱动没被启动」。改成一个 `56-run.ps1` + `-Phase <name>` 参数就干净了。
5. **ssh 会话在 session 0。** 所有 GUI 动作都要经 `schtasks /sc once /st 23:59 /it` 落到会话 1；重启后要等 `AutoAdminLogon=1` 把控制台会话登回来，否则 `query user` 是空的、任务也点不到窗口。

### 一句实话

这一节验到的是「识别 + 门禁 + 偏好持久化」三件事：状态行、按钮禁用、开关默认值与持久化，都有真机记录。**「点一下真的换成管理员令牌」没在这台机器上验过**——原因是环境造不出那个前置状态（坑 1），不是代码没写。这条路径目前的证据只有单测（错误码文案、`--relaunch-wait` 解析、宽字符结尾）与「先起后停」的代码顺序；要补它，需要一台开着 UAC 管理审批、且能用普通用户登录的机器。补的时候请照判据 7、8 走，别只看 `clicked: True`。

## 57. 内核交给 Windows 服务：装上以后内核是 SYSTEM，卸掉以后回到界面自己拉起（2026-11-25，云电脑 cloudpc-test）

### 要证的事

1. 点「安装服务」之后，`sc query XMatrixKernel` 真的是 `RUNNING`（不是「界面以为装了」）。
2. 服务要能知道内核在哪：`HKLM\Software\X-Matrix\Service` 的 `EnginesDir` 写进去了，值是当前内核目录。
3. 作业目录 `C:\ProgramData\X-Matrix\jobs` 对 `BUILTIN\Users` 有写权限（界面要能往里丢作业，否则服务模式对普通用户等于关着）。
4. 从界面启动内核，内核必须跑在服务下面：进程用户名 `NT AUTHORITY\SYSTEM`、会话 `Services`、会话号 `0`；不是服务时是 `Administrator`、会话 `1`。
5. 点「卸载服务」之后：`sc query` 回到 1060（没这个服务）、注册表键被删掉、内核回到界面的普通子进程（`Administrator` / 会话 `1`）。
6. 没装服务时「卸载服务」按钮必须是 disabled 的；装好之后反过来——安装 disabled、卸载 enabled。

### 验法

```bash
cd /d/tmp/shots && ./57-service-accept.sh "" svc6
```

一次会话里跑两个阶段（`install` → `uninstall`），驱动 `57-service.ps1` 用 UIA 点按钮、用 `sc query` / `reg query` / `icacls` / `tasklist /v` 当场取证；宿主侧再独立查一遍同样的四样东西，驱动日志和机器说法不一致就会被看见。

### 判据（`del/57-svc6-install.txt` / `del/57-svc6-uninstall.txt`）

| # | 判据 | 结果 |
|---|---|---|
| 1 | 点安装前：`sc query` 1060、两个按钮里只有安装 enabled | ✅ `sc before: absent`、`安装服务 enabled=True / 卸载服务 enabled=False` |
| 2 | 点安装后：服务 RUNNING | ✅ `STATE : 4 RUNNING (STOPPABLE, NOT_PAUSABLE, IGNORES_SHUTDOWN)`、`sc became running: True` |
| 3 | 注册表写下内核目录 | ✅ `EnginesDir REG_SZ C:\Users\Administrator\AppData\Roaming\com.xmatrix.client\engines` |
| 4 | 作业目录给 Users 写权限 | ✅ `BUILTIN\Users:(OI)(CI)(M)`；另有 SYSTEM/Administrators 的 `(F)` 继承项 |
| 5 | 界面状态行如实说清身份 | ✅ `服务在运行：内核由 SYSTEM 启动` |
| 6 | 从界面启动的内核跑在服务下 | ✅ `"xray.exe","1332","Services","0",…,"NT AUTHORITY\SYSTEM"` |
| 7 | 点卸载后服务消失、注册表键删掉 | ✅ `sc: 1060 指定的服务未安装`、`reg:`（空）、`sc became absent: True` |
| 8 | 卸载后内核回到界面自己拉起 | ✅ `"xray.exe","3988","Console","1",…,"Administrator"` |
| 9 | 装/卸后按钮 enabled 跟着翻 | ✅ 装完 `安装=False / 卸载=True`；卸完 `安装=True / 卸载=False` |

### 设计理由

1. **作业用目录，不用命名管道。** 管道要自己写安全描述符，写错就是提权洞（任何进程都能让 SYSTEM 起任意 exe）。用目录把「谁能请求」交给 ACL：`jobs\` 允许 Users 写，服务只读，`CreateFile` 时加 `FILE_SHARE_READ`，认领用同卷 `fs::rename`——原子，两个实例也只有一个能拿住同一个作业。
2. **服务不给客户端传 exe 路径。** 作业里只有 `kind`（xray/sing-box），真正的 exe 由服务从 `HKLM\Software\X-Matrix\Service\EnginesDir` 读，而且**每个作业重读一次**。就算有人往 `jobs\` 里塞一条 `kind=xray` 的作业，也只能启动服务自己登记的那个 `xray.exe`。
3. **先探测就绪再回话。** 服务起内核后每 100ms 探一次控制端口，最多 8 秒；没开就 kill 并回错误。这既让界面能立刻判断成败，也避免把「进程起来了但没在服务」报成成功。
4. **卸载保留目录与 ACL。** 卸载删服务、删注册表键，但 `%ProgramData%\X-Matrix\jobs` 和它的 ACL 留着——下次装回来不用重新授权，也不会有「目录还在但权限被回收」的中间态。这个决定要写在文档里，不然下一个人会以为是漏删。
5. **结果文件用 `.tmp` + rename。** 界面读到的结果永远是完整 JSON，不会读到半个文件；超时就把作业删掉，服务那边即使晚到也认领不到。

### 坑

1. **UIA 给的按钮坐标可能在窗口外面。** 权限卡在设置页很下面，`Buttons-Named` 返回 `rect=444,1152`，点 1174 等于点在窗口边框上——按钮 enabled 还是 True、日志里 `click install` 也返回 True，看起来「点了」，其实什么都没发生。必须按 `Get-Win` 的 `BoundingRectangle` 判断可点区间（这次是 `Top=64..800 底部-24`）。
2. **disabled 按钮点下去也返回成功。** 与 §56 同一个坑：`Click` 不报错、日志 `clicked: True`，区别只在 enabled 是 False。判断「禁用状态」要读 `El.Current.IsEnabled`，不要读点击返回值。
3. **`Buttons-Named` 返回的是 PSCustomObject，不是 AutomationElement。** `$b.Current…` 永远是空串，会让人误以为「按钮没渲染」；要取 `$b.Left/$b.Top/$b.W/$b.H` 与 `$b.El.Current.IsEnabled`。
4. **python 打印日志会在 GBK 控制台崩。** 日志里有 PUA 字符（图标字），`print` 直接 `UnicodeEncodeError: 'gbk' codec can't encode character '\ue047'`；`show_log.py` 里 `sys.stdout.reconfigure(encoding='utf-8', errors='replace')` 才稳。
5. **`sc query` 的中文经 ssh 管道是乱码**（`EnumQueryServicesStatus:OpenService 失败 1060`），判定要按 `STATE :`、`1060`、`RUNNING` 这些 ASCII 关键字，不要按中文。
6. **每次会话开头会先 `sc stop` + `sc delete` 老服务。** 所以只跑 `uninstall` 单个阶段时，服务一开始就是 absent——那只能证明「没装时按钮是禁用的」，不能证明卸载；验卸载必须同一轮先 install 再 uninstall。

### 一句实话

这次真机验到了：装服务、服务 RUNNING、注册表登记、作业目录 ACL、内核以 SYSTEM 起在服务下、卸载后服务与键消失、内核回到界面的普通子进程、按钮 enabled 跟随状态。**没验到的**：服务启动慢到 SCM 判 1053 的那种时序（8 秒就绪探测只在「快」的一侧验过）、`icacls` 失败分支、以及服务模式下内核日志写在 `%ProgramData%\X-Matrix\service\<kind>.log` 而界面「日志」面板仍读 app-data 的 `logs\<kind>.log`——服务分支没有回填 `log_path`，界面上看不到服务内核的日志，这一处是已知缺口，不当成「已经对齐」。

## 58. TUN：让 sing-box 在网卡层接管，且只在它能做的时候接管（2026-11-25，云电脑 cloudpc-test）

这一节回答的是：把「TUN 模式」从一句话变成能用、且不会骗人的东西。

**要证的事**

1. 打开 TUN 后启动内核，机器上真的多出一块 sing-box 的虚拟网卡，默认路由真的改到它上面。
2. 经过这块网卡发出去 HTTP 能通，且出口是节点而不是直连。
3. 关掉内核后，网卡和路由都复原，直连照常。
4. 三条「不该启动」的路径都拒绝，且拒绝发生在渲染之前——TUN + 系统代理、TUN + Xray、TUN + 非管理员（这条见「一句实话」）。
5. 不打开 TUN 时，渲染出来的配置与改动前逐字节一致。

**验法**

```bash
cd /d/tmp/shots
# 拒绝两段（TUN+Xray、TUN+系统代理），每段都点一次「启动」再读页面文字
./58-tun-accept.sh tun6

# 接管与复原：驱动自己先确保环回节点服务器在跑，再等内核起来
PHASES="tun" ./58-tun-accept.sh tun15
```

驱动本身在会话 1 里跑（`schtasks /it`），这样才能操作真实窗口。判定全部落在可复查的现场：`Get-NetAdapter -IncludeHidden` 的网卡、`Get-NetRoute 0.0.0.0/0` 的 NextHop、`curl` 的状态码、首页那行「出口 IP + 直连/经代理」、以及内核自己的 `logs\sing-box.log`。

**判据（tun6 的拒绝段 + tun15 的接管段）**

| # | 看什么 | 实测 | 结论 |
|---|---|---|---|
| 1 | TUN + Xray 点启动 | 节点页横幅「Xray 内核没有 TUN 入站：TUN 只对 sing-box 做了支持。切到 sing-box，或者关掉 TUN。」；`kernels after refusal` 为空；无 tun0 | 通过 |
| 2 | TUN + 系统代理点启动 | 首页「TUN 和系统代理不能同时开：TUN 已经在网卡层接管，系统代理只会把流量再绕回本机一遍。关掉其中一个再启动。」；无内核、无 tun0 | 通过 |
| 3 | TUN 开、sing-box 起 | `adapter after start: tun0\|sing-tun Tunnel\|Up` | 通过 |
| 4 | 默认路由 | `Get-NetRoute 0.0.0.0/0` 的 NextHop@ifIndex = `192.168.0.1@10`（10 就是 tun0 的索引） | 通过 |
| 5 | 经隧道发 HTTP | `curl http://cp.cloudflare.com/` = **204** | 通过 |
| 6 | 出口是代理 | 首页「出口 IP 180.119.140.33 · 经代理」 | 通过 |
| 7 | 隧道里的 DNS | `Resolve-DnsName example.com -Type A` 拿到 `172.66.147.243,104.20.23.154` | 通过 |
| 8 | 停止后复原 | `adapter after stop: <none>`；`curl after stop: 204`（直连）；首页徽章变「未运行」 | 通过 |

**设计理由**

1. **TUN 入站追加在最后、`sniff` 插在最前。** 入站数组的顺序就是 sing-box 的监听顺序，把 tun 放在 mixed 之后意味着「先有本地入站，再有网卡接管」；而 `route.rules[0] = {"action":"sniff"}` 必须在所有规则之前，否则域名规则看到的是 IP。关掉 TUN 时这两样一条都不出现（有单测逐字节对拍），这样「默认路径没变」是可以证明的。
2. **三条拒绝放在渲染之前。** `start_engine` 里先看 `tun_enabled`，命中就返回错误、根本不写配置文件。真机上 invalid 那次（§49 的端口冲突）已经证明过这个次序的价值：拒绝时旧的 `xray.json` 一字未动。
3. **TUN 与系统代理互斥，而不是「叠着也行」。** TUN 已经在网卡层接管，再让 WinINet 指到 127.0.0.1 就是自己绕自己；真机上那条提示文案直说了这层原因。界面上打开 TUN 时系统代理开关直接禁用、并自动关掉，避免用户先存下一个两边都开的状态。
4. **内核只管内核，权限判断放在应用里。** 服务模式在跑时内核是 SYSTEM，不需要额外提权；界面自己拉起内核时才检查令牌。为此 `EngineRuntime` 多了一个 `has_service()`，让「要不要拒绝」有据可依，而不是猜。
5. **不下载 wintun.dll。** 真机实测（把 `engines\wintun.dll` 改名后 sing-box 1.14.4 照样起在 tun0）证明这个版本把 wintun 编进了二进制。所以 S1 里没有「下载 wintun」这个功能，也就没有多一个会失败的网络步骤。

**坑**

1. **计划任务的 action 不能直接指向 `.ps1`。** `schtasks /tr "C:\...\run-app.ps1"` 会创建成功、执行时什么都不发生（`Last Result` 是空的），看起来像「应用起不来」。必须 `schtasks /tr "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File C:/.../run-app.ps1"`。
2. **切 prelude 别按 `$w = Get-Win` 这种短串切。** 同一份脚本里这个串出现 12 次（都在 helper 里），按它切会切出半截函数，整份脚本在解析期就报 `MissingEndCurlyBrace`，而 `[Parser]::ParseFile` 的「无异常」并不等于没有错误——要把 errors 集合取出来数。最终用行首正则 `(?m)^\$w = Get-Win$` 定位，并断言 `{}`/`()` 配平。
3. **每个阶段的日志要分开写。** 共用一份日志时，`findstr /C:DONE` 会在第二阶段立刻命中第一阶段的 DONE，脚本删任务、驱动被腰斩——现象是「日志停在半截」，很容易被读成「产品没做完」。
4. **`cleanup.sh` 会删掉 home 下所有 `*.bat/*.ps1`。** 环回测试服务器如果靠这些文件启动，每一轮都要重新推；驱动的最好做法是自己在会话里 `Start-Process` 起它（tun15 就是这么做的），而不是依赖上一轮留下的计划任务。
5. **测试节点在环回上时，别把某个 URL 探不通当成隧道坏。** tun15 里 `cp.cloudflare.com` 经隧道拿到 204，而 `www.gstatic.com` 三次都超时、`curl -4` 拿到 000——同一台机器直连 gstatic 是 204，所以失败点在环回节点的出网路径（测试服务器被 `bind_interface` 绑到物理网卡后，打 Google 那一路在本机网络上就是超时的），不在隧道接线。判据只看「至少一条真实的 HTTP 经隧道成功 + 出口 IP 变成经代理」。
6. **这台机器上验不了「非管理员拒绝 TUN」。** 云电脑 `EnableLUA=0`，会话里所有进程都是完整令牌（同 §56）。所以第三条拒绝只在单测里（`tun_permission_note`），真机是「不会被触发」，不是「被触发后正确」。

**一句实话**

TUN 的接线与网卡接管是真机验过的：网卡出现、默认路由改过去、`curl` 经隧道 204、首页出口 IP 变「经代理」、停止后网卡与路由复原且直连 204。但「非管理员时拒绝」这条只在代码和单测里——机器造不出非管理员令牌；另外环回测试节点打 Google 那一路在本机网络上不稳定，我把它记成测试环境的限制，没有拿它当判据，也没有为了好看去挑一条必然成功的 URL。
---

## 59. 多配置：一套节点与规则叫一个配置，切换时内核按新配置重建（2026-11-25，云电脑 cloudpc-test）

**要证的事**

1. 旧的 v1 `store.json` 打开一次就升级成 v2，节点一个不丢，而且只写一次盘。
2. 两个配置各自的节点与规则互不污染：切过去看到的是它自己的，切回来还是原来那份。
3. 内核在跑时切换配置 → 内核按新配置重启一次（PID 换了，界面直说「重启了」）。
4. 导出与云备份把**非激活**配置一起带上；激活的那份内联在 document 里，不重复存文件。

**验法**

```bash
cd /d/tmp/shots
./59-profiles-accept.sh p1                    # switch / back / backup 三段
PHASES="migrate" ./59-profiles-accept.sh p4   # v1 → v2 升级
```

种子由 `seed59.py` 写：v2 store 里两个配置——「默认」= 2 个订阅 VLESS 节点 + 2 条 `domain_suffix` 直连规则；「工作」= 3 个环回 shadowsocks 节点 + 0 条规则；激活的是「默认」。migrate 阶段另推一份 v1 store（5 个节点、没有 `active`/`profiles` 两个键），并删掉 `profiles/` 目录。

**判据**

| # | 要看什么 | 真机输出 | 结论 |
|---|---|---|---|
| 1 | v1 升成 v2，节点不丢 | 起应用后 `version=2 active=default profiles=1 ns=默认 nodes=5 rules=0 ports=7890`；配置页 1 行 + 1 个「切换到它」；节点页 5 个节点、5 个「启动」 | 通过 |
| 2 | 只写一次盘 | `store.json` 3773 B、mtime `2026/11/25 18:37`；再启动一次应用后仍是 3773 B、同一 mtime | 通过 |
| 3 | 切换时内核按新配置重启 | 切到「工作」：`kernels at start: xray#896` → `kernels after switch: xray#7392`；页面提示「内核已按 工作 重启」 | 通过 |
| 4 | 「工作」是它自己的数据 | `store after: active=p-work profiles=2 nodes=3 rules=0`；节点页 `[SS-Local \| SS-Local2 \| SS-Dead]`（3 行、2 个「启动」——运行中那行按钮是「停止」）；路由页 `editButtons=0` + 空态文案 | 通过 |
| 5 | 切回来不丢原数据 | `store before: active=p-work nodes=3 rules=0` → 切回「默认」：`kernels xray#748` → `xray#6572`、提示「内核已按 默认 重启」、`store after: active=p-default nodes=2 rules=2`、节点页 `[机场A · 香港 02 \| 机场A · 香港 01]`、路由页 `editButtons=2` | 通过 |
| 6 | 备份带上非激活配置 | 页面「已上传 5072 字节到 http://127.0.0.1:8099/dav/x-matrix-backup.json」；远端文件 `kind=x-matrix-backup`、`document.profiles` 2 条（默认/工作）、`active=p-default nodes=2 rules=2`、`profiles` 数组 1 条「工作」（3 个节点 `ss-local-1/ss-local-2/ss-dead-1`、0 条规则） | 通过 |
| 7 | 激活的那份不重复存文件 | `profiles/` 目录里只剩 `p-work.json`（`commit_switch` 用 `drop_profile_file` 删掉刚切换走的那份） | 通过 |
| 8 | 收尾干净 | `ProxyEnable REG_DWORD 0x0`、`tasks-above-should-be-empty`、无 X-Matrix/内核进程 | 通过 |

**设计理由**

1. **激活的那份内联，非激活的每份一个文件。** 切换只在「读目标文件 → 换内存 → 写盘」这条路上走，`store.json` 永远只装当前在用的节点与规则，不会随配置数量膨胀；v1 升级也只是原地加 `active`/`profiles` 两个键，节点字节不动。这一点决定了升级对老用户是「打开就完成」，不是「先导出再导入」。
2. **切换顺序是「先把离开的那份落盘，再读目标」。** 反过来写的话，读目标失败时用户刚改的节点就没了——真机上 `switch` 与 `back` 两轮之间 store 一直带着正确的那一份，说明这条顺序在跑通的路径上成立；而它真正保护的是失败路径。
3. **切换后必须重启内核，不能热换。** 内核的配置是在它启动那一刻渲染、它不会读第二份；所以 `profile_switch` 走的是 `proxy.disable()` → `runtime.stop()` → `start_engine()` 与「节点页启动」同一条路。两轮切换的 PID 都变了（#896→#7392、#748→#6572），重启这件事是能验的。
4. **端口、语言、热键、托盘不进 profile。** 这些是「这台机器上的客户端怎么表现」，换配置不该顺手把听诊器也换掉；界面上那句「端口、语言、热键、托盘这些是全局设置，不随配置切换」就是把这条意图说给用户看。
5. **备份要带全部配置，因为备份是给「另一台机器」用的。** 只导出激活那份，换机恢复就只能拿回一半；所以 `collect` 会把非激活配置的文件读进来一起写，缺文件时**报错**而不是静默导出空壳——`备份少了配置` 是会被当成事实的一句话。

**坑**

1. **v1 升级的触发条件要写成「`profiles` 空且没有 `active`」。** 只看 `version < 2` 会把「用户删到只剩一个配置」的正常状态又迁一遍；`normalize()` 里必须两个条件都满足才动手，而且迁移完只写一次盘（判据 2 就是查这个：`store.json` 的字节数与 mtime 在第二次启动后没变）。
2. **`ProfileParts` 不能 derive `PartialEq`。** `Subscription` 没有实现它，而这一轮又不许改 `domain/**`，所以「切回来是否一模一样」只能逐字段断言（测试里就是这么写的）。这条约束也提醒了：以后若要让配置可比较，得从 `domain` 层补 `PartialEq`，而不是在 `commands` 里手写比较。
3. **侧栏图标别撞车。** `layers` 已经被策略组占用，配置页只好用 `copy`；图标名重复时侧栏会出现两个一样的图形，看起来像同一个功能。
4. **切换时的端口检查给不出信息。** 走到 `start_engine` 时旧内核已经停了，端口必然空闲，所以「新配置换了分离端口」这类失败在这条路上不会发生；真机上没验这一支，也不该假装验过。
5. **备份里非激活配置的字段是扁平的。** `StoredProfile` 把 `ProfileParts` flatten 进顶层，没有 `parts` 这一层；验收脚本第一版按 `p["parts"]["nodes"]` 读，拿到 0 还以为是产品少存了节点，改成读顶层 `nodes` 才是 3。
6. **设置页比窗口长得多。** `WebDAV 云备份` 那一块在 `top=7093`，不先 `Scroll-Row` 就直接按坐标点，点的是窗口外面的空气——日志会说 `clicked: True`，但什么都没发生。

**一句实话**

多配置的两条主判据是真机验过的：两个配置各自的节点与规则互不污染（节点页与路由页逐项对得上），切换时内核确实按新配置重启（两次 PID 都变了），备份文件里也确实带着非激活那份的 3 个节点。**没验的**有三处，写清楚以免被读成「全覆盖」：一是「新配置里没有节点 → 内核保持停止」这条分支（种子的两个配置都有节点）；二是托盘菜单跟着刷新的样子（脚本只读了首页徽章，没有展开托盘）；三是计划里提到的 merge / script 覆盖脚本——这一轮只做到了 profile 层（节点、订阅、规则、策略组、规则集各自独立），订阅级覆盖脚本没有做，`render.rs` 也仍是「按当前激活配置渲染」而不是「按 profile 分支渲染」。

## 60. 热键再加两个动作、启动时测速：注册和动作都验了，真实按键那一段没验成（2026-11-25，云电脑 cloudpc-test）

候选表核查（`docs/CANDIDATES-PLAN.md`）里只剩两项半截：审计要的四个热键动作里 `mode` / `test_all` 没有，测速里 `test_on_start` 没有。这一节把这两项补齐，并如实验到哪一步。

### 要证的事

1. 四个动作都能各自绑一个组合键，默认 `Ctrl+Shift+X` / `Ctrl+Shift+W` / `Ctrl+Shift+M` / `Ctrl+Shift+T`，老 store 读出来不会退化。
2. 清空某个组合时，只有那一个动作打「已关闭」，其余三个照常注册。
3. 组合同一时刻只能被一个进程独占：应用在跑时，另一个进程再注册同一个组合必须失败。
4. 系统投递 `WM_HOTKEY` 之后，四个动作都真的做了事：启停内核、测全部节点、切代理模式（会在跑时按新配置重启内核）、显示/隐藏窗口。
5. `test_on_start` 打开时，启动后不点任何按钮就有延迟；关掉时一条都不写。
6. 快捷键面板四行、测速区多一个开关，`保存` 之后落盘、重启还在。

### 验法

```bash
./60-hotkeys-accept.sh h1                 # 四阶段：hotkeys / blind / onstart / offstart
PHASES="blind" ./60-hotkeys-accept.sh h4  # 只跑对照
```

驱动 `60-hotkeys.ps1`（`mk_60_body.py` 生成，head 复用 `58-head.ps1`）在每阶段读 store、读内核进程、读首页三个模式胶囊的开关状态，并尝试注入组合键；另有四个一次性探针（都是"先把结论跑出来再决定怎么写文档"用的，不进仓库）：

| 探针 | 干什么 | 结论 |
|---|---|---|
| `probe-hotkey.ps1` | 自己注册 `Ctrl+Shift+M` 再自己注入 | 应用没跑时注册成功并命中（`HIT id=3`）；应用在跑时注册返回 `False` → 组合确实被应用独占 |
| `probe-win.ps1` | 建一个隐藏窗口，注册 `Ctrl+Shift+M`，同进程注入 / 跨进程注入 | 同进程命中，跨进程不命中 |
| `probe-fg.ps1` / `probe-fg2.ps1` | 先用 `SetForegroundWindow`（UIA 拿到的 `Tauri Window` 句柄）把窗口拉到前台，再注入 | 仍然不命中 |
| `probe-post3.ps1` | 用 `EnumWindows` 找到类名 `XMatrixHotkeys` 的热键窗口，直接 `PostMessage(WM_HOTKEY, id)` | 四个动作全部按预期执行 |

### 判据

| # | 判据 | 实测 |
|---|---|---|
| 1 | 四个组合都注册上 | `err> x-matrix: 全局快捷键 Ctrl+Shift+X 已就绪` / `Ctrl+Shift+W` / `Ctrl+Shift+M` / `Ctrl+Shift+T` 四行齐 |
| 2 | 清空只影响那一个 | `blind` 阶段 `err> … 全局快捷键 切换代理模式 已关闭`，另三行仍是「已就绪」 |
| 3 | 组合被独占 | 应用在跑时探针 `register ctrl+shift+m -> False`；应用没跑时同一探针 `-> True` 且自注入 `HIT id=3` |
| 4a | 启停内核 | `after toggle(1): mode=rule kernels=[] probes=0 app=1`（前一行是 `kernels=[xray#8052]`），日志 `快捷键 启动/停止 触发` + 托盘菜单「内核未运行」 |
| 4b | 测全部节点 | `after test-all(4): … probes=3`，日志 `快捷键 测所有节点 触发` + `热键测速完成，3 个节点` |
| 4c | 切代理模式 | `after mode(3): mode=global`（store 落盘），日志 `快捷键 切换代理模式 触发` + 托盘菜单「模式 global」；另一轮内核在跑时是 `mode=global kernels=xray#464`（前一行 `xray#7704`）并追加 `热键切到 Global 模式，内核已按新配置重启` |
| 4d | 显示/隐藏窗口 | `visible=Ok(true) minimized=Ok(false)` → 再投一次 `visible=Ok(false)` |
| 5a | 启动时测速打开 | 应用启动 8 秒内 store 里已有三条：`ss-local-1 delay_ms=7`、`ss-local-2 delay_ms=7`、`ss-dead-1 delay_ms=null`（端口没人听，如实记 null） |
| 5b | 启动时测速关掉 | 22 秒后 `probes=0`、节点页没有任何延迟文字 |
| 6 | 界面与落盘 | 设置页四行热键 + 「启动时测速」开关；`保存` 后 store 里 `hotkey_mode='Ctrl+Shift+M'`、`test_on_start` 真/假两态都对，重启后保持 |
| 7 | 真实按键 → 注册 | ⏸ **未验**：三种注入方式（同会话 `keybd_event`、先 `SetForegroundWindow` 再注入、`/rl HIGHEST` 任务注入）都没让应用收到 `WM_HOTKEY`；而同一段注入代码能让注入进程自己注册的热键命中，说明这台机器上「把按键送给另一个进程的注册」这一环做不到 |

### 设计理由

- **四个动作共用一条注册线程，id 固定 1–4。** `Chord` 的 id 是协议的一部分：`WM_HOTKEY` 的 `wParam` 就是它。把新动作插在末尾（3 = 模式、4 = 测速）而不是重排，是为了让老版本注册过的 id 仍然指向同一个动作，也让 `chord_for_message` 的映射保持一张定值表。
- **保存即生效走 `WM_APP_REREGISTER`，而不是杀掉线程重建。** 重注册必须在 `GetMessageW` 那根线程上做（`RegisterHotKey` 绑线程），所以 `apply()` 只 `PostMessage` 通知，注册动作留在原线程；那条注释里记着"持锁再调 `register_all` 会死锁"的旧账（§41）。
- **`cycle_mode` 先落盘再重启。** 热键切模式时用户看不到设置页，如果先重启再落盘，内核起来的是新模式而 store 还是旧模式，下次启动就倒退；先写 settings + `persist()`，再走与前端 `engine.apply` 同一条 `apply_engine()` 路径（同一对端口、代理接管不断），失败只写日志不回滚（内存里的模式已经变了，UI 必须跟它一致）。
- **`test_all_nodes` / `test_on_start` 都开独立线程。** 测速是阻塞网络调用，放在主线程会让热键和托盘一起卡住；启动时测速挂在 `auto_connect` 之后，避免与内核启动抢同一批端口/连接。
- **热键触发时打一行日志。** `x-matrix: 快捷键 {} 触发` 是这次加的唯一一行"为验收服务"的日志：没有它，"按键到了但动作没跑"和"按键根本没到"在日志里长得一模一样——这次正是靠它把问题定位到注入链，而不是动作链。

### 坑

1. **模拟按键到不了另一个进程的 `RegisterHotKey`**：这台机器上三种注入方式都不行，而同进程自注入能命中。判据 7 因此只能标「未验」，改用 `PostMessage(WM_HOTKEY)` 验动作链——**这条不能写成"热键已验"**。
2. `FindWindowW('XMatrixHotkeys', $null)` 返回 0，`FindWindow(null,'X-Matrix')` 也返回 0，但 `EnumWindows` + `GetClassNameW` 能枚举到同一个窗口。要按类名找窗口就用 `EnumWindows` 自己筛，不要信 `FindWindow`。
3. `GetForegroundWindow()` 在这台机器的驱动进程里返回 0（没有前台窗口），所以"先拉到前台再注入"这条路连"是否真的到了前台"都无法自证。
4. `cleanup.sh` 每轮会删 home 下 `*.ps1`，因此 `run-app.ps1` 必须每轮重推；计划任务本身还在，脚本没了就静默什么都不做（表现为"应用没起来"）。
5. 只跑 `PHASES="blind"` 时，前一轮的 `DONE` 会留在别的阶段日志里——驱动已经按阶段分文件（`60-tun-<phase>.txt` 同款），`findstr` 只查当阶段那份。
6. 探针里 `$errFile` 必须自己定义：`58-head.ps1` 只带 helper，不带这个变量，缺了会静默跳过整段（连 `<no file>` 都不打）。

### 一句实话

动作链（四个动作各自的副作用）和注册链（四个组合都被本进程独占）都验了；**"人手按下去"这一段没验**——这台机器上的模拟输入到不了别的进程的热键注册，我们只能用 `PostMessage(WM_HOTKEY)` 把消息直接投进去。要真正闭环，需要一台有真实键盘输入的机器上按一次 `Ctrl+Shift+M`。

## 61. 配置覆盖层（merge）与服务日志路径：覆盖真的进了内核读的那份配置，服务日志真的被界面读到了（2026-11-26，云电脑 cloudpc-test）

这一节补两件事：S7 只做到 profile 层时明说没做的那半（配置覆盖 / merge），和 §57 验收里我自己写下的那个缺口（服务模式下内核日志在界面上看不到）。

覆盖层的意思是：每个配置可以带一段 YAML，渲染完内核配置之后把它合并进去，只影响下一次启动内核。不做 Clash Verge 那种 script 覆盖——那要引 JS 引擎和沙箱，体积和风险都不划算；界面上明说「这是 YAML 不是 JavaScript」，不许把「没做 script」说成「支持覆盖脚本」。

### 要证的事

1. 覆盖真的进了**内核读的那份配置文件**，不是只进了内存。判法：种子里放 `log:\n  loglevel: debug\n`，起内核后读 `configs\xray.json`，`log.loglevel` 必须是 `debug`。
2. 界面上的「覆盖（merge）」行能展开、能粘贴、**保存后写进 store**（不是只改 DOM）。
3. 服务模式下，内核日志落在 `%ProgramData%\X-Matrix\<kind>.log`（配置在同级 `service\` 子目录），日志页读到的就是它，不是用户 profile 下那份空的。
4. 服务模式下启动的内核，进程主属性是 `NT AUTHORITY\SYSTEM`。

### 验法

```bash
bash /d/tmp/shots/61-merge-accept.sh m20
```

两阶段：`merge`（种子里带覆盖 → 起内核 → 读回配置 → 再走界面粘贴保存）、`svclog`（装服务 → 由服务起内核 → 读服务日志与日志页）。驱动 `61-merge.ps1` 由 `mk_61_body.py` 生成（prelude 取 `58-head.ps1`，BOM + CRLF，远程 `ParseFile` 报 `errors: 0`）。

### 判据表（`m20` 一轮，2026-11-26 04:34–04:35）

| # | 判据 | 结果 | 证据 |
|---|---|---|---|
| 1 | 种子里带覆盖，配置文档可读 | ✅ | `store merge: [log: \n loglevel: debug \n ]`、`nodes 2` |
| 2 | 起内核后覆盖进了**磁盘上的**配置 | ✅ | `config loglevel: "debug"`（默认是 `warning`）、`config servers: [8.8.8.8]` |
| 3 | 界面「覆盖（merge）」行可展开 | ✅ | `candidate [覆盖（merge）] at 930,490 187x43` → `button now at 930,490; clicking 960,512` → 出现 `保存覆盖` 按钮 |
| 4 | 粘贴 + 保存真的写进 store | ✅ | 保存前 `[log: \n loglevel: debug \n ]` → 保存后 `[dns: \n servers: \n - 9.9.9.9 \n ]` |
| 5 | 服务装上并 RUNNING | ✅ | `STATE : 4 RUNNING (STOPPABLE, NOT_PAUSABLE, IGNORES_SHUTDOWN)`、`TYPE : 10 WIN32_OWN_PROCESS` |
| 6 | 由服务（不是界面）起内核 | ✅ | `kernel owner: pid=4896 user=NT AUTHORITY\SYSTEM`（对照：merge 阶段 `user=0cadhjae-vm2vX2\Administrator`） |
| 7 | 服务日志真的写在 `%ProgramData%\X-Matrix\xray.log` | ✅ | `service log: exists size=825`；同一次运行 `dir C:\ProgramData\X-Matrix` 里 `xray.log` 与 `service\xray.json` 并存 |
| 8 | 日志页读的是服务那份 | ✅ | 页面 `8 / 8 行`，首行 `[Info] infra/conf/serial: Reading config: &{Name:C:\ProgramData\X-Matrix\service\xray.json …}` —— 配置路径是服务目录那个，用户 profile 下的日志里不会是它 |
| 9 | 卸载服务后回到界面自己拉起 | ⏸ **未验** | 本轮只装了服务；卸载路径与 §57 同一段代码，§57 验过「卸掉后 xray 归属回到 Administrator」 |
| 10 | 非管理员装服务被拒 | ⏸ **未验** | 云电脑 `EnableLUA=0`，造不出非管理员令牌（同 §56 判据 7/8） |

### 设计理由

1. **只做 YAML 合并、不做 script**。JS 覆盖要引引擎、要沙箱、要防死循环，收益是「少数极端改写」；一句 YAML 能覆盖的配置面已经够大，而「没做」要写在界面上，不能靠用户猜。
2. **数组整段替换，不拼接**。拼接看着方便，实际会让「只改一个元素」变成靠下标的猜谜；整段替换可以用一句话说清，也不会两次合并叠出重复项。
3. **合并点在渲染之后、写盘之前**。`render_config` 是 trait 的默认方法：`render_config_raw` 出原配置，默认方法再合并。运行、预览、探测走同一条路，不会出现「预览好看、跑起来不一样」。
4. **日志路径跟着内核走**。`EngineRuntime::log_override` 在 `start()` 里按「这次是谁起的」设定：服务起 → `%ProgramData%\X-Matrix`；界面起 → 用户 profile 的 `logs\`。`set_service(None)` 时清空，所以卸载服务后日志页自动回到用户目录，不用重启应用。
5. **装完服务顺手再探一次 SCM**。`StartServiceW` 只是排队，SCM 要一两秒才报 RUNNING；`service_install` 等它 RUNNING 再 `refresh_service()`，`start()` 里在服务客户端为空时也再探一次。否则「装完不动、直接起内核」这一路仍然会走本地拉起，日志又跑回用户目录。

### 坑

1. **种子 JSON 的类型错会让整份文档静默作废**。`dns_servers` 是 `String`，我按直觉写成 `["8.8.8.8"]`，`Store::read` 反序列化失败 → 改名 `store.corrupt` → 应用起默认文档，整轮验收看起来像「产品没生效」。定位法：拿应用自己写的默认文档当基座、逐块替换。`store.rs` 现在仍不打印反序列化原因（历史行为，另开工单）。
2. **表格里的按钮会伸到窗口右边缘外**。1024 宽的窗口里 `覆盖（merge）` 按钮 rect 是 `930,490 187x43`，中心 x=1023.5 已经在窗口外；点中心等于点空。改成 `ScrollIntoView()` 后点「rect 左边缘 + 30」并把 y 夹进窗口。
3. **WebView2 的 textarea 只有在获得焦点后才以 `Edit` 出现**，`ValuePattern.SetValue` 又不触发 Vue 的 `input` 事件。可用顺序：先点进编辑区 → `Set-Clipboard` → `Ctrl+A`/`Ctrl+V`（`keybd_event`）。本条用「保存后 store 变了」作证，不靠 UIA 读回值。
4. **`清空` 不是日志页独有**。首页日志弹窗也有这个按钮，用「清空」作页面标记会停在首页。改用副标题「内核自己写下的每一行」。
5. **服务日志在 `%ProgramData%\X-Matrix\` 根目录，不在 `service\` 子目录**。配置在 `service\<kind>.json`，日志在 `<kind>.log`；两者差一层，写脚本时最容易错。
6. **每阶段 `taskkill /f /im sing-box.exe` 会连本地测试节点一起杀**，节点没了所有延迟都是「测不到」（§58 坑 6 的续集）。
7. **`schtasks /tr` 不能直接指 `.ps1`**，必须 `powershell -NoProfile -ExecutionPolicy Bypass -File …`（§58 坑 1）。
8. **bash 里不要写 `>NUL`**：cmd 的重定向写法在 bash 里会造出一个名叫 `NUL` 的文件，`git add` 直接报 `short read while indexing NUL`。

### 一句实话

这一节把 S7 的覆盖层与 §57 的服务日志缺口都补上了，两条判据链都有真机证据（覆盖进了配置、服务日志被界面读到）。仍然没验的是：**SCM 1053 慢启动**、**`icacls` 失败分支**（都在 §57 借了同一段代码，但没分别打桩）、**非管理员装服务被拒**（云电脑造不出非管理员，见 §56 判据 7/8）、**卸载服务后日志页回到用户目录**（代码有 `set_service(None)` 清空，但截图没抓）。另外 `render.rs` 仍只按**激活配置**渲染，多配置之间没有共享节点池——这是 S7 判据里就写明不做的那部分。

## 62. 安装包：从 MSI 装进空机器，到卸载之后什么都不剩（2026-11-26，云电脑 cloudpc-test）

前面 61 节都是「先放好 store、再点功能」。这一节问的是另一个问题：**一个没装过这个应用的 Windows 机器，用我们自己做出来的安装包装一遍，能不能装上、能不能用、卸了会不会留垃圾。**

用的是带 bundle 的构建（`npx tauri build`，不是一直用的 `--no-bundle`）：

- `src-tauri/target/release/x-matrix.exe` 11,115,008 B，md5 `2b48cd496cca5602f609be5c0d729e25`
- `src-tauri/target/release/bundle/msi/X-Matrix_0.1.0_x64_en-US.msi` 5,156,864 B，md5 `5ded88e8bac04a0d706b446d6fc9916c`
- `src-tauri/target/release/bundle/nsis/X-Matrix_0.1.0_x64-setup.exe` 3,587,292 B

### 要证的五件事

1. `msiexec /i *.msi /qn` 在**从未装过**的机器上能装成功，程序目录与卸载键都对。
2. 装完第一次启动，应用能自己生成一份默认配置，不崩。
3. 在界面上新建订阅 → **节点页立刻就有节点**（这一条是这次 E2E 抓出来的真实缺口，见下面的「缺口的修法」）。
4. 起内核之后系统代理被接管（`ProxyEnable=1`、`ProxyServer=127.0.0.1:7890`），并且**真的能出去**（经代理拿 204）。
5. 停止内核、卸载应用之后：系统代理被还原（`ProxyEnable=0`）、程序目录没了、服务没了、没有残留进程。

### 验法

```bash
bash /d/tmp/shots/62-msi-e2e.sh e2e10   # 装 → 首启 → 订阅 → 起内核 → 代理 → 停止
bash /d/tmp/shots/62-msi-e2e.sh e2e11   # 同上，再走一遍卸载与清理检查
```

脚本按顺序做十二步：停掉旧任务/进程/服务 → 备份 `engines` 目录后**清空** `%APPDATA%\com.xmatrix.client`、`%LOCALAPPDATA%\com.xmatrix.client`、`C:\Program Files\X-Matrix` → 推物料（`msi`、驱动、订阅服务、ss 测试服务）→ `msiexec /i ... /qn /l*v` 并查 `Program Files\X-Matrix` 与卸载键 → 把两个内核二进制预置进新的 `engines` → 起 8090 订阅服务与 8388/8389 两个 shadowsocks 环回节点 → 起安装版应用 → 跑驱动（`first`：建订阅、开系统代理、起内核；`stop`：停内核）→ 中间 `curl -x http://127.0.0.1:7890 http://cp.cloudflare.com/` 与查注册表 → 收尾 `msiexec /x` 卸载并逐项查残留 → `cleanup.sh`。

### 判据

| # | 要证的事 | 结果 |
|---|---|---|
| 1 | MSI 静默装成功 | ✅ `exit=0`；`C:\Program Files\X-Matrix` 出现；`InstallLocation=C:\Program Files\X-Matrix\`、`DisplayName=X-Matrix` |
| 2 | 装完的首启写默认配置 | ✅ 首启后 `store.json` 由应用自己生成；界面正常、内核未运行、托盘图标创建 |
| 3 | 新建订阅后节点立刻出现 | ✅ 保存后页面立刻出现「「E2E」更新完成：2 个节点（替换 0 个），跳过 1 个（重复或无法识别）」；节点页 `E2E-A`/`E2E-B` 两行 |
| 4 | 起内核后接管系统代理 | ✅ `ProxyEnable=1`、`ProxyServer=127.0.0.1:7890`；`kernels after start: xray#2300` |
| 5 | 经代理真的能出去 | ✅ `curl -x http://127.0.0.1:7890 http://cp.cloudflare.com/` → 204 |
| 6 | 停止后自己还原系统代理 | ✅ `kernels after stop` 只剩测试服务器；`ProxyEnable=0`、`ProxyServer` 空；直连也是 204 |
| 7 | 卸载成功 | ✅ `msiexec /x` `exit=0` |
| 8 | 卸载后程序目录消失 | ✅ `program-files-gone`；卸载键里查不到 X-Matrix |
| 9 | 卸载后服务与进程消失 | ✅ `sc query XMatrixKernel` → `1060`（服务不存在）；`tasklist` 无 `X-Matrix.exe` |
| 10 | 卸载后系统代理仍是还原态 | ✅ `ProxyEnable=0` |
| 11 | 用户数据保留（设计如此） | ✅ `%APPDATA%\com.xmatrix.client` 仍有 `store.json`、`configs`、`engines`、`logs` |

### 缺口：新建订阅只写了行，不拉节点（这次 E2E 抓到的）

第一次跑到第 3 条时看到：订阅保存成功、`store.json` 里确实有 `E2E` 订阅和两个节点，**但节点页是空的**。查下来是前端的问题：

`src/views/SubscriptionsView.vue` 的 `submit()` 在新建分支里只调 `store.create(name, url)`，把这一行写进 `store.json` 就结束了；拉取节点是「刷新」按钮、或到期刷新（`refresh_due`）才做的事。所以用户新加一个订阅，看到的是一行没有任何节点的订阅，得自己再点一次「刷新」——这在 Clash Verge / v2RayN 里都不是这个行为。

修法最小化：新建成功后走一次与「刷新」按钮完全相同的路径，

```ts
      // A row with no nodes is not a subscription yet: fetch it once through
      // the same path the 刷新 button uses, so what the dialog just created is
      // visible on the nodes page. A failed fetch keeps the row and says why.
      await refreshOne(created)
```

`refreshOne` 会写回「更新完成：N 个节点」的提示、失败时把原因显示在同一处，并且它自己处理「刷新换了节点 id 导致内核还在跑旧配置」的情况（§47）。**拉取失败时订阅行保留**，不静默删除。

### 设计理由

- **安装包用 WiX/MSI，不用自解压 exe**：MSI 有静默安装参数、有卸载键，系统管理员能看清装了什么；NSIS 那份只当备选（`targets="all"` 同时产出）。
- **内核不进安装包**：内核是独立上游文件（§53 会自己下载/更新），安装包只装界面；`engines` 放在 `%APPDATA%` 下，跟着用户走。
- **系统代理由内核启动路径接管，不由界面单独写**：`ProxyEnable=1` 是 `start_engine` 里接管的那一步做的（§48 的固定代理/ PAC 二选一），停止时同一处释放；所以 E2E 只验「起内核 → 代理在」「停内核 → 代理回」，没有第二条写注册表的路径。
- **卸载不删用户数据**：`store.json`、`logs`、`engines` 留在 `%APPDATA%`，重装后配置与日志还在；真要清是用户自己删目录（这一条写进了上面的判据 11，不是「忘了删」）。
- **订阅创建即拉取**：新建订阅的目的就是拿到节点；把它和「刷新」分成两步会让用户以为导入失败（这正是这次 E2E 暴露的）。

### 坑

1. **云电脑到 GitHub 只有 5.5 KB/s**（§53 里量过），16.7 MB 的 Xray 要五十分钟。所以这一节的「内核」是脚本预置进 `engines` 的：**「从零下载内核」没有在全新安装里验**，那是 §53 用镜像验的。
2. **UIA 在 ssh 会话 0 里看不到会话 1 的窗口**：所有点在会话 1 里跑的驱动都必须用 `schtasks /sc once /st 23:59 /it` 起，不能直接在 ssh 里跑。
3. **`ValuePattern.SetValue` 不触发 Vue 的 `input` 事件**：WebView2 的输入框要用「点进去 + 剪贴板 + `Ctrl+A`/`Ctrl+V`」才真的改得动 `v-model`（§61 已经踩过一次，这次在订阅表单又踩到）。
4. **页签不是筛选器**：节点页顶部的 `Xray` / `sing-box` 选的是「用哪个内核跑」，不是「只看这个内核的节点」。一开始我以为 shadowsocks 节点只在 sing-box 页签可见，白改了两轮驱动；真正的原因是前端节点列表没刷新。
5. **侧栏不是 Button**：`Navigate-Robust` 用鼠标坐标点，模态框关掉后残留覆盖层会吞掉点击；改成按元素 `Name` 找、优先 `InvokePattern` 才稳。
6. **`sc query` 的中文输出在 bash 里是 GBK 乱码**：判「服务不存在」只认 `1060` 这个数字。
7. **cmd 里的竖线会被吃掉**：`powershell -Command "... | Select-Object"` 报 `'Select-Object' 不是内部或外部命令`，检查一律写 `.ps1` 用 `-File` 跑。
8. **`cleanup.sh` 会删 home 目录下的 `*.ps1`/`*.bat`/`*.txt`**：每轮验收要重新推启动器与驱动，否则第二轮「应用起不来」。

### 一句实话

- 这一节验的是 **MSI 装 / 首启 / 订阅 / 系统代理 / 停止 / 卸载**这一整条链，全部是云电脑上真机点出来的。
- **没验**：不带预置内核的全新安装（GitHub 限速）；`Win10` 与真正的物理 Windows 11 桌面（只有这台 Server 2022 + WebView2）；MSI 的「升级安装」路径（0.1.0 → 0.1.1 没做）；卸载时正在运行的应用会不会被拦住（脚本是先 `quit` 再卸的）。
- 还留下一个已知差异：卸载后 `engines` 与 `logs` 留在 `%APPDATA%`，这是有意的，判据 11 写的就是它。

## 63. 长跑/压力：同一实例里启停内核 60 轮，进程、句柄、系统代理三样都不留尾巴（2026-11-26，云电脑 cloudpc-test）

到第 62 节为止，所有验收都是「点一次、看一次」。这一节换一个问题：**同一个应用实例里，把内核反复启停几十次，会不会把进程、句柄、内存或系统代理留在错误状态里。**

它对应候选表里第 4 项「长跑/压力」，也是这一轮里唯一一件不需要真节点就能做的压测——两个节点都指向云电脑上的环回 shadowsocks 服务（8388/8389），内核的生死与系统代理的接管/还原才是被测对象。

构建：`x-matrix.exe` 11,115,008 B，md5 `2b48cd496cca5602f609be5c0d729e25`（与 §62 同一个包，未改代码）。

### 验法

```bash
bash /d/tmp/shots/63-soak-accept.sh soak0 2   # 冒烟：2 轮
bash /d/tmp/shots/63-soak-accept.sh soak1 20  # 正式：20 轮
bash /d/tmp/shots/63-soak-accept.sh soak2 40  # 追加：40 轮（同一实例，合计 60 轮）
```

脚本做三件事：

1. 起 8388/8389 两个环回 shadowsocks 服务，把 `del/store63.json` 推成应用的 `store.json`（`system_proxy=true`、`auto_connect=false`、两个节点、`last_engine=sing-box`）。
2. 用 `schtasks /sc once /st 23:59 /it` 在会话 1 启动应用（会话 0 的 ssh 里看不到窗口），再同样起 `63-soak.ps1`。
3. 驱动 `63-soak.ps1`（`D:/tmp/shots/63-soak.ps1`，335 行）每轮走**界面**：节点页 → 点该行 `启动` → 等按钮变 `运行中`（最多 30s）→ 记内核 PID / 注册表代理三项 / 应用 `ws·handles·threads` → 首页 → 点 `停止` → 等节点页按钮回到 `启动`（25s）→ 再记一次残留内核与代理。

判据里「最小」和「残留」是分开记的：`left` 只算**不属于基线**的内核。基线是脚本启动时已经在跑的那个环回测试服务（`sing-box#2104`），它不是被应用拉起的，不能算成泄漏。

### 判据

| # | 要证的事 | 结果 |
|---|---|---|
| 1 | 每轮都能从界面把内核拉起来 | ✅ 60/60 轮 `start=True`、`running=True` |
| 2 | 每轮「启动→运行中」的耗时稳定 | ✅ 2315–2450 ms（60 轮全部落在 2.3–2.5 秒） |
| 3 | 每轮都能从界面把内核停掉 | ✅ 60/60 轮 `clicked=True`、`backToStart=True` |
| 4 | 停止后没有残留内核进程 | ✅ 60/60 轮 `left=`（空）；每轮 `kernels` 里只有基线 `sing-box#2104` + 当轮新 PID |
| 5 | 每轮拉到的是**新**内核 PID | ✅ PID 逐轮变化（`xray#4616 → #2376 → #7752 → … → #4868`），未出现同一 PID 复用 |
| 6 | 起内核后系统代理被接管 | ✅ 60/60 轮 `ProxyEnable=1`、`ProxyServer=127.0.0.1:7890`、`AutoConfigURL=`（空） |
| 7 | 停止后系统代理被还原 | ✅ 60/60 轮 `ProxyEnable=0`、`ProxyServer=`（空）、`AutoConfigURL=`（空） |
| 8 | 工作集不随轮次上涨 | ✅ 20 轮：14.3–14.9 MB；40 轮：13.5–14.9 MB；无单调上涨 |
| 9 | 句柄不随轮次上涨 | ⚠️ 起点 512–517，收敛在 527 上下（最大 533），最后 8 轮持平 —— 判「未证泄漏」，不是「证明不泄漏」（见下面的坑 2） |
| 10 | 线程数有界 | ✅ 17–23，无累积 |
| 11 | `store.json` 不被反复重写变大 | ✅ 20 轮后 2369 B、40 轮后仍 2369 B |
| 12 | 收尾三件套干净 | ✅ `ProxyEnable=0`；`schtasks /query \| findstr xm` 为空；`cleanup.sh` 报 `tasks-above-should-be-empty` |

### 设计理由（为什么这么测）

- **走界面、不走命令**：这一项要证的是「用户反复点开始/停止」会不会出问题。直接调 IPC 只能证后端，绕过了前端的状态镜像与按钮状态机；而真实缺陷往往就在那两处（§47 的幽灵节点就是这么来的）。
- **按名字找按钮、不按坐标**：WebView2 里同一个按钮的位置会随列表滚动/窗口变化，坐标点击会点空；按 `Name` 找元素再 `InvokePattern`，即使点空了也是「找不到」而不是「点到别的东西」。
- **判据里区分「基线内核」**：云电脑上一直有一个环回 `sing-box` 测试服务在跑（8388/8389 的 ss 节点），不把它算成泄漏，否则每一轮都会「假失败」——这正是后面坑 1 的来由。
- **两段式记录**：每轮记两次（起后、停后）。只记一次的话，无法区分「代理没接管」和「代理接管了但收尾没还原」。

### 坑

1. **`$home` 是 PowerShell 的自动变量**：脚本里写 `$home = Navigate-Smart '首页' '停止'`，赋值被忽略，日志里打印出 `C:\Users\Administrator`，而 `if ($home)` 永远为真 —— 循环「看起来停成功了」，其实只是碰巧点到了。改名 `$onHome` 后日志才对。同一个坑在 §61 的驱动里已经踩过一次（当时改的是 `$tag:`）。
2. **句柄那一条只能判「未证」**：60 轮里句柄从 512–517 抬到 527 附近，中途出现过 533。抬升集中在前 15 轮，之后 8 轮持平，看不出线性增长；但也没有回到起点。要证「不泄漏」需要更长时间的跑（几百轮 + 每轮强制 GC）或者直接查句柄类型分布——这两件这一轮没做。**所以这一节的结论是「60 轮内没有可观测的泄漏」，不是「没有泄漏」。**
3. **首轮工作集明显偏高**（26 MB → 第 1 轮 14.4 MB）：首轮包含 WebView2 首次渲染与内核首次拉起的分配，之后被系统回收。比对时不要拿首轮当基线。
4. **`findstr DONE` 会骗人**：第一次查 40 轮是否结束时，`del 63-soak.txt` 因为文件被 PowerShell 占着而失败，`DONE` 还是上一轮的——`finished` 是假的，日志只到第 38 轮。判「跑完」要同时看最后一行 `cycles: N failures: 0`，不要只找 `DONE`。
5. **环回 ss 服务要单独起、且不会自己退**：8388/8389 那两个服务是压测的「节点」，内核起来后 `kernels` 里总会多一个 `sing-box#<pid>`，这是测试基础设施，不是产品的残留进程。
6. **模式切换的 `running` 状态不是「内核已退出」**：停止后按钮回 `启动` 只证前端状态机走完了；真正的证据是 `kernels` 里那个 PID 消失（判据 4）。
7. **`store63.json` 的 `settings.system_proxy` 改成 `true` 才算数**：第一次跑 60 轮时种子还是旧版（`system_proxy=false`），代理一次都没接管，日志里全是 `ProxyEnable=0`。种子值错了，失败会伪装成「产品不接管代理」。

### 一句实话

- 60 轮全部走界面、全部真机点出来：**没有残留内核、没有残留代理、没有 PID 复用、工作集与线程数有界。**
- **没验**：经代理的真实流量（长跑里只查注册表与进程，`curl` 只在 §62 验过一次）；几小时级别的稳定性（60 轮约 9 分钟）；TUN 模式下的长跑；服务模式下的长跑；真实远程节点的长跑。
- 句柄那一条按上面坑 2 的说法只到「未证泄漏」——这是这一节唯一没打完的判据。

## 64. 「关于」页不再说自己不会：TUN 与内核更新从「不支持」翻成「支持」（2026-11-27，云电脑 cloudpc-test）

§58 做完 TUN、§53 做完内核在线更新之后，`src/views/AboutView.vue` 的能力对照表里那两行**一直没改**：`supported: false` + 「没做：要装虚拟网卡驱动…」「没做：内核需手动放进 engines 目录」。这一页是我们唯一向用户声明「我能做什么、不能做什么」的地方，所以它说错话比不做更糟——用户会以为这个客户端没有 TUN，或者永远只能手工换内核。

这一节只改文案与两个布尔，不改任何功能代码。

### 要证的三件事

1. 「TUN 虚拟网卡」与「在线更新内核」两行的徽章从红「不支持」变成绿「支持」。
2. 备注文案和新能力一致（TUN 的边界写清楚：只对 sing-box、与系统代理互斥、非管理员要先装服务；内核更新写清楚 sha256 有就核、没有就明说）。
3. 三份字典（简/繁/英）同步，`npm run check` 全绿。

### 验法

```bash
bash /d/tmp/shots/64-about-accept.sh about1
```

脚本：部署新二进制 → 推一份应用能接受的 store → `schtasks /it` 在会话 1 起应用 → 推驱动 `64-about.ps1` → 驱动点侧栏「关于」→ 用 `TrueCondition` 枚举把能力行（`ControlType.ListItem`）的 `Name` 全部打出来 → 把最后一节滚进视野后截图（`CopyFromScreen`，窗口 rect 由 `GetWindowRect` 拿**物理**像素，UIA 的 `BoundingRectangle` 是逻辑像素，高 DPI 下直接截会裁掉右边和下边）。

判据靠两样东西：UIA 里每行的 `Name` 会把「名字 + 徽章 + 备注」拼成一串（例如 `TUN 虚拟网卡支持支持，但只对 sing-box：…`），以及截图里徽章的实际颜色。

### 判据

| # | 要证的事 | 结果 |
|---|---|---|
| 1 | TUN 行徽章 = 支持 | ✅ UIA：`TUN 虚拟网卡支持支持，但只对 sing-box：Xray 内核没有 TUN 入站；TUN 与系统代理互斥；非管理员要先装内核服务。`；截图 `859×769` 里该行徽章为绿 `支持` |
| 2 | 内核更新行徽章 = 支持 | ✅ UIA：`在线更新内核支持支持：查 GitHub Release → 下载 → 有 sha256 就核对、没有就明说「未核对」→ 替换，旧文件留 .old。` |
| 3 | 其余七行没被改坏 | ✅ 系统代理/分流规则/策略组/订阅/连接管理/配置备份/PAC 仍是 `支持`（PAC 的备注保留「只表达域名这一层」） |
| 4 | 三份字典键数一致 | ✅ `python scripts/gen_i18n.py` 输出三份各 **865** 键（没有新增键，只改了两条 note 的值） |
| 5 | 门槛 | ✅ `npm run check`：architecture 68 文件、contract up to date、vitest **116 passed**（12 文件） |
| 6 | 构建 | ✅ `npx tauri build --no-bundle` → `x-matrix.exe` 11,115,008 B，md5 `640a075422acc50849586effaf33bcfd` |

### 设计理由

- **「不支持」必须能被推翻**：这条页面存在的理由是「宁可说不支持，也不放一个点了没反应的假开关」。反过来同样成立——功能做完还挂着「没做」，就是把用户往别的客户端赶。所以 `AboutView.vue` 的头注释里加了一句：每次发版都要拿这张表对着实际能力重读一遍。
- **备注写在能力边界上，不写营销词**：TUN 一句里塞了三件用户会踩的事（只 sing-box / 与系统代理互斥 / 要管理员或服务）；内核更新一句里塞了校验语义（有 digest 就核、没有就明说）。这正是「更干净」的口径：把代价写在能看见的地方。
- **改值不改键**：`about.caps.tun.note` / `about.caps.update.note` 两个键名保留，只换三种语言的值，`gen_i18n.py` 的键数因此不变（865），不会把契约检查搞红。
- **截图要拿物理像素**：这条坑是这一节现学的（见坑 1），写进验收脚本而不是留在脑子里。

### 坑

1. **`CopyFromScreen` 要物理像素，UIA 给的是逻辑像素**：先按 `BoundingRectangle` 截图，得到的 PNG 是 `861×757`，右边和下边各被裁掉一块——看起来像「页面滚不到底」，其实是被截掉了。改用 `GetWindowRect` 拿物理矩形后才对（这台机器 100% 缩放，两者数值接近，但窗口最大化后仍有差值）。
2. **这台云电脑的屏幕比窗口小**：`ShowWindow(SW_MAXIMIZE)` 后窗口是 `859×769`，能力表本来就比屏幕长，「一次截全」做不到；最后是靠把最后一行 `ScrollIntoView` 滚进视野，让 TUN 行落在画面最底部。
3. **`ScrollPattern` 在 WebView2 上拿不到**：遍历所有后代求 `ScrollPattern` 全部失败（`scroll pattern: not found`），鼠标滚轮在被裁剪的窗口上也滚不动内容。只能靠 `ScrollItemPattern.ScrollIntoView`。
4. **`cleanup.sh` 会删 home 下 `*.png`**：第一次跑完验收再回头 `scp` 截图，文件已经没了；截图必须在 `cleanup.sh` **之前**拉走，或者只删任务不删文件。
5. **能力行的 `Name` 是拼串**：`Text` 子元素没有被单独暴露成控件，整行的 `Name` = 名字 + 徽章 + 备注，所以判「徽章是支持还是不支持」只能在这一串里找位置，不能指望有独立的 badge 元素。

### 一句实话

- 这一节改的是**我们对自己的描述**，不是能力本身；两行从红翻绿，三份字典同步，门槛与构建都过，真机截图与 UIA 文本双证。
- **没验**：英文/繁体界面下的实际渲染（只核了字典键数，没切语言截图）；另外这一页其余七行的文案没有逐条重读（只确认它们没被动过）。
- 顺带说清一件事：这一节不是「修 bug」，是**修一句已经过期的自我描述**——它能在仓库里躺两个月，说明没有一个「发版前对着能力表重读」的检查。这条检查目前靠人，没进 CI。

## §65 启动检查内核更新：缺内核的提示条 + 每天最多一次的闸（2026-11-27）

§53 把「下载并换内核」做完了，但它只挂在设置页的一个按钮上：新装的应用没有一个内核，首页只会说「未运行」，用户得自己猜到去设置页翻「内核二进制」。§64 又把关于页那两行「不支持」翻成了「支持」，于是落差更明显——关于页说有，首页却不说怎么用。这一节补两件前端事：

1. **缺内核时，首页自己说清楚**：缺哪个文件、应该放在哪个目录、「打开设置」和「打开目录」两条路，外加一个「知道了」不再烦。
2. **启动时自动查一次更新**：查 GitHub Release，每天最多一次；只提示不自动换；开关关掉就一个请求都不发。

两项都只动前端（`src/services/kernelupdate.ts` 是新增的纯逻辑，配 20 条 vitest），Rust 侧一行没改，所以命令数仍是 98。

### 验法

脚本 `D:/tmp/shots/65-accept.sh hint2`（6 次启动）、`65-shots.sh`（复现两张图）、`65-off.sh`（只测开关）。远端助手 `65-e2e.ps1` 按 `-Phase` 分 A / A2 / B / B2 / OFF / ON / STATE。

1. 清掉 `%LOCALAPPDATA%\com.xmatrix.client`（WebView2 配置目录，`localStorage` 就在里面）与 `engines\` 里的两个内核，推一份只含一个节点、`last_engine = xray` 的 store。**这一步很重要**：不删配置目录，上一次的「知道了」还留着，提示条根本不会出现。
2. 起应用 → `-Phase A`：读提示条的标题、目录行、缺文件行、三个按钮是否存在，然后点「知道了」。
3. 杀掉重启 → `-Phase A2`：提示条应为 0（关掉了就不再烦）。
4. 把真 `xray.exe`/`sing-box.exe` 放回 `engines\`；用 `65-patch-feed.py` 把二进制里两条 feed URL **等长**换成 `http://127.0.0.1:8080/` 加若干 `x`（校验各出现一次、总长不变），这样测的是真二进制真走的同一条代码，只是把 GitHub 换成本机镜像；镜像返回一份 `tag_name: v99.9.9` 的 release。
5. 起应用 → `-Phase B`：首页应出现「发现新内核 99.9.9」；截图。
6. 同一天再启动一次 → `-Phase B2`：横幅应消失（闸已落）。
7. `-Phase OFF` 把「每天自动检查内核更新」拨到关；重启后 `-Phase STATE` 只读开关状态（应为 Off），再 `-Phase ON` 拨回来（On）。
8. 数证据：镜像 `mirror.log` 里 `200 /xxx…` 出现的次数就是「真发出去几次」；`404 /nope` 那行是探活，单独看。

### 判据

| # | 判据 | 结果 |
|---|---|---|
| 1 | 内核目录空时，首页出现缺内核提示条 | ✅ `hint title hits: 1`，文本 `还没有可用的内核` |
| 2 | 提示条写明目录 | ✅ `C:\Users\Administrator\AppData\Roaming\com.xmatrix.client\engines` |
| 3 | 写明缺哪个文件 | ✅ `缺少 xray.exe。它应该放在这个目录：` |
| 4 | 三条操作都在 | ✅ `打开设置: True`、`打开目录: True`、`知道了: True` |
| 5 | 关掉后当次消失 | ✅ `click 知道了: True` → `hint after dismiss: 0` |
| 6 | 关掉后重启仍不出现 | ✅ A2 `hint after restart: 0`、`update banner: 0` |
| 7 | 有内核且有新版本时首页提示 | ✅ B `update banner lines: 1`，`发现新内核 99.9.9（本机 26.10.31）` |
| 8 | 同一天第二次启动不再提示 | ✅ B2 `update banner after relaunch: 0` |
| 9 | 一天只查一次（真发出去的请求数） | ✅ 镜像日志整个 run 只有 **1** 行 `200 /xxx…`（299 bytes） |
| 10 | 开关能拨动并读出状态 | ✅ `flip switch: On -> Off`、`switch after: Off`；`Off -> On` |
| 11 | 关掉后重启仍是关 | ✅ 重启后 `switch before: Off`（读的就是持久化后的状态） |
| 12 | 两张图能对上文字 | ✅ `65-shot-A.png` 230,662 B / `65-shot-B.png` 207,061 B |

计数：命令 **98**（不变）、`cargo test --lib` **539**（不变）、vitest **136**（13 文件，+20）、i18n **873** 键 × 3（865 → 删掉一条没人再引用的 `home.binaryMissing`、加 9 条 → 873）。

### 设计理由

- **提示条只在前端判断，不去猜后端**：`showKernelHint({missing, running, dismissed})` 三个条件合取。少一个都会出现「内核好好跑着还劝你装内核」这种蠢话；`running` 参与判断是为了让正在跑内核的用户不被提示条挤走视线。
- **闸只认「查成功」那一刻**：`recordCheck` 只在拿到 release 之后写时间戳。查失败（断网、GitHub 5xx）不写，下次启动还会再试——否则一次网络抖动就把用户锁在「今天不再检查」里。这是 §53 那条「没有 digest 就明说未核对」的同一个原则：失败要如实，别假装成功。
- **开关在发请求之前就返回**：`autoCheck(kind, { enabled })` 里 `if (!enabled) return null`，不是「查了但不显示」。关掉开关的用户不应该被偷偷发出去一个 HTTPS 请求。
- **「知道了」记在 `localStorage`，不写 store**：它不是配置，是「这次别烦我」。写进 store 会让 WebDAV 备份把「某人某天点过一次知道了」也带到另一台机器上；而且 store 的字段一旦多一个就要迁移。
- **提示只提示，不自动换内核**：换内核要重启内核、要断线，这种事必须用户按下按钮（§53 的设置页那两颗）。首页这条横幅的注释里就写着「这里只提示」。

### 坑

1. **`cleanup.sh` 会删掉家目录下的 `*.ps1` 和 `*.png`**。每轮都得重推 `65-e2e.ps1` 与 `run-app65.ps1`，截图要在清理**之前**拉回来，否则下次跑就是这样：`A png: missing bytes`、驱动日志也不存在（`-File … 65-e2e.ps1` 报「不存在」）。我第一次就是这么白跑一轮。
2. **开关的「名字」是一个 `Text`，不是那个按钮**。`Find-Name '每天自动检查内核更新' 'eq'` 先命中旁边那行说明文字，它没有 `TogglePattern`，于是 `switch found: True`、`click: True`、状态却纹丝不动——**点击成功不是行为证据**。必须按 `ControlType.Button` 过滤，再用 `TogglePattern.Toggle()`；`aria-checked` 在 UIA 里就表现为 `ToggleState`。
3. **WebView2 上的 `PropertyCondition` 按中文名找元素会漏**（`FindAll` 返回 0，而 `TrueCondition` 枚举里明明有）。所有查找都是 `TrueCondition` + PowerShell 里 `-eq` 过滤，这条从 §51 一直用到今天。
4. **窗口比屏幕宽**：应用 1135 px，云电脑桌面只有 859 px，截图上「知道了」被切在右边看不见（但 `Invoke` 照样有效）。所以截图只能证「文字与两个按钮」，第三个按钮靠 UIA 的 `IsEnabled/Name` 证。
5. **`scp` 拉 Windows 路径要用正斜杠**：`Administrator@host:C:\Users\...` 会报「No such file or directory」，`C:/Users/...` 才行。
6. **`del 不存在的文件` 会打一行「系统找不到指定的文件。」**，那不是失败，别被它骗着去排查。
7. **镜像的 `200 /xxx…` 计数要在请求落地之后再读**。B 阶段刚启动完就读会读到 0（应用那一下还在路上），B2 才看见 1——看起来像「第二次才查」，其实是同一个请求晚了几秒。结论以镜像日志行数为准，不以某个时刻的读数为准。
8. **同一个 `localStorage` 里既放开关又放闸**：想验「关掉就一个请求都不发」，得同时满足「闸没落」+「开关是关」，而闸恰恰是上一次成功检查写下的。删配置目录会把开关也一起清成默认 On——所以这条只能靠单测 `autoCheck(enabled:false)` 证，真机只能证「闸落了一次就不再发」。这条写进下面的「一句实话」。

### 一句实话

- 查更新这一半是拿**本机镜像**验的（feed URL 等长替换，真二进制、真代码路径、假上游）。真去 `api.github.com` 拉一次 release 在本节**没有**重验，§53 验过的那次靠的是同一段代码。
- 补记（2026-11-28 03:29，正式 MSI 在 cloudpc-test 全新安装后首次启动）：首页出现「发现新内核 26.11.9（本机 26.10.31）」。这一次是**真 **、真解析，没有镜像也没有改二进制——所以「查 GitHub Release → 解析 tag_name」这一段在真上游是通的；仍然没验的是 rate limit / 403 分支和真下载（云电脑到 GitHub 只有 5.5 KB/s，见 §53）。
- 「开关关掉 → 一个请求都不发」只有单测证据（`src/services/kernelupdate.test.ts` 里 `autoCheck` 的 `enabled: false` 分支），真机上闸已经落过，分不开是闸挡的还是开关挡的。
- 提示条与横幅只验了**简体中文**；英文/繁体只保证键存在、渲染没逐条看（与 §64 同一个口子）。
- 「打开目录」按钮点了存在、点了不报错，但**没有验资源管理器真的弹到那个目录**——`explorer.exe` 在新会话里起来后很可能在别的桌面，UIA 也看不见它。
- 关掉提示后的「不再烦」只验了同一次安装配置（`localStorage` 持久）；换用户、换机器不保证。

## 66. P0 桌面壳（Avalonia）+ Rust core 通道：窗口里的「启动内核」真的把内核拉起来了（2026-11-28，云电脑 cloudpc-test）

**为什么有这一节**：用户 2026-11-28 决定「按 Clash 的 UI 质感、用原生框架重写」，选定 **Avalonia + Rust sidecar**（`docs/REWRITE-PLAN.md`）。P0 的任务书是 `docs/REWRITE-P0-TASK.md`：Rust 侧多一个 `x-matrix-core.exe --serve` headless 通道（`/health` `/status` `/nodes` `/engine/start` `/engine/stop` `/shutdown`，回环 + token），Avalonia 侧一个能自证「它真的在跟 core 说话」的壳。这一节只证 P0 那 8 条判据，不证观感（P2 的事）。

### 验法

本机（两道门槛 + 两个构建）：

```bash
cd src-tauri && cargo test --lib              # 564 passed
cd .. && npm run check                        # vitest 136（13 文件）
cargo build --release --manifest-path src-tauri/Cargo.toml
DOTNET_ROOT=D:\CODE.config\dotnet D:\CODE.config\dotnet\dotnet.exe \
  publish desktop/XMatrix.Desktop -c Release -r win-x64 --self-contained true -o /d/tmp/p0pub
```

云电脑（`D:/tmp/shots/p0-accept.sh <label>` + `p0-e2e4.ps1`，另一份 `D:/tmp/shots/startclick.ps1` 专门点按钮）：

1. tar 管道推 `C:\p0`（219 文件 / 101 MB），scp `x-matrix.exe`（core）与种子 `store-p0.json`（两节点、`system_proxy=true`、`mixed_port=7890`、`last_engine=xray`）。
2. `schtasks /it` 起应用（会话 1 才有窗口）。
3. core 侧：读 `%APPDATA%\com.xmatrix.client\core.endpoint`（`port/token/pid`），打 `/health`、`/nodes`、无 token 的 `/nodes`、`/shutdown`，再读端点文件是否消失。
4. 窗口侧：UIA 读四项导航、节点行、状态栏；再**真鼠标点**「启动内核」「停止内核」，每一步查 `Get-Process xray,sing-box`、`/status`、注册表 `ProxyEnable/ProxyServer`、`Get-NetTCPConnection -LocalPort 7890`。
5. 收尾 `cleanup.sh`，确认 `ProxyEnable=0x0`、无 `xm*` 计划任务。

### 判据

| # | 判据 | 结果 |
|---|---|---|
| 1 | `--serve` 不发窗口、只发端点文件 | ✅ 起 core 后 `MainWindowHandle=0`；端点 `port=1993 pid=9984 tokenLen=32`（每轮端口都不同：1069/12186/14436/14666/1993…） |
| 2 | `/health` 回 `{"ok":true,"version":"0.1.0"}` | ✅ |
| 3 | `/nodes` 回两节点且只含名字/协议/地址 | ✅ `[{"host":"8.134.34.136","id":"vless-18ea2e7eabfffa7c-0","name":"The-One-Line-in-US","port":10101,"protocol":"vless"},{…"香港-HK-02"…}]` |
| 4 | 不带 token 一律 401（未知路径也是） | ✅ `dispatch()` 先验 token 再路由；`token_matches` 异或累加常数时间 |
| 5 | `/shutdown` 先排水再删端点 | ✅ 返回 `{"ok":true}` 后 `endpoint gone: True`，代理复原 |
| 6 | Avalonia 壳四项导航 + 节点页读 core 真实数据 | ✅ 文本 `core 已连接`、`2 个节点`、两行 `The-One-Line-in-US / 8.134.34.136:10101 / VLESS`、`香港-HK-02 / 203.0.113.7:8443 / VLESS` |
| 7 | 底部状态栏显示内核与代理实况 | ✅ `内核：未运行 · 系统代理：关`、`127.0.0.1:1993 · pid 9984` |
| 8 | 窗口里点「启动内核」→ 内核真起来 + 系统代理被接管；点「停止内核」→ 都退回去 | ✅ 点后 `xray#2424`、`ProxyEnable=1 ProxyServer=127.0.0.1:7890`、`/status running=True kind=xray node=The-One-Line-in-US pid=2424 mixed=7890`、`listener 7890: 2424`；点停止后内核空、`ProxyEnable=0 ProxyServer=` |

产物：`src-tauri/target/release/x-matrix.exe` 10,816,512 B md5 `501aebe113cc9b8f20ed065b40f2f6c0`；`dotnet publish` 219 文件 / 101 MB（自包含，含 .NET 运行时）。

### 设计理由

- **core 与界面之间只走回环 HTTP/JSON**，不引 axum/hyper，手写的那一小段 HTTP/1.1 只做三件事：一行状态行、`Content-Length`、`Connection: close`。界面换框架（现在是 Avalonia，将来还可能换）时，协议不用动；协议越窄，换壳的成本越低。
- **token 走文件不走命令行**：`core.endpoint` 只有当前用户可读，`{"port","token","pid"}` 用 `tmp` + rename 落盘。命令行参数会出现在别的进程的 `Get-CommandLine` 里，文件不会。
- **先验 token 再路由**：未知路径也回 401，避免把「有哪些路由」这个信息泄露给本机上的其它进程。
- **窗口先按屏幕收一次**：`FitsScreen()` 用 `WorkingArea / Scaling` 算 DIP 上限并压 `MinWidth/MinHeight`。云电脑 1920×1080@150%、实际可视 1280×800，按 1120×720 DIP 摆会有一个按钮在屏幕外——那不是审美问题，是「点不到」。
- **失败要被看见**：`RunBusyAsync` 先 `RefreshAsync()` 再写错误行。反过来写会被 `/status` 那一次渲染立刻覆盖，用户看到的就是「点了没反应」——真机上确实如此，见坑 4。

### 坑

1. **Windows 上 `listener.set_nonblocking(true)` 会被 accept 出来的 socket 继承**。`read_request` 的 `stream.read()` 于是在数据还没到时返回 `WSAEWOULDBLOCK`（os error 10035），界面读到的是 500 正文 `无法立即完成一个非阻止性套接字操作。`。数据恰好在缓冲区时又能成功——所以 curl/PowerShell「多数时候是通的」，只有界面一直失败。修法：`handle_connection` 开头显式 `stream.set_nonblocking(false)`。这一条是本项目最像「玄学」的 bug，判据 3 之前的所有尝试都栽在它上面。
2. **.NET 的 `PostAsJsonAsync` 发的是 chunked**（长度未知），而 core 只按 `Content-Length` 读正文 → 正文为空 → 400 `请求体不是合法 JSON：EOF while parsing a value at line 1 column 0`。修法：`JsonSerializer.Serialize` + `StringContent`（长度已知）。**「HTTP 能通」不等于「正文能通」**，这一次是通道本身在说谎。
3. **HttpClient 会复用连接，而 core 一次连一个请求**。复用让它把第二个请求写到正在关闭的 socket 上，客户端看到 `Unable to read data from the transport connection: 你的主机中的软件中止了一个已建立的连接`。修法：客户端 `ConnectionClose = true` + 服务端写完 `shutdown(Write)`（让 FIN 先走，而不是直接 drop 触发 RST）。
4. **错误行会被下一次刷新抹掉**：`catch` 里先写 `操作失败：…` 再 `await RefreshAsync()`，刷新按 `/status` 重画状态行 → 错误只活了 0 毫秒。真机上表现为「点了没反应、也没有报错」。修法：先刷新，再写错误。
5. **XAML 里字符串中间的 `{...}` 不是转义**：`Text="系统代理状态：{StatusText} 在…"` 会把原文整句画出来。修法是把它写成一句正常的话，状态只从底部状态栏看。
6. **`FitsScreen()` 抛异常会连带吞掉首次刷新**：`Opened += async` 里先 `try { FitsScreen() } catch` 再 `await RefreshAsync()`。原先是「尺寸修不好 → 首次读取也没发生」，表现为启动后节点列表空、点「刷新」才有——看起来像 core 没数据，其实是界面没读。
7. **注入的鼠标点击第一次只激活窗口**：`schtasks` 起的壳在后台，第一次 `mouse_event` 落在非前台窗口上只把它拉到前台，按钮不响应。`startclick.ps1` 的顺序是「先点一次侧栏『订阅』→ 再点『节点』→ 再点『启动内核』」；单点一次按钮会得到 `clicked … (no kernel yet)` 而看不出原因。`SetForegroundWindow` + `GetForegroundWindow` 对得上也不够，必须真有一次点击。
8. **Avalonia 的 `InvokePattern.Invoke()` 在这台机器上不可用**（PowerShell 里抛 `使用"0"个参数调用"Invoke"时发生异常`），而 `LegacyIAccessible.DoDefaultAction()` 也不报错但没效果。按钮只能靠坐标点；而 `GetWindowRect` 用 `Add-Type -MemberDefinition` 的 `out RECT` 会恒返回 `0,0 0x0`——坐标只能取 UIA 的 `BoundingRectangle`，这个窗口的 DIP 与物理像素恰好 1:1（`1135×757` 对 `1120×720`），所以这一步没有缩放问题。
9. **accept 循环里的 `active` 计数**、`/shutdown` 排水 3 秒：如果客户端在排水窗口里写响应，会拿到 `{"ok":true}`；超出窗口才可能被切断。P0 没验「排水超时」那条分支。

### 一句实话

- P0 **只**做到「通道 + 四项导航 + 节点页 + 启停」。其余 10 个视图、托盘、单实例、提权、订阅/规则/日志/设置全都还在 Vue 版里；core 现在只有 6 条路由，P1 要把 98 条 IPC 一条条映射过来。
- core 复用的是 Tauri 版的业务体（`commands::engine::prepare_start/start_engine`、`sysproxy`、`store`），但 `commands/` 里的函数仍然吃 `tauri::State`/`AppHandle`。P0 用 `CoreContext` 把状态拿出来，P1 还得把业务体从 Tauri 壳里彻底剥开——**现在两边不是一份代码，是一份代码的两个入口**。
- 壳里 UIA 能看到 `NodeItem { Id = …, Name = … }` 这种调试串（`ItemsControl` 把对象 `ToString()` 挂成了 Name），P2 要压掉，否则读屏软件会念出类型名。
- 自包含发布 101 MB / 219 文件，没有做单文件裁剪、没有签名、没有安装包；托盘、单实例、提权、深色主题都还没进 Avalonia 壳。
- 判据 8 的两次成功是同一台机器、同一个账号、非 RDP 会话（`schtasks /it` 起的交互会话）。**RDP 里手动点**没验；真键盘也没验（与 §60 同一个口子）。

### 补记（2026-11-28 19:00）：第 9 条「窗口必须落在屏幕内」

判据 8 那次通过之后我自己又跑了一轮整机验收，才发现窗口本身压在了屏幕外：UIA 报出的按钮横坐标是负数（`btn 首页 rect -42,108`），截图里标题栏只剩 `trix` 三个字母。这条不修，判据 8 的「点得到」就只是自动化脚本碰巧点到了，人手在屏幕上找不到按钮。

**验法**：`D:/tmp/shots/p0-acc3.sh`（`-Label` 给个名字）在云电脑上跑一遍六段：A core 通道（端点文件 / `/health` / `/nodes` / 401 / 404）→ B 窗口几何（`GetWindowRect` + `GetSystemMetrics` + 全量按钮坐标）→ C 四页导航并逐页截图 → D 窗内点「启动内核」后每秒轮询到 core 与注册表一致 → E 窗内点「停止内核」同样轮询 → F `/shutdown` 后核对端点文件消失、进程归零、代理复原。

**判据与实测（`acc6`，2026-11-28 18:53）**：

| # | 判据 | 实测 |
|---|---|---|
| 9.1 | 窗口矩形完整落在屏幕内 | `B1 window rect: 10,17 to 837,774 (827x757)`，`B2 screen: 844x795` |
| 9.2 | 侧栏与页内按钮的坐标全为正、在屏幕内 | `首页 32,127` … `去节点页 269,298`；`启动内核` 点中的是 `686,149` |
| 9.3 | 窗内启动 → 内核起来、代理被接管 | `D1 converged: True`，`xray#10076`，`ProxyEnable=1 ProxyServer=127.0.0.1:7890` |
| 9.4 | 窗内停止 → 内核退出、代理复原 | `E1 converged: True`，内核空、`ProxyEnable=0` |
| 9.5 | 退出后 core 归零、端点文件消失 | `F2 endpoint gone: True`、`F3 core processes left: 0`、`F5 kernels at exit: []` |

**设计理由**：窗口定位不能靠推算。这台机器上 Avalonia 的 `Screen.WorkingArea` 报 `1920×1140 @1.5`、`GetSystemMetrics` 报 `1280×800`、而截图与 UIA 看到的是 `844×795`——三套数字互不相同，任何「按 96/120 DPI 换算应该放得下」的算式都会算错。所以 `desktop/XMatrix.Desktop/MainWindow.axaml.cs` 的 `SettlePlacement()` 改成量出来的结果说话：`GetWindowRect` 拿真实矩形、`GetSystemMetrics(SM_CXSCREEN)` 拿真实屏幕，按「右沿/下沿超出多少」回算要缩多少 DIP，最多三轮；屏幕比设计尺寸（1120×720）还小时直接 `WindowState = Maximized`，把尺寸与布局都交给 Windows。

**坑**：

1. **`GetWindowRect` 的两种写法只有一个能用**：PowerShell 里 `Add-Type -MemberDefinition` 的 `out RECT` 恒返回 `0,0 0x0`；C# 里用 `[DllImport]` + `[StructLayout(Sequential)]` 就正常。同一个 API，两种 P/Invoke 声明方式结果不同。
2. **窗口宽度改变后内容不会自动重排一次**：`Width = target` 之后必须 `UpdateLayout()`（必要时再 500 ms 后补一次 `SettlePlacement()`），否则右对齐的工具栏还留在旧宽度上——截图上看起来像「按钮丢了」。
3. **`D1 converged` 判据自己写错过两回**：`[bool]$Kernels` 里 `$Kernels` 是变量不是函数调用（恒 `$null` → 恒 False）；一次性 `-and` 长链在这版 PowerShell 里也不可靠。改成逐项 `$haveKernel / $isRunning / $proxyOn` 三个布尔再与，才对得上日志里已经成立的 `running=true proxy=1`。
4. **截图文件名不要用中文**：`scp "…/acc-首页.png"` 在 cmd 语义下静默失败，回拉目录里什么都没有；改成 `acc-home/acc-subs/acc-settings/acc-nodes` 之后一次就到位（要中文名也行，用 `C:/...` 正斜杠并单独重拉）。
5. **壳在后台启动时，第一次 `mouse_event` 只把窗口拉到前台**：必须先点一次页面（例如「订阅」→「节点」）再点真正的按钮，否则永远 `(no kernel yet)`，而且日志上看起来与「按钮没响应」一模一样。

**一句实话**：窗口在 844 宽的这台虚拟桌面上右沿仍会压出去 6–15 px（记 I-05），按钮可靠 UIA 拿到、自动化点得中，但人手在屏幕最右侧可能看不到「启动内核」——这是 P2 响应式布局要解决的，不是 P0 的判据 8 能掩盖的。

## §67 P1 批次 A：engine 与 sysproxy 的 24 条命令搬进 core 的 HTTP 通道

> 2026-11-29。重写计划的第一个功能性批次（`docs/REWRITE-PLAN.md` 的 P1）。这一节只证明
> 「命令能被 HTTP 完整地打一遍，行为与 Tauri 版一致」，不证明 GUI 已经用上它们——那是 P2。

### 验法

一条命令跑完，`D:/tmp/shots/p1-accept.sh`：

1. 清掉上一轮的内核、`xmp1` 计划任务与残留 `C:\p1`；
2. 推 `src-tauri/target/release/x-matrix.exe`（md5 `80da74fe3d8cde5602ce44e069ded637`）与一份带两个节点的种子 store 到 `C:\p1`，种进 `%APPDATA%\com.xmatrix.client\store.json`（`system_proxy=true`、`last_node_id=vless-18ea2e7eabfffa7c-0`、`mixed_port=7890`）；
3. 用 `schtasks /sc once /st 23:57 /it` 在**交互会话**里跑 `run-p1.bat`（`start "" C:\p1\x-matrix.exe --serve`，然后跑驱动）；
4. 驱动等 `core.endpoint` 出现，读端口与 token，先验「无 token / 错 token → 401」，再按 `C:\p1\routes.txt` 的 `路径|JSON 体` 逐条 POST，记状态码与正文前缀；`engine_apply`/`engine_start` 之后停 4 秒记内核 PID 与注册表，`engine_stop` 之后停 2 秒再记一次；
5. 结束后用 `/shutdown` 让**产品自己**还原代理，再核对 `ProxyEnable`、残留进程与计划任务，最后 `cleanup.sh`。

### 判据（实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | 无 token 访问 `/status` 被拒 | `A1 no token: 401` |
| 2 | 错 token 被拒 | `A2 wrong token: 401` |
| 3 | 22 条新路由都有响应，且 17 条成功 | `routes total=23 200=17 non-200=6` |
| 4 | 6 条非 200 全是**设计内**的错误分支 | `proxy_latency`/`proxy_speed`/`close_connection`/`close_connections` → 500 `{"code":"engine",…}`（内核没跑）；`group_delay`/`node_delay` → 404 `{"code":"not_found",…}` |
| 5 | 只读路由返回真数据 | `engine_version` → `"Xray 26.10.31 (Xray, Penetrates Everything.) a4a3dff (go1.27.3 windows/amd64)"`；`engine_binaries` → 两条 `present:true`；`engine_log_tail` → 内核真日志；`engine_config_preview` → 完整 xray 配置 |
| 6 | `engine_apply` 真的起了内核并接管代理 | `after /engine/engine_apply: kernels=[xray#3048] ProxyEnable=1 ProxyServer=127.0.0.1:7890` |
| 7 | `engine_start` 同样成立（第二次） | `after /engine/engine_start: kernels=[xray#6172] ProxyEnable=1 ProxyServer=127.0.0.1:7890` |
| 8 | `engine_stop` 真的停内核并还原代理 | `after /engine/engine_stop: kernels=[] ProxyEnable=0 ProxyServer=`（两次都对） |
| 9 | 覆盖测试是机器判定，不是人眼比对清单 | `every_ipc_command_has_a_route()` 对 `COVERED_MODULES=["engine","sysproxy"]` 严格、断言恰好 24 条；`NOT_ROUTED` 两条（`pick_engine_binary`、`engine_open_dir`）必须写理由 |
| 10 | Tauri 版的契约没被这套改动碰坏 | `src/services/bindings.ts` 逐字节未变（子代理重新生成后 diff 为空），`check:contract` 通过 |
| 11 | 门槛 | `cargo test --lib` **590 passed**（564→590，+26）、`npm run check` 全绿（architecture 70 文件、vitest **136**） |
| 12 | 退出后不留痕 | `/shutdown` → `endpoint gone: True`；末态 `ProxyEnable REG_DWORD 0x0`、无 `xmp1` 任务、无 `x-matrix/xray/sing-box` 进程 |

### 设计理由

- **路由表是唯一事实源**：`core/endpoints.rs` 的 `ROUTES: &[Route]` 同时被 `dispatch()` 和覆盖测试读，所以不会出现「测试绿但真路由没接」。路径就用 `ipc.rs` 里的函数名（`POST /engine/engine_start`），不转连字符、不复数化——名字一致才能用机器比对 98 条是否搬完。
- **薄壳不碰签名**：22+2 条命令的名字、参数名、返回类型、`///` 文档一字未改，业务体搬进 `src-tauri/src/services/`。这样 P1 期间 Vue 版继续能用、`bindings.ts` 不漂移，而 core 拿到同一份业务代码——两套传输共享一份实现，是这次重写能「不重写业务」的前提。
- **`Ctx` 的 state/proxy 是可选的**：不是每条命令都要窗口状态或代理守卫，缺了返回 `AppError::Internal` 而不是 panic；`Notifier` 在 core 侧是 `NoopNotifier`（这批命令原本零 `app.emit`，加 `AppHandle` 版就是死代码）。
- **`NOT_ROUTED` 必须写理由**：`pick_engine_binary`（原生文件对话框）与 `engine_open_dir`（弹 Explorer）是**窗口进程的壳动作**，headless core 没有窗口可弹。留白名单而不是硬塞路由，避免为了凑数把 UI 语义塞进服务端。

### 坑

1. **PowerShell 5.1 会把原生命令参数里的双引号吃掉**：`curl --data-binary '{"kind":"xray"}'` 到 core 变成 `{kind:xray}`，报 `key must be a string at line 1 column 2`。改成把正文写进 `C:/p1/body.json` 再 `--data-binary '@C:/p1/body.json'`。
2. **`Invoke-WebRequest` 在 5.1 上读不到 4xx/5xx 的正文**（`ErrorDetails` 与 `Response` 流都可能空），错误分支等于没法验。整条驱动改用 `curl.exe`（Server 2022 自带）+ `-w "\n%{http_code}"`，一次拿到正文与状态码。
3. **我自己写脚本时把 `\b` 写成了真退格**：`'C:\p1\body.json'` 在生成脚本的那一层被当转义，落到盘上的是 `C:\p1` + 退格 + `ody.json`，curl 报 `Failed to open C:\p1ody.json`。凡是 Windows 路径，脚本里一律用正斜杠 `C:/p1/...`。
4. **core 只按 `Content-Length` 读正文**：发 chunked 的客户端（.NET `PostAsJsonAsync` 就是这样）会得到「正文为空」。P0 已经因此栽过一次，这批验收脚本与将来的桌面客户端都必须发定长正文——这是通道的已知边界，记进 P2 的检查项。
5. **`p1.txt` 是追加写的，`findstr === DONE` 会命中上一轮**：驱动一启动就先 `Set-Content` 清空日志，`run-p1.bat` 里也先 `del /q`，否则 runner 5 秒就「完成」，只收到半轮结果。
6. **`run-p1.bat` 必须自己 `start` core**：第一次跑忘了，驱动等 120 次 `core.endpoint` 都没出现，日志只有一行 `FATAL core endpoint never appeared`——看起来像 core 起不来，其实是没人起它。

### 一句实话

23 次 POST 覆盖了本批全部新路由（含 6 条刻意打错的错误分支），P0 那 6 条 GET/POST 路由这一轮没有逐条重打（§66 已验，且本轮 `engine_apply`/`engine_start`/`engine_stop` 走的是新前缀）。**没验**：并发请求、`proxy_latency`/`proxy_speed` 的最长 5 秒同步占连接、以及「内核没跑」返回 500 `engine` 而不是 409 的语义问题（要加分体错误码就得同时改 `bindings.ts` 与前端，留到 P2 一起改）。批次 B/C/D 的 74 条命令同理，每批都要各自跑一遍这个脚本。

## §68 P1 批次 B：node / group / process / import 的 20 条命令进 HTTP 通道

> 2026-11-29。P1 第二批。范围：`node` 12 + `group` 5 + `process` 1 + `import` 2。做完这一批，
> 通道上有 44 条路由（A 的 24 + B 的 20），覆盖测试同步收紧到 6 个模块。

### 验法

`D:/tmp/shots/p1-accept.sh`（与 §67 同一个，只换 `p1-routes.txt`）：推 core（md5 `500df0355ee3b614daec0f403844aee1`）+ 两节点种子 → 交互会话 `--serve` → 逐条 POST → `/shutdown` 收尾。

本批的正文刻意只用三种形状：存在的 id、不存在的 id、空列表/空文本——既不真的去打外网，也不让一轮跑超过一分钟。因此 3 条 `not_found`（`delete_nodes` 删一个已被前一条删掉的 id、`test_node_latency`、`node_delay_offline`）是**设计内**的，不是缺陷。

### 判据（实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | 20 条新路由全部有响应 | `routes total=20 200=17 non-200=3` |
| 2 | 3 条非 200 全是我刻意给的错 id | `delete_nodes` → 404 `node b-probe-1`；`test_node_latency` / `node_delay_offline` → 404 `节点 nope 不存在` |
| 3 | 写命令真的落进 store 并回吐新状态 | `upsert_group` → `[{…"id":"b-grp-1","name":"B-GROUP"…}]`；`select_group_member` → `"selected":"vless-18ea2e7eabfffa7c-0"`；`toggle_group` → `"enabled":false`；`delete_group` → `[]` |
| 4 | 节点写命令真改了列表 | `upsert_node` 新增 `b-probe-1` → `delete_node` 删掉后列表回到原始两条；`tag_nodes` 返回带新标签的列表；`move_node` 把 HK-02 换到第 1 位 |
| 5 | 真实延迟探测走通（本批唯一碰网络的读命令） | `test_nodes_latency`（`ids:[]` 时按设置里的节点数补全）→ `[{"id":"vless-18ea2e7eabfffa7c-0","ms":37},{"id":"vless-demo-hk-1","ms":null,"error":"连接 203.0.113.7:8443 失败：connection timed out"}]`；`node_probes` 读出同样两个结果 |
| 6 | `export_node_links` 生成可用的分享链接 | `"vless://17b94b8f-…@8.134.34.136:10101?encryption=none&flow=xtls-rprx-vision&type=tcp&security=reality&pbk=pyA5wyvd…&sid=00256d&sni=www.sony…"` |
| 7 | `import_preview` 解析真链接、`import_nodes` 空文本不报错 | `import_preview` → 1 个 `B-IMPORT` 节点（`vless-18ec4dd972ac0f50-0`）；`import_nodes {"text":""}` → `{"imported":0,"duplicates":0}` |
| 8 | `list_processes` 读到真实进程表 | `[{"name":"AggregatorHost.exe","pids":[4344]},…]`（几十条，含多 pid 归并的 `aiuse-agent-daemon.exe`） |
| 9 | 覆盖测试收紧到 6 个模块、断言 44 条 | `COVERED_MODULES = ["engine","sysproxy","node","group","process","import"]`、`checked == 44` |
| 10 | Tauri 契约没被碰坏 | `bindings.ts` 无 diff；`contract up to date` |
| 11 | 门槛 | `cargo test --lib` **622 passed**（590→622，+32）、`npm run check` 全绿（architecture 70 文件、vitest 136） |
| 12 | 收尾干净 | `/shutdown` → `endpoint gone: True`；`ProxyEnable=0x0`、无 `xmp1` 任务、无残留进程 |

### 设计理由

- **`state_route!` 宏**：15 条命令的形状完全一样（`fn(state, Args)` + 序列化返回），宏一处展开，路由表就只写「路径 → 处理函数」。剩下 5 条（`delete_node`/`delete_nodes`/`node_delay_offline`/`import_preview`/`list_processes`）形状不同，各写各的 handler。宏只省样板，不省行为。
- **`probe_nodes` 留在壳里**：`lib.rs:308`、`lib.rs:779` 两处用 `block_on` 调它做「启动前测速」的编排，它本来就不是一条 `#[tauri::command]`。搬进 services 只会让 core 也带上一个没人调用的编排函数。
- **`list_processes` 不吃 state**：service 签名只有 `EmptyArgs`，handler 也就不该假装需要 `AppState`。
- **参数名保持 camelCase**：`select_group_member` 的 Rust 字段是 `node_id`，但 `bindings.ts` 里叫 `nodeId`，所以用 `#[serde(rename_all = "camelCase")]` 对齐——契约以 TypeScript 侧为准，Rust 侧服从。

### 坑

1. **我第一版正文有三条写错字段名**：`export_node_links`、`clear_node_probes` 都要 `{ids:[…]}` 而我给了 `{}`，得到 `missing field 'ids'`；`delete_nodes` 给空数组得到「没有选中任何节点」。三条都是 400 `invalid_input`，**产品是对的**，错的是验收数据。改正文重跑后 17 条 200——这类 400 恰恰证明了参数校验在工作，不该为了凑 200 去改产品。
2. **`clear_node_probes` 只清你点名的 id**：传 A 之后回执里仍能看到 B 的探测结果。这是「按 id 清」，不是「清全部」，读回执时别误判成没生效。
3. **`test_nodes_latency` 传空数组不是「什么都不测」**：它按设置补全成全部节点，于是这批量到了一次真实外网（37 ms 成功、另一个 `203.0.113.7` 超时）。想完全不碰网络就不能传空数组。
4. **`cargo test` 偶发一条 flake**：`commands::engine::tests::a_split_pac_takeover_encodes_the_http_port` 在并发时单跑失败过一次，随后连续 9 次全绿——与本批改动无关的既有 flake，已记在这里备查。

### 一句实话

20 条路由逐条打过，17 条 200、3 条是我自己写错 id 的设计内 404。**没验**：`node_delay_offline` 真正起临时内核的那条路径（本机不许起内核，云电脑这轮也没给能连通的节点，只能证明它在「节点不存在」时正确 404、在内核正在运行时正确拒绝）；`list_processes` 的 Fake 枚举器不存在，单测只断言返回数组形状。这两条都写进了 `P1-REPORT.md` §5 的遗留。

## §69 P1 批次 C：subscription / ruleset / routing 的 21 条命令进 HTTP 通道

> 2026-11-29。P1 第三批，做完通道上有 65 条路由（A 24 + B 20 + C 21），覆盖测试断言 `checked == 65`。
> 这一批顺手消掉了批次 A 记下的分层倒挂：`services::engine` 不再反调 `commands::ruleset`。

### 验法

同一个 `D:/tmp/shots/p1-accept.sh`，只换 `p1-routes.txt`（`D:/tmp/shots/mkc.py` 生成，20 行）。core 是本批新构建的 `x-matrix.exe`，md5 `dd455cbede8d72896347b355e1717fc4`。

**故意少打一条**：`ruleset/update_geo_assets` 一次要下几 MB GeoIP 数据、超时 180 s，而 cloudpc-test 到 GitHub 约 5 kB/s，打它会把 30 秒的冒烟变成三分钟且不提供任何新信息。它的安全分支由单测覆盖，这里如实登记为「本批未在真机打」。

正文一律用三种形状：新建一个能成功的对象、用一个不存在的 id、用空体。**不真发订阅请求、不下规则集、不动内核。**

### 判据（实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | 通道鉴权仍然有效 | `A1 no token: 401`、`A2 wrong token: 401` |
| 2 | 20 条路由全部有响应、无一挂起 | `routes total=20 200=14 non-200=6`，整轮 3 秒 |
| 3 | 6 条非 200 全部是「我给了不存在的 id」 | 4 条 `规则集 no-such-set 不存在`、2 条 `订阅 no-such-sub 不存在`，均 404 `not_found` |
| 4 | 规则写命令真落盘并能被匹配到 | `upsert_rule` 返回 `C-RULE`；随后 `test_domain a.example.org` → `{"action":{"kind":"direct"},"rule":"C-RULE","skipped":0}`——**域名后缀规则真的命中了** |
| 5 | 规则开关/删除真生效 | `toggle_rule` 回 `"enabled":false`；`delete_rule` 回 `[]` |
| 6 | 规则集能从 UI 形状创建并读回 | `create_rule_set {"name":"C-SET","url":""}` → `id=rs-18ec4fb7edeca5140, source=local, entry_count=0`；再 `list_rule_sets` 里还是它 |
| 7 | GeoIP 资产状态可读（不下载） | `geo_assets` → 6 条 `{"exists":false,"bytes":0.0,"path":"…engines\\geoip.dat"}` |
| 8 | 订阅能从 UI 形状创建并读回 | `create_subscription {"name":"C-SUB","url":"http://127.0.0.1:9/x.yaml"}` → `id=sub-18ec4fb80192fbe01, node_count=0`（没去拉，所以是 0）；再 `list_subscriptions` 里还是它 |
| 9 | 定时刷新入口在无可刷新项时安全返回 | `refresh_due` → `[]` |
| 10 | 分层倒挂已消除 | `grep -rn "commands::ruleset" src-tauri/src/services` 空输出；`loaded_sets` 已下移到 `services/ruleset.rs` |
| 11 | 契约未被动过 | `git diff --stat src/services/bindings.ts` 空；`contract up to date` |
| 12 | 门槛 | `cargo test --lib` **637 passed**（622→637，+15）、`npm run check` 全绿（architecture 70 文件、vitest 136） |
| 13 | 收尾干净 | `/shutdown` → `endpoint gone: True`；`ProxyEnable=0x0`；无 `xmp1` 任务；无 xray / sing-box 残留 |

### 设计理由

- **`loaded_sets` 下移而不是加一层转发**：它是「把启用的规则集读进内存给渲染用」，属于业务，本来就是 services 该有的东西。留在 `commands/ruleset.rs` 里再让 services 反过来调它，core 就永远绕不开 Tauri 模块。搬完两边都干净，commands 侧只留 `#[tauri::command]` 的壳。
- **`create_*` 只收 `name` + `url`**：UI 表单只有这两个输入，`id` 与 `source`/`entry_count` 是服务端定的。让 HTTP 侧也能自造 `id` 等于把「谁是 id 的主人」这件事搞乱——`CreateRuleSetArgs`/`CreateSubscriptionArgs` 就是为此存在的窄入参。
- **`SubscriptionArgs`/`RuleSetArgs` 里嵌整个对象**：`upsert_*` 的语义就是「用这一份覆盖那一份」，入参天然是一个完整实体；只给 id 再给几个字段会变成 patch，而 UI 没有 patch 语义。
- **`refresh_due` 也进通道**：它是「把所有到期的源刷一遍」，窗口侧原本挂定时器调用；以后定时器可以只留在壳里，core 侧同一入口随时可被调，两边行为一致。

### 坑

1. **中文错误消息在冒烟日志里是乱码**（`瑙勫垯闆?` 其实是「规则集」）：core 发的是 UTF-8 JSON，写入 `p1.txt` 的 `Add-Content` 用系统 ANSI（cp936）落盘，于是字节被当 cp936 解释。**产品没问题**（curl 打印的是原样字节），是驱动的记录编码问题；以后读这类日志要按 UTF-8 解，别按「乱码=产品错」判断。
2. **`create_rule_set` 的 `url` 必须给**（哪怕空串），少字段会 400 `missing field url`——`CreateRuleSetArgs` 两个字段都非 `Option`。这是故意的：让「建本地集」和「建远程集」走同一个入参，`url` 空即本地。
3. **刚创建的对象立刻 `list` 能看到，但 `node_count` 是 0**：新建订阅不拉取（§62 修的是「前端立即刷新」，core 的 `create` 仍只写行）。走通道时想立刻有节点必须再调 `refresh_subscription`。
4. **`refresh_subscription` 打不存在的 id 是 404 而不是 200+空**：与 `refresh_due` 的「无到期项回空数组」不同，前者点名某个源，点不到就是错。写验收预期时别把两者混为一谈。

### 一句实话

20 条逐个打过，14 条 200、6 条是我故意给的错 id（404，产品正确）。真机**没验**：`update_geo_assets`（会下几 MB，跳过的理由写在上头）、`refresh_subscription` 命中真实源后的导入路径（本机与云电脑都没有可连的订阅地址）、`refresh_rule_set` 拉远程集的解析（同上）。这三条的单测只覆盖「缺 id / 空 url」这类安全分支，已在 `P1-REPORT.md` §5 登记。

## §70 P1 批次 D：settings / profile / backup / webdav / kernel / service / elevate / system —— 98 条命令全部有了归属

> 2026-11-29。P1 最后一批。做完这一批，`ipc.rs` 注册的 98 条命令**每一条都有明确归属**：85 条进 HTTP 路由，
> 13 条进 `NOT_ROUTED` 并各自写明为什么 headless core 不该做这件事。通道上共 91 条路由（P0 的 6 条 + 85 条命令）。

### 验法

同一个 `D:/tmp/shots/p1-accept.sh`，换 `p1-routes-d.txt`（19 行）与 `p1-routes-d2.txt`（2 行补测）。core md5 `b96a83527e42af76ef1771ae059a03df`。

本批**刻意不打**五条有真实副作用的：`service_install`/`service_uninstall`（动 SCM）、`kernel_install`（下 16 MB）、`webdav_upload`/`webdav_restore`（要真实服务器）。它们的安全分支由单测覆盖（非管理员→`Err`、自定义内核路径→400、空 URL→400），单测全程 `OffProxy` + 临时目录。

### 判据（实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | 通道鉴权仍然有效 | `A1/A2 → 401` |
| 2 | 19 条路由全部有响应、无一挂起 | `routes total=19 200=12 non-200=7`，整轮 3 秒 |
| 3 | 非 200 全部是「我给了空体或错 id」的设计内错误 | `save_settings {}`→400 `missing field settings`；3 条 `配置 no-such-profile 不存在`→404；`profile_merge_set` 第一版我写错字段名→400 `missing field text`；`webdav_upload/restore {}`→400 `先填一个 WebDAV 地址` |
| 4 | 读命令真读到了本机状态 | `get_settings` 回整套设置（`api_port 9090`、`close_to_tray true`、`dns_servers ""`…）；`autostart_status → false`；`profiles_list` 回 `default`（`nodes 2`）；`app_info` 回 `X-Matrix 0.1.0 windows x86_64` |
| 5 | `set_language` 真改语言 | `set_language {"language":"zh"} → "zh"` |
| 6 | 配置档能建、能写 merge、能读回 | `profile_create {"name":"D-PROF"}` → `id=p-176bb3c29580, nodes 0`；`profile_merge_set {"id":"default","text":"dns:…"}` → 200 且 `merge` 字段回同一段文本；`profiles_list` 里 `default.merge` 已是那段 YAML |
| 7 | `kernel_check` 真问了 GitHub | `{"current":"26.10.31","tag":"v26.11.9","version":"26.11.9","bytes":16697596.0,"url":"https://github.com/XTLS/Xray-core/releases/download/v26.11.9/Xray-windows-64.zip"}` |
| 8 | `service_state` 如实说没装 | `{"installed":false,"running":false,"detail":"没有安装","engines_dir":"…\\engines"}` |
| 9 | `app_elevated` 读的是真令牌 | 云电脑 `→ true`（该机 `EnableLUA=0`，进程确实管理员） |
| 10 | `check_update` 真查了应用自己的 release | `{"current":"0.1.0","latest":"v0.1.0","has_update":false,"notes":"第一个能自己跑起来的版本。…"}` |
| 11 | `exit_ip` 真测了出口 | `{"ip":"180.119.140.33","via":"direct"}`（内核没跑，如实报直连） |
| 12 | 98 条命令全部有归属 | `COVERED_MODULES` 17 个模块、`checked == 98`；`ROUTES` 91 条；`NOT_ROUTED` 13 条（2 条 engine + 11 条本批） |
| 13 | 壳动作被明确排除而不是悄悄漏掉 | `NOT_ROUTED` 11 条逐条写了理由（见下） |
| 14 | 契约没被动过 | `git diff --stat src/services/bindings.ts` 空；`contract up to date` |
| 15 | 门槛 | `cargo test --lib` **647 passed**（637→647，+10）、`npm run check` 全绿（architecture 70 文件、vitest 136） |
| 16 | 收尾干净 | `/shutdown` → `endpoint gone: True`；`ProxyEnable=0x0`；无 `xmp1` 任务；无残留进程 |

### `NOT_ROUTED` 的 11 条（本批新增）与理由

判据只有一条：**headless core 有没有意义做这件事**——不是「能不能编译」。

| 命令 | 理由 |
|---|---|
| `backup_save` / `backup_load` | 导出与恢复都要先弹文件选择框，路径由用户挑；core 没有对话框 |
| `app_paths` | 要 Tauri `AppHandle` 才能解析 `app_data_dir`；core 没有窗口进程的路径上下文 |
| `app_open_data_dir` / `app_open_log_dir` | 在所属机器上开 Explorer；窗口进程的壳动作 |
| `app_open_url` | 调系统默认浏览器；窗口进程的壳动作 |
| `save_text_file` / `open_text_file` | 先弹文件选择框再读写；core 没有对话框 |
| `export_diagnostics` | 报告内容不需要窗口，但落盘要对话框 |
| `ui_set_window_theme` | 改标题栏主题；只有窗口进程有窗口 |
| `restart_elevated` | 以管理员身份重启自身；窗口进程的生命周期动作 |

`backup` 的 `collect`/`apply`/`parse_backup` 仍在 `services::backup` 里，窗口壳要用随时可调——被排除的是「弹框」这一步，不是备份逻辑本身。

### 设计理由

- **不让 core 造 `AppHandle`**：凡是签名里带 `AppHandle`/`WebviewWindow` 的命令，搬进 services 的第一步就是把它换成「窗口壳自己做最后一步」。这正是 `NOT_ROUTED` 存在的原因——**排除要有名单和理由，不能靠「这类命令我们没搬」这种说法**，否则下一个人分不清「有意不做」和「漏了」。
- **`checked == 98` 是全量断言**：`COVERED_MODULES` 列了 17 个模块，`registered_commands()` 直接读 `include_str!("../ipc.rs")` 的文本。以后谁新增一条 `#[tauri::command]` 而不加路由，测试立刻红；谁把模块名从数组里删掉来「变绿」，就等于把那条命令从此不再被检查——所以注释里明写「A red run is fixed by adding the missing routes — never by deleting a module name」。
- **`NOT_ROUTED` 也有反向校验**：每条理由非空，且命令必须在 `ipc.rs` 里真的存在——防止名单比代码活得久、变成新的谎。

### 坑

1. **`save_settings` 的入参是 `{settings: {...}}` 不是裸 Settings**：我第一版给 `{}` 得到 `missing field settings`。这条 400 是对的——`save_settings` 在 Tauri 侧本来就是 `save_settings(settings: Settings)` 一条命令带一个大对象，HTTP 侧又包了一层。写正文前先看 `P1-REPORT.md` 的入参列，别照抄字段名。
2. **`profile_merge_set` 的字段叫 `text` 不是 `merge`**：给 `merge` 得到 `missing field text`。`ProfileView` 里那个字段才叫 `merge`（读回来的形状），入参叫 `text`（写进去的 YAML）。读写字段名不一致是这类薄壳最容易踩的地方。
3. **`webdav_state` 回 `has_password: true` 而 `url` 是空串**：上一轮云电脑上试过保存密码（§54），凭据管理器里的密码还在，但 URL 是这次种子里的空值。看回执别以为「没配置却有密码」是 bug——一个是凭据库、一个是 store 字段。
4. **`exit_ip` 与 `check_update`、`kernel_check` 都会真的出网**：本轮 cloudpc 上三条都通（`180.119.140.33` / `v0.1.0` / `v26.11.9`）。但它们是「读命令也会花时间」的例子——冒烟时别把这类放在最前面，否则一轮的耗时全被网络占掉。
5. **中文错误消息仍是 cp936 乱码**（`鍏堝～涓€涓?WebDAV 鍦板潃` 其实是「先填一个 WebDAV 地址」）：同 §69 的坑，驱动的 `Add-Content` 编码问题，产品发的是 UTF-8。

### 一句实话

19 条逐个打过，12 条 200、7 条是我自己给的空体/错 id/错字段名（产品全部正确），另补测 2 条把 `profile_merge_set` 的正确形状跑成 200。真机**没验**：`service_install`/`service_uninstall`（会装/卸 SCM，本机与云电脑都不许）、`kernel_install`（下 16 MB，cloudpc 到 GitHub 5 kB/s）、`webdav_upload`/`webdav_restore`（要真实 WebDAV 服务器）、以及 11 条 `NOT_ROUTED` 的壳行为（它们本来就不在 core 里）。这些都在 `P1-REPORT.md` §5 与本节判据里如实登记，没有一条是「跑通了所以没说」。

## §71 P2 切片 1：Avalonia 的壳、首页与节点页

> 2026-11-29。P1 把 91 条 HTTP 路由交出去之后，壳终于可以只做「画界面」。
> 这一片要证的不是「能跑」，而是**看起来像个桌面程序**：自绘标题栏、自绘侧栏、卡片与分区、深色模式，而不是 Fluent 默认控件堆在一起。

### 验法

1. `dotnet build desktop/XMatrix.Desktop -c Release`（全路径 `D:\CODE.config\dotnet\dotnet.exe`，`DOTNET_ROOT` 同目录）。
2. `dotnet publish … -r win-x64 --self-contained true -o /d/tmp/p2pub`。
3. `D:/tmp/shots/p2-accept.sh <label>`：把 219 个文件的发布目录 + `x-matrix.exe` + 两节点种子推到 `C:\p2`，在交互会话里起 core 与壳，驱动（`D:/tmp/shots/p2-e2e.ps1`）依次：读 `/health` → 截首页 → 点「节点」→ 截节点页 → 点「深色模式」→ 截深色 → 点节点卡上的「启动」→ 等 `xray.exe` 与 `ProxyEnable=1` → 回首页点「停止内核」→ 等 `ProxyEnable=0` → `/shutdown`。
4. 截图三张（`shot-home.png` / `shot-nodes.png` / `shot-dark.png`）人工看：是不是 Fluent 默认样、有没有被裁。

### 判据（实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | 构建干净 | `已成功生成。 0 个警告 0 个错误` |
| 2 | 能出包 | `dotnet publish` → `/d/tmp/p2pub` **219 个文件** |
| 3 | 窗口完整落在屏幕内 | `window rect: 3,0 849x755`（云电脑屏 844x795，随后一次是 `837x720`） |
| 4 | 首页读到真状态 | UIA 文本含 `core 已连接`、`当前节点`、`已停止`、`未运行`、`内核 未运行`、`系统代理 关`、`代理模式 规则`、`127.0.0.1:3551 · pid 2016` |
| 5 | 节点页读到真节点 | `2 个节点`、`Xray`/`sing-box`、`刷新`/`全部测速`、`The-One-Line-in-US 8.134.34.136:10101 VLESS 未测速 测速 启动`、`香港-HK-02 203.0.113.7:8443` |
| 6 | 深色模式真的换了主题 | 点后按钮自述变成「浅色模式」，截图整体转深（`shot-dark.png`），文字对比度保持 |
| 7 | 窗内点「启动」能起内核并接管系统代理 | `started: True after 0s`、`kernels: xray#4024`、`ProxyEnable=1 ProxyServer=127.0.0.1:7890`、页头变 `2 个节点 · 正在运行 Xray · The-One-Line-in-US` |
| 8 | 窗内点「停止内核」能释放 | `stopped: True after 0s`、`ProxyEnable=0 ProxyServer=` |
| 9 | 收尾不留东西 | `/shutdown` → `endpoint gone: True`；`ProxyEnable=0x0`；无 `xmp2` 任务；无 `XMatrix.Desktop.exe` / `xray.exe` 残留 |
| 10 | 壳不链接 Rust 工程 | `grep -rn "src-tauri" desktop/XMatrix.Desktop/*.csproj` 无输出 |
| 11 | 没有假开关 | 9 个未迁的页统一显示「P2 之后接入」，没有可点但无效的按钮 |

### 这一片里我当场改掉的四个缺陷

验收第一轮（`s1`）截图暴露的不是「没做完」，而是四个真实的布局/可访问性问题：

1. **窗口最小宽度 960 DIP 挡住了小屏**：云电脑是 844×795、150% 缩放，逻辑工作区只有 ~560 DIP。`FitsScreen()` 会把 `MinWidth` 压到工作区内，但 XAML 里写死的 `MinWidth="960"` 让内容仍按 960 排版，右侧被裁。改成 `Width=1100 Height=720 MinWidth=620 MinHeight=480`——设计面仍是 1100，但允许缩到 620。
2. **首页两张大卡与四张统计卡是硬一行**：`Grid ColumnDefinitions="*,300"` 和 `*,*,*,*` 在 300 DIP 宽的内容区必然溢出。两张卡改成 `WrapPanel`，统计卡改成定宽 184 的 `WrapPanel`，窄屏自动换行。
3. **节点页工具栏溢出，且搜索框诡异地靠右**：先是 `WrapPanel` 把分段控件挤在第一行尾部被切；改成两行后又发现 `HorizontalAlignment="Stretch"` + `MaxWidth` 的 `TextBox` 在列里被**居中**，于是它半个身子跑到屏幕外。最终定稿：第一行「定宽 190 的搜索框（左对齐）+ 计数」，第二行「分段 + 刷新 + 全部测速」用 `WrapPanel`。
4. **UIA 把节点卡片读成 `XMatrix.Desktop.Models.NodeItem`**：Avalonia 没有 `AutomationProperties.Name` 时用 `ToString()` 当名字。给 `NodeItem` 加 `public override string ToString() => Name;`，读屏与自动化拿到的是节点名。

### 设计理由

- **设计 token 只从 `src/styles/tokens.css` 抄**，不新造颜色：浅/深两套 `ResourceDictionary`，控件样式一律 `DynamicResource`，换主题时不需要重建控件。Vue 那边改配色，Avalonia 这边照抄同一个值即可。
- **标题栏与侧栏自绘**：`ExtendClientAreaToDecorationsHint` + `NoChrome` 去掉系统标题栏，自己画 40px 条与 208px 侧栏。这是「像桌面程序」与「像网页套壳」的分界线——系统标题栏在，用户第一眼就知道是原生程序。
- **页面用 `ContentControl` + 缓存**：切页不销毁重建，滚动位置和筛选条件留在原处；页与页之间不走导航栈（桌面程序的侧栏不是浏览器历史）。
- **不许有假开关**：没有后端能力的页面就写「P2 之后接入」。宁可少一个按钮，也不要一个点了没反应的按钮。

### 坑

1. **`ContentControl` 默认 `HorizontalContentAlignment` 不是 `Stretch`**：页面按内容宽撑开、右侧被裁。必须在宿主上写 `HorizontalContentAlignment="Stretch"`。
2. **`WrapPanel` 不是万能**：它只在「整块放不下」时换行，块本身超出可用宽度时照样被裁。工具栏那种「一块里还有三个控件」的布局，要先用「行」把必然同行的东西分组。
3. **`Stretch` + `MaxWidth` 的组合会居中**：元素在列里居中而不是靠左，窄屏上就跑到屏幕外。定宽元素一律显式 `HorizontalAlignment="Left"`（或用定宽 + 不设 Stretch）。
4. **Avalonia 没有 `backdrop-filter`**：玻璃卡片只能做半透明 `SurfaceGlass`，**没有真正模糊背后内容**。`--bg-glow` 的三层 `radial-gradient` + `color-mix` 也用单层线性渐变近似。这两条都写进了 `desktop/README.md`，不假装做到了。
5. **XAML 改动后先 build 再 publish**：我删旧工具栏时把 `</StackPanel>` 之后的一小段留下了，`AVLN1001` 只报在 `GenerateAvaloniaResourcesTask`，看不出是哪个标签；靠肉眼对 `sed -n '1,45p'` 才定位到重复尾巴。

### 一句实话

窗内启停这条最关键的链路是真机点出来的（`xray#4024` + `ProxyEnable=1` → 停止后 `0`）。**没验**：9 个占位页（本来就没做）、托盘/单实例/提权（P2 后续切片）、深色模式**重启后是否保持**（当前只改 `RequestedThemeVariant`，没写进 store，重启回浅色——这是已知缺口，不是 bug）、125%/200% 缩放下字重与间距的微调、9 个占位页之外的英/繁两套文案。

## §72 P2 切片 2：订阅、配置两页做真，主题记住自己

**为什么有这一节。** 切片 1 只做了壳、首页、节点页，其余九页是占位。这一片把「用户资产」两页做成真的：订阅能建、能立刻拉节点、拉不到就把 core 的原话摆在行上；配置能新建、能切换（会让内核重启）、正在用的那份删不掉。顺带把切片 1 遗留的「深色模式重启就忘」修掉——主题是壳自己的偏好，写在壳自己的 `shell-ui.json`，不碰 core 的 `store.json`。

### 验法

1. 本机 `D:/CODE.config/dotnet/dotnet.exe publish desktop/XMatrix.Desktop -c Release -r win-x64 --self-contained true -o /d/tmp/p2bpub` → 219 个文件；`dotnet build` 0 警告 0 错误。
2. `D:/tmp/shots/p2b-accept.sh b5`：把 payload + core（`src-tauri/target/release/x-matrix.exe`，md5 `b96a83527e42af76ef1771ae059a03df`）+ 两颗种子节点推到 cloudpc-test 的 `C:\p2b`，清掉 `%APPDATA%\com.xmatrix.client` 后写入种子 store，`schtasks /it` 在交互会话里起 `run-ui.bat`（先 `x-matrix.exe --serve`，再 `XMatrix.Desktop.exe`），驱动 `p2b-e2e.ps1 -Phase ui` 走一遍；随后杀壳、只重启壳跑 `-Phase after`，验证主题是否记住。
3. 驱动全部靠 UIA 名字找元素（`TrueCondition` + 字符串过滤，Avalonia 在这台机器上按名字做 `PropertyCondition` 会漏），点不到 `InvokePattern` 的按钮退回注入鼠标。
4. 收尾 `/shutdown` 让 core 自己还代理，再核对 `ProxyEnable`、`xm*` 计划任务、残留进程。

### 判据（2026-11-29 06:52 实测，`p2b-b5-*`）

| # | 判据 | 结果 |
|---|---|---|
| 1 | `dotnet build` 0 警告 0 错误 / publish 219 文件 | ✅ |
| 2 | 订阅页「新建订阅」→ 填 `P2B2` + `http://127.0.0.1:9/z` → 创建并拉取 | ✅ 行出现，摘要「1 条订阅」 |
| 3 | 拉不到时行上显示 core 原话，不是「失败」两个字 | ✅ `「P2B2」更新失败：拉取订阅失败：error sending request for url (http://127.0.0.1:9/z)` |
| 4 | 配置页「新建配置」→ `P2B-C` → 列表出现且不是当前 | ✅ 摘要「2 个配置 · 使用中：默认（2 个节点）」→ 建成后 P2B-C 在列 |
| 5 | 点「使用」切到 P2B-C | ✅ 摘要「使用中：P2B-C（0 个节点）」，notice「已切换到「P2B-C」」 |
| 6 | 再点「使用」切回默认 | ✅ 摘要「使用中：默认（2 个节点）」 |
| 7 | 删除正在用的那份被拒，且把 core 的原话显示出来 | ⚠️ core 侧已实测 400 `不能删除正在使用的配置：先切到另一个`（`/profile/profile_delete {"id":"default"}`）；**UI 上那一步没验成**——见 I-06 |
| 8 | 深色模式重启后仍是深色 | ✅ 切深色后 `shell-ui.json` = `{"dark":true}`，杀壳重开，`ThemeLabel` 仍是「浅色模式」（=当前深色），截图 `p2b-b5-ui-10-after-restart.png` |
| 9 | 壳里不出现 `store.json`、不直接读写 store | ✅ 只有 `shell-ui.json`；切片 1 遗留的两处「store.json」文案也改成了「配置/加点节点」 |
| 10 | 没有假开关：做不了的写明在哪一片做 | ✅ 配置行写「合并覆盖：无（编辑在切片 3）」 |
| 11 | 收尾干净 | ✅ `{"ok":true}`、端点文件消失、`ProxyEnable=0x0`、无 `xm2b*` 任务 |

### 设计理由

- **主题放壳自己那儿**：`store.json` 是 core 的，壳只经通道读写它；界面偏好（深浅色）是壳的私事，写 `%APPDATA%\com.xmatrix.client\shell-ui.json`，坏文件回浅色，原子写（tmp + move）。
- **新建订阅后立刻拉一次**：这是 §62 在 Vue 侧修过的真实缺口（建完订阅节点页空），core 的 `create_subscription` 本身不拉取；壳建完主动 `refresh_subscription`，失败保留这一行并显示原话——「拉不到」也是信息，不该把行丢掉。
- **删当前配置不预禁用按钮**：让 core 拒绝并把原话显示出来，比灰掉按钮更能说清规则（core 是唯一裁判）。

### 坑

1. **Avalonia 的侧栏分组标题和导航按钮重名**：`配置`/`运行` 是纯文本标题，下面才是同名按钮；按名字取第一个元素会点到标题（`type=ControlType.Text rect=25,183`），页面不动。判据：同名元素里优先 `ControlType.Button`，否则取 Y 最大的那个（实测标题 183 / 按钮 291）。
2. **注入鼠标第一次只把窗口拉到前台**：无条件点两下会把开关来回拨（实测主题两下翻回浅色，`shell-ui.json` 却是 `dark:false`）。改成「第一次点两下（激活 + 点），之后只点一下」。
3. **Avalonia 的 `InvokePattern` 在导航项上不可用**（`不支持的模式`），按钮上可用但有例外；一律「先 Invoke，失败退继承模式，再退鼠标」。
4. **窄屏下列表页会横向溢出**（I-06）：837 px 窗口（150% 缩放，≈520 DIP）下，首页正常，但订阅/配置页的 notice 条、卡片和弹层都画到窗口右沿之外，`删除` 确认框有一半在屏外，所以判据 7 的 UI 那一步点不到确认。这不是这一片引入的，是切片 1 的窗口/布局自适应没做完，登记 I-06 到 P2 响应式那一轮。
5. **`cleanup.sh` 会删 home 下 `*.ps1/*.png`**：每轮重推驱动，截图先拉回本机。
6. **`APPDATA` 环境变量对壳无效**：.NET 走 `SHGetKnownFolderPath`，壳永远读写真实 `%APPDATA%\com.xmatrix.client`；想隔离只能临时把 `core.endpoint` 指过去（子代理自测时这么干过，已还原）。

### 一句实话

订阅与配置这两页的功能面是真跑通的（建/拉/显示原话、建/切/切回、主题记住），但**窗口窄到 837 px 时这两页的右半边会画到屏幕外**（I-06），所以「删除当前配置被拒」的 UI 那一步我只验到 core 的原话（400），没能在界面上点到确认框；`合并覆盖` 的编辑、订阅的间隔/启用编辑、流量统计都还没做（切片 3 与后续）。英/繁两套文案这一片没另看。

## §73 P2 切片 3：路由、规则集两页做真，配置页加合并覆盖（I-06 修一半）

**为什么有这一节。** 到切片 2 为止，11 个页面只有壳、首页、节点、订阅、配置是真的；「路由」和「规则集」还是占位。这两页是分流的核心：用户在这里决定哪个域名/IP 走哪个出口，以及用哪些域名名单。切片 1 留下的窄窗裁切（I-06）也在这一片一起处理——它影响后面每一页。

### 验法

1. 本机 `dotnet publish desktop/XMatrix.Desktop -c Release -r win-x64 --self-contained true -o /d/tmp/p2cpub` → 219 个文件；`dotnet build` 0 警告 0 错误。
2. `D:/tmp/shots/p2c-accept.sh c3`：推 payload + core（md5 `b96a83527e42af76ef1771ae059a03df`）+ 两颗种子节点到 cloudpc-test 的 `C:\p2c`，清 `%APPDATA%\com.xmatrix.client` 写种子 store，`schtasks /it` 起 `run-p2c.bat`（先 `x-matrix.exe --serve`，再壳），驱动 `p2c-e2e.ps1 -Phase ui3` 在真窗口里点。
3. 驱动每次操作后**同时**读界面文本和 core 的 `/routing/list_rules`、`/ruleset/list_rule_sets`、`/ruleset/geo_assets`、`/profile/profiles_list`（用 `x-core-token` 头）——不靠界面自证。
4. 收尾 `/shutdown`、杀进程、删任务，核对 `ProxyEnable`。

### 判据（2026-11-29 08:03 实测，`p2c-c3`）

| # | 判据 | 结果 |
|---|---|---|
| 1 | `dotnet build` 0 警告 0 错误 / publish 219 文件 | ✅ |
| 2 | 空态文案「还没有分流规则」 | ✅ |
| 3 | 新建规则（域名后缀 example.com → 直连）后列表出现、条件显示人话「域名后缀 example.com」 | ✅ |
| 4 | core 收到同一条：`{"action":{"kind":"direct"},"enabled":true,"matcher":{"kind":"domain_suffix","value":"example.com"},"name":"R3-直连"}` | ✅ id 由壳生成 GUID |
| 5 | 「测试域名」`a.example.com` → 「命中「R3-直连」→ 直连」 | ✅ |
| 6 | 再建一条（拦截）后「上移」真的改了顺序：core 列表里 `ads.example.net` 到第一位 | ✅ |
| 7 | 「停用」后 `enabled:false` 且行上出现「已停用」 | ✅ |
| 8 | 「删除」走确认框，确认后 core 只剩 1 条 | ✅ |
| 9 | 新建本地规则集 `C3-LOCAL`（地址留空）→ `source:"local"`、`entry_count:0`、界面「本地 · 0 条 · 还没更新过」 | ✅ |
| 10 | 「编辑正文」贴 `example.com` / `1.2.3.0/24` → 「整份替换」→ core `entry_count:2` + `updated_at_ms`，界面「共 2 条」 | ✅ |
| 11 | geo 资产区按 core 返回画（本机只有 geoip.dat / geosite.dat 两行，`exists:false`），**没有点**「更新资产」 | ✅（避开几十 MB 下载） |
| 12 | 配置页「合并覆盖」写 `dns:` + `enable: true` → core `merge: "dns:\r\n enable: true"` | ✅ |
| 13 | 837×720 窗口（屏幕 844×795）下 UIA 报「越出右沿的元素 0 个」 | ✅（但见 I-07：截图仍显示列表页右沿被裁） |
| 14 | 收尾 `{"ok":true}`、无 `xmp2c*` 任务、无残留进程 | ✅ |

### 设计理由

- **id 在壳里生成**：`upsert_rule` 不生成 id（Vue 侧一直用 `crypto.randomUUID()`），桌面用 `Guid.NewGuid().ToString()`，这样与 Tauri 版行为一致，也避免 core 里出现 `id:""` 的规则。
- **规则顺序就是优先级**：界面的序号是数组下标，上移/下移走 `move_rule` 的 `delta`；到端点时 core 不报错（原样返回），所以首/末行的按钮由壳自己置灰。
- **测试域名照 core 的原话**：命中原话是「`a.example.com` → 命中「规则名」→ 直连」，没命中是「没有命中任何规则，走默认出口」；`skipped` 只统计 geoip/端口/进程这类光看域名判不了的条目。
- **规则集正文只能整份替换**：core 没有「读正文」的通道（`RuleSet` 里只有 `entry_count`），所以编辑弹层空白打开并写明「整份替换，不是追加」，不假装能把旧内容读出来。
- **合并覆盖是 YAML 不是 JSON**：`profile_merge_set` 的 `text` 会并到内核配置顶层；读回字段叫 `merge`。弹层里写清这一点，并给等宽字体。

### 坑

1. **任务书写错了三处通道形状，按 core 的来**（子代理纠正我）：① 这些命令返回**裸数组/裸对象**，没有 `{"rules":[…]}` 信封（`src/services/bindings.ts:269` `listRules: () => typedError<RoutingRule[], …>` 就是裸数组）；② `upsert_rule_set` 的请求键是 **camelCase `ruleSet`**（该结构上挂了 `#[serde(rename_all="camelCase")]`），其余 14 条是 snake_case，传错 400 `missing field ruleSet`；③ matcher 里没有 `domain`，是 `domain_full`（另有 `rule_set`）；action 的策略组是 `{"kind":"group","group_id":…}`，不是 `proxy-group`。
2. **I-06 的真凶不是 `ListBox`**：订阅/配置页本来就不溢出；溢出的是**首页和节点页写死宽度的卡片**（300 / 308 DIP，内容区只有 260 DIP），节点标题被裁成「ne-One-Line-in-US」。改法是 `Converters/ClampWidthConverter.cs` 把卡片宽度绑到容器 `Bounds.Width`（`Width="{ReflectionBinding #HomeScroll.Bounds.Width, …, '300,20'}"`，因为工程开了 `AvaloniaUseCompiledBindingsByDefault`，编译绑定解不了控件属性路径）。没有用 `ClipToBounds` 掩盖。
3. **UIA 说没越界，肉眼说越界**：837 px 窗口里 UIA 报「越出右沿 0 个」，但截图显示规则集/订阅页的 notice 条和空态文字仍被右沿切（见 I-07）。UIA 的 `BoundingRectangle` 在被裁剪的元素上会报裁剪后的矩形，所以**不能用它证「没裁」**——这条教训要带到后面每一页。
4. **确认框里有多个同名「删除」**：行内每行一个「删除」，弹层里还有一个。按索引取会点到被遮住的行内按钮（点了没反应）。正确做法是取**最后一个可用的同名按钮**。
5. **弹层打开后编辑框顺序包含页面上的搜索框**：路由页顶部有「测试域名」输入框，弹层打开时 `EditBoxes` 返回 3 个，前两个才是「规则名/条件值」——要么按 `x:Name` 的 `AutomationId` 找，要么跳过最上面那个。
6. **`cleanup.sh` 会删 home 下 `*.ps1/*.png`**：驱动每轮重推，截图先拉回本机（本轮 15 张）。

### 一句实话

路由页六条通道、规则集页九条通道的主路径都在真窗口里点通了，而且每一步都拿 core 的 JSON 对过；**但列表页（订阅/配置/路由/规则集）在 837 px 窗口下右沿仍被裁一截**（I-07，UIA 量不出来，截图能看出来），这一片只把首页与节点页的卡片宽度修对了。`update_geo_assets`（几十 MB 下载）没点；规则集的「改名」「刷新远端集」没点；路由的 `rule_set` / `process` / `port` / `geosite` / `geoip` 五种条件只做了字段与下拉，没有逐个建规则验匹配。

## §74 P2 切片 4：策略组、连接、日志三页做真，并撤回 I-07

**为什么有这一节。** 切片 3 结束时还有三页是占位：策略组（`/group/*`）、连接（`traffic_*` 与 `close_connection`）、日志（`engine_log_*`）。同时 I-07 记着「列表页右沿被裁」，需要定案。这一节两件事都做完了，I-07 的结论是**我的测量工具在骗人**，不是产品缺陷。

### 验法

1. `D:/CODE.config/dotnet/dotnet.exe build desktop/XMatrix.Desktop -c Release` → 0 警告 0 错误；`dotnet publish … -r win-x64 --self-contained -o /d/tmp/p2dpub` 成功。
2. `D:/tmp/shots/p2d-accept.sh d1`：推 219 文件 + core（`b96a83527e42af76ef1771ae059a03df`）+ 两颗种子节点到 `C:\p2d`，清 appdata 写种子，`schtasks /it` 起 `run-p2d.bat`（core `--serve` + 壳），驱动 `p2d-e2e.ps1 -Phase ui4` 在真窗口里点。
3. **驱动开头先调 `SetProcessDPIAware()`**（本节的中心教训），再用 `GetWindowRect`/`GetSystemMetrics` 取窗口与屏幕，二者与 `CopyFromScreen` 才在同一个像素坐标系里。
4. 每一步同时读界面文本与 core（`/group/list_groups`、`/engine/traffic_sample`、`/engine/engine_log_tail`）。

### 判据（2026-11-29 08:53 实测，`p2d-d1`）

| # | 判据 | 结果 |
|---|---|---|
| 1 | `dotnet build` 0 警告 0 错误、publish 成功 | ✅ |
| 2 | DPI-aware 下窗口与屏幕：`0,26 1255x1080` / `screen 1266x1192`，右沿 1255 ≤ 1266、下沿 1106 ≤ 1192 | ✅ 窗口完整在屏内 |
| 3 | 策略组空态「还没有策略组」 | ✅ |
| 4 | core 收到组：`{"id":"g4-fallback","kind":"fallback","members":[2],"name":"G4-FA","selected":"vless-18ea2e7eabfffa7c-0","enabled":true}`；界面卡片「G4-FA」+ 徽章「故障转移」+「2 个成员 · 当前：The-One-Line-in-US」 | ✅ |
| 5 | 点第二行「选它」→ core `selected` 变 `vless-demo-hk-1` | ✅ |
| 6 | 点「停用」→ core `enabled:false`、按钮文案翻成「启用」 | ✅ |
| 7 | 点「删除」走确认框 → `list_groups` 变 `[]`、摘要「0 个策略组」 | ✅ |
| 8 | 连接页内核没跑：摘要「内核没在运行 · 累计 ↑ — · ↓ — · 速率 —」、空态「内核没在运行」、`断开全部` 置灰 | ✅ |
| 9 | 点「采样一次」→ core `/engine/traffic_sample` 返回 `null`，界面不编数、改回上述摘要 | ✅ |
| 10 | 日志页写 3 行 → 「刷新一次」读出 3 行；再追加 2 行 → 5 行（core tail `"line one\n…\nline five"`，界面「屏上 49 字符」） | ✅ |
| 11 | 「清空日志」走确认框 → 文件 0 字节、`engine_log_tail` 返回 `""` | ✅ |
| 12 | 四个列表页（路由/规则集/配置/订阅）在 1255×1080 全窗口截图里右沿完整、空态文字不裁；UIA 报越界 0 个 | ✅ |
| 13 | 收尾 `/shutdown` `{"ok":true}`、无 `xmp2d*` 任务、无残留进程 | ✅ |

### 设计理由

- **I-07 撤回，但保留加固**：三组数字对上了——`837×720`（DPI 虚拟坐标）× 1.5 = `1255×1080`（物理），也就是说窗口一直是 1255×1080、从来没有比屏幕宽；是我的 PowerShell 截图进程不 DPI-aware，按虚拟坐标去截物理窗口，只截到左上角 80%，看起来就像「右沿被裁」。所以 I-07 不是布局缺陷。仍然保留 `MainWindow.axaml.cs:288` 的 `MeasureDipFactor()`：它用「实测 px per DIP = GetWindowRect / Bounds.Width」代替 Avalonia 报的 `Screens.Scaling`，遇到 `Scaling` 说谎的机器（本机正是）不会再把窗口算得比屏幕大——这是防御，不是修 bug。
- **组卡片照 core 的四种 `GroupKind`**：`select` / `url-test` / `fallback` / `load-balance`，徽章写「手动选择 / 自动测速 / 故障转移 / 负载均衡」，与 `docs/ACCEPTANCE.md` §52 的语义一致：sing-box 下由内核按策略选，Xray 下只是静态副本。
- **连接页不编数**：`traffic_sample` 的 `up_total`/`down_total` 是**累计字节**，速率由壳用相邻两次采样差分算（`Δt < 0.05s` 或计数回退显示「—」）；内核没跑时 core 返回 `null`，界面就显示「—」并说明原因，不显示「0 B/s」冒充正常。
- **日志的游标是字节不是行**：`engine_log_delta` 返回 `size`（字节）与 `reset`（文件变短要重读），所以「实时追尾」按字节游标取增量；「刷新一次」才是整屏替换。

### 坑

1. **不 DPI-aware 的截图会伪造「裁剪」**：这是本节最大的教训。150% 缩放机器上，Windows 给不感知 DPI 的进程返回**虚拟化**坐标（837×720），而窗口实际是 1255×1080 px。按虚拟坐标截 837×720，得到的是窗口左上角那一块——卡片右圆角、notice 条、URL 全「不见」，跟真的被裁一模一样。以后所有截图/UIA 脚本第一行都要 `SetProcessDPIAware()`（C# `[DllImport("user32.dll")] SetProcessDPIAware()`），并报出 `window rect` 与 `screen` 两个数，让读数自证。
2. **任务书又写错了七处**（子代理照 core 改的，我把 core 的事实记在这里）：① `GroupKind` 是四个 kebab-case 值，不是 `fallback/balance`；② `group_delay` 只收 `{id}`、只回**一个** `u32`（整组一个延迟，不逐成员）；③ 没有 `/engine/connections`，连接表在 `traffic_sample.connections` 里；④ `select_group_member` 字段是 `nodeId`（`#[serde(rename_all="camelCase")]`）；⑤ `traffic_sample` 的 `up_total`/`down_total` 是累计字节不是速率；⑥ `LogDelta.size` 是字节游标、`reset=true` 表示文件变短；⑦ 这些命令全是 `POST`，任务书误写成 GET。
3. **同名「删除」有两个**：组卡片的行内「删除」与确认框里的「删除」同名，按索引会点到被遮住的按钮。取最后一个可用的。
4. **日志文件路径**：非服务模式是 `%APPDATA%\com.xmatrix.client\logs\xray.log`，服务模式是 `%ProgramData%\X-Matrix\xray.log`（§61）。写测试行必须写到当前引擎对应的那一份，否则页面读不到。
5. **`cleanup.sh` 会删 home 下 `*.ps1/*.png`**：驱动与截图每轮重推/先拉。

### 一句实话

三页都点通了，而且组的选择/停用/删除都拿 core 的 JSON 对过。**但内核没跑时的「有数据」分支没验**：连接表真实行、`断开`、`断开全部`、真实速率、`group_delay` 的真数值、`实时追尾`连续跑十分钟，都要一台有内核在跑的机器才能看（P4 按 §49–§65 重跑时一起做）。I-07 撤回这件事也说明：**这一轮里凡是「看起来坏了」的结论，都要先用两个独立工具复核**（这次是截图 vs UIA vs 换算），否则会把测量误差写进验收文档。

## §75 P2 切片 5：设置页与关于页搬到真实控件上（2026-11-29）

### 这一节要证明什么

P2 的倒数第二片：**设置页 10 组字段和关于页的能力表，全部接到 core 的真字段上，改一次、读回来一次，不许有假开关。** 具体五件事：

1. 「接管 Windows 系统代理」这个勾打下去、保存后，`store.json` 的 `settings.system_proxy` 跟着变；撤销也变回来。
2. 混合端口改成 7891 保存后，core 里就是 7891；填 70000（越界）前端拦住、不写盘；改回 7890 也成立。
3. 关于页的 `app_info` / `check_update` / `exit_ip` / `app_elevated` 四个数字来自 core，不是壳编的。
4. 关于页能力表照 §64 的口径写：TUN「支持，但只对 sing-box」、在线更新内核「有 sha256 就核对，没有就明说未核对」。
5. 窗口在云电脑这块屏上仍然完整（`w2 fits: True`），不是靠猜。

### 验法

`D:/tmp/shots/p2e-accept.sh e6 ui5`：把 `dotnet publish` 出的 220 个文件推到 `C:\p2e`，把 core（`x-matrix.exe --serve`）与壳都在交互会话里起来，跑 `p2e-e2e.ps1 -Phase ui5`，驱动用 UIA 真点，每一步读 `%APPDATA%\com.xmatrix.client\store.json` 与 HKLM 的 `ProxyEnable`，最后 `/shutdown` 让 core 自己收尾。

驱动这边本轮改了两处，都是为了不再靠猜：**① 给关键控件加了 `AutomationProperties.AutomationId`**（`system-proxy`、`pac-enabled`、`tun-enabled`、`mixed-port`、`save-settings`、`check-update`、`exit-ip`），驱动按 id 找，不再按中文名字碰运气；**② 驱动进程第一句 `SetProcessDPIAware()`**（上一片 I-07 的教训：不 DPI-aware 的截图会自己把右边裁掉）。

### 判据

| # | 判据 | 实测 |
|---|---|---|
| 1 | 窗口完整在屏内 | `w1 window: 5,26 1255x1080  screen 1266x1192`、`w2 fits: True` |
| 2 | 设置页渲染出 system-proxy 这个控件 | `p0 proxy checkbox: found`（按 AutomationId，不按名字） |
| 3 | 取消勾选 + 保存 → store 变 false | `p1 toggled -> Off` → `p2 store: … system_proxy=False` |
| 4 | 再勾上 + 保存 → store 变 true | `p3 toggled -> On` → `p4 store: … system_proxy=True` |
| 5 | 复位成 false，机器交回去是干净的 | `p5 store: … system_proxy=False` |
| 6 | 混合端口 7890 → 7891 保存生效 | `m1 store: mixed_port=7891` |
| 7 | 70000 越界被拦，不写盘 | `m2 store: mixed_port=7891`（没变成 70000） |
| 8 | 改回 7890 生效 | `m4 store: mixed_port=7890` |
| 9 | 关于页 app_info 来自 core | `{"arch":"x86_64","name":"X-Matrix","platform":"windows","version":"0.1.0"}` |
| 10 | check_update 真问 GitHub | `{"current":"0.1.0","has_update":false,"latest":"v0.1.0",…}` |
| 11 | exit_ip 是真实出口 | `{"ip":"180.119.140.33","via":"direct"}` |
| 12 | 提权状态如实 | `a6 elevated: true`（云电脑 `EnableLUA=0`，见 §56） |
| 13 | 能力表 TUN 一行是 §64 的口径 | `支持，但只对 sing-box：Xray 内核没有 TUN 入站；TUN 与系统代理互斥；非管理员要先装内核服务。` |
| 14 | 能力表内核更新一行是 §64 的口径 | `支持：查 GitHub Release → 下载 → 有 sha256 就核对、没有就明说「未核对」→ 替换，旧文件留 .old。` |
| 15 | 发布说明旁边有「可能过时」的提示 | `a3 caveat shown: True` |

### 设计理由

- **为什么勾了「接管系统代理」注册表还是 0**：`system_proxy` 是「启动内核时要不要接管」的开关，不是「现在就接管」。内核没跑，`ProxyEnable` 本来就该是 0（§58 的 TUN 三条拒绝、§65 的首页提示都按这个口径）。所以判据 3/4 看的是 `store.json`，不是注册表 —— 要看注册表，得先点「启动内核」。
- **为什么端口从 7890 开改**：种子里就是 7890；先改 7891、再填越界、再改回 7890，三步能同时证「能改」「能拦」「能回」。只改一次证明不了拦截真的存在。
- **为什么能力表要在壳里再写一遍**：core 的 `check_update` 把 GitHub Release 的 `body` 原样透出（`src-tauri/src/update.rs:84`），而仓库里 v0.1.0 的正文写着「明确没做的：TUN 模式、PAC 脚本、在线更新内核」——那是当时的事实，现在不对了。壳不能改 GitHub，但可以在那段原文旁边写清「这是当时的发布说明，能力以下面的表为准」。这条记成 **I-09**（下次发版时把 GitHub 上 v0.1.0 的正文改掉）。
- **为什么给控件加 AutomationId**：I-04 记着「Avalonia 的按钮不吃 `InvokePattern`、读屏点不动」。这一片先把 id 补上，读屏软件和自动化脚本都能按 id 定位，不再依赖中文名匹配；按钮本身吃不吃的那个问题仍留 P3 一起看。

### 坑

1. **`CheckBox` 按名字找不到，按 AutomationId 才行。** 这一片第一次跑（e4/e5）`s1 elements: 149; checkboxes: 0` —— 页面清清楚楚有四个复选框，UIA 里一个 `ControlType.CheckBox` 都没有。同一个页面换成 AutomationId 找，立刻 `found`。以后不要再拿「名字 + 类型」当定位手段。
2. **驱动顺序会污染结论。** e4 先做端口编辑再做开关，`CheckBoxByName` 报 `MISSING`，看着像产品少了控件；其实是先点过「保存」之后页面结构变了，名字匹配彻底失效。改顺序（先开关、后端口）+ 换 AutomationId，同一份产品代码就全绿。**判据失败先怀疑驱动。**
3. **`bash` heredoc 生成 PowerShell 会吃掉反斜杠。** `gen_p2e.py` 里凡是 `\n`、`\r\n`、`\S` 都要在 `write` 工具里写，别在 bash 内联 python 里拼字符串；生成完必须过一遍 `parsecheck.ps1`（`[System.Management.Automation.Language.Parser]::ParseFile` 数 `$errors.Count`）。
4. **`run-p2e.bat` 里的 `-Phase %PHASE%` 要在 scp 前用 `sed` 落成字面值。** cmd 不认 bash 变量，`%PHASE%` 原样过去就是空字符串，驱动会静默什么都不做、`out.txt` 一片空白 —— 我第一次以为「驱动没跑」，其实是参数没传进去。
5. **云电脑上 `Nav` 打不动侧栏的 `InvokePattern`**（报「不支持的模式」），最终是 `mouse at 96,842` 坐标点击成功的。侧栏项在 UIA 里是 `Text` 不是 `Button`（§72 已记），坐标点击要**先点两下**（第一下只把窗口拉到前台）。

### 一句实话

设置页与关于页的每一条数值都对过 core 的 JSON，没有一条是壳自己编的。**但没验的还有**：WebDAV 那一组（要一台真的 WebDAV 服务器，§54 也只用了自写假服务器）、热键四组输入（要真键盘，§60 同样标了未验）、`log_level` / `test_timeout_ms` 改了之后内核行为是否真的变（要起内核看日志级别）、以及「恢复默认」按钮点下去之后的整份回填。这四类都要真环境，P4 重跑时一起做。

## §76 P3 切片 1：托盘、单实例、启动与关闭行为（2026-11-29）

### 这一节要证明什么

用户把窗口关掉以后，程序不能就这么没了。四件事：

1. **托盘**：窗口收起来时，托盘区有一个真图标；菜单四项（显示主窗口 / 启动内核 / 停止内核 / 退出）都在，且「启动」「停止」跟着内核真实状态启用或置灰。
2. **单实例**：再双击一次 exe，不许出现第二个窗口；已经开着的那个要跳到前台，新进程自己退出。
3. **`close_to_tray`**：为真时点 × = 收进托盘（进程与内核都活着）；为假时点 × = 真的退出，且退出前把系统代理还原。
4. **`start_minimized`**：为真时启动只有托盘、不弹窗；`auto_start` 打开时注册表 `HKCU\...\Run` 有 `X-Matrix` 值、关掉就删。

### 验法

`D:/tmp/shots/p3-accept.sh <label> <phase> <seed>`，四个 phase 各跑一次（每次都是干净的 `%APPDATA%\com.xmatrix.client` + 一份按 seed 改过的 `store.json`）：

- `tray`（seed `totray`：`close_to_tray=true`）：起 core + 壳 → 记窗口与全屏截图 → `PostMessage(WM_CLOSE)` → 再数进程/窗口 → 再启动一次 exe → 数进程/窗口。
- `exit`（seed `quit`：`close_to_tray=false`）：同样 `WM_CLOSE`，但这次数的是「壳和 core 是否都退出」+ 代理是否还原。
- `min`（seed `minimized`：`start_minimized=true`）：起壳后 25 秒内不许出现可见窗口；再启动一次 → 窗口出现。
- `auto`（seed `default`）：设置页勾「开机自启」→ 保存 → 读注册表与 core 的 `settings/autostart_status`；再取消 → 保存 → 再读一次。

驱动是 `p3-e2e.ps1`，判据全部用 Win32 数出来（`EnumWindows` + `IsWindowVisible` + `GetClassName` + `GetWindowThreadProcessId`）和注册表读出来，不靠窗口文字。

### 判据

| # | 判据 | 实测 |
|---|---|---|
| 1 | 壳与 core 都起来了 | `sp0 shells: 6292`、`sp0 cores: 7704` |
| 2 | 主窗口在 | `t2 windows: Avalonia-…\|X-Matrix\|vis=True` |
| 3 | 点 × 后窗口不可见 | `c1 after close: shells=1 cores=1 visible=0`，窗口列表里 `X-Matrix[vis=False]` |
| 4 | 点 × 后进程与内核都没死 | 同上 `shells=1 cores=1` |
| 5 | 壳自己记了这次是「收进托盘」 | `shell.log`: `关闭：close_to_tray=true，窗口隐藏到托盘。` |
| 6 | 收起后托盘区真有图标 | 全屏截图 `del/p3-tray5-full.png`（1266×1192）：任务栏右下角、溢出箭头右侧有一个紫底白 X 的方图标，此时主窗口不可见 |
| 7 | 再启动一次不产生第二个进程 | `c2 after second launch: shells=1 (before 1)` |
| 8 | 再启动一次把窗口叫回前台 | `c2` 里 `X-Matrix[vis=True]`、`visible=1` |
| 9 | `close_to_tray=false` 时点 × 真退出 | `e1 after close: shells=0 cores=0` |
| 10 | 退出时内核也停、代理还原 | `e1 reg: ProxyEnable=0 ProxyServer=` |
| 11 | `start_minimized` 启动不弹窗 | `m1 window: none-visible(expected)`、`m3 windows: X-Matrix[vis=False]` |
| 12 | `start_minimized` 时进程仍活、能被叫出来 | `m2 shells: 1`；`m4 after second launch: window=visible` |
| 13 | 开自启 → 注册表出现带引号的 exe 全路径 | `a3 run value after on: "C:\p3\XMatrix.Desktop.exe"` |
| 14 | core 也认这个状态 | `a4 core says: true`（`settings/autostart_status`） |
| 15 | 关自启 → 值被删掉 | `a5 run value after off:`（空） |
| 16 | core 也认关掉了 | `a6 core says: false` |

### 设计理由

- **为什么用 `WM_CLOSE` 而不是点坐标**：点 × 要算标题栏按钮的位置，DPI 一变就错（§74 的教训）；`WM_CLOSE` 走的是同一条 `OnClosing` 路径，业务判断一行都不少。
- **为什么单实例用「命名 Mutex + 事件」而不是端口**：内核与 core 已经各占一个端口，再加一个监听端口会跟「只开一个实例」的语义混在一起；事件唤醒在第二个进程里只需要 `Set()` 一次，失败也没有副作用。
- **为什么 `start_minimized` 时也不建 `desktop.MainWindow`**：Avalonia 的 `MainWindow` 一旦设上就会在 `Show()` 时弹出来。改成私有字段持有窗口、`ShutdownMode=OnExplicitShutdown`，托盘在窗口 `Show()` 之前先建好，这样收起来时托盘已经在了。代价是 `Opened` 不触发，所以要另跑一次「隐藏时刷新」，否则托盘菜单里没有节点可选。
- **为什么自启要壳来写、还要回读两次**：core 自己也有一份 `autostart.rs`，但它写的是**它自己**的 `x-matrix.exe`；用户登录时该起的是壳。所以壳在后写、覆盖成正确的那一个，并同时读注册表与 core 的状态，两处不一致就在「已保存」提示里说出来，不装作成功。

### 坑

1. **Avalonia 11.3 的 `TrayIcon` 没有 `DoubleClicked`**（上游只处理 `WM_LBUTTONUP`），所以实现是「单击即恢复窗口」，双击就是连着两次幂等。任务书原来写「双击」，实现按能力降级，这里如实记下来。
2. **托盘图标在 UIA 里查不到**：`Shell_TrayWnd` 底下 `FindAll(Button)` 返回 0，`AutomationElement.RootElement` 全树也搜不到 `X-Matrix`。不是没图标——Win11 把新图标放进溢出区（XAML island）。**唯一可靠的证据是全屏截图**（判据 6）。以后验托盘别指望 UIA。
3. **`$((ShellProcs).Count)` 这种写法在字符串里会算成空**：要先 `$sc = @(ShellProcs).Count` 再拼字符串。第一次跑出来的 `shells= cores=` 就是这个坑，别误读成「进程没了」。
4. **全屏截图要 `SystemInformation.VirtualScreen`**，不是主屏 `Bounds`；云电脑主屏 1266×1192，虚拟屏一样，但换成多显示器就不一样了。
5. **本机不许跑产品 exe**（I-08 的教训）：这一片全程只在 cloudpc 上起壳与 core；本机只跑了 `dotnet build` / `dotnet publish`。

### 一句实话

**托盘图标存在、四项菜单的代码路径在，但「用鼠标点托盘菜单」这一动作自动化做不了**——托盘图标没有 UIA 句柄，菜单是原生弹出菜单、也没有可枚举的名字。四项回调本身（显示窗口 / 启动内核 / 停止内核 / 退出）在 §71 与 §75 里已经用界面上同样的方法验过，这一片只核对了它们指向同一批方法（`MainWindow.axaml.cs:555/1257/1282/642`）。

另外两件必须写下来的产品缺口：

- **壳不会自己拉起 core**。现在 `XMatrix.Desktop.exe` 单独启动会显示「core 未运行」。这意味着「开机自启」目前只会拉起一个空壳。这记成 **I-10**，下一片第一件事就是把 core 的启动/守护收进壳里（隐藏窗口起 `x-matrix.exe --serve`、退出时关掉、已有 endpoint 就复用）。
- **core 与壳都写同一个 `X-Matrix` 自启值**（core 写自己、壳写自己），现在靠「壳后写」压过 core。这属于设计上的重复，P4 收口时应该只留一处（要么 core 不再写，要么壳不再写）。

## §77 P3 切片 2：壳自己管 core 的生死 + 提权提示 + 热键反馈（2026-11-29）

### 这一节要证明什么

§76 留下了 I-10：壳不会自己起 core，开机自启只拉起一个「连不上 core」的空壳。这一片把它修掉，并顺手把提权与热键两处「假开关嫌疑」验实：

1. **只起壳**（不预先跑 core）：壳自己把 core 拉起来，界面显示 `core 已连接`，而且系统里只有一个 `x-matrix.exe --serve`。
2. **关壳**：自己起的 core 跟着退出，`core.endpoint` 消失。
3. **先手动起 core 再起壳**：壳复用它、不重复起；此时关壳，core **不**退出（不是它起的，不归它管）。
4. **提权行**说真话：已提权就说已提权、按钮禁掉并写「无需提权」；没提权就给「以管理员身份重启」，UAC 被拒只报错不退出。
5. **热键输入**：填一个 core 不认的组合，core 的原话要出现在那一行下面；改回合法值再保存，那句话要消失。

### 验法

`D:/tmp/shots/p3b-accept.sh <label> <phase> <seed>`，三个 phase：

- `solo`（seed `quit`：`close_to_tray=false`）：启动脚本**故意不**起 core，只 `start "" XMatrix.Desktop.exe` → 等窗口 → 记 `ShellProcs/CoreProcs` 计数、`core.endpoint` 内容、界面文字 → 对主窗口 `PostMessage(WM_CLOSE)` → 6 秒后再数一遍。
- `reuse`：先 `start "" x-matrix.exe --serve`，4 秒后再起壳 → 同样数一遍 → 关壳 → 6 秒后再数一遍（core 必须还在）。
- `ui`（seed `default`）：进设置页 → 读 `elevation-status` 与 `elevation-restart` 两个 AutomationId 的文本/可用性 → 在 `hotkey-mode` 里填 `Ctrl+Shift+Nope` → 保存 → 读 `hotkey-mode-hint` → 改回 `Ctrl+Shift+M` → 保存 → 再读一次。

驱动 `D:/tmp/shots/p3b-e2e.ps1`（第一行 `SetProcessDPIAware()`）。进程计数一律用 `Get-CimInstance Win32_Process -Filter "Name='x-matrix.exe'"`，不是看窗口。

### 判据

| # | 判据 | 实测（solo1/solo2） |
|---|---|---|
| 1 | 只起壳也能连上 core | `s2 has connected text: True`；`s4 status texts: core 已连接` |
| 2 | 系统里只有一个 core | `s1 shells=1 cores=1 endpoint=port=11365 pid=8400` |
| 3 | 壳的日志说得清它是自己起的 | `shell.log`: `启动：已起 core（pid 8400，端口 11365）。` |
| 4 | core 的日志也有同一件事 | `core.out.log`: `启动 core：C:\p3b\x-matrix.exe --serve（壳 pid 3640）` / `core 就绪：pid 8400，端口 11365。` |
| 5 | 关壳后 core 跟着退出 | `s6 after close: shells=0 cores=0 endpoint=absent` |
| 6 | 关停路径写在日志里 | `退出：已请求自己起的 core（pid 8400）shutdown。` / `退出：自己起的 core（pid 8400）已正常退出。` |

| # | 判据 | 实测（reuse1） |
|---|---|---|
| 7 | 已有 core 时复用、不重复起 | `s1 shells=1 cores=1 endpoint=port=11417 pid=3712`（起壳前后同一个 pid） |
| 8 | 日志写明是复用 | `shell.log`: `启动：复用已在运行的 core（pid 3712，端口 11417）。` |
| 9 | 关壳时不动别人的 core | `s6 after close: shells=0 cores=1 endpoint=port=11417 pid=3712` |
| 10 | 日志写明不关它 | `退出：core 不是本壳起的（或没起过），不关它。` |

| # | 判据 | 实测（ui1） |
|---|---|---|
| 11 | 提权状态如实 | `u1 elevation status text: 已以管理员身份运行`（云电脑 `EnableLUA=0`，进程确实是提权的） |
| 12 | 已提权时按钮禁用且改文案 | `u2 elevation button: found enabled=False name=无需提权` |
| 13 | 非法热键显示 core 原话 | `u4 hint after bad: 看不懂「Nope」这个按键；可以是 A–Z、0–9、F1–F24，或 Space/Enter/Tab/Esc/方向键` |
| 14 | 改回合法值后错误消失 | `u6 hint after good: MISSING`、`u7 still says error:`（空）—— 成功后这一行不再出现在界面树里 |
| 15 | 这些操作没碰系统代理 | `u8 reg: 0`，收尾 `ProxyEnable=0x0` |

### 设计理由

- **复用判据为什么是「端点可解析 + pid 活着 + `/health` 通」三重**：只看 pid 会被 PID 复用骗（重启后旧 pid 可能属于别的进程）；只看 endpoint 文件会被残留文件骗（进程崩了文件还在）。三重都过才认「有活着的 core」。
- **pid 活着但 `/health` 5 秒不应答，选择「仍然起自己的一个」**：宁可短暂出现两个进程，也不让用户永远卡在「有 pid 但连不上」的死局。这条取舍写在这里，是拍过板的决定，不是遗漏。
- **提权重启先把自己起的 core 干净关掉**：跨进程交接 core 的所有权要传 token 与 pid，还要防「新实例起来时旧 core 已被杀」的竞态，收益只是一个不到 1 秒的重启空档。选简单可靠的那条，代价写在 README。
- **热键错误归属用「原话里的 token」而不是自己另写一套解析**：core 已经有一份解析器（`src-tauri/src/hotkeys.rs`），壳再写一份一定会漂移。归不上就放顶部提示条，绝不硬塞到某个框里假装是那一项的问题。

### 坑

1. **`WinsOf` 拿到的第一个句柄不一定是主窗口**。第一轮 `PostMessage(WM_CLOSE)` 打到壳的一个辅助窗口上，日志里根本没有「退出」记录，进程还活着。改成 `Get-Process -Id … .MainWindowHandle` 才对（`solo2` 通过）。**别用「枚举到的所有窗口都发一遍」代替主窗口**——发到错误句柄是静默无效。
2. **`Get-Member`-式的探针会骗人**：`Test-Path` 为真不等于 endpoint 可用，`Process` 存在不等于 core 可用。判据一律用「文件能解析 + pid 活 + `/health` 200」。
3. **core 自己的 stderr 没进 `core.out.log`**：这个文件里只有壳写的三行（启动/就绪/失败），core 自己的输出走的是它自己的日志目录。所以「热键注册成功」这一条这一轮**没有独立证据**，只能靠 §60 的 `PostMessage(0x0312, id)` 结论与这里的错误回显链路。
4. **`schtasks /it` 起的进程没有前台焦点**：`Nav` 第一次点侧栏只把窗口拉前台，第二次才生效（`armed` 那套仍要保留）。
5. **本机红线**：这一片全程没在本机跑任何产品 exe；`dotnet build` 0 警告 0 错误（子代理那边报 2 条 `NU1900`，是它本机连不上 nuget.org，我这边复跑为 0）。

### 一句实话

**热键「真的能按下生效」这一条这一轮没有新证据**：我验的是「编辑 → 保存 → core 拒绝/接受 → 界面回显」这条链，注册本身依赖 core 的 `RegisterHotKey`（§60 用 `PostMessage(0x0312, id)` 验过动作链，真实物理按键在本机自动化里按不到别的进程）。

**提权的两条分支只验到了「已提权」那一条**：云电脑 `EnableLUA=0`，造不出「非管理员且能弹 UAC」的环境，所以「以管理员身份重启 → UAC → 新实例接上 → 旧实例退出」这条路径仍未验（与 §56 同一台机器的同一限制）。UAC 取消（Win32 1223）只做了代码路径与文案，没有真机证据。

I-10 到此关闭（判据 1–6 与 9–10 都是新行为）。剩余相关缺口：托盘图标仍无 tooltip；core 与壳仍各写一次 `X-Matrix` 自启值（P4 收口只留一处）。

## §78 P3 切片 3：强调色（6 预设 + 自定义）与轻量模式（2026-11-29）

### 这一节要证明什么

1. **强调色真的会变**：点一个色块，界面上「用强调色的东西」（侧栏选中项、主按钮、输入框聚焦、标题栏标记、背景渐晕）真的换色，不是只改了一个变量。
2. **选中的颜色记得住**：重启壳之后还是它。
3. **自定义色能用，非法输入不写盘**：`#0ea5e9` 生效；`zzz` 给红字、文件不变。
4. **恢复默认**：回到 `#5b5bd6`，`shell-ui.json` 里那条被清掉。
5. **轻量模式真有效果**：开的时候收缩工作集（有前后 MB 数字）、日志不再追尾；关掉能恢复。

### 验法

`D:/tmp/shots/p3c-accept.sh <label> <phase>`：

- `accent`：进设置页 → 截图 → 点 `accent-emerald` → 截图 → 读 `shell-ui.json` → 自定义 `#0ea5e9` → 应用 → 截图/读文件 → 输入 `zzz` → 应用 → 读 `accent-error` 文本与文件 → `accent-reset` → 读文件。
- `accent-set`：只点 `accent-emerald`，然后脚本**杀掉壳重开**再跑 `accent-keep`，证明持久化。
- `lite`：勾 `lite-mode` → 保存 → 读 `shell.log` 的收缩行 → 进日志页数 25 秒前后的文本行数 → 关闭并保存。

颜色证据不是靠肉眼：把截图用纯 Python（zlib 解 PNG，不用 pillow）解成像素，统计**接近目标色**（容差 14）的采样点数。

### 判据

| # | 判据 | 实测 |
|---|---|---|
| 1 | 六个预设 + 自定义 + 应用 + 恢复默认都在，且都可被自动化识别 | `a1 accent-indigo…accent-red : found type=ControlType.Button`、`accent-custom : found type=ControlType.Edit`、`accent-apply/accent-reset : found` |
| 2 | 点「翠绿」后界面真变色（像素级） | `accent-before`: 靛蓝 1432 采样点 / 翠绿 81；`accent-emerald`: 靛蓝 82 / **翠绿 1431** |
| 3 | 点「翠绿」写盘 | `a2 after emerald: {"dark":false,"accent":"emerald"}` |
| 4 | 自定义 `#0ea5e9` 生效（像素级） | `accent-custom`: **天蓝 1255** 采样点（靛蓝 82 / 翠绿 81） |
| 5 | 自定义写盘 | `a3 after custom: {"dark":false,"accent":"#0ea5e9"}` |
| 6 | 非法输入给红字且不动文件 | `a4 error text: 这不是合法的颜色：填 #rrggbb 或 rrggbb，例如 #0ea5e9。`；`a5 after bad: {"dark":false,"accent":"#0ea5e9"}`（没被 `zzz` 覆盖） |
| 7 | 恢复默认回到靛蓝且清掉键 | `a6 after reset: {"dark":false}`；`accent-reset` 截图靛蓝 **1432** 点 |
| 8 | 重启后仍是选中的颜色 | 重启前 `{"dark":false,"accent":"emerald"}` → 重启后 `k0 shell-ui after restart: {"dark":false,"accent":"emerald"}`；重启后整屏截图里靛蓝 **0** 点、翠绿 **1596** 点（首页），设置页翠绿 1431 |
| 9 | 开轻量模式有工作集收缩记录 | `l3: 精简模式（精简模式）工作集收缩：205 MB → 2 MB（释放 203 MB）。` |
| 10 | 开轻量模式后日志不追尾 | `l4 log rows: first=45 after25s=45`（25 秒内行数没变） |
| 11 | 轻量模式能关掉 | `l5` 保存后 `shell.log`: `精简模式关闭：恢复托盘心跳；日志追尾下次打开日志页时自动继续，流量自动刷新按原状态恢复。` |
| 12 | 这些操作没碰系统代理 | `a7 reg: 0`、`l6 reg: 0`，收尾 `ProxyEnable=0x0` |

### 设计理由

- **强调色存 `shell-ui.json` 而不是 core 的 `settings`**：这是「这台机器上这个用户看着舒服」的偏好，跟内核行为无关；放进 core 的设置会让「切配置」把颜色一起换掉。所以点色块立刻生效、不用点保存（设置页的说明文字也这么写）。
- **改的是已合并字典里的 `SolidColorBrush.Color` 而不是换 token 表**：Avalonia 换 `ThemeVariant` 需要重建资源字典，代价是整个视图树重排；改刷子颜色只触发重绘。前提是样式全部用 `DynamicResource`——这一点在 `Controls.axaml` 里是成立的，所以真机上一改就变（判据 2/4/8 就是来证这件事的）。
- **轻量模式在启动路径就「不建」定时器**，不是建了再停：`StartTrayHeartbeat()` 第一行 `if (_liteMode) return;`，`App` 在 `InitializeShell()` 之前先把 lite 置上，所以 lite 启动的进程里那个 5 秒 `DispatcherTimer` 从未被 new 出来。少一次无谓的对象构造，也少一条「忘了停」的路径。
- **`EmptyWorkingSet` 只是「请求回收」**：205 MB → 2 MB 是「把可回收页交还系统」，不是「真的少用了 200 MB 内存」，用起来会慢慢涨回去。这条必须写清楚，不许当成省内存 200 MB 宣传。

### 坑

1. **`Color.Parse` 会把 `1F5B5BD6` 当非法**：Alpha 型颜色必须写成 `#AARRGGBB`（带 `#`）。第一版 `AccentTheme` 用 `(variant=="Dark"?"29":"1F") + accent.TrimStart('#')` 拼出没有 `#` 的串 → 启动直接抛 `System.FormatException: Invalid color string: '1F5B5BD6'`，壳在窗口出来之前就崩了（事件日志 `.NET Runtime` 里能看到）。修法两处：拼 `#` 前缀；所有 `Color.Parse` 换成 `Color.TryParse` 并提供 `ParseOr(hex, fallback)`，一处坏色不许再弄崩整个应用。
2. **`acc1`/`acc2` 两轮「没有窗口」不是环境问题**：`Wait-Win` 40 秒等不到窗口，就是因为上面那条崩溃。**先看事件日志再怀疑脚本**（`Get-WinEvent -FilterHashtable @{LogName='Application'}` 里 `P1: XMatrix.Desktop.exe / P4: KERNELBASE.dll / P7: e0434352`）。
3. **`$log` 这种变量名会和 `Say` 里的日志路径打架**：驱动脚本里我先 `$log = Get-Content …`，`Say` 内部又用 `$log` 当路径，PowerShell 动态作用域让 `Add-Content -Path <数组>` 报 `找不到与参数名称"Encoding"匹配的参数`，脚本当场死。改名 `$logLines`。
4. **lite 第一次跑（c4）`store.lite_mode` 落到 `false`**：那轮在勾选后只等 400 ms 就点了保存，重跑（c7）从勾选到保存的间隔相同却正确写入 `true`，未能复现。记录在案：**验收脚本点保存前至少要等 500 ms**，别把「payload 还是旧值」当成产品丢设置。
5. **像素统计是最便宜的颜色证据**：不用 pillow，纯 zlib+PNG 反滤波 30 行代码就能数「接近目标色的采样点」，比截图肉眼比对可靠、比 UIA 读颜色现实（UIA 不暴露画刷颜色）。

### 一句实话

**浅色模式下的四种状态（预设 / 自定义 / 恢复默认 / 重启后）都验了，深色模式只验了「亮版本可读」这一半**：`accent-keep` 那次截图是浅色主题；深色下的亮变体（`#8f8ff8` 那类）没有单独截图与像素统计，只确认了代码里深色走 `Palette.Dark` 分支、且 `TryGetResource(key, variant)` 对两个变体都返回了刷子（否则会写 `shell.log` 的「应用强调色失败」——日志里没有这条）。

**轻量模式的「关掉以后追尾恢复」没有当场证**：按设计是「记住意愿，下次进日志页自动接上」，所以当场看到的只是保存成功与 `shell.log` 的恢复行，不是「30 秒内行数又开始涨」。这条留 P4 收口时补。

**工作集 205 MB → 2 MB 是 `EmptyWorkingSet` 的账面效果**，不等于真实占用减少；实际使用会按需换页回来。

## §79 P3 切片 4：三语（简体 / English / 繁體）真的能切、能记住

**为什么有这一节。** 到 §78 为止，Avalonia 壳只有简体中文，而 Tauri 版早有 873 条三语字典（`scripts/i18n-pairs.json`，每行 `[key, zh, en, tw]`）。重写版如果只留一种语言，"追平"就倒退了一大步。这一片只做**基础设施 + 外壳文案**：字典要能进程序、语言要能切、切完要能记住、壳上最显眼的那一圈字（侧栏、页头、底栏、常用按钮）必须跟着变；页面内部的正文不要求一次改完，但要如实报清单。

### 验法

1. `D:/CODE.config/dotnet/dotnet.exe publish desktop/XMatrix.Desktop -c Release -r win-x64 --self-contained true -o /d/tmp/p3dpub` → 219 个文件。
2. `D:/tmp/shots/p3d-accept.sh d1 probe`：在 cloudpc-test 起 core + 壳，点侧栏「设置」（按 `AutomationId=nav-settings`），打印 `language-combo` 的类型/矩形，`ExpandCollapsePattern.Expand()` 后枚举 `ListItem` 得到三个选项与坐标。
3. `./p3d-accept.sh d3 lang-en` → 用 `SelectionItemPattern.Select()` 选 `English`，读侧栏文本与 `shell-ui.json`。
4. `./p3d-accept.sh d6 lang-tw` → 同上选 `繁體中文`。
5. `./p3d-accept.sh d7 after` → **杀掉壳重开（不动 appdata）**，只读侧栏与 `shell-ui.json`，证明语言被记住。
6. `./p3d-accept.sh d8 lang-zh` → 切回简体（这一轮同时重置种子）。
7. 每一轮结束都读 `HKLM\…\Internet Settings\ProxyEnable`，应为 `0x0`。

### 判据与实测

| # | 判据 | 实测 | 结论 |
|---|---|---|---|
| 1 | Release 构建 0 警告 0 错误 | `dotnet build` 输出 `0 个警告 0 个错误`；`publish` 219 文件 | ✅ |
| 2 | 三份字典进程序（不是躺在源码树里） | 三份 json 各 873 键（`zh` 50,551 B / `en` 51,367 B / `tw` 50,581 B），作为 `EmbeddedResource` 打进 `XMatrix.Desktop.dll`（在 dll 里按字节搜得到），运行时 `Loc` 用 `GetManifestResourceStream` 读 | ✅ |
| 3 | 切 English：侧栏变英文 | `Home / Nodes / Routing / Proxy groups / Profiles / Rule sets / Subscriptions / Connections / Logs / Settings / About`，主题按钮 `Dark` | ✅ |
| 4 | 切 English：`shell-ui.json` 写语言 | `{"dark":false,"language":"en"}` | ✅ |
| 5 | 切 繁體：侧栏变繁体 | `首頁 / 節點 / 路由 / 策略組 / 設定檔 / 規則集 / 訂閱 / 連接 / 日誌 / 設定 / 關於` | ✅ |
| 6 | 切 繁體：`shell-ui.json` 变 `tw` | `{"dark":false,"language":"tw"}` | ✅ |
| 7 | 重启后仍是上次的语言 | 杀掉壳重启（不动 appdata），侧栏直接是繁体，`shell-ui.json` 仍 `{"dark":false,"language":"tw"}` | ✅ |
| 8 | 切回简体正常 | `首页 / 节点 / 路由 / 策略组 / 配置 / 规则集 / 订阅 / 连接 / 日志 / 设置 / 关于` | ✅ |
| 9 | 常用按钮跟着变 | 繁体下设置页三按钮是 `刷新 / 恢復預設 / 儲存` | ✅ |
| 10 | `Loc.T` 查不到键时回到键名而不是空串/异常 | 代码路径：`T()` → 当前语言 → `zh` → `return key`（`Services/Loc.cs`）；本机 873 键全量审计 `missing=[]` | ✅（读码） |
| 11 | 非法语言值不写盘 | `SetLanguage` 对非 `zh/en/tw` 直接 return，不动 `shell-ui.json` | ✅（读码） |
| 12 | 全程不动系统代理 | 每轮 `ProxyEnable = 0x0` | ✅ |

### 当场发现并修掉的缺陷

**字典里 `nav.profiles` 与 `nav.settings` 的繁体都是「設定」。** 切到繁體后侧栏同时出现两个「設定」（配置档那一项与设置那一项），用户根本分不清点哪个。这不是 Avalonia 版的问题，`scripts/i18n-pairs.json` 里 `tw` 列本身就这么写的，Tauri 版也一样错。修法：`nav.profiles` 的 `tw` 改成「設定檔」（`0x8a2d 0x5b9a 0x6a94`），`python scripts/gen_i18n.py` 重生成 `src/i18n/{zh,en,tw}.ts`、`python desktop/tools/gen_i18n.py` 重生成三份 json；`npm run check` 全绿（136 个前端测试）。修后同一轮实测：`設定檔@77,436` 与 `設定@77,828` 分开了。

### 设计理由

- **字典只有一份**：Avalonia 版不另写一套文案，直接从 `scripts/i18n-pairs.json` 生成，这样两个版本的说法永远不会漂。生成器 `desktop/tools/gen_i18n.py` 可重复运行且字节稳定（`--check` 两次输出一致）。
- **查不到就回退、再查不到就显示键名**：宁可让界面露出 `home.control.engine` 这种键名（一眼能看出是漏翻），也不许显示空白或崩掉——空白会被当成"功能坏了"，键名会被当成"这里没翻"。
- **语言进 `shell-ui.json`，不进 core 的 `store.json`**：语言是壳的事，core 不该因为换个语言就重写配置、重启内核。
- **先做外壳一圈，不做全站**：外壳是用户每时每刻都在看的地方，收益最高；页面正文一次改完会拖很久且容易漏，所以分片做，并在报告里给出「已本地化 / 仍写死」的实际清单。

### 坑

1. **Avalonia 的侧栏按钮没有名字可供 UIA 查**：`Text` 元素有中文名，但切到英文后我按「设置」去找就找不到了（名字变成 `Settings`）。根因是导航按钮没设 `AutomationProperties.AutomationId`。已给 11 个导航按钮补 `nav-home … nav-about`，驱动改成按 AutomationId 点——这也顺手解决了 I-04 的一半（读屏与自动化终于有稳定抓手）。
2. **`ComboBox` 的选项要 `Expand()` 之后才在 UIA 树里出现**：收起状态下 `ListItem` 数量为 0；`ExpandCollapsePattern.Expand()` 后立刻能枚举到 `简体中文 / English / 繁體中文` 与它们的矩形，再用 `SelectionItemPattern.Select()` 一步选中（比算坐标点可靠）。
3. **第一次注入鼠标只把窗口拉到前台**：不先点一下窗口，"点侧栏"会被当成激活窗口。驱动里加了 `Arm`（第一次在标题栏点一下并置 `$script:armed`），之后每次单击。
4. **页面滚到中间时控件矩形是"窗口坐标里的大数"**：probe 那次 `language-combo` 报 `rect=385,4862`——那是内容坐标，不是屏幕坐标；先 `ScrollIntoView` 或按名称点，别拿它当点击目标。
5. **`shell-ui.json` 在 `%APPDATA%\com.xmatrix.client\`，不在 core 的 store 目录之外**：我一开始在驱动里用 `$env:APPDATA` 拼路径读，输出是空——那是会话 0 与交互会话的环境差异造成的假象，直接从云电脑 `type` 一遍就看到 `{"dark":false,"language":"en"}`。**读文件要读到内容再下结论。**

### 一句实话

**这一片只把"壳上那一圈"翻完了，页面正文绝大多数还是中文**：订阅/配置/路由/规则集/策略组/连接/日志/首页/节点/关于整页仍写死中文，设置页除四张卡标题、外观说明、系统代理勾选与三个按钮外也都是中文；侧栏的分组标题（总览/配置/运行/系统）也还是中文——这些都在 `D:/tmp/shots/P3D-REPORT.md` 的清单里逐页列了条数。

**没有单测工程**：`Loc.T("不存在的键")` 返回键名、非法语言不写盘这两条是读代码确认的，不是跑出来的。

**中文之外的排版宽度没验**：英文/繁体的长词（`Subscriptions`、`Proxy groups`）在窄窗口下有没有挤压、截断，这一片没量。

## 80. P4 切片 1：代理模式、保存闭环、stale 提示、还原系统代理（Avalonia 壳）

这一节补的是**壳与 core 之间丢掉的那一圈**：设置页缺了「代理模式」，保存后没人告诉用户「你改的东西内核还没用上」，系统代理被接管之后也没有任何地方能把它放开。三件事都在本片做完，并把真机上抓到的两个错一并修掉。

### 验法

在 cloudpc-test（`Administrator@100.106.121.0`）上跑 `D:/tmp/shots/p4s1-accept.sh <label> s1`：清空 `%APPDATA%\com.xmatrix.client` 后写种子（`system_proxy=false`、`mode=rule`、`mixed_port=7890`、`log_level=info`、两个节点），从 `C:\engines` 补回 `xray.exe`/`sing-box.exe`，`schtasks /it` 起 `x-matrix.exe --serve` 与 `XMatrix.Desktop.exe`，驱动 `p4s1-e2e.ps1` 用 UIA 真点（`AutomationId`：`mode-rule`/`mode-global`/`mode-direct`/`save-settings`/`stale-apply`/`restore-proxy`/`system-proxy`），每一步回读 `store.json`、`/status`、`HKCU\...\Internet Settings` 与屏上文本。

### 判据（12 条，全部实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | 窗口完整落在屏幕内 | `w1 0,26 1255x1080`、`screen 1266x1192`、`w2 fits: True` |
| 2 | 内核能由 core 起起来 | `k1 started: running=True pid=5856 mode=rule` |
| 3 | 不改任何字段点保存，模式不被重置 | `p1 store: ... （mode 仍 rule）` |
| 4 | 切「全局」保存后真的存下去 | `p2` 之后 `p5 ... mode=global` |
| 5 | 保存后出现 stale 条并点名哪一项 | `p3 stale texts: [stale-apply] 用新设置重启内核`；`p4 stale sentence: 代理模式` |
| 6 | 点「用新设置重启内核」内核真的换了模式 | `p5 after apply: running=True pid=1800 mode=global`、`p6 pid changed: True` |
| 7 | 生效后 stale 条消失 | `p7 stale texts after apply: （空）` |
| 8 | 打开接管并保存，机器真的被接管 | `q2 reg(HKCU): ProxyEnable=1 ProxyServer=127.0.0.1:7890`，HKLM 仍 `0` |
| 9 | 点「还原系统代理」机器真的放开 | `q3 reg(HKCU): ProxyEnable=0 ProxyServer=` |
| 10 | 还原后的文案不吹牛 | 屏上「已还原系统代理：注册表回到了接管前的样子。core 回读：接管=否、系统代理=关、ProxyServer=空。」 |
| 11 | 上一轮留下的死指针在 core 启动时被清掉 | 本轮 `st0 reg(HKCU): ProxyEnable=0`（上一轮结束时留的是 `1`/`127.0.0.1:7890`） |
| 12 | 门槛 | `dotnet build -c Release` 0 警告 0 错误；`cargo test --lib` **651 passed**；`npm run check` 136 passed（13 文件） |

### 设计理由

- **模式是「保存的一部分」，不是「另一个开关」**。`mode` 落在 `Settings` 里，`save_settings` 整份回写；旧壳用 `_base.DeepClone()` 拼请求，mode 被悄悄带成默认值 —— 用户只改端口，保存后模式就被重置。这一片显式写进 payload，并且种子测试专门验「不改模式，保存后模式不变」。
- **「已保存」和「已生效」是两件事**。内核只在启动时读配置，所以保存之后必须有一处告诉用户「哪些字段内核还没用上」；stale 条就是那个地方，比较的是 `/status` 里内核**正在**用的值和刚保存的值，只比对真正需要重启才生效的字段（模式、端口、日志级别、allow_lan、mux/fragment、dns、test_url；其中后三项只对 sing-box 有意义）。
- **重启用的节点只能是内核正在跑的那个**。「用新设置重启内核」的语义是「重启当前内核」，不是「切节点」：因此节点优先级是 `/status.node_id` > 节点页选中 > `last_node_id`。否则用户在节点页浏览一圈，回来点重启，流量就跑到另一个节点上去了 —— 那不是他按这个按钮的意思。
- **还原系统代理必须四种结局四种话**。快照有 → 真还原；没快照但机器指向我们自己的端口 → 清成直连并说明「回不到更早的设置」；指向别人的代理 → 一个字不动并说明；还是我们拿着 → 明说没成功。旧文案只有三种，会把「清掉了残留」说成「本来就没接管」，把没做的事说成做了。
- **启动时也要收尸**。进程可能死在「接管完成」与「写快照」之间，甚至死在「删快照」之后：这时机器指着一个没人听的 7890 端口，而程序自己不承认。`ProxyGuard::recover` 现在除了恢复快照，还会把「指向我们自己端口、但没有快照」的残留清成直连。

### 坑

1. **代理写在 HKCU，不是 HKLM**（`src-tauri/src/sysproxy/mod.rs` 的 `HKEY_CURRENT_USER`）。我第一版驱动读 HKLM，一路读到 `ProxyEnable=0`，差点把「已经接管成功」判成失败。
2. **壳的 `_status` 是缓存**。保存后不重读 `/status`，stale 条永远算不出来 —— 内核若是经 API 或托盘起的，这个缓存可能是几分钟前的。
3. **快照本身可能是坏值**。上一轮崩在写快照之前，这一轮接管的「之前状态」就是 `127.0.0.1:7890`；照原样恢复等于写回一个死指针。现在 `release`/`recover` 都会识别并清成直连。
4. **PowerShell 的 `Set-Content -Encoding UTF8` 会写 BOM**，core 的 JSON 解析器读到 BOM 会报 `expected value at line 1 column 1`。给 core 递正文一律用 `[IO.File]::WriteAllText(... UTF8Encoding($false))`。
5. **驱动里三个撞名**：`$ts`（UIA `TreeScope` 别名）、`$log`（`Say` 的日志路径）、`$home`（自动变量）—— 同名赋值会静默失效或让 `All` 报「无法将参数 scope 从 Null 转换」。
6. **`FRESH` 清 `%APPDATA%\com.xmatrix.client` 会把 `engines\` 一起删掉**，之后 `engine_start` 返回 500。现在先在云电脑常驻 `C:\engines`，清完再 `copy /y` 回去（`xcopy` 到不存在的目录会静默失败）。

### 一句实话

只验了 rule↔global 的**存与生效**，没有用真实流量验证 global 模式下所有请求真的进了代理；PAC 与 TUN 的组合、服务模式下的接管都没有验；stale 的真机证据只有「代理模式」一项，其余字段的比对逻辑是读码确认的。另外 `cargo test --lib` 在并发跑时偶发过一次 12 条失败（单跑与随后复跑均 651 全绿），没有查清根因，只记在这里。

## 81. P4 切片 2：节点页从「只能看」变成「能改」（Avalonia 壳）

**要证什么**：`desktop/XMatrix.Desktop` 的节点页原来只有列表、搜索、排序、启停、测速；这一片把七个写/探测通道接上——`/node/upsert_node`、`/node/delete_nodes`、`/node/move_node`、`/node/tag_nodes`、`/node/node_probes`、`/node/clear_node_probes`、`/node/node_delay_offline`，并证明界面改的确实是 core 里的那份数据，而不是界面自己的副本。

### 验法

`D:/tmp/shots/p4s2-accept.sh <label> s2`（由 `p3d-accept.sh` 派生的同一条通道）：`dotnet publish` 自包含 → tar 推到 `C:\p4s2` → 连同 core `x-matrix.exe` 与 `C:\engines\{xray,sing-box}.exe` → 清 `%APPDATA%\com.xmatrix.client` 后写两节点种子（`system_proxy=False`、`mode=rule`、`mixed_port=7890`）→ `schtasks /it` 起 `run-p4s2.bat`（先 `x-matrix.exe --serve` 再 `XMatrix.Desktop.exe`）→ 驱动 `p4s2-e2e.ps1 -Phase s2` 用 UIA 真点、每步读 `/node/list_nodes` 与 `store.json` 作对照、逐屏截图。另有 `-Phase s2b` 专验批量勾选。

### 判据（12 行，全部实测）

| # | 判据 | 证据 |
|---|---|---|
| 1 | `dotnet build -c Release` 0 警告 0 错误 | `已成功生成。 0 个警告 0 个错误`（3.74s） |
| 2 | `dotnet publish` 成功 | 219 文件 |
| 3 | 新建 `S2-ONE`（Vless/Tcp/None，203.0.113.9:443）后 core 与 store 都有它 | `n1 nodes(3): … | S2-ONE`；`S2-ONE:node-8f2465c9:443` |
| 4 | 编辑改名 + 改端口落盘 | `n2 nodes(3): … | S2-ONE-B`；`S2-ONE-B:node-8f2465c9:8443` |
| 5 | 上移真的改了 core 的顺序 | `n3 nodes(3): The-One-Line-in-US | S2-ONE-B | 香港-HK-02`（原来在最后） |
| 6 | 打标签 `s2tag` 进 store，卡片上出现标签行 | `S2-ONE-B:…:8443:s2tag`；notice「已加上标签「s2tag」。」；`tag badge lines: 2` |
| 7 | 不可达地址点「真实延迟」只显示 core 原话，没有 0 ms | `测不到=1`；底部原文「真实延迟失败：临时内核没能就绪：内核已退出（exit code: 23）…」 |
| 8 | 单条删除：列表、store 同时少一条 | `n6 nodes(2)`、`store nodes(2)` |
| 9 | 勾选后工具栏显示选中数并按选中删除 | `删除勾选（1）`／`给勾选打标签（1）`；`b3 notice: 已删除 1 个节点。`、`nodes(1)` |
| 10 | 每次写操作后按**服务端返回的列表**重画 | 驱动每步都用 `/node/list_nodes` 对照，顺序与界面一致 |
| 11 | 失败只显示 core 原话 | 见判据 7；未出现「保存失败」这类自造文案 |
| 12 | 窗口完整在屏、卡片与模态不被裁 | `w1 window: 0,26 1255x1106`；截图 `p4s2-a2-s5-delay.png` 里五个行内按钮与标签行都在 |

### 设计理由

1. **id 由客户端造，不是 core 给**。`src-tauri/src/services/node.rs` 的 `upsert_node` 按 id 替换、否则 push，**从不生成 id**；空 id 会互相覆盖。Tauri 版的 `src/components/NodeEditor.vue:317` 也是 `crypto.randomUUID()` 自造。所以壳里用 `node-<8hex>`，与既有产品行为一致；要真改成 core 生成，得动 core 与契约，不在这一片。
2. **编辑表单读 `/node/list_nodes` 而不是 `GET /nodes`**。`GET /nodes` 的 `NodeView` 只暴露五个字段（`endpoints.rs` 有测试钉住），编辑需要的 uuid / 密码 / transport / security 只能从 `list_nodes` 取；刷新时多一次请求，失败只降级成「—」，不会把可编辑状态弄坏。
3. **`测速（TCP）` 与 `真实延迟（离线）` 分开**。前者是 core 里已有的 TCP 握手测量（快），后者走 `node_delay_offline`——它会临时起一个内核去试，慢且可能失败。两个按钮、两种解释，用户不会把「测不到」误当成「0 毫秒」。
4. **写后用返回列表重画**（`ApplyNodeList` 按服务端顺序重建），因为原来的 `MergeNodes` 只合并不重排，上移下移在界面上看不出来。

### 坑

1. **`Rect()` 拼字符串**：`("... " + (Rect))` 打印出类型名 `W2+RECT`，必须逐字段取 `Left/Top/Right/Bottom`。
2. **`CoreGet` 走 GET，而所有通道都是 POST**：驱动第一版用 `CoreGet "/node/list_nodes"` 恒得空数组，`idx=-1` 导致后面编辑/移动/标签全被跳过——看着像「产品没反应」，其实是驱动调错了方法。**这条是这一轮最值钱的教训：断言失败先怀疑驱动。**
3. **截图不带扩展名**：驱动 `Shot "s0-list"` 在云电脑上落成 `C:\p4s2\s0-list`（无 `.png`），拉取时要按原名。
4. **勾选框点不准**：`node-select-N` 是自定义控件，`InvokePattern` 报「不支持的模式」，只能坐标点；而 UIA 报的矩形比实际勾选框高约 45 px（页面刚重排时更明显），于是两连点常常只有一次落上。这一轮能证「勾选被采纳、计数正确、删除数如实」，但**两连勾选我自己没点成过**，只删到 1 个。要不要给勾选框补 `AutomationProperties.AutomationId` 之外的稳定命中点，留 P4 切片 11（列表页收尾）一起处理。
5. **`store.json` 是唯一可信对照**：界面显示「共 3 个节点」与 store 里 3 条必须同时成立才算过；只看界面会被缓存骗。

### 一句实话

验的是「界面改的东西 core 真的收到了、真的落盘了」，**没有验**：节点真实可用性（用的是 TEST-NET 地址，连不上是预期的）、六种协议各自的表单组合（只走通了 Vless/Tcp/None）、批量勾选两个以上（见坑 4）、800 px 窄窗下模态的表现、以及拖拽排序（没有拖拽，只有上移下移）。

## 82. P4 切片 3：节点导入（粘贴 / 剪贴板 / 文件 → 预览 → 真的写进去）（Avalonia 壳）

**要证什么**：`/import/import_preview` 与 `/import/import_nodes` 两个通道在壳里真的能用，且**预览说会做什么、确认后就真的只做那些**；解析不了的东西不写盘。

### 验法

`D:/tmp/shots/p4s3-accept.sh a1 s3`（与 §80/§81 同一条通道：`dotnet publish` → tar 推 `C:\p4s3` + core + `C:\engines\{xray,sing-box}.exe` → 清 `%APPDATA%\com.xmatrix.client` 写两节点种子（`groups=0 rules=0`）→ `schtasks /it` 起 `run-p4s3.bat`）→ 驱动 `p4s3-e2e.ps1 -Phase s3` 用 UIA 真点，四轮：① 一条合法 `vless://` + 一行垃圾；② 同一段再贴一次（去重）；③ 一整份 Clash YAML（2 个 ss + 1 个 select 组 + 1 条 `DOMAIN-SUFFIX`）；④ `hello world`。每轮都读 `store.json` 的 `nodes/groups/rules` 数量作对照。

### 判据（11 行，全部实测）

| # | 判据 | 证据 |
|---|---|---|
| 1 | `dotnet build -c Release` 0 警告 0 错误 | `已成功生成。 0 个警告 0 个错误` |
| 2 | 工具栏「导入」打开对话框，八个控件都在 | `hit open dialog: invoke ok`；截图 `p4s3-a1-i1-preview.png` |
| 3 | 剪贴板粘贴真的把系统剪贴板内容填进文本框 | `hit paste: invoke ok` + 截图里 YAML 全文在框内（走 `TopLevel.Clipboard`，不是 Web API） |
| 4 | 一条合法 + 一行垃圾 → 可导入 1、跳过 1 且列出原文 | `可导入 1 个节点 / 跳过 1 行 / · 第 1 行：不支持的链接类型：这不是链接 / 组 0 个 / 规则 0 条` |
| 5 | 确认后节点真的多一个 | `i1 store: nodes=3`（原 2）；截图 `p4s3-a1-i1-imported.png` 卡片多一张 |
| 6 | 同一段再导入 → 0 个新节点、1 个已存在 | `导入了 0 个节点，跳过 1 个已存在的。`；`i2 store: nodes=3` |
| 7 | 整份 Clash → 预览节点 2、组 1、规则 1，且组名/规则行是给人读的 | `可导入 2 个节点 / 组 1 个 · S3-GROUP / 规则 1 条 · 域名后缀 example.net → S3-GROUP`（截图同上） |
| 8 | 确认后 nodes/groups/rules 同时增加 | `i3 store: nodes=5 groups=1 rules=1` |
| 9 | 解析不了 → 写「没有解析出节点」并列出跳过原文 | `没有解析出节点 / 跳过 1 行 / · 第 1 行：不支持的链接类型：hello world / 组 0 个 / 规则 0 条` |
| 10 | 解析不了时「确认导入」不可用，确认不写盘 | `i4 confirm enabled: False`；`i4 store: nodes=5 groups=1 rules=1`（与第 8 条相同，没有变化） |
| 11 | 结果句按 core 返回的四个计数拼，不自造 | `导入了 2 个节点，新增 1 个策略组、1 条规则。`（截图 `p4s3-a1-i3-preview.png` 底部） |

### 设计理由

1. **文本框是唯一入口，剪贴板/文件只是「填框」**。用户能看到将要被解析的原文，改一行再预览，比「点了按钮就直接写库」可解释得多；也让「从文件导入」失败时能看见文件里到底是什么。
2. **预览与写入用同一段文本，两次请求**。`import_preview` 是纯解析（不碰状态），`import_nodes` 才合并落盘。界面在文本一改就作废旧预览、禁用「确认导入」，避免「预览的是 A、写进去的是 B」。
3. **组和规则要在预览里出现**。一份 Clash 配置不只是节点清单，它还说节点该怎么一起用；只在导入后才发现多了策略组和规则，用户会觉得程序偷偷动了路由。
4. **`imported=0, duplicates=1` 如实显示**。重复导入一份订阅是最常见的操作，界面必须说清「这次什么都没加，因为已经在了」，而不是弹一句「导入成功」。

### 坑

1. **工具栏按钮的 `AutomationId` 是 `node-import`，不是任务书里猜的 `import-open`**：驱动第一版按 `import-open` 找，直接 `MISSING`。**教训：先读实现的 AutomationId，再写驱动。**
2. **预览框是限高 160 的内部滚动区**：规则行在 1080 高的窗口里也会被切掉半行（截图 `p4s3-a1-i3-preview.png` 底部），要滚动才看全。这不是「裁掉」，但属于「一眼看不全」，记在这里。
3. **`import_nodes` 在存档已有规则时会整段跳过规则**（core 既定行为），所以「规则 +1」只在 `rules` 为空时成立；本次种子 `rules=0`，成立。若换一个已有规则的存档，预览会说「规则 1 条」但写入后计数可能不变——这是 core 的语义，不是壳的 bug，但目前**界面没有提示这一点**，留 S13 文档面一起说清。
4. **驱动的 `PreviewLines` 靠关键词过滤整窗文本**：节点页自己的「共 N 个节点」「勾选这个节点」也会被捞进来（日志里能看到），判断时要看那几行连续的预览内容，不能只看条数。
5. **多行文本用 `Set-Clipboard` 再点「从剪贴板粘贴」**：比逐字符注入可靠得多（`TypeInto` 打 60 多个字符的 YAML 又慢又容易被截断）。

### 一句实话

验的是「预览与写入说的是同一件事、解析不了不写盘」。**没有验**：从文件选择器真的选一个文件（`StorageProvider` 走的是 Windows 文件对话框，自动化点不动，只在代码里读过路径）、六种分享链接全部（只测了 `vless://` 与 ss 的 YAML）、超大文本（几 MB 的订阅）、以及导入对话框的三语文案（这一片是纯中文，属 S13）。

## §83 P4 切片 4：节点导出与二维码（Avalonia 版）

**要证什么**：节点页能把一条链路导出成分享链接、能把链接画成二维码、能批量导出勾选的节点；core 拒绝的节点（shadowsocks + TLS/REALITY）必须原话说明白，不许自己编一个链接。

**验法**：`D:/tmp/shots/p4s4-accept.sh a5 s4`——推 219 文件的自包含发布到 `C:\p4s4`、种子 3 个节点（Vless+TCP+Reality、Vless+TCP+Reality、Shadowsocks+TCP+TLS）、`schtasks /it` 在会话 1 起「先 `x-matrix.exe --serve` 再 `XMatrix.Desktop.exe`」、驱动按 AutomationId 点按钮、回拉 `p4s4-a5-s4.txt` 与 5 张截图。

**判据（12 条）**

| # | 判据 | 实测 |
|---|---|---|
| 1 | 单卡「链接」打开分享链接卡，正文一行、以 `vless://` 开头 | `s1 link-text lines: 1 first-prefix: vless://17b94b8f` ✔ |
| 2 | 「复制链接」写进剪贴板与框里一致 | `s1 clipboard same as box: True` ✔ |
| 3 | 「二维码」画出可读矩阵（不是空框） | 截图 `p4s4-a5-s2-qr.png`：大字二维码 + 链接 + 底部「已生成二维码。」 ✔ |
| 4 | 自写编码器与参考实现位级一致（v6/中文 v18/792 字符 v23） | `t1 same=True 41/41`、`t2 same=True 89/89`、`t3 same=True 109/109` ✔ |
| 5 | core 拒绝的节点：**二维码卡内**显示 core 原话，不出现链接正文 | 截图 `p4s4-a5-s3-refusal.png`：标题「二维码」+ 红字「shadowsocks 链接不支持 TLS / REALITY」+ 无正文 + 状态栏「导出失败。」；`s3 qr-link empty: True` ✔ |
| 6 | 未勾选时「导出勾选」是禁用的 | `s0 export enabled before select: False` ✔ |
| 7 | 勾选后启用、导出得到对应行数 | `s4 export enabled: True`、`s4 exported lines: 1` ✔（只勾上 1 个，见坑 1） |
| 8 | 导出的链接可被 core 自己再解析回去 | 导入侧 §82 已用同一批链接验过 `可导入 1 个节点` ✔ |
| 9 | 失败一律落 core 原话，不自造文案 | 判据 5 的红字就是 `src-tauri/src/export.rs:223` 的原文 ✔ |
| 10 | 窗口仍在屏内、弹层不被裁 | 每张截图 `rect=5,26 1255x1080`、屏 `1266x1192` ✔ |
| 11 | `dotnet build -c Release` 0 警告 0 错误；`npm run check` 136 通过 | 见下「门槛」 ✔ |
| 12 | 收尾无残留：无 `xm*` 任务、`HKCU ProxyEnable=0x0` | 见「收尾」 ✔ |

**门槛**：`dotnet build desktop/XMatrix.Desktop/XMatrix.Desktop.csproj -c Release` → 0 警告 0 错误；`npm run check` → 136 passed（13 文件）。

**设计理由**

1. **二维码自己写，不引包**：`desktop/` 不新增 NuGet 是 P0 就定下的边界（自包含发布才好控制体积与供应链）。`Services/QrCode.cs` 只做字节模式 + ECC M + 版本 1–40 + 四条掩码罚分，正好覆盖分享链接这个长度区间；用 `segno` 当参考实现做位级回归（`--qr-dump` 只打印矩阵，不建窗口、不起 core、不写文件）。
2. **失败落在用户点的那个卡里**：第一版把「二维码生成失败」画进了分享链接卡，真机截图一眼就看出错位（用户点的是二维码，弹出来的标题是「分享链接」）。改成 `QrError` 独立一块、`ShowQrError()` 走 `QrLayer`，两张卡各自说话。
3. **每张卡一个 AutomationId**：常量 id 在 `ItemsControl` 里会被 UIA 折叠成一个（I-12），链接/二维码这两个改按节点 id 生成，驱动才能点到第 2、3 张卡。
4. **导出走 core，不自己拼**：链接格式（`vless://…?security=reality&pbk=…`）由 `src-tauri/src/export.rs` 生成，shadowsocks 表达不了 TLS/REALITY 时它直接拒绝；壳只负责显示，绝不"帮它补一个能用的链接"。

**坑**

1. **勾选框坐标偏高 45 px**：`node-select-N` 的 UIA 矩形把标题行算进去了，连点两次只勾上一个，所以判据 7 只导出 1 条。产品没错（提示如实写「已删除/导出 1 个」），是驱动精度问题，记 I-13，留切片 11 修。
2. **同名 AutomationId 会被折叠**：见 I-12，三个常量按钮只暴露 1 个元素，一开始误以为是 `ItemsControl` 没渲染，实际是 UIA 语义。
3. **框架依赖发布在云电脑起不来**：`missing_runtime=true`。必须 `-r win-x64 --self-contained true`（219 文件 / 101 MB）；这也解释了 §62 里为什么要预置内核。
4. **PowerShell 拿不到 WinExe 的 stdout**：`& $exe --qr-dump` 输出为空，`Start-Process -RedirectStandardOutput` 或 cmd 的 `> file` 才行。GUI 子系统程序的 stdout 不会接到控制台。
5. **`ItemsControl` 里的按钮 Invoke 会抛**：`GetCurrentPattern(InvokePattern)` 报「不支持的模式」/「引发类型为 System.Exception 的异常」，驱动必须退回鼠标点击（先点一次标题栏把窗口拉前台，`$script:armed` 之后只点一次）。

**一句实话**：二维码只在本机（`--qr-dump`）与截图层面验过"画出来了且矩阵正确"，**没有用手机真的扫一次**；批量导出只验了 1 条（勾选精度，I-13）；`node-edit`/`node-start` 等其余按钮的重复 id 仍是常量，自动化点不到第 2、3 张卡（I-12 后半段）。

## §84 P4 切片 5：真实延迟、带宽与内核信息（Avalonia 版）

**要证什么**：节点页能分清"这个地址通不通"（TCP）、"经内核真的快不快"（真实延迟）、"不启动内核也能单独量一个节点"（离线真实延迟）；首页能给经内核的真实延迟与带宽；设置页能说出两种内核在哪、什么版本，并能看"将要交给内核的那份配置"，而且**预览不写盘**；以上任何一步失败都必须显示 core 的原话，不许出现 `0 ms` 或空白。

**验法**：`D:/tmp/shots/p4s5-accept.sh a5 s5`——自包含发布 219 文件推到 `C:\p4s5`、种子 3 个节点（两个 Vless+Reality、一个 Shadowsocks+TLS）、`mode=rule`、`system_proxy=false`；`schtasks /it` 在会话 1 起「先 `x-matrix.exe --serve` 再 `XMatrix.Desktop.exe`」；驱动按 AutomationId 点按钮、用 `Core`/`CoreGet` 直查通道、回拉 `p4s5-a5-s5.txt` 与 8 张截图。

**判据（16 条）**

| # | 判据 | 实测 |
|---|---|---|
| 1 | `dotnet build -c Release` 0 警告 0 错误；`dotnet publish -r win-x64 --self-contained` 成功 | 0/0，219 文件 ✔ |
| 2 | 内核没跑时首页两个按钮禁用，结果行就是 core 那句话 | `h1 latency enabled: False speed enabled: False`、`h2 result text: 内核没在运行，测不到真实延迟；先启动内核` ✔ |
| 3 | 内核没跑时点节点「真实延迟」→ 显示 core 原话、徽章「测不到」 | 截图 `cloudpc-real-delay-stopped.png`：徽章「测不到」、状态栏「真实延迟失败：内核没在运行，测不到真实延迟；先启动内核」 ✔ |
| 4 | 三张卡各有三个延迟按钮，id 按节点生成且唯一 | `n1 ids tcp/real/offline: 1/1/1`（第一个节点）；另外两张卡用同一绑定生成（代码同一处），**未逐个点验** ⚠ |
| 5 | 从卡片「启动」后 core 真的在跑 | `k1 running: True pid: 8084 kind: xray node: The-One-Line-in-US` ✔ |
| 6 | 内核在跑时首页两个按钮启用 | `h3 latency enabled: True speed enabled: True` ✔ |
| 7 | 首页「测延迟」给出数字（不是 0、不是空白） | `h4 result after latency: 延迟 665 ms`（另一次 773 ms） ✔ |
| 8 | 首页「测带宽」失败时显示 core 原话，不自造数字 | `h5 result after speed: 测速地址没有返回任何内容（换个地址，或确认隧道是通的）` ✔ |
| 9 | 内核在跑、Xray 内核下点「真实延迟」→ 显示 core 对 Xray 的拒绝原话 | 截图 `cloudpc-real-delay-xray.png`：状态栏「真实延迟失败：Xray 没有 Clash API，分组延迟只能在 sing-box 内核下测」 ✔ |
| 10 | 任何一轮都不出现 `0 ms` | `n3/n4 texts saying 0 ms` 的命中元素 `Current.Name` 全为空、把页面所有 Text 元素按 `ms` 过滤为 0 条；截图里只有「测不到」 ✔ |
| 11 | 设置页列出两种内核的真实路径、是否在、版本 | 截图 `cloudpc-engine-rows.png`：`…\engines\xray.exe` 文件在 / `Xray 26.10.31 …`；`…\engines\sing-box.exe` 文件在 / `sing-box version 1.14.3` ✔ |
| 12 | 版本失败时照抄 core 原话，不写「未知」 | 实现如此（`SetEngineVersion` 失败分支写 `error.Message`），本机与云电脑没造出失败场景 ⚠ |
| 13 | 「预览配置」弹窗贴出完整文档，含 `inbounds`/`outbounds` | `g4 preview length: 1642`、`g5 outbounds: True`、`g6 inbounds: True`；截图 `cloudpc-engine-preview.png` ✔ |
| 14 | 预览不写盘 | `configs\xray.json` 仍是 1,642 字节、时间戳停在 18:39（内核启动那次），预览发生在 18:40:54 之后没有改动它 ✔ |
| 15 | 窗口仍完整在屏内 | 每张截图 `rect=5,26 1255x1080`，屏 `1266×1192` ✔ |
| 16 | 收尾无残留 | 无 `xm*` 任务、`HKCU ProxyEnable=0x0`、无 `XMatrix.Desktop`/`x-matrix` 进程 ✔ |

**设计理由**

1. **三种延迟分开叫名字，而不是一个「测速」**。TCP 探测只说明地址通不通（`test_node_latency`，不经过内核）；真实延迟要走运行中的内核（`/engine/node_delay`，受"必须当前节点或在启用策略组里"约束）；离线真实延迟是 core 自己起一个临时内核单测（`/node/node_delay_offline`，慢）。合成一个按钮就必然在某个场景里给出误导的数字——这是 Tauri 版最容易被误读的地方，Avalonia 版不重复。
2. **带宽除以 125000，写成 Mbps**。core 的 `proxy_speed` 返回字节/秒；直接贴字节数没人看得懂。失败就贴 core 原话（本次是"测速地址没有返回任何内容"），不显示 `0.0 Mbps`。
3. **内核信息只写 core 真给得出的**。`EngineBinary` 只有 `kind/name/path/present`，没有执行位字段，所以界面**不写「可执行」**，只写"文件在/不存在"，并在下方一行说明这个限制；版本来自内核自己 `version` 输出。
4. **预览用 core 的渲染函数，不自己拼**。`/engine/engine_config_preview` 调的就是 `render_config`，与真交给内核的文档同一份；弹窗标题与副标题都写明"不会写入磁盘"，实测 `configs\xray.json` 时间戳未变。

**坑**

1. **`/status` 是 GET，其它通道是 POST**：驱动第一次用 POST 打 `/status` 得到 `HTTP 404`，差点判成"内核没起来"。所有 `/<module>/<command>` 都是 POST，只有 P0 那四个（`/health` `/status` `/nodes` `/shutdown`）是 GET。
2. **壳不会感知"从通道起的内核"**：先用 API `engine_start` 起内核，首页两个按钮仍是禁用（壳的 `/status` 缓存没刷新）。改成从卡片点「启动」走 UI 路径，按钮立刻变成可用（`h3 True/True`）。这条不是缺陷，但驱动必须按用户路径点。
3. **`Shot` 落盘不带扩展名**：`$bmp.Save($path, ImageFormat.Png)` 不会补 `.png`，拉文件要按无扩展名拉（拉 `.png` 会「找不到文件」）。这是驱动坑，已记在这里，免得下次又踩。
4. **UIA 的 `AllTextMatching "0 ms"` 会命中一个没有名字的元素**：计数是 1 但 `Current.Name` 为空，把页面所有 Text 元素按 `ms` 过滤是 0 条。判据 10 因此以"截图 + 全量文本"为准，不以那个计数为准。
5. **`engine_config_preview` 的入参是 `nodeId`（camelCase）**，任务书写 `node_id` 是错的；`engine_kinds` 只返回字符串数组，没有展示名，展示名是桌面端本地映射（`xray` → `Xray`）。

**一句实话**：判据 4 只点了第一张卡的三个按钮（三张卡用同一处绑定生成，没逐个点）；判据 12（版本读取失败的文案）没有真造出失败场景；带宽只验到**失败路径**（种子节点是假地址，隧道不通），没验到成功时的 `x Mbps` 数字；真实延迟在 Xray 下必然被 core 拒绝（设计如此），sing-box 成功路径没验。

## §85 P4 切片 6：订阅编辑、到期检查与流量行（Avalonia 版）

**要证什么**：订阅能改（名字、地址、改名前缀、包含/排除、启用、间隔），**改一整条不会把别的字段抹掉**；非法正则被拒且不写盘；停用的源不再自动刷新、行上有「已停用」；「检查到期」在没到期时说没有、失败时贴 core 原话；源没报流量时不许编数字。

**验法**：`D:/tmp/shots/p4s6-accept.sh a4 s6`——自包含发布推到 `C:\p4s6`，种子 store 里预置一条订阅（`sub-p4s6` / `S6-ONE` / `http://127.0.0.1:9/sub` / 间隔 360 / 未启用过），`schtasks /it` 起 core + 壳，驱动按 AutomationId 走「列表 → 编辑 → 保存 → 再编辑 → 停用 → 检查到期」，每步回读 `store.json` 的订阅行。

**判据（8 条）**

| # | 判据 | 实测 |
|---|---|---|
| 1 | `dotnet build -c Release` 0 警告 0 错误；`dotnet publish -r win-x64 --self-contained` 成功 | 0/0，发布成功 ✔ |
| 2 | 改名 + 改间隔保存后只有这两个字段变，其余（id/url/prefix/include/exclude/enabled/node_count）一个不丢 | `r2 store: id=sub-p4s6 name=S6-RENAMED interval=60 prefix=[] include=[] exclude=[] enabled=True node_count=0 last_error=` ✔ |
| 3 | 改名前缀原样存下（含中点与空格） | `prefix=[机场A · ]` ✔ |
| 4 | 非法正则 `[` → 显示 core 原话，**不写盘** | `e3 error text: [只保留的名字正则写错了：regex parse error: [ ^ error: unclosed character class]`；`r4` 里 `include=[]`、`prefix=[机场A · ]` 仍是上一步的值 ✔ |
| 5 | 停用开关 → `enabled:false`，行上「已停用」 | `toggled sub-enabled: On -> Off`；`r5 … enabled=False`；行文本「已停用」「停用后不再自动刷新，也不进内核」；摘要「1 条订阅 · 1 条已停用」 ✔ |
| 6 | 「检查到期」：停用时「没有到期的订阅」；到期且拉取失败时贴 core 原话 | `u1 notice: 没有到期的订阅`；重新启用 + 间隔 1 分钟后再点 → `u2 notice: 「S6-RENAMED」失败：拉取订阅失败：error sending request for url (http://127.0.0.1:9/sub)` ✔ |
| 7 | 源没报流量 → 「这个源没报流量信息」，不出现 `0 GB` | 行文本 `0 个节点 · 每 1 小时 · 从未更新` + `这个源没报流量信息`，全页无 `0 GB` ✔ |
| 8 | 窗口仍完整在屏内 | 每张截图 `rect=5,26 1255x1080` ✔ |

**设计理由**

1. **整条替换但先取原对象**。`upsert_subscription` 收的是完整 `Subscription`，缺字段会被写空。所以编辑 `Clone()`（显式拷 `Id`，`CopyFrom` 不拷）→ 只覆盖用户改的六项 → `ToUpsertPayload()` 发全 14 个 snake_case 字段。`node_count`/`updated_at_ms`/`last_error`/流量三个字段因此不会被"编辑一下"抹掉。
2. **正则不做前端校验**。Rust 的 `regex` 与 .NET 语法不同，前端拦会把合法表达式误判。交给 core 的 `validate()` 拒，界面照抄它的句子并把弹窗留在原地。
3. **`refresh_due` 的失败不在返回数组里**。core 只把失败写进该行的 `last_error`（`services/subscription.rs` 的 `record_refresh_error`），所以调用后重拉列表，用调用前的快照比对 `last_error`/`updated_at` 归因，避免把旧错误算到这一次头上。
4. **流量行宁可少写**。`traffic_total` 为 null 时整行只写「这个源没报流量信息」——`expires_at_ms` 单独存在时也不显示，因为"共多少"缺了，单看一个到期日容易误读。

**坑**

1. **`sub-enabled` 是 CheckBox，`InvokePattern` 报「不支持的模式」**：用鼠标点会落到错误位置（第一次实测 `mouse at 564,974` 没生效，`enabled` 仍是 `True`）。必须用 `TogglePattern.Toggle()`（`toggled: On -> Off`）。
2. **侧栏导航的 AutomationId 是 `nav-subscriptions` 不是 `nav-subs`**：写错就一直在首页，后续全部 `MISSING`，看起来像"功能没做"。
3. **驱动日志文件名沿用上一片的 `p4s5-<phase>.txt`**：`Say` 的 `$log` 从上一版头里带过来，accept 脚本按新名字拉就「找不到文件」。派生脚本时要把文件名一起改。
4. **`record_refresh_error` 会同时把 `updated_at_ms` 往前推**（字段注释说的是"上次成功拉取"），所以失败后立刻再点「检查到期」会是「没有到期的订阅」，不是"又失败一次"。这是 core 的既有行为，壳没有掩盖：行上仍是红字 `last_error`。
5. **创建是两次写**（create 只收 name+url，再整条 upsert 补前缀/正则/间隔/启用），第二次失败时会把刚建的那行删掉并如实报错——不会留下半条记录。

**一句实话**：判据 6 的"拉取成功"没验（种子地址是 `127.0.0.1:9`，必然失败），只验了失败归因与"没有到期"；流量行只验了"没有流量信息"这一支，有 `traffic_total` 时的换算没造数据验；相对时间不会自己走秒（只在重画时算），没验跨分钟跳变。

## §86 J1：黑窗口（I-01 / I-03）与版本探测缓存

**要证什么**：桌面版拉起内核、读版本、下载后校验内核、装服务时**不再闪黑窗**；同一内核的版本号**只探测一次**，文件变了才重探；版本接口形状与 `bindings.ts` 不变。

**验法**：旧 core（`C:\p4s6\x-matrix.exe`，10,983,936 B，切片 6 那次发布）与新 core（`src-tauri/target/release`，10,987,520 B md5 `8c7eac4d3ba3039b12a5a549071bae24`）各跑一次同一套脚本：`D:/tmp/shots/j1-accept4.sh <label> <phase>`——推二进制到 `C:\j1`、写种子 store（两节点、`system_proxy=false`）、`schtasks /it` 在交互会话起 `x-matrix.exe --serve`，然后**同时**做两件事：① 一个独立的 PowerShell 监视进程每轮枚举 `ConsoleWindowClass` 且可见的顶层窗口、按 `HH:mm:ss.fff` 追加到文件；② 主脚本依次 `POST /engine/engine_version`（xray、xray、sing-box、sing-box），记录每次耗时与窗口区间。跑完按时间戳把每条窗口样本归属到它落在哪次调用里。

**判据（7 条）**

| # | 判据 | 实测 |
|---|---|---|
| 1 | `cargo test --lib` 全绿，基线 651 → 654 | `654 passed; 0 failed; 0 ignored` ✔ |
| 2 | `npm run check` 全绿，且 `check:contract` 真的跑过（不是"契约不可能漂移"的推断） | `architecture ok (70 files checked)`、`contract up to date`、`136 passed (13 files)` ✔ |
| 3 | 那条防回归测试真的会抓人 | 临时往 `engine/temp.rs` 插一行裸 `Command::new("x")`，单跑即失败：`engine/temp.rs:140 calls Command::new without sysproc::hidden within 8 lines`；删掉后复跑全绿 ✔ |
| 4 | **旧** core 每次探测版本都会带出一个可见的控制台窗口 | 4 次调用里采到 4 条"我们的 `engines\xray.exe`"标题；其中 2 条落在 `xray-1`（`23:26:25.233`、`.262`），1 条落在 `sb-1`（`23:26:26.923`），1 条落在 `sb-2`（`23:26:27.656`） ✔ |
| 5 | **新** core 同样 4 次调用，窗口监视一次都没看到我们的内核 | `consoleSamplesWithOurEngine=0 insideAVersionCall=0`（这一轮 65 个样本，上一轮 83 个） ✔ |
| 6 | 同一内核第二次调用不再 spawn，文件变了才重探 | 新 core：`xray-1 832 ms → xray-2 43 ms`、`sb-1 814 ms → sb-2 130 ms`；旧 core 没有缓存，`xray-1 1254 → xray-2 284`、`sb-1 528 → sb-2 267`（每次都要起子进程，快慢只看进程调度） ✔ |
| 7 | 测完不留垃圾：代理没被碰、端点文件被自己的 `/shutdown` 删掉、无残留进程 | `proxy ProxyEnable=0`；`shutdown http=200 {"ok":true}`；`endpoint after shutdown exists: False` ✔ |

**设计理由**

1. **一个函数收口，而不是六处补标志**。六处 `Command::new` 里有三处带 `CREATE_NO_WINDOW`、三处裸奔（`run_version`、`probe_version` 就是黑窗的来源），补第四、五、六处只会让第七处再犯。`sysproc::hidden()` 把"这个子进程不许有窗"变成唯一入口，再用 `every_spawned_program_is_hidden()` 扫源码把规矩钉住。
2. **守卫测试是白名单式的**（扫 `include_str!` 的四个文件），所以新文件写裸 `Command::new` 不会变红——这是明写的取舍：源码扫描只能管到已知文件，真正的兜底是"新代码抄旧代码时抄到 `hidden()`"。
3. **缓存键用文件身份，不用时间**。内核被替换时长度几乎必然变，mtime 通常也变；`stat` 失败就不缓存（宁可多探一次，也不编一个版本号）。锁只在查表和写回时短暂持有，spawn 不在锁里——否则两个并发请求会把连接线程串起来。
4. **失败不写缓存**。杀软正在扫新下载的二进制时 `version` 会短暂失败；把失败钉进进程生命周期，用户会一直看到一个"跑不起来"的内核，直到重启应用。

**坑**

1. **PowerShell 5.1 的 `Start-Process -ArgumentList` 会把含空格的参数拆开**：`-H "x-core-token: <token>"` 变成两个 argv，token 丢失 → 每次都是 `401 unauthorized`。改用 `Invoke-WebRequest -Headers @{}` 一次解决。
2. **`New-Object System.Net.Http.HttpRequestMessage (args)` 在 5.1 里返回 `$null`**：必须写 `-ArgumentList`，并且先 `Add-Type -AssemblyName System.Net.Http`。这次的弯路值得记，因为报错只说"不能对 Null 值表达式调用方法"。
3. **前后两次数 `conhost.exe` 的差集永远是 0**：conhost 跟着子进程一起退出，等调用返回再数就已经没了。要抓闪窗必须在**调用进行中**采样顶层窗口，而不是事后数进程。
4. **Python 写 CRLF 文件要 `newline=""`**：默认的换行翻译会把刚写的 `\r\n` 变成 `\r\r\n`，文件行数翻倍、PowerShell 报行号 1649 这种根本不存在的位置；`utf-8-sig` 在已有 BOM 的文件上再写一次会留下第二个 BOM，表现为 `?param` 无法识别。
5. **`Add-Content` 每轮约 120 ms**：说是 15 ms 轮询，实际采样间隔比一次闪窗（约 60 ms）还粗，所以"某一次没闪"不能当证据，只能看"整轮 0 次"。

**一句实话**：判据 4/5 是采样证据，不是逐帧录像——旧 core 的 4 次调用里有 1 次（`xray-2`）没采到窗口，新 core 的 0 次是 65/83 个样本下的结果，配合静态改动与守卫测试才成立。`elevate.rs` 的 `ShellExecuteExW`（提权重启自身）与 SCM 拉起服务不在 `hidden()` 覆盖内，本片没动；并发首次探测仍可能重复 spawn 一次（没有 in-flight 去重）；`mtime` 拿不到且长度恰好相同时会保留旧版本号。

---

## §87 J2：每行一个可访问 id（I-12）与勾选框矩形（I-13），I-06 撤回

**验法**（2026-11-30 03:44，cloudpc-test `100.115.220.67`，`bash /d/tmp/shots/j2-accept.sh a8 j2`）
`dotnet publish -r win-x64 --self-contained` 219 文件（`/d/tmp/j2pub`）→ 推 core（`x-matrix.exe` 10,987,520 B md5 `8c7eac4d3ba3039b12a5a549071bae24`）与 payload 到 `C:\j2` → 种子 `store-j2.json`（3 个节点、`system_proxy=false`、`mode=rule`）→ 驱动先经通道造一行订阅 / 一条规则 / 一个规则集 / 一个策略组（保证 wire 形状由 core 自己校验）→ 逐页用 UIA 的 `AutomationId` 计数、按 id 点勾选框、批量删除 → 截图。驱动 `D:/tmp/shots/gen_j2.py` → `j2-e2e.ps1`（BOM+CRLF，第一行 `SetProcessDPIAware()`）。

**判据（12 行，实测）**

| # | 判据 | 实测 |
|---|---|---|
| 1 | `dotnet build -c Release` 0 警告 0 错误 | ✅ 0/0（11.35 s） |
| 2 | 节点页每行 `node-edit-<id>` 数量等于行数 | ✅ `3 -> node-edit-vless-18ea2e7eabfffa7c-0,node-edit-vless-demo-hk-1,node-edit-vless-j2third-0` |
| 3 | 节点页每行 `node-select-<id>` 数量等于行数 | ✅ 3（同上按 id 展开） |
| 4 | 批量删除按钮与逐行删除不撞名 | ✅ 前缀计数 4 = `node-delete-selected` + 3 个 `node-delete-<id>` |
| 5 | 每行 `node-move-up-<id>` 数量等于行数 | ✅ 3 |
| 6 | 两行勾选框各点一次即选中 | ✅ `setselect … try1 -> On` ×2，`c2 checked: 2` |
| 7 | 工具栏计数跟着走 | ✅ `c3 toolbar: 删除勾选（2）` |
| 8 | 批量删除真的删两个 | ✅ `c4 notice: 已删除 2 个节点。`、截图里剩 1 张卡「共 1 个节点」 |
| 9 | 订阅行四个动作 id 带行主键 | ✅ `sub-edit-…`/`sub-toggle-…`/`sub-refresh-…`/`sub-delete-sub-18ec9b9c41a965b81` |
| 10 | 路由行五个动作 id 带行主键 | ✅ `rule-{toggle,move-up,move-down,edit,delete}-j2-rule-1` |
| 11 | 规则集/策略组/配置行 id 带主键 | ✅ `ruleset-*` ×5、`group-select-j2-group-1-<节点>` + `group-{delay,toggle,edit,delete}-j2-group-1`、`profile-*` ×4 |
| 12 | 窗口完整在屏内 | ✅ `5,139 1325x900`，屏幕 `1336x1228` |

**设计理由**

1. **id 在模型侧算，不用 XAML `StringFormat`**：Avalonia 的 UIA 不展开字符串格式化（`{Binding Id, StringFormat=node-edit-{0}}` 出来是空串），只能在模型上暴露 `$"node-edit-{Id}"` 这样的只读属性再 `{Binding …}`。`NodeItem` 的 `Id` setter 逐个 `OnPropertyChanged`，避免容器复用时把上一行的 id 留下来。
2. **`node-speed-<id>` 是改名，不是新增**：原来叫 `node-tcp-`，与「连通延迟」这个按钮的语义对不上；仓库里没有脚本引用旧名（grep 过 `scripts/`、`docs/`），改名是安全的。
3. **勾选框把尺寸钉死而不是外面套 Border**：Avalonia 11.3 的 `ControlAutomationPeer.GetBoundingRectangleCore()` 返回的是**控件自身 Bounds**，套一层普通 `Border` 得到的是 `NoneAutomationPeer`（`IsControlElement`/`IsContentElement` 都是 false），UIA 的 Control/Content 视图可能根本枚举不到。所以 `CheckBox` 上 `Width=20 Height=32 MinHeight=0 Padding=0`，把 Fluent 模板的 20×20 方框与 32 高的居中行对齐，控件 Bounds 就等于方框那一块。
4. **订阅「启用/停用」是新增控件**：修复前订阅行根本没有这个动作，任务书要求「缺哪个补哪个」，于是补了按钮 + `ToggleSubscriptionAsync`（整行 `upsert_subscription`，失败回滚并如实提示）。core 没有单独的 toggle 端点，整行 upsert 是唯一不新增契约的做法。

**坑（这一轮真踩到的）**

1. **设备重置**：`cloudpc-test` 被重置，Tailscale 地址由 `100.106.121.0` 变为 **`100.115.220.67`**（`tailscale status` 里节点名 `cloud-pc-test`，主机名仍是 `0cadhjae-vm2vX2`）；SSH 的 `authorized_keys` 仍在（key 能登），但 `DefaultShell` 变成 PowerShell，`&` 直接报 `AmpersandNotAllowed`。改回 `HKLM\SOFTWARE\OpenSSH` 的 `DefaultShell = C:\Windows\System32\cmd.exe` 之后所有 cmd 语义脚本恢复可用。
2. 重置后**没有任何内核与 .NET 运行时**（`dotnet --list-runtimes` 不存在、`C:\engines` 不存在）。内核从本机 `D:/tmp/old-xray/xray.exe`（34,555,392 B）与 `D:/tmp/old-sb/sing-box-1.14.3-windows-amd64/sing-box.exe`（81,987,584 B）重新上传到 `C:\engines`；桌面用自包含发布（219 文件），不依赖机器上的运行时。
3. **导航必须按 `AutomationId`，不能按名字**：按名字 `节点` 会匹配到页面标题那块 Text（点 `1147,796`，什么都没发生），于是第一版驱动整轮「节点页 0 行」。改成 `nav-nodes`/`nav-subscriptions`/`nav-routing`/`nav-rulesets`/`nav-groups`/`nav-profiles` 才全通。
4. **PowerShell 字符串里的 `$id:` 会被当驱动器变量**：`"setselect $id: MISSING"` 解析期就死（`无效的变量引用`），要写 `${id}`。
5. **首点唤醒**：`schtasks` 起的窗口在后台，注入的第一个鼠标事件只把窗口拉到前台。判据里两次勾选因此要「点一次、读状态、不对再点一次」循环（`SetSelect`），不能假设一次点击必中。
6. 截图与 UIA 必须 `SetProcessDPIAware()`（I-07 的教训）；本机 125% 缩放下 20×32 DIP 的勾选框在 UIA 里报 `25×40` px。

**I-06 撤回（同 I-07，是截图伪影）**
复核依据：`docs/ISSUES.md` 里 I-06 的现场「837×720」其实是**DIP**（1255×1080 px ÷ 1.5），当时的截图进程不 DPI-aware，只截到左上 558×480 DIP 的一块，于是 notice 条右段、卡片错误整句、居中确认框的右半都「跑出」了边缘。静态布局也不可能横向溢出：`MainWindow.axaml` 侧栏固定 208 DIP、内容区 `Margin="26,0,26,16"`，两个列表页的 `ListBox` 都 `HorizontalScrollBarVisibility="Disabled"`（行宽 = 视口宽），notice/摘要/空态都 `TextWrapping="Wrap"`，弹层只有 `MaxWidth` 没有 `Width`。本轮**没有为 I-06 改任何布局代码**，`MeasureDipFactor()` 留作防御。

**一句实话**
- 没验：订阅「启用/停用」这条新动作在真机上的**回滚分支**（core 拒绝时界面是否回到原状态）——本轮只验了按钮 id 与存在性；其余页面的行内动作只验了「id 存在且带主键」，没有逐个点。
- 没验：`group-select-<groupId>-<memberId>` 的双键在同一个组里成员重名时的稳定性（成员 id 是节点 id，理论上唯一）。
- 已知遗留：状态栏在删除完成后仍显示「正在删除 2 个节点…」而 notice 已经写「已删除 2 个节点。」（截图 `del/j2-a8-j2-nodes.png` 可见），登记为 **I-14**。

## §88 状态栏：删除/保存做完后必须回到真相（I-14）

**为什么有这一节**

§87 的真机截图里，批量删除已经提示「已删除 2 个节点。」，底部状态栏却还停在「正在删除 2 个节点…」。这不是观感小事：底栏是这台机器「内核在不在跑、系统代理开没开」的唯一常驻读数，被一条过时的进行时占着，读数就等于没有。登记 I-14 后按它修，顺手把同一条路径上的「保存节点」也一并覆盖（两处都走 `SyncNodeStatusAsync`）。

**验法**

1. 本机 `dotnet build desktop/XMatrix.Desktop/XMatrix.Desktop.csproj -c Release` → 0 警告 0 错误（10.57 s）。
2. `dotnet publish desktop/XMatrix.Desktop -c Release -r win-x64 --self-contained true` → 219 个文件，推到 `C:\j2`（整机交付的同一份）。
3. 种子里 3 个节点（`The-One-Line-in-US` / `香港-HK-02` / `J2-THIRD`）、`system_proxy=false`、`mode=rule`；`schtasks /it` 在交互桌面起 `x-matrix.exe --serve` + `XMatrix.Desktop.exe`。
4. 驱动 `D:/tmp/shots/j2-e2e.ps1`（`gen_j2.py` 生成，`newline="\r\n"` + BOM），phase `j2`：
   - 节点页勾选前两行（`SetSelect` 点一次读状态、不对再点）→ 工具栏「删除勾选（2）」→ 确认「删除」；
   - 等 600 ms，读**底部那一行**的文本（按 `内核：` 前缀在整棵树里取 Text——`StatusText` 上的 `AutomationProperties.AutomationId="status-line"` 在这版 Avalonia 里枚举不到，见坑 1）；
   - 再逐页 `IdsStarting` 数行内 id、截图、`/shutdown`、查 `HKCU\…\Internet Settings\ProxyEnable`。

**判据（2026-11-30 04:01，`j2-accept.sh i15 j2`）**

| # | 判据 | 实测 | 结论 |
|---|---|---|---|
| 1 | 构建 0 警告 0 错误 | `0 个警告 / 0 个错误`，10.57 s | ✅ |
| 2 | 发布自包含 219 文件 | publish 成功，`C:\j2` 收到 219 个文件 | ✅ |
| 3 | 两行勾选各一次命中 | `c1 states: node-select-…-0=On \| node-select-…-hk-1=On \| node-select-…-third-0=Off`、`c2 checked: 2` | ✅ |
| 4 | 工具栏跟随勾选数 | `删除勾选（2）` | ✅ |
| 5 | 删除结果如实 | `c4 notice: 已删除 2 个节点。` | ✅ |
| 6 | **删除后底栏回到真相** | `s5 status after delete: 内核：未运行 · 系统代理：已关闭`（不再是「正在删除 2 个节点…」） | ✅ |
| 7 | 六页行内 id 仍全带主键 | 订阅 7、路由 5、规则集 5、策略组 5、配置 4，均带 `-<id>` | ✅（§87 回归） |
| 8 | 收尾不碰系统代理 | `HKCU ProxyEnable REG_DWORD 0x0` | ✅ |

**改了什么（两行）**

- `desktop/XMatrix.Desktop/MainWindow.axaml.cs` 的 `SyncNodeStatusAsync()`：读完 `/status`、重画节点之后补一句 `ApplyStatusText()`。理由写进代码注释：调用方先把「正在保存…/正在删除…」写进 `StatusText`，若只更新 `_status` 不重画底栏，就会留下过时的进行时。
- `desktop/XMatrix.Desktop/MainWindow.axaml`：`StatusText` 加 `AutomationProperties.AutomationId="status-line"`（给自动化留入口，本版枚举不到，见坑 1）。

**设计理由**

1. **底栏只讲真相，进程内文案只讲「正在」**：一次操作结束后底栏要么回到「内核/系统代理」的读数，要么由失败文案接管；不让「正在…」活着离开操作。
2. **修在共享函数上，而不是逐个调用点**：`DeleteNodesAsync` 与 `SaveNodeAsync` 都走 `SyncNodeStatusAsync`，在那里收口比在每个 `finally` 里各写一遍更难漏。
3. **失败文案保留在底栏**：与其它动作一致（`导出失败。`/`保存失败。`），因为失败往往同时写在表单里，底栏再留一条不算冗余。

**坑**

1. **`TextBlock` 的 AutomationId 在 UIA 里枚举不到**：加了 `status-line` 后驱动 `AllId 'status-line'` 仍 `MISSING`；同样是 Text 的节点标题却能读到。改用「按文本前缀 `内核：` 在整棵树里找 Text」才拿到值。以后给纯 Text 加自动化入口要**实测能否枚举**，不能假设属性存在即可见。
2. **同名 Text 会串页**：`内核：` 这个前缀在节点页只有底栏一处；但如果以后在别处复用同一句式，按文本找就会误命中——所以这次只在「刚删完、停在节点页」这一个瞬间读，没有做成通用 helper 的默认路径。
3. **先刷新再说话这条顺序是被 §86 教过的**：`RunBusyAsync` 的「先 `RefreshAsync()` 再写错误」就是同一类修正；这次反过来是「刷新之后要把文案也刷回去」，同一份教训的两个方向。

**一句实话**

- 没验：单节点「保存」那条路径只做了代码审读（与删除共享 `SyncNodeStatusAsync`），没有单独在真机点一遍；导出/二维码成功后底栏写「已导出链接。」「已生成二维码。」属有意保留的操作结果，不在这条修复范围内。
- 没验：多语言下底栏句式（`内核：/系统代理：`）只有中文实测，英/繁走同一 `Loc.T` 键但没逐字核对。
---

## §89 J3：剪贴板走插件（I-02）、发布说明（I-09）、自启值只有主人（I-10，部分）

**为什么有这一节**：`docs/ISSUES.md` 里 I-02（导入时弹浏览器式「允许/拒绝」气泡）、I-09（GitHub 上 v0.1.0 的发布正文写着「TUN / PAC / 在线更新内核没做」，而 §64 已真机证明能用的）、I-10（core 与壳抢同一个自启值）三条必须落地。这一节只证三件：**气泡没了**、**说明书写对了**、**自启值分家以后谁也没有被对方改写**。

### 验法

| 步 | 做什么 | 期望 |
| --- | --- | --- |
| 1 | 本机门槛 | `npm run check`（typecheck + arch + contract + vitest）、`cargo test --lib`、`dotnet build` 全绿 |
| 2 | 装 WebView2 运行时（测试机 2026-11-30 被重置后**没有**它，旧 Tauri 版起不来） | `C:\Program Files (x86)\Microsoft\EdgeWebView\Application` 出现 |
| 3 | 上机跑 Tauri 版：节点页 → 导入 → 从剪贴板 | 文本框里出现剪贴板原文；桌面上**不存在**任何「允许/拒绝」窗口；截图 |
| 4 | 上机跑壳 + core：设置页把「开机自启」拨到 On 再保存 | `HKCU\…\Run\X-Matrix Desktop` = 壳路径；`X-Matrix` 不被壳改写 |
| 5 | 再拨回 Off 保存 | 壳自己的值被删；`X-Matrix` 仍不被壳改写 |

脚本：`D:/tmp/shots/t1-clip.sh`（Tauri 剪贴板）、`D:/tmp/shots/t2-autostart.sh`（自启值）、驱动 `t1-clip.ps1` / `t2-e2e.ps1`（UTF-8 **BOM** + CRLF，否则 PS 5.1 按 cp936 读中文直接 `ParserError`）。

### 判据

| # | 判据 | 结果 |
| --- | --- | --- |
| 1 | `npm run check` | ✅ 14 文件 / **139 passed**；architecture **72 文件**；contract up to date |
| 2 | `cargo test --lib` | ✅ **656 passed**（J1 的 654 + autostart 2 条） |
| 3 | `dotnet build desktop/XMatrix.Desktop -c Release` | ✅ 0 警告 0 错误（本机 SDK 在 `D:\CODE.config\dotnet`，`DOTNET_ROOT` 指定后可用） |
| 4 | 剪贴板原文进了文本框 | ✅ 141 字符的 vless 链接原样出现在 `edit value:` |
| 5 | 点「从剪贴板」**不**再弹权限气泡 | ✅ `permission-like windows: none`；当时桌面上的窗口只有 `cmd` / `ego` / `explorer` / `TextInputHost` / `x-matrix` |
| 6 | 剪贴板读取失败时显示插件原话 | ✅ 代码路径（`clipboardFailureText`）+ 单测；真机未造失败场景 |
| 7 | `capabilities` 只加最小权限 | ✅ 只有 `clipboard-manager:allow-read-text` / `allow-write-text` |
| 8 | `docs/RELEASE-NOTES.md` 存在且能力表带章节号 | ✅ 82 行，逐项标 §49–§85 |
| 9 | 壳写自己的自启值 | ✅ `reg X-Matrix Desktop = "C:\t2\app\XMatrix.Desktop.exe"` |
| 10 | 壳不动 `X-Matrix` | ❌ **没做到**：拨 On 保存后 `reg X-Matrix = "C:\t2\x-matrix.exe"`（把我预置的哨兵 `C:\t2\sentinel-other-app.exe` 覆盖成了 core 路径）；拨 Off 保存后 `reg X-Matrix = <absent>`（连别人的值一起删了） |

### 设计理由

1. **气泡的根因是 Web API，不是 Tauri**：`navigator.clipboard.readText()` 在 WebView2 里就是一条网页权限请求。改用 `@tauri-apps/plugin-clipboard-manager` 后走的是宿主进程，权限由 `capabilities` 静态声明，没有弹窗这一层。
2. **写剪贴板的 4 处一起改**：只改读的一处会留下「复制链接还走 navigator」的不一致，用户下次照样看到一个网页式的失败。
3. **发布说明必须能对回章节号**：能力表每条都标 `§49` 之类，读者可以自己翻 `docs/ACCEPTANCE.md` 核对；说明书里不允许出现「大概支持」。
4. **自启值必须一个值一个主人**：同一台机器上 Tauri 版和壳都可能装，谁写谁删必须分清；否则关掉壳的自启会把 Tauri 版的开机启动一起删掉（判据 10 就是现场证据）。

### 坑

1. 重置后的测试机**没有 WebView2 运行时**，Tauri 版双击没反应也不报错；`wv2setup.exe`（1,841,888 B）`/silent /install` 装完才有 `EdgeWebView\Application`。这不是产品缺陷，是环境缺件。
2. 驱动 `.ps1` 必须是 **UTF-8 BOM + CRLF**：无 BOM 时 PS 5.1 按 cp936 读，`"剪贴板|失败|不允许"` 里的中文会把引号吃掉，报 `字符串缺少终止符` / `哈希文本缺少结束的"}`。
3. 第一次运行只见 `x-matrix.exe` 进程、没有日志——驱动在 `Add-Type` 之前就死了，日志文件根本不会创建；**日志文件本身要放在脚本最前面创建**，否则「没有日志」会被误读成「应用没起来」。
4. `C:\t1` 在上一轮脚本里被 `if exist … rmdir` 里的 `&` 顺序连带删掉过一次；给测试目录建目录就一句 `mkdir`，不要和 `rmdir` 串在一行。
5. 托盘/UIA 读不到的控件，别拿进程名当证据：剪贴板这一步的结论来自「文本框的 `ValuePattern` 值」和「桌面窗口列表里没有权限窗口」，而不是「点了按钮返回 True」。

### 一句实话

判据 1–9 过了；**判据 10 没过**——J3 只把「壳自己的值名」分了出去（`X-Matrix Desktop`），core 在保存设置时仍会因为 `auto_start` 字段去写/删 `X-Matrix`，实测把我预置的哨兵值改写成了 core 自己的路径、关闭时又把它删掉。这条已按其真实状态记进 `docs/ISSUES.md` 的 I-10，下一片 J4 修（方向：core 只在值**真的变化**时才动注册表；壳的自启开关不再写 `auto_start` 字段）。另外：`I-09` 只做到「仓库里有一份当前准确的说明」，GitHub 上 v0.1.0 那段历史正文只能等下次发版时替换；壳的 C# 改动本机用 `D:\CODE.config\dotnet` 编译过（0 警告），但真机只验了自启值这一条链路。

## §90 J4：自启注册表值分家（I-10 第二半，2026-11-30）

### 为什么要这一节

I-10 记的是「壳不自己拉起 core」与「core 和壳双写同一个 `X-Matrix` 值」。第一半在 §77 做完，第二半一直挂着：Tauri 版把开机自启写在 `HKCU\…\Run\X-Matrix`，新的 Avalonia 壳也有一个「开机自启」开关，两者写同一个名字，谁后保存谁覆盖——在一台机器上装两个版本时，A 版用户关掉自启会把 B 版的自启一起删掉，而且两边界面都还显示「开着」。

J3 把壳的值名改成 `X-Matrix Desktop`（§89 中标为「部分修」），J4 补的是 core 侧：**保存设置时只有 `auto_start` 真的变了才动注册表，而且只删自己名下的值。**

### 验法（cloudpc-test，`D:/tmp/shots/t2-autostart.sh`）

1. 预置哨兵：`reg add "HKCU\…\Run" /v X-Matrix /t REG_SZ /d C:\t2\sentinel-other-app.exe /f`（模拟「另一版/别的程序占着这个名字」），并独立 `reg query` 确认写进去了——第一版脚本把 seed 和启动塞在一条 `&` 链里，`tail -1` 只看到 `seeded`，查不出 `reg add` 到底是成是败，白跑了两轮。
2. 种子 `store.json`（`auto_start=false`）→ `schtasks /it` 起 `x-matrix.exe --serve` 与 `XMatrix.Desktop.exe`。
3. 驱动（`gen_t2.py` → `t2-e2e.ps1`）读一次哨兵，拨「开机自启」开关到 On 并点「保存」，再读一次；拨回 Off 保存，再读一次。
4. 收尾 `taskkill` + 删任务 + 删两个值。

### 判据（`del/t2-c3.txt`）

| # | 判据 | 实测 |
| --- | --- | --- |
| 1 | 驱动启动时哨兵在（模拟别人占名） | `reg X-Matrix = C:\t2\sentinel-other-app.exe` ✅ |
| 2 | 拨 On + 保存后壳自己的值被写 | `reg X-Matrix Desktop = "C:\t2\app\XMatrix.Desktop.exe"` ✅ |
| 3 | 同一时刻哨兵**原样** | `reg X-Matrix = C:\t2\sentinel-other-app.exe` ✅ |
| 4 | 保存回复说清两边各是谁 | 「壳自启（X-Matrix Desktop）：已写 …，core 的 auto_start=False（Tauri 版自启 X-Matrix 值，壳不改）」✅ |
| 5 | 拨 Off + 保存后壳自己的值被删 | `reg X-Matrix Desktop = <absent>` ✅ |
| 6 | 哨兵仍然原样 | `reg X-Matrix = C:\t2\sentinel-other-app.exe` ✅ |
| 7 | `store.json` 的 `auto_start` 不再被壳改写 | 三次读取都是 `auto_start = False` ✅ |
| 8 | `cargo test --lib` | **662 passed**（J4 的 `autostart_change` 4 条 + 本轮 `points_at` 2 条）✅ |
| 9 | `npm run check` | 139 passed / 13 文件、arch 72 文件、contract up to date ✅ |
| 10 | `dotnet build -c Release` | 0 警告 0 错误 ✅ |

### 两个真缺陷（都在这一节修掉）

1. **core 保存时无条件应用自启。** 旧代码在 `save_settings` 里直接 `WindowsAutoStart.set(settings.auto_start)`，而壳的保存 payload 是「整份回写」——`auto_start` 即使是原值也会被重新应用一次，值为 `false` 时就是一次 `delete`。c1/c2 两轮看到的「保存后哨兵消失」就是这么来的：壳只是保存了端口，core 顺手删了别人的开机自启。
   修法：`src-tauri/src/autostart.rs` 新增 `autostart_change(previous, next) -> Option<bool>`（相等返回 `None`），`services/settings.rs:146` 只在 `Some(next)` 时动注册表。
2. **「删」不认主人。** 即使真该关自启，也不能删掉一个指向别人的值。修法：`autostart.rs` 新增 `points_at(command, exe)`，比较文件名（`x-matrix.exe`）而不是整条路径——旧安装被移动过也算「自己的」，一条指向不存在目录的值留在 Run 里比没有更糟。`apply` 的关闭分支改成「读当前值，只有认得出是自己才删」，其余原样留着。

第一版 core（`C:\t2\x-matrix.exe` 还是 J3 那版）没有这两处修改，所以 c1/c2 两轮都失败；换成 J4 + `points_at` 的新 core（10,989,056 B，md5 `128c1c567e27cd196023a0185dcffc22`）之后一次全绿。**教训：真机跑的是哪个二进制，要跟改的代码对得上，别拿旧 core 验新逻辑。**

### 设计理由

- **名字是所有权，不是常量。** 两个版本共存期间，`X-Matrix` 与 `X-Matrix Desktop` 各归各的；这不是 UI 文案问题，是「关掉 A 会不会关掉 B」的问题。
- **整份回写的保存必须区分「没改」和「改成 false」。** 只比较布尔就会把「我没提这个字段」当成「我要关掉它」；`autostart_change` 只有值真变了才返回动作。
- **删除要认主人。** 同样的原则在 §80 的系统代理还原里已经用过（只清指向自己端口的残留）：注册表项被别的程序占着时，宁可不删也不误删。
- 壳的开关不再回传 `auto_start`（`TryBuildPayload` 删掉该键、`FillFrom` 不回填），payload 保留 core 自己的值，所以壳的保存永远不会把 Tauri 版的自启改掉。

### 坑

1. 驱动/脚本里 `reg add` 与启动塞在同一条 `&` 链、再 `tail -1`，等于没有校验；**每个有副作用的命令都要单独读回一次**。
2. `findstr` 找 `=== DONE` 会命中**上一轮**残留的日志，runner 提前拉日志并杀进程 → 每轮开头必须 `del` 那个日志文件（c1 起固定这么做）。
3. `reg delete` 一个不存在的值会打「系统找不到指定的注册表项或值。」，退出码非 0 —— 清理脚本里这是正常态，不要当失败。
4. 真机上 `C:\t2\app\XMatrix.Desktop.exe` 是自包含发布，换壳的二进制要整目录重推；只换 `x-matrix.exe` 不影响壳（本轮就是只换了 core）。
5. 托盘/壳里保存成功后那句提示很长（一行里同时说端口、core 回读、壳自启），驱动断言时用 `Select-String` 取关键片段，别整行比对。

### 一句实话

- 判据 7 只证明「壳的保存不改 `auto_start`」，没有验「在 Tauri 版界面里把自启打开/关掉」那条路（那需要装 MSI 版并点它的设置页）。
- 判据 8–10 是本机门槛，真机只验了上面 1–7 条。
- 这一节没有覆盖「用 `runas` 提权后再改自启」的情形：值在 HKCU，提权后仍是同一个用户，理论上一致，未实测。

## §91 撤回 I-04：Avalonia 的按钮其实响应 Invoke（2026-11-30）

### 为什么要这一节

`docs/ISSUES.md` 的 I-04 一直写着「Avalonia 壳里的按钮不响应 UI Automation 的 Invoke」，并把它当成需要自定义 AutomationPeer 才能修的缺陷。这个结论建立在「点不动「启动内核」」的观察上，但从来没有把**异常原文**和**按钮是否可用**对上。这一节用一次最小探针把两件事分开：enabled 的按钮 Invoke 到底会不会真的点下去；抛异常的是不是因为按钮当时是 disabled。

### 验法（cloudpc-test，`D:/tmp/shots/probe5.ps1`）

1. `schtasks /it` 起 `x-matrix.exe --serve` 与 `XMatrix.Desktop.exe`（自包含发布，`C:\t2\app`）。
2. 用 UIA 读首页文本 → 按 `AutomationId = nav-routing` 取按钮 → 调 `InvokePattern.Invoke()` → 等 900 ms 再读文本。
3. 再 `nav-nodes` 走到节点页，枚举所有 `ControlType.Button` 里 `IsEnabled = false` 的，挑第一个调 `Invoke`，记录异常。

### 判据（`del/probe5.txt`）

| # | 判据 | 实测 |
| --- | --- | --- |
| 1 | 首页文本可读 | `… 首页 / 运行状态总览 / core 运行中 …` ✅ |
| 2 | `nav-routing` 是 enabled | `nav-routing enabled=True` ✅ |
| 3 | enabled 按钮 `Invoke` 不抛 | `invoke ok` ✅ |
| 4 | **界面真的切过去了** | 之后文本变成 `… 路由 / 分流规则 / 0 条规则 / 还没有分流规则 …` ✅ |
| 5 | `nav-nodes` 同样成功 | `nav-nodes invoke ok` ✅ |
| 6 | disabled 按钮有几个 | `disabled buttons: 3` ✅ |
| 7 | 对 disabled 调 `Invoke` 的异常 | `disabled invoke EX Exception: 引发类型为“System.Exception”的异常。` ✅（与 I-04 记录的原文一致） |

### 结论

- **Avalonia 的 Button peer 实现了 `IInvokeProvider`，enabled 时 `Invoke()` 真的会点击**（判据 3–5 是页面切换的硬证据，不是「没抛异常」这种弱证据）。
- I-04 记录的「Invoke 抛异常」发生在**按钮 disabled**的时候：Avalonia 对不可用控件的 Invoke 抛 `System.Exception`，属于合理行为，不是产品缺陷。
- 之前的驱动之所以点不动，是因为它在页面刚切过去、按钮还在 `IsEnabled=false`（或首点只把窗口拉到前台）时就调 Invoke，然后把异常当成「Avalonia 不支持 Invoke」。
- 于是 I-04 **撤回**；驱动侧的规则改成：**调用前先读 `IsEnabled`，false 就等或改鼠标点**（`AllId`/`Hit` 已在用这套兜底）。

### 设计理由

- 读屏与自动化能被支持是产品能力，不该用「反正鼠标能点」糊过去；但也不能把驱动自己的时序错误记成产品缺陷——两者都会让后面的人走错路。
- 判据写成「页面文本变了」而不是「没抛异常」：不抛异常但什么都没做（`LegacyIAccessible.DoDefaultAction()` 就是这种）才是真问题，这节必须能分辨。

### 一句实话

- 只验了 `nav-routing` / `nav-nodes` 两个导航按钮与一个 disabled 按钮；页面里的行内按钮（`node-start-<id>` 等）没逐个调 Invoke——但它们与导航按钮是同一个 `Button` 类、同一个 peer，风险低。
- 读屏软件的实际朗读与焦点顺序没有验（需要 NVDA/Narrator，本机与云电脑都没有装）。
- I-05（小屏右沿）在同一台机器上已由 `MeasureDipFactor()` + `SettlePlacement()` 三轮校正消掉：§87 实测窗口 `5,139 1325×900`、屏 `1336×1228`，右沿 1330 < 1336。

## §92 P4 切片 7：把「只在 Tauri 的 run() 里活着」的六件事搬进 core（2026-11-30）

### 为什么要这一节

Avalonia 壳只跟 `x-matrix.exe --serve` 说话，而「启动自动连接、内核崩了要更新状态、订阅到期自动刷新、启动测速、退出/崩溃后回收系统代理」这些行为此前全部写在 Tauri 的 `run()` 里——`core::serve()` 里**零 `thread::spawn`**。所以换壳之后：种子写着 `auto_connect: true`，打开应用内核也不起；手动 kill 掉内核，界面还挂着「正在运行」；订阅永远等不到自动刷新；上一次硬退出留下的代理快照没人交还。

这一片把这六件事搬进 core 的 `--serve` 路径，并保证与 Tauri 版**不会双跑**。

### 改了什么

- 新 `src-tauri/src/core/background.rs`（435 行）：
  - 启动即 `ProxyGuard::recover([mixed, http, socks])`（同步执行，`let read = …` 规避 `E0716`）；
  - `auto_connect`：1200 ms 分片睡眠后 `prepare_start` → `start_engine` → `remember_session`，三道 skip 只记日志；
  - 启动测速（`test_on_start`，一次性）；
  - 内核退出监测：每 1000 ms `status()` + `take_unexpected_exit()`，退出后 `release_if_active`，只写 stderr；
  - 订阅到期扫描：每 60 s 取 `due_subscription_ids` 逐个 `refresh_one_blocking`，失败 `record_refresh_error`；同一 tick 顺带刷新到期规则集（与 Tauri 一致）；
  - 纯函数 `plan_auto_connect` / `plan_test_on_start`（可单测）。
- `src-tauri/src/core/mod.rs`：`pub mod background;`；`serve()` 改成 `start → server::serve → request_shutdown() → background.join()`；**顺手修掉一个生命周期 bug**：bind/accept 失败路径原本没有人置 shutdown，`join()` 会永久阻塞，现在失败分支无条件 `request_shutdown()`。
- 不双跑的论证写进模块头注释：`main.rs` 在 `run()` 之前按 `--serve` 分流，一个进程只可能是 Tauri 或 core 之一；后台只由 `core::serve` 启动。

### 验法（cloudpc-test，`D:/tmp/shots/s7-accept.sh a3`）

1. 全新 `%APPDATA%\com.xmatrix.client`，种子里 `auto_connect=true`、`last_engine=xray`、`system_proxy=false`，并把两个内核放回 `engines\`。
2. `schtasks /it` 起 `x-matrix.exe --serve`，**不点任何按钮**，驱动只轮询 `/status`。
3. 内核起来后 `Stop-Process` 杀掉 `xray.exe`，继续轮询 `/status`。
4. `POST /shutdown`，再看端点文件与残留进程。

### 判据（`del/s7-a3.txt`）

| # | 判据 | 实测 |
| --- | --- | --- |
| 1 | 种子 `auto_connect=true` 时**没人点按钮**内核也会起 | 驱动第一次读 `/status` 就已经 `running:true`、`pid:8824`、`node_id: vless-18ea2e7eabfffa7c-0` ✅ |
| 2 | 起的是种子里的那个节点与内核 | `kind: xray`、`node_name: The-One-Line-in-US` ✅ |
| 3 | 杀掉内核 5 秒内 `/status` 变未运行 | `c4 exit noticed: true`（同一秒），`running:false`、`pid:0` ✅ |
| 4 | 退出码被记下来，不是空的 | `last_exit_code: -1`（被 `Stop-Process` 强杀）✅ |
| 5 | 全程没碰系统代理（种子 `system_proxy=false`） | `proxy ProxyEnable=0`、`/status.proxy.enabled=false` ✅ |
| 6 | `/shutdown` 干净退出 | `{"ok":true}`、`endpoint after: False`、`cores left: 0` ✅ |
| 7 | `cargo test --lib` | **669 passed**（基线 662，+7 条纯函数测试）✅ |
| 8 | `cargo build --release` | `x-matrix.exe` 10,999,808 B，md5 `f16a4a21dcd6643b814d7e391fd95a47` ✅ |
| 9 | `npm run check` | 139 vitest / 14 文件、arch 72 文件、contract up to date ✅ |

### 设计理由

- **后台只能在 core 里活。** 壳可以被关掉（最小化到托盘、`/shutdown` 语义），而「内核崩了要更新状态」「订阅到期要刷新」需要有人醒着；`--serve` 的 core 就是那个常驻进程。
- **分流点唯一。** `main.rs` 在进 GUI 之前判 `--serve`，所以「Tauri 版内联跑一遍 + core 后台再跑一遍」这种双跑在结构上不可能——比加运行期开关更可靠。
- **失败只记日志、不 panic。** 后台线程 panic 是静默的，用户会得到一个看起来活着但什么都不做的 core；所有动作 `.ok()` 后写 stderr，launcher 会把它折进 `logs/core.out.log`。
- **分片睡眠。** 60 s 的扫描用 500 ms 片睡观察 shutdown，`/shutdown` 不必等一整轮；一次性任务（自动连接、启动测速）detached，启动前查 shutdown，随进程退出。

### 坑

1. **`/status` 是 GET，其余通道是 POST。** 驱动第一版用 POST 打 `/status`，拿到 `{"error":{"code":"not_found","message":"未知路由：POST /status"}}`，于是「自动连接成功」被读成「超时」——真机上内核其实早起来了（`c3 kernels: xray#7748`）。通道方法不能靠猜，看 `core/endpoints.rs` 的 `Route` 表。
2. **`if exist X del X & mkdir Y` 里的 `mkdir` 属于 if 体。** 目录不存在时 `mkdir` 永远不执行，之后 `scp` 静默失败、驱动文件不存在、日志没有——整整一轮白跑（§66 记过一次，这次又踩到）。建目录必须单独一条命令。
3. driver 日志用 `-Encoding UTF8` 写、`type` 读出来是 cp936 乱码；结论看 ASCII 数字字段（`running=true`、`last_exit_code: -1`），别拿中文 notice 当判据。
4. `Stop-Process -Force` 的退出码是 `-1`，不是 SCM 那种 1060；判据只要求「有退出码」，不猜具体值。

### 一句实话

- 判据 1–6 是这一轮真机实测；判据 3 的「5 秒内」实测是同一秒发现（轮询窗口 500 ms）。
- **没验**：订阅到期自动刷新的真实到期场景（种子无到期订阅，60 s 扫描空转）、`test_on_start` 的启动测速（会真的打测速地址，留 S8 一起验）、`auto_connect` 失败路径（内核缺失/端口被占时只记日志，没有可观测的对外信号）。
- 两个一次性任务线程是 detached（为了 3 秒内能 `/shutdown`），极端情况下「刚 `auto_connect` 起来就被 `/shutdown`」会留下一个孤儿内核——这是设计取舍，记在这里而不是假装没有。

### §93 壳自己的全局热键（P4 切片 8 / 2026-11-30）

**为什么有这一节。** Tauri 版的四个热键注册在 `src-tauri/src/lib.rs` 里，随主窗口进程活着。重写成 Avalonia 壳之后，core 变成无窗口的 `--serve` 进程，热键必须由壳自己注册、自己接收、自己转成四个动作。这一节要证的是：四个 `Ctrl+Alt+F9…F12` 真的注册上了、`WM_HOTKEY` 真的进了壳的消息循环、四个动作真的各干各的事、坏掉一个组合键不会连累另外三个。

**验法。** 云电脑 `cloud-pc-test`（`100.115.220.67`），`./s8-accept.sh s8d --publish`：自包含发布 219 文件 → 推 core（`10,999,808 B`）与种子（`auto_connect=false`、`system_proxy=false`、`mode=rule`、四条热键 `Ctrl+Alt+F9…F12`）→ 清空 `%APPDATA%\com.xmatrix.client` 后铺 `engines\` 与种子 → `schtasks /it` 在交互会话里起 `x-matrix.exe --serve` 和壳 → 驱动用 `PostMessage(hwnd, 0x0312, id, 0)` 依次触发 id 1..4（真键盘走不到别的进程的 `RegisterHotKey`，这一点与 §60 同）→ 每一步读 `/status`、数 `xray.exe`、读 `HKCU\…\Internet Settings\ProxyEnable`、读壳自己写的 `app\shell.log` → 收尾用 core 的 `/shutdown` 让产品自己还原代理。另跑 `./s8-badhot.sh`：把 `hotkey_mode` 改成 `Nope`，只起壳 10 秒，看注册日志。

**判据（12 行，全部实测）**

| # | 要证的事 | 实测证据 | 结论 |
|---|---|---|---|
| 1 | 壳编译干净 | `dotnet build -c Release` 0 警告 0 错误 | ✅ |
| 2 | 四条热键都注册上 | `shell.log` 四行「已注册 启动/停止内核 → Ctrl+Alt+F9（id=1）」…「测速全部节点 → Ctrl+Alt+F12（id=4）」 | ✅ |
| 3 | 消息钩子挂在主窗口 | `热键：消息钩子已挂到主窗口 hwnd=0x4F0364`，与驱动 `EnumWindows` 得到的句柄一致 | ✅ |
| 4 | 热键 1 启动内核 | `k1 after hotkey 1: running=True pid=3016 kind=xray kernels=1` | ✅ |
| 5 | 热键 1 再按停止 | `k2 after hotkey 1 again: running=False kernels=0` | ✅ |
| 6 | 热键 2 收起窗口 | `w1 after hotkey 2: visible=False` | ✅ |
| 7 | 热键 2 再按恢复并前置 | `w2 … visible=True foreground=7865332 hwnd=7865332`（前台句柄就是主窗口） | ✅ |
| 8 | 热键 3 切模式并重启内核 | `m1 running=True pid=6344 mode=rule` → `m2 store mode=global status mode=global running=True pid=4600 pid changed=True`；`shell.log`「已切到代理模式 全局，内核已按新配置重启（Xray · pid 4600）」 | ✅ |
| 9 | 热键 4 测全部节点 | `t1 probed=1`，`/node/node_probes` 里 `vless-…-0 delay_ms=30`、`vless-demo-hk-1 delay_ms=null`（不可达就写 null，不编数字） | ✅ |
| 10 | 坏组合键只坏自己 | `hotkey_mode=Nope` 时：`热键：切换代理模式「Nope」解析失败：看不懂「Nope」这个按键；可以是 A–Z、0–9、F1–F24，或 Space/Enter/Tab/Esc/方向键`，同时 1/2/4 三条「已注册」照旧 | ✅ |
| 11 | 退出走 core 的 `/shutdown` | `x2 shutdown: {"ok":true}`、`x3 endpoint exists: False`、`x4 cores left: 0` | ✅ |
| 12 | 全程不碰系统代理 | 每轮 `ProxyEnable REG_DWORD 0x0`（种子 `system_proxy=false`） | ✅ |

**当场发现并修掉的两个缺陷。**

1. **热键从缓存的 `/status` 做决定。** 第一次真机里，驱动用 `/engine/engine_start` 把内核拉起来后立刻按热键 3，壳的 `_status` 还是 0.4 秒前的「未运行」，于是走了「只落盘，下次启动生效」的分支：`store.json` 的 `mode` 已经变 `global`，但内核还在用 `rule` 跑、PID 没变。这不是热键独有的问题——托盘菜单、另一个页面的按钮、core 的自动重启都会让这份缓存过时。修法：`MainWindow.axaml.cs` 新增 `RefreshStatusOnlyAsync()`（只取 `/status` 并写回 `_status`，失败保留旧值而不是清成「未运行」），`ToggleEngineHotkeyAsync()` 与 `CycleModeHotkeyAsync()` 在做判断前都先调它。修后同一轮：`m1 pid=6344 mode=rule` → `m2 pid=4600 mode=global`。
2. **热键动作成功时没有日志。** 第一次验收时 `shell.log` 里只有「触发」「切换代理模式 rule → global」，然后什么都没有——成功路径只写状态栏、不写日志，从外面看像卡住。修法：成功分支补一行 `Log($"热键：{message}（core 现在 mode=…, pid=…）")`。日志是外部唯一的证据来源，静默成功等于不可验。

**设计理由。**

- **注册在壳、执行也走 HTTP。** 热键必须挂在有窗口句柄的进程上（`RegisterHotKey` 要 hwnd），而业务都在 core 里；两者只通过既有的 `/engine/*`、`/settings/*`、`/node/*` 通道说话，不新增 IPC 面。
- **失败要按 core 的原话显示。** 组合键解析在 shell 与 core 里有同一份语法与同一批文案（`Services/Hotkeys.cs` 与 `src-tauri/src/hotkeys.rs` 对齐），注册失败用 `GetLastWin32Error` 判定 1409（已被别的程序占用）并把系统错误翻成「这个组合键已经被别的程序占用」；不把「注册失败」写成「已启用」。
- **全量注销再注册。** 改一条热键就整组重来，避免「旧的还挂着、新的没注册上」这种半状态；注册前先看签名（`RegisterHotkeysFromDocument(force)`），普通刷新不会反复 churn 系统注册表。
- **非法组合键不阻断其它三条。** 一条解析失败时那条显示原话、其余三条照常注册。用户改错一个字不该把已经好用的三个快捷键一起废掉。

**坑。**

1. **隐藏窗口的 `MainWindowHandle` 是 0。** 驱动一开始用 `Get-Process … MainWindowHandle` 拿句柄，热键 2 收起窗口后再去拿就得到 0，后续两次「热键没反应」全是驱动的错。改成 `EnumWindows` + `GetWindowThreadProcessId` 按 PID 找顶层窗口，并把句柄在开头缓存一次。
2. **测速结果不在 `/nodes` 里。** `/nodes` 只回 `id/name/protocol/host/port` 五个字段（有测试钉着），延迟在 `/node/node_probes` 的 `delay_ms` 上。驱动第一版拿 `/nodes` 找 `latency_ms`，永远 0 条。
3. **驱动阶段名要和日志文件名一致。** `run-s8.bat` 里原本写死 `-Phase s8`，而 runner 按 `<label>` 找 `C:\t4\s8-<label>.txt`，第一次跑完拉不到日志，只能上机器 `dir` 才看见 `s8-s8.txt`。改成 heredoc 里插 `$LABEL`。
4. **`timeout /t` 之后要留够壳的启动时间。** 壳先连 core、再挂热键钩子、再注册四条，实测要 2–3 秒；驱动 `ShellWindow` 最多等 18 秒，够了，但 `bat` 里 core 与壳之间只隔 3 秒时偶发「端点还没写出来」，加到 6 秒之后稳定。
5. **托盘/隐藏态下的自动化只能靠消息。** 窗口收起来后 UIA 读不到任何东西，驱动只能 `PostMessage`；这也是为什么这一节用 `WM_HOTKEY` 而不去模拟真键盘——真键盘在 RDP 断开的会话里根本送不到目标进程（§60 的结论）。

**一句实话。** 这一节证的是「消息进来了、四个动作按设计执行了」，不是「真手指按下去有反应」：`PostMessage(0x0312, id)` 绕过键盘驱动与 `RegisterHotKey` 的匹配逻辑，只证明壳的消息循环、id 映射与动作实现是对的。真键盘还需要一台能被人按的机器（用户自测项）。另外未验：两条热键改成同一个组合键时 core 的 `validate()` 拒绝后壳的显示、注册被 1409 占用时的页面提示（代码路径已写，没有可复现的占用者）、高 DPI 下热键在窗口隐藏时的行为。

## §94 P4 切片 9：内核更新与服务模式（2026-11-30）

### 为什么有这一节

`docs/REWRITE-P4S9-TASK.md` 把两条一直被壳绕开的通道接上：`/kernel/kernel_check`、`/kernel/kernel_install`，以及 `/service/service_state|install|uninstall`。这两件事在 Tauri 版是设置页的两个按钮，在 Avalonia 版直到这一片才有。判据 7 条，真机 6 条过、1 条只过了一半（见「一句实话」）。

### 验法

1. `dotnet build desktop/XMatrix.Desktop -c Release` 与 `dotnet publish -r win-x64 --self-contained`。
2. `dotnet run --project desktop/XMatrix.Desktop.Tests/XMatrix.Desktop.Tests.csproj -c Release`（xunit.v3 走 MTP）。
3. `D:/tmp/shots/s9-accept.sh s9a --publish`：推 core 到 `C:\t5`、写种子（`xray_binary = C:\t5\custom-xray.exe`）、`schtasks /it` 起 `x-matrix.exe --serve` + 壳 + 驱动 `s9-e2e.ps1`；驱动点「检查更新」「更新」「安装服务」「卸载服务」，沿途读 `kernel-xray-current/upstream`、`kernel-update-notice`、`service-detail`、`sc query XMatrixKernel`、`store.json` 的 mtime 与 `engines/xray.exe` 的字节数/mtime，最后 `/shutdown`。

### 判据表

| # | 判据 | 实测 | 结论 |
|---|---|---|---|
| 1 | `dotnet build` 0 警告 0 错误 | `0 个警告 / 0 个错误`（7.52 s） | ✅ |
| 2 | publish 成功 | 219 文件；`XMatrix.Desktop.exe` 162,816 B | ✅ |
| 3 | 桌面单测全绿 | `Total: 47, Errors: 0, Failed: 0` | ✅（新增 18 项：`KernelFormatTests`） |
| 4 | 两张新卡片可见 | 截图 `del/s9-s9a-s0-settings.png`；检查/更新按钮矩形 `1048,3091 86x35` / `1144,3091 130x35` 均在窗口内 | ✅ |
| 5 | 检查更新读到真实上游 | `上游：v26.11.9（16,697,596 字节）`、notice「已查到上游 v26.11.9（16,697,596 字节）」；同日 core 直查 `{"tag":"v26.11.9","bytes":16697596.0,"url":"https://github.com/XTLS/Xray-core/releases/download/v26.11.9/Xray-windows-64.zip"}` | ✅ |
| 6 | 自定义路径时拒绝且不下载 | notice 原文「xray 用的是自定义内核路径（C:\\t5\\custom-xray.exe）；这个按钮只更新内核目录里的官方文件，先用「恢复默认」再更新」；`engines\xray.exe` 前后都是 `34555392@03:21:06` | ✅ |
| 7 | 服务安装后状态与 SCM 一致 | `service_state` → `{"installed":true,"running":true,"detail":"已安装，正在运行，PID 4292","engines_dir":"…\\com.xmatrix.client\\engines"}`；`sc query XMatrixKernel` → `STATE: 4 RUNNING`、`WIN32_EXIT_CODE 0` | ✅ |
| 8 | 卸载后 SCM 里没有 | `service_state` → `{"installed":false,"detail":"没有安装"}`；`sc query` → `OpenService 失败 1060`（指定的服务未安装） | ✅ |
| 9 | 两条只读路径不写 store | `store.json` mtime 前后都是 `07:25:12.390` | ✅ |
| 10 | 窗口完整在屏、按钮点得到 | `w1 rect: 5,139 1325x900`、`screen 1336x1228`；四次点击都生效 | ✅ |
| 11 | 本机单测里的纯函数（版本比较/字节格式） | `KernelFormatTests` 18 项，含 `(go1.24)` 干扰串 | ✅ |
| 12 | 真下载 17 MB 内核 | 未跑（云电脑到 GitHub 约 5.5 KB/s，50 分钟） | ⏸ |
| 13 | 非管理员点安装被拒 | 未跑（云电脑 `EnableLUA=0`，构造不出非管理员） | ⏸ |

### 当场看到的两处现象（不是缺陷，但要知道）

1. xray 行启动时显示「本机：未检查」——因为种子把 `xray_binary` 指向了一个不存在的自定义文件，core 无从探测；sing-box 行同时显示 `本机：sing-box version 1.14.3`。这恰好说明「本机版本」不是硬编码的。
2. 卸载成功后 `service-notice` 被清空并 `IsVisible=false`（`SettingsView.axaml.cs:1546`），所以驱动按 AutomationId 读不到它；状态由 `service-detail` 的「没有安装」承担。想让它同时显示一句「已卸载服务」，得改壳的收尾逻辑——那是审美问题，不是正确性问题。

### 设计理由

1. **拒绝发生在联网之前**。`src-tauri/src/services/kernel.rs:303-309` 先比对 `settings.xray_binary`，非空就直接 `InvalidInput`，一个字都不下载——判据 6 的「文件没变」是这套顺序的直接结果。
2. **`verified=false` 不许美化**。core 只在真拿到上游 `.dgst` 并比对成功时置 `true`；壳把它显示成「上游未提供校验值，未核对」，而不是「已校验」。
3. **服务状态只认 SCM**。装/卸之后壳都用 core 返回的 `ServiceState` 重画，不自行推断；`detail` 与 `engines_dir` 都是 core 读 `HKLM` 与服务管理器得来的。
4. **两张卡都用固定两行而不是 `ItemsControl`**。`ItemsControl` 会把同名 `AutomationId` 折叠成一个（I-12 的教训），硬编码 xray/sing-box 两行才能保证驱动与读屏都能逐个点到。

### 坑

1. `sc query` 的中文输出在 ssh 会话里是乱码，只有 `1060` 与 `STATE : 4` 这类 ASCII 可靠。
2. 驱动读 `service-notice` 得 `<MISSING>` 不是因为元素不存在，而是 `IsVisible=false` 的元素不进 UIA 树。
3. `schtasks /create` 的 action 里带 `%PHASE%` 这类变量没有意义（cmd 不会替换），必须在 scp 前写成字面值；这次是 `-Phase s9a`。
4. `dotnet publish` 输出目录若是上一次留下的，会混进旧的 `XMatrix.Desktop.exe`；`s9-accept.sh --publish` 先 `rm -rf /d/tmp/p2dpub`。
5. 云电脑重置后没有 .NET 运行时，所以只能 `--self-contained` 发布；框架依赖版双击无反应（已在 §89 记过）。

### 一句实话

内核更新这条链**没有在真机上下载过 17 MB 的真实包**（云电脑到 GitHub 大约 5.5 KB/s，跑完要 50 分钟），所以「下载 → 校验 → 替换 → 旧文件留成 `.old` → 重启内核」这一段只有 §53 在 Tauri 版用镜像源验过，Avalonia 壳这一侧验到的是「查到上游 / 自定义路径被拒 / 文件未被改动」。非管理员被拒也验不了（云电脑 `EnableLUA=0`，任何进程都是管理员）。服务安装与卸载是本轮真跑过的，SCM 状态、`engines_dir`、卸载后 1060 都对得上。

## §95 默认端口改到 2077 / 7777 / 9090（2026-11-30）

用户要求把默认监听端口换成 2077 / 1024 / 7777。照做之后真机第一轮就撞上一件不能假装没看见的事：**测试机上 1024 被 Windows 自己的 `services.exe` 占着**，于是产品的端口预检如实拒绝启动内核。我把选择题交回用户，他选了「保留 9090 当 API」。最终默认值：

| 项 | 端口 | 说明 |
| --- | --- | --- |
| 混合（HTTP + SOCKS 同端口） | **2077** | 系统代理指向它 |
| HTTP | **0** | 0 = 跟随混合端口（沿用既有语义，不另开一个监听） |
| SOCKS | **7777** | 单独给只认 SOCKS 的程序用 |
| API（Clash 控制口） | **9090** | 1024 在测试机上被 `services.exe` 占着，用户确认回用 9090 |

### 验法

1. `src-tauri/src/domain/settings.rs` 的 `Default` 改成上表，`settings.rs` 的默认断言、三条碰撞用例（`http_is_api` / `socks_is_api` / `http_is_mixed`）一同更新。
2. `cargo test --lib`：先因为本机 7777 正被占用红了三条测试 —— 改成 `src/core/endpoints.rs` 的 `freed_ports(&state)`（`mixed_port=free_port()`、`api_port=free_port()`、`http/socks=0`），**测试不再依赖机器上恰好空闲的端口**。
3. `cargo build --release` → `x-matrix.exe` 10,999,808 B md5 `6bb3f0de7d6a9224db6f0494b53228e2`。
4. 真机（`D:/tmp/shots/p-defaults.sh ports3`）：推 core 到 `C:\t6`，只留 `engines\`、**不放 store**（让产品自己造默认文档），`schtasks /it` 起 `x-matrix.exe --serve`，驱动读 `settings/get_settings` → `save_settings`（只把 `system_proxy` 改真、`last_node_id` 指向种子节点）→ `engine/engine_start` → 读 `/status`、监听表、注册表、生成的 `configs/xray.json` → `engine/engine_stop` → `/shutdown`。

### 判据（全部来自 `del/p-ports3.txt`）

| # | 判据 | 实测 | 结论 |
| --- | --- | --- | --- |
| 1 | 空 store 的默认值是 2077 / 0 / 7777 / 9090 | `s3 defaults: mixed=2077 http=0 socks=7777 api=9090` | ✅ |
| 2 | 起内核后 `/status` 报四个端口 | `k1 … mixed_port=2077 http_port=2077 socks_port=7777 api_port=9090` | ✅ |
| 3 | 2077 与 7777 真的在监听 | `k3 listen 2077=1 7777=1` | ✅ |
| 4 | 系统代理指向混合端口 | `k5 ProxyServer REG_SZ 127.0.0.1:2077`、`k4 ProxyEnable=1` | ✅ |
| 5 | 生成的配置里有 2077 与 7777、**没有** 1024 | `k6 cfg has 7777: True has 2077: True has 1024: False` | ✅ |
| 6 | 停内核后系统代理被还原 | `x2 ProxyEnable REG_DWORD 0x0` | ✅ |
| 7 | `/shutdown` 干净退出 | `x3 {"ok":true}` | ✅ |
| 8 | 端口预检对占用端口说人话 | core 原话模板 `net/ports.rs:47`「{what} {port} 已被占用：可能是另一个代理客户端还在跑。先关掉它，或在设置里换一个端口」—— 1024 那轮实测触发 | ✅ |

### 设计理由

- **HTTP 仍然是 0**：产品一直把「混合端口」当成默认入口（系统代理只指它），单开 HTTP 是给「要喂给别人」的场景用的（§49），默认不占一个多余端口。
- **API 端口不参与系统代理**：它只是 Clash 兼容控制口（策略组切换、连接表），用户日常不会去连它，所以撞车时的报错要能直接指到设置页。
- **测试用 `free_port()` 而不是写死端口**：写死端口会让单测依赖「这台机器现在恰好没占这个端口」，本机 7777 被占用一次就把三条测试变成假红。产品行为由真机验，单测只验逻辑。

### 坑

1. **1024 在测试机上属于 `services.exe`**：`Get-NetTCPConnection -State Listen -LocalPort 1024` 报 `OwningProcess=736`、进程名 `services`。这是 Windows 自己长期持有的口，不是我们或别的代理客户端。用户确认后 API 回到 9090。
2. **`netstat | findstr :1024` 在 cmd 里会被竖线吃掉**（报 netstat 用法），要么写 `.ps1` 用 `Get-NetTCPConnection`，要么 `^|` 转义。
3. **种子节点的 serde tag 要大写**：`{"kind":"Vless",…}`、`{"kind":"Reality",…}`，因为 `domain::node` 的 tagged enum 没有 `rename_all`；写成小写会让整个 `upsert_node` 400。
4. **`engine_start` 的 500 可能完全没正文**：`Invoke-WebRequest` 在 PowerShell 5.1 拿不到 4xx/5xx 的 body，我这轮先看到 `ERR …(500)… body=`，靠再跑一次把预检原话读出来；驱动里已改成从 `Exception.Response` 的 stream 里读。

### 一句实话

只验了「默认值 + 起停」这一条路：**没有**验「运行中改端口要不要重启」「单开 HTTP 端口（http_port>0）」以及「端口被占用时界面把原话显示出来」——前两条是产品既有行为（§49 验过 Tauri 版），第三条这次是 core 侧证据，壳侧提示留到后面的切片一起看。

## §96 P4 切片 10：进程选择器，和一条规则真的指向策略组（2026-11-30）

### 为什么有这一节

盘点（§P4-GAP）里「路由」是唯一一处**写出了看不见的东西**的地方，两条：

1. 条件类型选了「进程」时，wire 上的 kind 是 `process`，而 core 的 `RuleMatcher` 是 `#[serde(rename_all = "snake_case")]` 的 serde 枚举，真实名字是 **`process_name`**。壳照旧发 `process` 会被 core 当未知类型拒掉——也就是说这个界面上的选项一直是个死开关。
2. 动作选「策略组」时，界面存了 `RuleAction::Group`，但**组 id 从来没被放进请求**，落到 core 的是空 id 或干脆不是组动作，规则看起来指了组、实际指不到。

这一片把两处都改成真的，并且让「组不存在」这件事在列表里说出来，而不是继续装作指到了。

### 验法（cloudpc-test，`./s10-accept.sh s10i`，日志 `del/s10-s10i.txt`、截图 `desktop/screenshots/cloudpc-{process-picker,routing}.png`）

1. 全新 appdata + 种子 `store-s10.json`（2 个节点、0 个组、1 条**故意指向不存在组**的规则 `P10-DANGLE` → `group-gone`），`engines\` 里放两个内核；`run-s10.bat` 先起 `x-matrix.exe --serve`，再起桌面壳，最后由 `s10-e2e.ps1` 驱动。
2. 侧栏「策略组」→「新建策略组」→ 填 `P10-GROUP` → 在成员列表里点两个节点 → 保存 → 读 `POST /group/list_groups`。
3. 侧栏「路由」→「新建规则」→ 名字 `P10-GRP`、条件「域名后缀」、动作「策略组」→ 下拉里选 `P10-GROUP` → 值 `grp.example.net` → 保存 → 读 `POST /routing/list_rules`。
4. 再建一条：名字 `P10-PROC`、条件「进程」→「选择进程」→ 搜索框打 `explorer` → 点第一行 → 读条件值 → 保存 → 读列表。
5. 回「策略组」删掉 `P10-GROUP`，再回「路由」刷新，看那条规则和 `P10-DANGLE` 现在各自怎么说。
6. 收尾核对窗口矩形、`HKCU\…\Internet Settings\ProxyEnable`、残留进程与任务。

### 判据

| # | 判据 | 实测 |
|---|---|---|
| 1 | 壳能编译、单测全绿 | `dotnet build … -c Release` **0 警告 0 错误**；`dotnet run --project desktop/XMatrix.Desktop.Tests` **Total: 70, Errors: 0, Failed: 0**（47 既有 + 23 新增 `RoutingChoiceTests.cs`） |
| 2 | 界面建组能落到 core | `g3 groups: [{"enabled":true,"id":"group-26206002","kind":"select","members":["vless-demo-hk-1"],…,"name":"P10-GROUP","selected":"vless-demo-hk-1"}]` |
| 3 | 组的动作**真的带 id** | `r4 rules: … {"action":{"group_id":"group-26206002","kind":"group"},…"name":"P10-GRP"}`——`group_id` 就是刚建的组 id |
| 4 | 进程 rule 的 matcher 名对 | `r10 rules: … {"action":{"kind":"proxy"},"matcher":{"kind":"process_name","value":"explorer.exe"},"name":"P10-PROC"}` |
| 5 | 进程选择器能开、能搜、能回填 | `r6 pick button: True` → `r7 filter: True` → 输入 `explorer` → `r8 first row: True` → 点行 → **`r9 value after pick: explorer.exe`** |
| 6 | 条件类型下拉只有 10 类且顺序没变 | `combo 域名后缀 : 11 items`（10 个类型 + 1 个占位），选中 `域名后缀`；其余 9 个标签未动（单测 `All.Length == 10` 守着） |
| 7 | 组不存在的规则要说出「已不存在」 | `P10-DANGLE` 行文本：**`组 group-gone（已不存在）`**，`x4 has missing marker: True` |
| 8 | 删除组后，指向它的规则不再假装指得到 | `x5 rules` 里 `P10-GRP` 的动作已被 core 改写成 `{"kind":"proxy"}`（`src-tauri/src/services/group.rs:72-79` 的既有语义），列表随之显示「代理」 |
| 9 | 保存后有可见反馈 | `x6 texts` 含 3 条规则与 `已保存规则「P10-PROC」。`；尾部 `内核：未运行 · 系统代理：已关闭` |
| 10 | 窗口完整在屏 | `w1 rect: 5,139 1325x900`（屏 `1336x1228`） |
| 11 | 系统代理没有被这次操作留下 | `ProxyEnable REG_DWORD 0x0` |
| 12 | 没有残留进程与计划任务 | 收尾 `taskkill` 只找到 `x-matrix.exe`、没有 `xray.exe`；`schtasks` 删除 `xms10` 成功 |

### 设计理由

1. **进程名要用「选」而不是「打」**：`chrome.exe` 与 `chrome` 是两个不同的匹配值，手打必然出错；而 core 已经能把进程表读出来（`/process/list_processes`），界面没有理由让用户背名字。列表在壳侧过滤（不打通道），因为一次读回几百行、每次敲字都请求一次既慢又把通道当搜索框用。
2. **动作要发 id，不要发名字**：组可以被改名，规则不应该因此断掉；同理规则集指向的也是 id（`RuleSet` 的注释写得很清楚）。界面上显示名字只是给人看。
3. **「组不存在」必须说出来**：静默显示「策略组」会让用户以为分流生效了，而真实流量走了默认出口——这种错比报错难查得多。四种词（组名 / 已不存在 / 这次没读到 / 没带 id）分别对应四种不同的原因，不合并成一个「未知」。
4. **删除组时 core 自己改写规则**是有道理的（否则配置里留着悬空 id，内核起不来），所以壳不去争这件事；它只负责在**读到**悬空 id 时说清楚。

### 坑

1. **按钮的文字要从 XAML 里看，不要凭记忆**：工具栏按钮的 UIA 名是 `新建规则`，我第一版驱动用「新增规则」，`ByName` 什么都找不到，`Hit` 报 `element disabled, skip`，看着像产品把按钮禁用了。探针把所有 `ControlType.Button` 的名字打出来才看清（`新建规则` 在 `297,296`）。教训同 §66：**先枚举，再断言**。
2. **`.seg` 分段按钮不吃 `InvokePattern`**：`hit action-group : invoke failed (…不支持的模式。)`，而 `ByName "策略组"` 会先命中侧栏同名项（矩形为空、点了没反应）。正确做法是按 `AutomationId=rule-action-group` 找，再退回坐标点击。
3. **路由页本来就有一个 `Edit`（测试域名的输入框）**：模态打开后 `EditBoxes` 是 3 个，名字/值分别是第 2、3 个；照 `[0]/[1]` 写会把「测试域名」改成规则名。§73 踩过同一个坑（那次是搜索框）。
4. **core 删除组会把指它的规则改成「代理」**（`services/group.rs:72-79`），所以「已不存在」经界面正常操作走不到，只能用数据层造悬空 `group_id` 来验。这不是缺陷，是两边的约定；§96 的种子就是这么造的（`P10-DANGLE`）。
5. **下拉用 `SelectionItemPattern.Select()` 选完不会自己收起**：第一版截图里类型下拉一直盖在进程选择器上面（`del/s10-picker.png` 的旧版就是一例）。用户在界面上点选会收起，程序化选中要自己补一次 `ExpandCollapsePattern.Collapse()`；驱动已改，`cloudpc-process-picker.png` 是收起后的样子。
6. **成员多选只吃了一个**：驱动点了两行（`797,732` 与 `797,752`），core 里 `members` 只有一个 `vless-demo-hk-1`——两行只隔 20 px，第二下多半落在同一行上。组本身建成了，但「选两个成员」这条没验到，记在这里不装作验过。

### 一句实话

界面侧的「进程」和「策略组」两条路都真跑通了（`process_name` 与 `group_id` 都是 core 回的原文），但**多选成员**、**编辑一条已悬空的规则并保存**、以及**没有组时第 4 段的禁用态**这三条这次没取到证据；另外三语只做到目录层，路由页正文仍是中文（S13 范围）。

## §97 P4 切片 11：日志页筛选/复制/清空、连接页搜索/聚合/排序/CSV（2026-11-30）

### 为什么有这一节

P4 差距盘点把「日志/连接只能看、不能管」列成 32 条零入口通道之外的界面欠账，
切片 11 要把它补成可用页面；同时这一片第一次让 **sing-box 的 `/connections`**
跑通，于是顺带撞出一个会让 sing-box 根本起不来的渲染 bug（见「真缺陷」）。

### 验法

全部在 `cloudpc-test`（`100.115.220.67`）上做，驱动 `D:/tmp/shots/s11-e2e.ps1`，
runner `D:/tmp/shots/s11-accept.sh s11r --publish`：

1. 全新 appdata + 种子 `store-s11.json`（2 节点、`mode=direct`、`last_engine=sing-box`、
   `mixed 2077 / socks 7777 / api 9090`、不放 `engines\` 之外的任何东西，内核从
   `C:\engines` 复制进来）。
2. `x-matrix.exe --serve`（`C:\t8`）+ `XMatrix.Desktop.exe`，`schtasks /it` 起会话。
3. 驱动向 `%APPDATA%\com.xmatrix.client\logs\xray.log` 写 5 行 → 点 `logs-refresh`。
4. 过滤框输入 `line three`；点 `logs-copy`；清空过滤后点 `logs-clear`；
   再点 `logs-kind-singbox` 并确认提示条不跟过来。
5. 连接页：先在内核未跑时看导出按钮；再经 core 通道
   `POST /engine/engine_start {"kind":"sing-box","nodeId":"vless-18ea2e7eabfffa7c-0"}`
   起内核，用 `curl --limit-rate 3k` 经 `http://127.0.0.1:2077` 拉
   `https://speed.cloudflare.com/__down?bytes=4000000`（把连接挂住），点 `conn-refresh`。
6. 连接页依次：搜索 `cloudflare`（1 行）→ 搜索 `zzz-nothing`（0 行 + 空态）→
   `conn-mode-grouped`（1 个域名行）→ 切回全部 → `conn-sort` 选「下载最多」→
   点 `conn-export`，在原生「导出连接 CSV」对话框里输入 `C:\t8\export.csv` 并回车。
7. 收尾 `/engine/engine_stop`、`/shutdown`，核对 `HKCU ProxyEnable`。

### 判据（实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | 写 5 行后刷新显示 5 行 | `s2 line ids: 5`，摘要 `Xray 日志 · 显示 5 / 共 5 行` |
| 2 | 过滤只留匹配行且点数变化 | `s5 filtered ids: 1`，摘要 `显示 1 / 共 5 行 · 过滤「line three」` |
| 3 | 复制内容等于可见行 | `s7 clipboard lines=1 contains-three=True contains-one=False` |
| 4 | 清空后 0 行 | `s8 after clear ids: 0`，摘要 `显示 0 / 共 0 行` |
| 5 | 切到 sing-box 页签后是另一个文件、提示条不跟随 | `s10 singbox ids: 0`、`s10b notice cleared on switch: True`、`s10c singbox 日志 · 显示 0 / 共 0 行` |
| 6 | 内核未跑时导出禁用 | `c1 export enabled with no kernel: False` |
| 7 | 有连接时行 id 按主键、行内显示进程与链路 | `c6 row ids: 1 sample=conn-row-3957735b-…`，截图里 `speed.cloudflare.com / ↑843 B ↓2.2 MiB / 网络 tcp · 规则 => route(direct) · 链路 direct / C:\Windows\System32\curl.exe` |
| 8 | 计数 `M 条连接（共 N 条）` | `c7 1 条连接（共 1 条）` |
| 9 | 搜索能筛出 1 行、筛不到时 0 行并给空态 | `c8 searched rows: 1`、`c8b negative search rows: 0`，截图 `没有匹配的连接` |
| 10 | 聚合视图给出域名行 | `c9 grouped ids: 1` |
| 11 | 四种排序可选、切换后行数不变 | `c11 sort items: 4`、`c12 sort selected download`、`c13 rows after sort: 1` |
| 12 | 导出 CSV：文件落地、首行表头、数据行数=可见数、UTF-8 BOM | `c16 csv exists: True`、`c17 csv head: host,network,rule,chains,upload,download,start \|\| speed.cloudflare.com,tcp, => route(direct),direct,507,2240418,…`、`c18 csv bytes: 145`、`c18b csv bom: 239,187,191` |
| 13 | 全程不碰系统代理 | 每轮 `ProxyEnable 0x0`，`/shutdown` 后端点消失、无残留进程 |

### 真缺陷（验收时发现并修掉）

1. **sing-box 起不来：`inbounds[0].udp: json: unknown field "udp"`**（`sing-box.log` 原文）。
   根因：`src-tauri/src/engine/singbox.rs` 的分端口 `socks` 入站抄了 Xray 的 `"udp": true`，
   而 sing-box 的 SOCKS 入站没有这个字段，**整份配置被拒**。分端口默认（`socks 7777`
   与 `http/mixed` 不同）正是新默认端口组合，所以这条会让默认配置直接起不来。
   修法：删掉该字段（SOCKS 入站默认就转发 UDP），并改掉把它钉住的单测
   `assert!(inbounds[0].get("udp").is_none())`；`cargo test --lib` 仍 669 passed，
   `cargo build --release` 后 `xray.exe` 侧不受影响（Xray 的 mixed 入站仍带 `udp`）。
2. **清空 xray 日志后切到 sing-box 页签，提示条「已清空 xray 日志。」还挂着**（截图可见）。
   修法：`LogsView.SetKind` 在切页签时先 `NoticeBar.IsVisible = false;`（注释写明理由）；
   复测 `s10b notice cleared on switch: True`。登记为 **I-16**。

### 设计理由

- **筛选、复制、两种视图、排序、CSV 全在壳侧做**：日志已经完整在内存里，连接已经
  一次采样拿到，多问 core 一次只会让「点了没反应」更难排查；也保证过滤器输入不会
  触发网络请求（真机上用 core 日志核过没有额外 tail 调用）。
- **复制的是「可见行」而不是全部**：用户刚筛完就要那几行；复制全部会让过滤变成假动作。
- **CSV 必须带 UTF-8 BOM**：Windows 上 Excel 打开无 BOM 的 UTF-8 会把中文 host 拆成乱码，
  这不是偏好问题而是结果正确性。
- **聚合视图导出的是背后的逐条连接**（旧 Vue 同行为，页脚已写明）：聚合只改变看的角度，
  不改变数据；导出给人做后续分析，逐条才有用。
- **导出按钮随可见行数启停**：空表导出只剩表头，用户会以为导出坏了；禁用加提示更诚实。

### 坑

1. **`curl` 的输出路径里 `\t` 会被 PowerShell/Python 当制表符**：`"C:\t8\slow.bin"` 写出来
   是 `C:` + TAB + `8\slow.bin`，curl 立刻失败，症状是「连接页一直 0 条」而流量计数在涨。
   一律用正斜杠或双反斜杠。
2. **连接是瞬时对象**：`curl` 一结束，`/connections` 里就没了。要验连接列表必须挂一个
   慢速下载（`--limit-rate 3k`）把连接holding 住，然后在它活着的时候采样。
3. **第一次注入点击只负责把窗口拉到前台**：导出的第一次点击会「成功」但没有对话框；
   重新取一次元素再点（并多等 900 ms 抓一张图）才稳定。
4. **原生保存对话框要按 UIA 找 `#32770` 不如直接 `SendKeys`**：真机上对话框标题是
   「导出连接 CSV」、文件名框已预填 `x-matrix-connections-20261130-183149.csv`，
   `SendKeys` 路径 + 回车即可；我先写的 UIA 版本反而因为等待过长错过了焦点。
5. **`TypeInto ""` 不会清空输入框**（剪贴板里是空字符串，Ctrl+V 什么都不发生）：
   要清空必须 `SetFocus` + `Ctrl+A` + `Delete`。

### 一句实话

判据 1–13 都在真机上拿到了证据；但**「跟随模式追到 3000 行上限」与「单行 20 万字符截断」
只由单测覆盖**（要造那么大日志得跑几十分钟），**聚合视图的流量求和没有与大流量场景对账**，
`conn-close-<id>` 的断开按钮只看了它渲染出来、没点下去核连接是否真断。

## §98 P4 切片 12：托盘节点子菜单 + 关于页诊断包（2026-11-30）

### 为什么有这一节

P4 差距盘点里「托盘只有 4 项、换节点必须回窗口」和「出问题只能让用户自己打包日志」
是最后两块日常欠账。切片 12 把它们补上：托盘里能直接换节点，关于页能一键导出
一个排查用 zip。

### 验法

1. 本机（开发机，只编译不运行产品）：`dotnet build -c Release`、`dotnet run --project
   desktop/XMatrix.Desktop.Tests`、`python desktop/tools/gen_i18n.py --check`、`npm run check`。
2. 真机 `cloudpc-test`（`100.115.220.67`）：`s12-accept.sh` 推自包含发布 219 文件 + core +
   种子（3 节点 `S12-A/B/C`、`mode=direct`、`sing-box`、端口 2077/7777/9090），起
   `x-matrix.exe --serve` → 壳 → 驱动 `s12-e2e.ps1`：
   - 经 core 通道起内核（`engine_start {"kind":"sing-box","nodeId":"vless-s12-0"}`）；
   - 导航到「关于」→ 滚到「排查用的诊断包」卡 → 点 `about-diagnostics` → 原生保存框里
     输入 `C:\t9\diag.zip` → 回车；
   - 托盘：点通知区域的图标，枚举 `ControlType.MenuItem` 找节点项。

### 判据（本机 / 真机分开记）

| # | 判据 | 结果 |
|---|---|---|
| 1 | `dotnet build -c Release` 0 警告 0 错误 | ✅ `0 个警告 / 0 个错误`，1.40 s |
| 2 | 桌面单测全绿（含新增 29 例） | ✅ `Total: 129, Errors: 0, Failed: 0` |
| 3 | 三语字典与生成物不漂移 | ✅ `all catalogs up to date`；925 键 × 三语 |
| 4 | 契约与前端检查 | ✅ `139 passed`（14 文件）、contract up to date |
| 5 | 关于页出现「排查用的诊断包」卡与按钮，core 在跑时可用 | ✅ 真机截图 `del/s12-about.png`；驱动 `b1 diagnostics button: found enabled=True` |
| 6 | 导出成功：文件落地、字节数、成功提示 | ✅ `b2 zip exists: True`、`b3 zip bytes: 3020`、`b4 notice: True`（截图 `del/s12-about-done.png`） |
| 7 | 诊断包内容清单与擦除（`version.txt`/`settings.json`/`nodes.txt`/`logs/*`/`shell.log`/`README.txt`、`password|uuid|pbk` → `***`） | ⚠️ **只由单测覆盖**（16 例含 zip 往返）；真机包的内容清单与 `grep` 零命中**没来得及验**（机器在托盘那一步掉线） |
| 8 | 托盘出现「节点」分组、列出前 10 条、当前节点勾选、`还有 N 个…` | ❌ **未验**：真机两次跑都没在弹出的菜单里枚举到 `MenuItem`，随后 `cloud-pc-test` 从 tailnet 掉线（`last seen 27m ago`），无法继续 |
| 9 | 点托盘节点 → `/status.node_id` 与内核 PID 变化、失败原话可见 | ❌ **未验**（同上，依赖第 8 条） |
| 10 | 全程不动系统代理 | ✅ 每轮收尾 `ProxyEnable 0x0` |

### 实现要点

- 托盘：`Services/TrayNodes.cs`（纯逻辑：10 条上限、当前节点、`还有 N 个…`、两条失败文案；
  13 例单测）+ `Services/TrayService.cs` 的「节点」子菜单（每次菜单打开重新拉
  `/node/list_nodes`，另有 5 s 心跳跟 `/status.node_id`）；点节点 = 整份 `save_settings`
  只改 `last_node_id` → 内核在跑再 `engine_apply {kind,nodeId}` → 全成功才动勾；失败写
  `切换节点失败：<core 原话>` 进托盘并落 `shell.log`；拉不到列表 → `拿不到节点列表：<core 原话>`
  且行禁用。
- 诊断包：`Services/DiagnosticsPackage.cs`（369 行，8 条目、日志末 200 行/每条 500 字、
  `System.IO.Compression` 写 zip、UTF-8 条目名）；`AboutView` 的 `about-diagnostics`
  在 core 断连时禁用，保存框走 `StorageProvider.SaveFilePickerAsync`。
- 不泄密：`nodes.txt` 用 `GET /nodes` 的公开投影（该类型连 uuid/password 字段都没有）；
  `settings.json` 递归删凭据命名属性（core 的 Settings 本来就没有密码字段，密码在 Windows
  凭据管理器，代码注释写明）；日志/节点名/version/非白名单设置值把 `password|uuid|pbk`
  擦成 `***`。

### 设计理由

- **托盘只做「切换」，不做新增/编辑**：托盘的意义是「不想开窗口时也能动一下」，重操作留给窗口，
  否则托盘菜单会长成一棵树。
- **点节点必须走 `engine_apply` 而不是只存设置**：内核正在跑时只改 `last_node_id`，用户会以为
  切换失败了（§80 已经证明这种「只落盘」最难解释）。
- **每次打开菜单重新拉**：core 是真相，托盘不缓存第二份；代价是原生菜单没有异步钩子，首次
  打开可能显示上一次快照（报告 §4 已如实写明）。
- **诊断包先擦再打包，而不是打完再擦**：先擦能保证「包里从来没有过」这些字符串，事后擦容易漏
  压缩流里的副本。

### 坑

1. **原生保存对话框不能用 UIA 慢搜**：等 `#32770` 出现再找文件名框会把焦点拖没；直接
   `SendKeys` 路径 + 回车，前面留 900 ms 截图是稳的（§97 同款）。
2. **`mouse_event` 的 `data` 参数在 C# 里声明成 `uint` 就传不了 `-120`**（滚轮向上），
   PowerShell 报「无法将值 -120 转换为 UInt32」；声明成 `int` 才行。
3. **`EnumWindows` 的回调里用 `$script:` 变量收集句柄不可靠**：闭包捕获不到，`$script:_found`
   一直是 0 → `FromHandle(0)` 抛类型转换异常；改成先把句柄收进 `ArrayList` 再在外面取。
4. **截图里的托盘图标坐标不能硬编码**（每台机器、每次会话都不同）：第一次按屏幕右下角
   估算的坐标点了个空；第二次想按像素扫描找图标，PowerShell 的 `GetPixel` 扫 90×500 太慢，
   直接把驱动拖成 20 分钟没结束。
5. **机器会掉线**：`cloud-pc-test` 在这轮托盘验证中途从 tailnet 消失（`tailscale status`
   显示 `offline, last seen 27m ago`），所有真机步骤立刻不可继续；验收脚本必须能在
   「机器没了」时干净退出，而不是无限等。

### 一句实话

切片 12 的**代码与本机单测都过了**（129 例、925 键、0 警告），**关于页诊断包也在真机上验到了
「点得下去、文件落地 3020 字节、提示出现」**；但**「包里的清单与擦除」只有单测证据**，
**托盘节点菜单一条都没在真机上验**（菜单没枚举到 `MenuItem`，随后测试机掉线）。这两项留在
`docs/ISSUES.md` 的 I-18，等测试机回来补验，不在文档里假装通过。

## §99 P4 切片 13：三语从外壳推进到页面内部（2026-12-01）

### 为什么有这一节

P3 切片 4 只让「侧栏 + 页面标题 + 状态栏 + 少量按钮」跟语言走，11 个页面的正文、卡片说明、
空态、列名、对话框标签、托盘菜单仍是硬编码中文；英文/繁体用户进第二页就掉回中文。
切片 13 要做的就是把这一圈补上，并把「还有多少中文没翻」变成可数的数字。

### 验法

1. 本机（开发机，只编译不运行产品）：`dotnet build -c Release`、`dotnet run --project
   desktop/XMatrix.Desktop.Tests`、`python desktop/tools/gen_i18n.py --check`、`npm run check`
   由我复跑一遍（子代理的原始输出见其报告）。
2. 子代理逐文件清点硬编码中文 → 逐条改走 `Loc.T` / 新增 `{i18n:Tr}` 标记扩展 → 同步
   `scripts/i18n-pairs.json` 四元组 → 重生成三份字典。
3. 单测新增三组：`I18nTests`（三语非空、键集合一致、`zh`/`tw` 逐字相同的比例 < 25%、
   XAML 去注释后无中文）、`PageLanguageTests`（首页/节点/路由/设置/关于各一条：切英文后
   至少一半文案变化、中文残留 ≤ 25%、切回中文 ≥ 90% 恢复）、`RuntimeProbeTests`
   （首绘即 `Loc.T`、切语言后文本变化）。三组按 `[Collection("i18n-live")]` 串行执行。

### 判据（本机实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | `dotnet build -c Release` 0 警告 0 错误 | ✅ `0 个警告 / 0 个错误`，1.70 s |
| 2 | 桌面单测全绿（基线 129 → 141） | ✅ `Total: 141, Errors: 0, Failed: 0` |
| 3 | 三语字典与生成物不漂移 | ✅ `all catalogs up to date` |
| 4 | 契约与前端检查 | ✅ vitest `139 passed`（14 文件）、contract up to date、architecture 0 错 |
| 5 | 字典规模与新增 key | ✅ 925 → **1757**（+832：XAML 批 +288、代码批 +544）；既有 925 键的 zh/en/tw 值一字未改（脚本比对 changed 0 / missing 0） |
| 6 | 硬编码中文从 1368 处降到 132 处 | ✅ 保留项：日志正文 113（`MainWindow.Log` 81、`CoreProcess` 17、`Hotkeys` 6、`Program`/`App` 12、`LiteMode`/`TrayService` 各 1）、内部异常 7、调试/诊断 5、XAML XML 注释 3、语言自称 2、兜底句 |
| 7 | 真机切 English / 繁體：五页正文与托盘菜单跟着变 | ❌ **未验**：`cloud-pc-test` 自 2026-11-30 19:47 起从 tailnet 掉线（`tailscale status` → `offline`），无法起壳；登记 I-19 |
| 8 | 重启后仍是上次语言 | ⚠️ P3 切片 4 已验过同一路径（`shell-ui.json` 的 `language`），切片 13 未变这段逻辑，但**没有在新字典下重验** |
| 9 | 全程不动系统代理 | ⚠️ 未跑真机（同上） |

### 实现要点

- 新标记扩展 `desktop/XMatrix.Desktop/Services/TrExtension.cs`：`{i18n:Tr key}` 在 XAML 里直接
  取值，`ProvideValue` 时把目标登记为 `WeakReference`，由**一个**静态 `Loc.Changed` 处理器在
  `UIThread.Post` 里重设文本；`DataTemplate` 重建出来的行不会泄漏。
- `Loc.F(key, args…)`（InvariantCulture 的 `string.Format`）用于带占位符的句；与 Vue 共享、
  用命名占位符（`{x}`）的键一律 `Loc.T(...).Replace("{x}", …)`，顺带修掉 8 处用错 `Loc.F`
  或把整句缩成短语的调用（`logs.count`、`about.update.failed`×3、`settings.kernel.updated`、
  `logs.filter`→新键 `logs.filtered`、`sub.status.disabled`→`sub.status.disabledNamed`、
  `settings.kernel.installing`→`settings.kernel.installingKind`）。
- `MainWindow.OnLanguageChanged()` 额外 `RepaintPages()`：连上 core 时 `RenderConnected`
  重画全页，否则按断线态重画 10 页；`TrayService.Relocalize()` 重设托盘四项 Header、节点标题
  与状态行。
- 删掉 8 处「XAML 的 `{i18n:Tr}` 与代码 `LocUi.Bind` 同时写一个 `TextBlock`」的冲突属性
  （`AboutView` 的 `DiagnosticsNote`；`SettingsView` 的 `AppearanceHint`/`PortsTitle`/`KernelTitle`/
  `SystemProxyCheck`/`ServiceHint`/`ReloadButton`/`DefaultsButton`），保留代码绑定（与改动前
  实际显示一致）；这 8 个旧 key 仍留在字典里（与 Vue 共享，不能删）。

### 设计理由

- **标记扩展而不是逐处 `Loc.T` 赋值**：XAML 里 300 多处文本，逐处写代码会把它变成半代码半
  XAML 的杂糅；标记扩展让「文本在哪」保持可见，切换语言由一处广播。
- **`WeakReference` 登记**：模板行会被反复重建，强引用会让每次重建都留下一个死目标，
  切语言时越切越慢。
- **保留 113 处日志正文中文**：日志是给人看的排障文本，里面混着 core 原话与路径；翻译它
  既不可能完全（core 原话是中文），也会让「日志与 core 对不上」。
- **繁中与简中逐字相同的比例设 < 25% 的门槛**：不做母语校对也可以，但不能靠「复制简中」
  冒充繁体；当前 185/1757（10.5%）相同，主要是「节点」「内核」这类两岸同写的词。

### 坑

1. **`{i18n:Tr}` 与代码绑定同时写同一个 `TextBlock` 会打架**：XAML 值在加载时设一次，代码
   绑定随后覆盖，切语言后 XAML 的处理器又把旧 key 的译文写回去 → 界面出现「半新半旧」。
   只能保留一个来源（这轮保留代码绑定 8 处，因为那是改动前真实显示的内容）。
2. **把带命名占位符的键塞进 `Loc.F`（数字格式化）会抛 `FormatException`**：`{x}` 不是合法
   的数字占位符；这类键必须走 `Replace`。
3. **`logs.filter` 这种「短语 + 参数」的旧键在 Vue 里是整句**：直接复用会让句子缺主语，
   必须新增 `logs.filtered` 之类的整句键，而不是硬拼。
4. **切语言会 `RepaintPages → LoadDocument`**：设置页未保存的编辑会被覆盖。这是已知取舍
   （报告 §五-3），要修得先做 dirty 检查，留到下一片。
5. **测试要串行**：`Loc` 是全局状态，三个测试类并行会互相切语言；用 `[Collection("i18n-live")]`
   钉住顺序。

### 一句实话

字典从 925 涨到 1757 键、硬编码中文从 1368 处降到 132 处（其中 113 处是日志正文，任务书允许），
本机 build / 141 个桌面单测 / 两套 i18n 检查全绿；但**「真机上切英文、切繁体，五个页面和托盘
菜单真的变了」这一条没有验**——`cloud-pc-test` 从 2026-11-30 19:47 起离线，我拿不到机器。
繁中只有 10.5% 与简中逐字相同（其余是人工按台湾用词写的），但**没有母语校对**；
托盘 `Relocalize()` 只有代码级验证，没在真实 `TrayIcon` 上跑过。这些都记在 I-19。

## §100 P5 切片 1：Avalonia 版的单文件安装包（2026-12-01）

### 为什么有这一节

`docs/REWRITE-PLAN.md:55` 的 P3 行原本就写着「打包（单安装包带 core）」。Tauri 版有 MSI
（§62 验过），但换成 Avalonia 壳之后**没有任何安装包**：用户拿到的是 101 MB 的目录，
解压再双击 `XMatrix.Desktop.exe`。这一节把「双击装好、开始菜单能打开」这一步补上。

### 验法

1. `desktop/installer/build.ps1`（PowerShell）：`dotnet publish` 壳（`-r win-x64
   --self-contained true`）→ 把 `src-tauri/target/release/x-matrix.exe` 复制进暂存目录 →
   `makensis` 编出 `desktop/installer/out/X-Matrix-<ver>-setup.exe` → 打印字节数与 SHA256。
2. 我用 `build.ps1`（完整路径与 `-SkipBuild` 各跑一遍）复算产物，再用 7-Zip 解包核对清单、
   逐个比对 `x-matrix.exe` 的 SHA256、`grep` 确认包里没有内核。
3. 真机安装/卸载 E2E（装到 `Program Files`、开始菜单、`/S` 静默、卸载清干净、`HKCU ProxyEnable=0`）
   **本轮没做**（见判据 9）。

### 判据（本机实测）

| # | 判据 | 实测 |
|---|---|---|
| 1 | `build.ps1` 完整路径能编出安装包 | ✅ `Total size: 36623438 / …`、`Payload: 220 files staged (shell + core)` |
| 2 | `-SkipBuild` 复用产物，结果与我先跑的完整构建一致 | ✅ 两次完整构建同字节数/SHA256；`-SkipBuild` 从同一暂存目录出包 |
| 3 | `makensis` 0 error 0 warning | ✅ 日志 28 行，`grep -in 'warning\|error'` 无匹配；`Install: 6 pages, 3 sections`、`Uninstall: 3 pages, 1 section` |
| 4 | 包里同时有壳与 core，且 core 与 cargo 产物逐字节相同 | ✅ `x-matrix.exe` SHA256 `86385451…` 与 `src-tauri/target/release/x-matrix.exe` 相同；`XMatrix.Desktop.exe` 162,816 B |
| 5 | 包里**不含**内核二进制 | ✅ 解包清单 `grep -i "xray\|sing-box"` 无匹配；解包后只有 3 个 exe（壳、core、.NET 的 `createdump.exe`） |
| 6 | 版本单一来源 | ✅ 在 `desktop/XMatrix.Desktop/XMatrix.Desktop.csproj` 补 `<Version>0.1.0</Version>`（此前 csproj 没有 Version，脚本回退读 `tauri.conf.json`）；补齐后重编，产物 36,623,438 B / SHA256 `9dc7a11d…` |
| 7 | 卸载段与安装段对称 | ✅ 报告里「写/删」对照表：开始菜单 `.lnk`、桌面 `.lnk`、`HKLM\…\Uninstall\X-Matrix` 项、`$INSTDIR` 全在卸载段；`%APPDATA%\com.xmatrix.client` 保留（用户设置不该被卸载删） |
| 8 | core 缺失时构建失败而不是静默出半成品 | ✅ 假 `-CoreExe` 路径 → `EXIT=1` + 「cargo build --release …」提示 |
| 9 | 真机安装 → 开始菜单启动 → 卸载清干净、`ProxyEnable` 不变 | ❌ **未验**：`cloud-pc-test` 自 2026-11-30 19:47 离线，本轮只能在开发机编译；登记 I-20 |
| 10 | 安装包不碰系统代理、不注册服务 | ✅ 静态核对脚本：全文无 `ProxyEnable`/`AutoConfigURL`/`sc create` 写入 |

### 实现要点

- `desktop/installer/XMatrix.nsi`（232 行，UTF-8 **带 BOM**）：6 页向导（欢迎/许可/目录/组件/
  安装/完成），3 个安装节（主程序、开始菜单、桌面快捷方式），1 个卸载节；`RequestExecutionLevel
  admin`；支持 `/S` 静默与 `/D=` 目录；完成页勾「立即运行」会 `Exec` 壳。
- `desktop/installer/build.ps1`（235 行）：`-OutDir`/`-SkipBuild`/`-PublishDir`/`-CoreExe`/
  `-Makensis`；失败非零退出并打原话；打印字节数与 SHA256 并写 `.sha256` 文件。
- 卸载：先用 `nsExec::ExecToStack` 对 `XMatrix.Desktop.exe`、`x-matrix.exe` 做 `taskkill`，
  退出码与原话写 `%TEMP%\X-Matrix-uninstall.log`；删目录前校验 `$INSTDIR\Uninstall.exe` 存在
  （防止有人手改 `InstallLocation` 把 rmdir 指到别的盘）。
- 版本来源：`csproj` 的 `<Version>` → 缺则 `src-tauri/tauri.conf.json` → 再缺
  `package.json`；`nsi` 在没传 `/DAPP_VERSION` 时也按同一顺序读。

### 设计理由

- **壳与 core 装进同一个目录**：壳是按「同目录的 `x-matrix.exe`」找 core 的
  （`Services/CoreProcess.cs`），分两个目录就要新增配置项与失败分支，得不偿失。
- **不带内核**：与 Tauri 版 MSI 一致（§62）；内核走「设置 → 内核二进制 → 检查更新」，
  才能独立升级。代价是首次启动必须联网或手放二进制，安装包的完成页与 README 都写明。
- **卸载保留 `%APPDATA%\com.xmatrix.client`**：里面有 `store.json`、配置、日志与内核副本，
  卸载是「拆程序」不是「清用户数据」；要彻底清理由用户自己删。
- **卸载前只 `taskkill` 不 `/shutdown`**：卸载时壳可能正被用户使用，调 core 优雅退出要解析
  端点文件与 token，失败分支比 `taskkill` 多得多；`ProxyGuard` 会在下次启动时把遗留接管还原（§80）。

### 坑

1. **`XMatrix.nsi` 与 `License.txt` 必须是 UTF-8 带 BOM**：`makensis` 按 BOM 判编码，无 BOM 会
   当 ANSI 读，一遇中文就 `Bad text encoding: …:81`；用编辑器存的「UTF-8」会悄悄丢 BOM。
2. **csproj 原本没有 `<Version>`**：产物里文件版本会是 `1.0.0.0`，安装包却叫 `0.1.0`，两边对不上；
   补 `<Version>0.1.0</Version>` 之后产物体积变了 8122 字节（版本资源进了壳的 exe），SHA256 也变。
3. **NSIS 的 `Section` 里引用可选组件要判 `SectionGetFlags`**：直接 `SectionIn` 只是默认勾选，
   用户取消桌面快捷方式后仍会创建。
4. **`-SkipBuild` 之后 `obj/stage` 可能残留上一次的文件**：脚本每次先清空再复制，否则会打进去
   已经被删除的旧文件（本次核对 220 个条目与实际 publish 目录一致，靠的就是先清）。

### 一句实话

安装包**真的编出来了**：`X-Matrix-0.1.0-setup.exe` 36,623,438 B、SHA256 `9dc7a11de5298383cc17261a9ff3a7190ab946d09b464bf6c191e852491a95b6`，
解包 223 条目、payload 220 文件与 publish 目录一致、core 与 cargo 产物同哈希、包里没有内核；
但**我没有在真机上装过、也没卸载过它**——`cloud-pc-test` 从 2026-11-30 19:47 起离线。
安装/卸载闭环、开始菜单快捷方式、`/S` 静默、卸载残留与 `ProxyEnable` 全部登记为 I-20，
机器回来后与 I-18/I-19 一次跑完。

## §101 三条悬着的真机验证：三语切换（过）、托盘（只证到图标）、安装包（过）
**日期** 2026-12-01 · **机器** cloud-pc-test（`100.115.220.67`，模板重置后屏 2560×1440，Win11 托盘为溢出岛） · **对应** I-18 / I-19 / I-20

### 验法
1. 合并驱动 `D:\tmp\shots\s12x-e2e.ps1`（`s12x-accept.sh x2`）：起 core + 壳，`/engine/engine_start` 起 sing-box，然后用 `language-combo` 的 `ExpandCollapse` → `SelectionItem.Select()` 依次切 `English` / `繁體中文` / `简体中文`，每步 `Shot` 并读 `%APPDATA%\com.xmatrix.client\shell-ui.json`。
2. 托盘：`s12p-e2e.ps1` 先用 `taskkill /f /im explorer.exe` + 重启资源管理器清掉强制终止留下的鬼影图标，再用 Win+B / Enter 打开溢出岛，按 `NotifyIconOverflowWindow` 的实时矩形四象限点击（左键与右键都试）。
3. 安装包 `i20-accept.sh i1` + `i20b-accept.sh`：推 `X-Matrix-0.1.0-setup.exe` → `start /wait … /S` → 查 Program Files / 开始菜单 / 卸载键 → 起已安装的壳看它是否自己拉起 core → 用 `start "" /wait "C:\Program Files\X-Matrix\Uninstall.exe" /S` 卸载 → 查残留。

### 判据
| # | 判据 | 结果 |
|---|---|---|
| 1 | 切 English 后首页正文为英文 | ✅ `Overview / Everything at a glance / Current node / Not running / Start core / Measure latency / The kernel is not running…` |
| 2 | 切繁體后首页正文为繁体 | ✅ `總覽 / 運行狀態總覽 / 目前節點 / 未運行 / 啟動內核 / 測延遲 / 內核沒在運行…` |
| 3 | 切回简体正常 | ✅ 首页回到 `首页 / 运行状态总览 / 当前节点` |
| 4 | 语言写进 `shell-ui.json` | ✅ 三步后文件为 `{"dark":false,"language":"zh"}` |
| 5 | 托盘图标存在 | ✅ 清掉鬼影后溢出岛里剩三个图标，左下是紫底白 X（`del/x12p-hovered.png`） |
| 6 | 托盘菜单（节点子菜单 / 切节点） | ❌ 未验到：Win11 溢出岛不给 UIA 子元素，`NotifyIconOverflowWindow` 的 `Pane` 下 `FindAll` 为 0；四象限左键/右键都没有弹出菜单 |
| 7 | 安装包落位 | ✅ `C:\Program Files\X-Matrix` 221 个文件（`XMatrix.Desktop.exe`、`x-matrix.exe`、`Uninstall.exe`） |
| 8 | 开始菜单快捷方式 | ✅ `C:\ProgramData\Microsoft\Windows\Start Menu\Programs\X-Matrix.lnk` |
| 9 | 已安装的壳能自己拉起 core | ✅ 从 `Program Files` 启动后 `core.endpoint` = `{"port":3324,"pid":6132}` |
| 10 | 静默卸载干净 | ✅ 卸载日志 `DeleteRegKey … done`、`Removed C:\Program Files\X-Matrix`；卸后 `PF_GONE`、`SM_GONE`、`HKLM`（含 WOW6432Node）无卸载键 |
| 11 | 用户数据按设计保留 | ✅ `%APPDATA%\com.xmatrix.client\store.json` 仍在（README 写明保留） |
| 12 | 代理未被安装/卸载动过 | ✅ `HKCU ProxyEnable=0x0` |

### 设计理由
- **三语只查正文不查侧栏**：侧栏按钮在 Avalonia 里 `Name` 暴露成控件类名（`Avalonia.Controls.StackPanel`），UIA 读不到文案；首页正文与卡片是全量文本，更能证明「页内文案真的跟着语言走了」。
- **托盘不硬编坐标**：Win11 的溢出岛是 XAML island，宽度随图标数变化（这次从 396×352 缩到 100×100），所以改成先读 `NotifyIconOverflowWindow` 的实时矩形再点四象限；仍然点不出菜单，说明问题不在坐标，而在岛本身不吃注入的鼠标。
- **卸载必须用 `start "" /wait`**：`start /wait "C:\…\Uninstall.exe" /S` 会把带引号的路径当成窗口标题，命令变成「启动 `/S`」——第一次卸载失败是我的驱动写错，不是安装包的问题；核对卸载器自己写的 `%TEMP%\X-Matrix-uninstall.log` 才定位到。

### 坑
1. 屏从 1024×768 恢复到 2560×1440 后，之前记下的托盘候选坐标全部作废；坐标必须每次从窗口矩形算。
2. `taskkill /f` 强杀的 shell 会在 Win11 溢出岛留下鬼影图标（这次累积到几十个，全是同一个 X）；重启资源管理器后只剩真正活着的三个。
3. Avalonia 的自绘窗口 `Name` 是 `X-Matrix`，按名字找「X-Matrix」会先命中主窗口（`592,245 1375×900`），不是托盘图标——要限定在托盘窗口里找。
4. 溢出岛里的图标没有 `Name`/`AutomationId`，只能靠像素；这也意味着读屏用户同样用不了这一块。
5. 卸载器日志在 `%TEMP%\X-Matrix-uninstall.log`，装机时就应该先看它，而不是先怀疑文件没删干净。

### 一句实话
三语切到页面内部这条**过了**（首页三种语言都对，文件也对）；安装包**过了**（装、跑、卸、留数据、代理不动）；托盘只证到**图标存在**，菜单与「用托盘换节点」没验到——Win11 溢出岛不接受注入的鼠标/键盘，本机也没有别的办法读到它。这条我留在 I-18 里，不写成「通过」。