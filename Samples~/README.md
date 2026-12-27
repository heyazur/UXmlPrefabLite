# Samples / UI（Lite）

示例工程片段。**导入方式**：把本目录（`UI/`）整体复制到工程的 `Assets/UI/`，保持相对结构不变：

```text
Assets/UI/
├── Demo.unity   # 演示场景：已挂载 Generated/Sample_BasicPanel.prefab
├── Source/      # XML 源文件（保存即自动生成 Prefab）
├── Art/         # 占位切图（Sprite，九宫格 Border 已设好）
└── Generated/   # 生成物目录；随示例附带 Sample_BasicPanel.prefab 供演示场景挂载
```

`Demo.unity` 是随示例分发的演示场景：已挂载由 `Source/Sample_BasicPanel.xml` 生成的
`Generated/Sample_BasicPanel.prefab`（切图引用已对齐 `Art/` 的 GUID），打开即可看到实际界面；
场景里的 `Panel` 是默认隐藏的 Setup steps，启用即可查看生成步骤。Prefab 不参与 XML 生成，
可随 `UI/` 一起复制。

| 文件 | 演示点 |
| :--- | :--- |
| `Source/Sample_BasicPanel.xml` | 完整玩家资料页（1920×1080）：标题栏 / 资料卡（头像环、等级章、徽章、经验条）/ 战绩 2×2 / 任务双进度 / 最近动态 / 底部双按钮 |

`Sample_BasicPanel.xml` 刻意做成“能直接上线的完整界面”，而不是最小骨架，
所以你可以把它整份复制过去当起点：改文案、改颜色、换切图即可，不用从空 XML 开始堆节点。
示例文案与 XML 注释均为英文。
它覆盖的写法包括：

* 锚点九宫格（`anchorMin/anchorMax/pivot/anchoredPosition/sizeDelta`）与拉伸节点（`offsetMin/offsetMax`）
* `Image` 的 `Sliced`（卡片 / 按钮 / 徽章）与 `Filled`（`fillMethod="Horizontal"` + `fillAmount` 进度条）
* `#RRGGBB` / `#RRGGBBAA` 与 `1,1,1,1` 两种颜色写法
* `Text` 默认字体、`fontStyle`、`alignment`、`raycastTarget="false"`
* `Button` 自动绑定同节点 `Image` 的 `targetGraphic`，以及按钮内嵌 `Label` 子节点
* 只用 `RectTransform` / `Image` / `Text` / `Button` —— **不依赖任何专业版组件**

`Art/` 里是**中性色**九宫格切图（面板底 / 主按钮 / 次按钮 / 小徽章 `pill` / 进度条 `bar_track` +
`bar_fill` / 头像环 `ring` / 柔光 `glow` / 屏幕底 `bg_screen` / 关闭图标 / 7 个单色图标），
`color` 写什么颜色就是什么颜色，所以一张图能反复当主按钮、次按钮、卡片、徽章、进度条用。
正式项目请替换成自己的 UI 切图，保持文件名与九宫格 Border 即可；样例里的卡片、徽章、进度条
都是这套图换 `color` 组合出来的，换掉这套图就整体换肤，XML 结构不用动。

> 体验版只带这一份样例。滚动列表、弹窗、页签、网格等样例依赖专业版组件
> （`ScrollRect`、各 `LayoutGroup`、`CanvasGroup`…），在 Lite 版会被跳过并提示升级，
> 因此不随包分发 —— 需要时见 Pro 包的 `Samples~/UI`。

样例 XML 没有写 `xsi:noNamespaceSchemaLocation`，避免复制后相对路径失效；
需要 IDE 补全时按 `Documentation~/UserGuide.md` 第 7 章指向你工程里的 XSD。
