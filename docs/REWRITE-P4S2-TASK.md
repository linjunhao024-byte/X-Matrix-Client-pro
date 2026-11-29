# P4 切片 2 任务书：节点页变成能改的页（增 / 改 / 删 / 排序 / 标签 / 探测）

> 只改 `desktop/**`。
> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），本机只做 `dotnet build` / `dotnet publish`。真机联调由 Lead 在 cloudpc-test 做。
> 第二条：通道一律 `POST /<module>/<command>`，响应是**裸数组/裸对象**，没有信封；错误是 `{"error":{"code","message"}}`，`message` 是给人看的原话，**照抄显示，不许重写**。

## 一、现状

`desktop/XMatrix.Desktop/Views/NodesView.axaml(.cs)` 现在只能：列表、搜索、按名称/延迟/协议排序、启动/停止、测速（`test_node_latency`/`test_nodes_latency`）。**没有任何写操作**。`Services/CoreClient.cs` 已覆盖 61 个通道，本片要加的六个都在通道上、但还没有客户端方法与界面。

## 二、这一片要做的六个通道

| 通道 | 入参（wire 名照抄） | 返回 |
|---|---|---|
| `/node/upsert_node` | `{"node": <Node>}` | `Node[]`（整份列表） |
| `/node/delete_nodes` | `{"ids": [<NodeId>, …]}` | `Node[]` |
| `/node/move_node` | `{"id": <NodeId>, "delta": <i32>}` | `Node[]` |
| `/node/tag_nodes` | `{"ids": [...], "tag": "s2tag", "remove": false}` | `Node[]` |
| `/node/node_probes` | `{}` | `{ "<nodeId>": {…} }` |
| `/node/clear_node_probes` | `{"ids": [...]}` | 探针表 |
| `/node/node_delay_offline` | `{"id": "<nodeId>"}` | 数字或错误 |

`Node` 的 wire 形状（`src-tauri/src/domain/node.rs`，**tagged enum，字段名 snake_case**）：

```json
{
  "id": "vless-xxxx-0",            // 新建时可以给空串或任意临时值：core 会重排/生成
  "name": "S2-ONE",
  "server": "203.0.113.9",
  "port": 443,
  "protocol": { "kind": "Vless", "uuid": "...", "flow": null },
  "transport": { "kind": "Tcp" },
  "security": { "kind": "Tls", "sni": null, "alpn": [], "allow_insecure": false, "pinned_cert_sha256": [] },
  "tags": []
}
```

可选的 `protocol.kind`：`Vless{uuid,flow?}`、`Vmess{uuid,alter_id}`、`Trojan{password}`、`Shadowsocks{method,password}`、`Hysteria2{password,obfs_password?,up_mbps?,down_mbps?}`、`Tuic{uuid,password,congestion_control?,udp_relay_mode?}`。
`transport.kind`：`Tcp`、`Ws{path,host?}`、`Grpc{service_name}`。
`security.kind`：`None`、`Tls{sni?,alpn[],allow_insecure,pinned_cert_sha256[]}`、`Reality{public_key,short_id,server_name,fingerprint?}`。

## 三、界面要求

1. **新增 / 编辑共用一个表单**（模态），字段随所选协议/传输/安全类型显隐；必填项缺失时**在字段上**说明缺什么，不许只弹一句「保存失败」。
2. **行内操作**：编辑、上移、下移、删除、标签。删除要确认；多选后可以批量删除与批量打标签。
3. **真实延迟**：`node_delay_offline`（离线判定）与已有 `test_node_latency` 分开，按钮文案要能看出区别；连不上时**如实显示 core 的原话**，不许显示 `0 ms`。
4. 每次写操作之后用**返回的列表**重画（不要本地拼接，避免与 core 分叉），并把结果一句写进页面上的 notice（例如「已删除 2 个节点」）。
5. 每个可交互控件加 `AutomationProperties.AutomationId`，前缀 `node-`（如 `node-add`、`node-edit`、`node-delete`、`node-up`、`node-down`、`node-tag`、`node-delay-real`、`node-form-name`、`node-form-server`、`node-form-port`、`node-form-protocol`、`node-form-save`、`node-form-cancel`、`node-select-<序号>`）。

## 四、验收判据（Lead 在 cloudpc-test 核对，你用自检说明每条怎么验）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish` 成功。
2. 新建一个 `Vless + Tcp + Tls` 节点（`S2-ONE`，`203.0.113.9:443`）→ 列表出现，`store.json` 里有它，`id` 由 core 给。
3. 编辑它：改名 `S2-ONE-B`、端口 `8443` → `store.json` 跟着变。
4. 上移 / 下移真的改变 core 返回的顺序。
5. 打标签 `s2tag` → `store.json` 里该节点 `tags` 含 `s2tag`；取消后移除。
6. 单选删除 → 列表与 `store.json` 都少一条；多选批量删除两条同样生效。
7. 对一个不可达地址点真实延迟 → 显示 core 的原话错误，不出现编造的数字。
8. 800 px 宽窗口里表单与列表都不被裁（可见控件全在窗口内）。

## 五、边界

- 只改 `desktop/**`；不动 `src-tauri/**`、`src/**`、`scripts/**`、五份 docs。
- 不加 NuGet 包；不要 git commit。
- 不实现「导入 / 二维码 / 导出链接」（那是切片 3/4）。
- 交付 `D:/tmp/shots/P4S2-REPORT.md`：改了哪些文件（行数）、build/publish 原始行、六个通道各自的调用点、每条判据的自检方式、以及所有做不到或只能近似的地方（不许美化）。
