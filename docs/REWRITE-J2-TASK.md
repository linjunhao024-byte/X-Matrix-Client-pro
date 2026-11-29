# J2 任务书（Avalonia 壳）：把「自动化点不到第二张卡」和「勾选框矩形偏高」修掉（I-12 / I-13），并复核窄窗口（I-06）

> 只改 `desktop/**`。**本机绝不许运行任何产品可执行文件**；本机只 `dotnet build` / `dotnet publish`。真机由 Lead 在 cloudpc-test 验。

## 一、I-12：列表卡片里的按钮 id 必须逐条唯一

**现象**：`ItemsControl` 里每张卡用同一个常量 `AutomationProperties.AutomationId`，Avalonia 把它们折叠成同一个可访问对象——UIA 只能看到/点到第一张卡。已修：`node-link` / `node-qr`（`Models/NodeItem.cs` 的 `LinkAutomationId` / `QrAutomationId`）。

**要做**：把剩下所有「每行一个」的按钮/勾选框都改成按行 id 生成，命名沿用 `节点-动作-<行id>`：

- 节点卡：`node-start-<id>`、`node-speed-<id>`（TCP 连通延迟）、`node-real-<id>`（真实延迟）、`node-offline-<id>`（离线真实延迟，如已有则保持）、`node-move-up-<id>`、`node-move-down-<id>`、`node-edit-<id>`、`node-tag-<id>`、`node-delete-<id>`、`node-select-<id>`。
- 订阅行：`sub-edit-<id>`（已有）、`sub-delete-<id>`、`sub-toggle-<id>`、`sub-refresh-<id>`——缺哪个补哪个。
- 路由行 / 规则集行 / 策略组行 / 配置卡：同样处理（`rule-*`、`ruleset-*`、`group-*`、`profile-*`），行 id 用该行模型的主键。

实现方式与 `NodeItem.LinkAutomationId` 一致：模型上暴露计算属性（`$"node-edit-{Id}"`），XAML 绑定它；`Id` 变化时 `OnPropertyChanged` 要通知（否则复用容器时 id 会是旧的）。

**不要**为了少写而把 id 拼在 XAML 里（`{Binding Id, StringFormat=...}` 在 Avalonia UIA 上不生效），必须在模型侧算好。

## 二、I-13：勾选框的可访问矩形要收敛到方框本身

**现象**：`node-select-<id>` 的 UIA `BoundingRectangle` 把整行标题算进去，中心比画面上的方框高约 45 px，自动化连点两次只勾上一个。

**要做**：给勾选框套一层只包住方框的容器，例如

```xml
<Border AutomationProperties.Name="选择此节点"
        AutomationProperties.AutomationId="{Binding SelectAutomationId}"
        HorizontalAlignment="Left" VerticalAlignment="Top">
    <CheckBox IsChecked="{Binding Selected}" ... />
</Border>
```

（或把 `AutomationProperties.AutomationId` 直接放在 `CheckBox` 上并给它 `Width/Height` 定值。）目标是：用 UIA 读到的矩形中心落在方框里。**改完在报告里写出你改的那段 XAML 与预期矩形大致尺寸**，真机由我量。

## 三、I-06 复核：窄窗口下列表页是否真的溢出

已知教训：**截图/UIA 进程不 DPI-aware 时，按虚拟化坐标截物理窗口，只会截到左上角**，看起来像"右沿被裁"，其实完整（I-07 就是这么撤回的）。

**要做**：在报告里写清「你认为 I-06 是否同因」，并给出可验证的理由（例如：页面根 `Grid` 的实际测量宽度 = 视口宽度 − 侧栏 − 页边距，可用 `Bounds.Width` 打点）。**如果**你确认这是真实布局缺陷（例如 `ListBox` 的 `ItemsPresenter` 按内容宽度测量），就修：给列表页根加 `ClipToBounds="True"`、让 notice 与卡片的文本 `TextWrapping="Wrap"`、必要时限制 `ItemsPresenter` 的 `MaxWidth` 绑定到页面可用宽度。**如果是截图伪影，就不要改代码**，只在报告里写结论与证据。

## 四、判据（Lead 在 cloudpc-test 核）

1. `dotnet build -c Release` 0 警告 0 错误；`dotnet publish -r win-x64 --self-contained` 成功。
2. 节点页三张卡：`node-edit-<id>`、`node-delete-<id>`、`node-select-<id>` 各能查到 3 个（真机用 `AllId2` 计数）。
3. 勾选框矩形中心落在方框内（驱动连点两个，两个都勾上，批量删除「已删除 2 个节点。」）。
4. 订阅/路由/规则集/策略组/配置各页的行按钮 id 都带该行主键，且计数等于行数。
5. 窗口仍完整在屏内（`1255×1080 @5,26`）。

## 五、边界与交付

- 只改 `desktop/**`；不动 `src-tauri/**`、`docs/**`、`scripts/**`；不加 NuGet；不 commit。
- 交付 `D:/tmp/shots/J2-REPORT.md`：每个模型的 id 计算属性清单与 XAML 绑定位置（`文件:行`）、勾选框改法与实际 XAML 片段、I-06 的结论与理由、build/publish 原文、你认为没解决的部分。
