# Changelog

本文件格式参考 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，
版本号遵循语义化版本（MAJOR.MINOR.PATCH）。

## [1.0.0] - 2026-12-12

首个上架版本。核心链路：**XML 版式 → 离屏预览 → 确定性生成 UGUI Prefab**，
配套三栏可视化微调、格式无损回写、纯内存撤销、组合模板、多语言与 CI 批处理。

### Added

- **补充演示场景。** 新增 `Samples~/UI/Demo.unity`（带 `.unity.meta`）以及随示例分发的
  `Samples~/UI/Generated/Sample_BasicPanel.prefab`（带 `.prefab.meta`）：场景中已挂载由
  `Source/Sample_BasicPanel.xml` 生成的 `Sample_BasicPanel`，并保留默认隐藏的 Setup steps 面板；
  打包脚本同步保留 `.unity.meta` / `.prefab.meta`，满足 Asset Store 的 Check Demo Scenes 校验。

**生成主链路**

- 三阶段确定性构建（树 → 组件 → 属性），同一份 XML 反复生成得到字节一致的 Prefab；
  节点名参与 fileID 分配，因此要求**全文档唯一**（习惯做法是子节点名带父级前缀）。
- 保存 XML 即触发防抖重建；校验失败**中止并且不覆盖**已有 Prefab，旧资产保持原样。
- 生成前走 XSD 校验；`<Style>` 内的 `$var` / `${var}` 模板变量在 `fontSize`、`color`、
  向量、Rect、RectOffset 等属性上均放行。
- 输出路径拒绝任何含 `..` 的写法，避免生成到声明目录之外。

**预览与编辑**

- 离屏预览：多分辨率、线框、安全区、热重载；Inspector 底部实时预览。
- 三栏工作台（Pro）：层级树 + 拖拽吸附画布 + 属性检查器，所有修改**格式无损回写**原始 XML，
  并支持纯内存撤销 / 重做。
- 组件属性悬停提示随界面语言切换，标签保持英文技术名。

**复用与本地化**

- 组合模板、模板变量 / 样式 / `Include` 片段复用。
- `textKey` 多语言词条表，支持 CSV 导入导出；运行时 `textKey` 与编辑器词表互斥防护。
- 编辑器界面中英双语；词表、AI 提示词正文均为**随包 JSON**，不再硬编码在 C# 数据表里。
- Project Settings 面板可配置提示词目录，每种语言一份 `<语言>.prompt.json`，
  存在时整份替换该语言条目，解析失败回退默认并告警。

**AI 协作**

- AI 提示词库窗口（Pro）：9 个场景模板（识图出初版 / 滚动列表 / 网格列表 / 局部迭代 /
  弹窗骨架 / 表单控件 / 页签分栏 / 模板变量与 Include / 修复排错），一键复制；
  组件白名单取自**当前工程**，换工程后文案自动跟上。
- 机器可读规格 `AI_SPEC.md` + `Documentation~/AIPromptSpec.md`，含白名单、属性写法、
  `@` / `@ref:` 引用、示例与错误清单。

**工程化**

- Lite（免费体验版）与 Pro（完整版）共用同一份核心源码，差异收敛在
  `UXPEdition`（能力边界）与 `UXPFeatures`（构建扩展点）两个文件；
  `Tools/build-packages.ps1` 从真源物理裁剪出 Lite 包。
- `Tools/compile-check.ps1` 不启动 Unity 即可做整包编译校验，支持 `-SourceRoot` / `-OutName`。
- CI 批处理（Pro）：批量生成并输出 Markdown 报告。
- 内置自验收：生成幂等性、样例内容、本地化、提示词库、菜单与接线。

**样例**

- 15 份 XML 样例统一 1920×1080 设计分辨率，文案全英文，可直接出图；
  `Documentation~/Images/` 提供每份样例的渲染快照与总览图。
- 中性色九宫格切图（面板 / 按钮 / 徽章 / 进度条轨道与填充 / 头像环 / 柔光 / 图标），
  同一张图配不同 `color` 即可复用作主次按钮、卡片、徽章与进度条。
- `Sample_BasicPanel` 为完整玩家资料页，且**只用 Lite 白名单组件**，两版都能直出。

### Notes

- 仅 `Editor` 平台编译，零运行时依赖、零包体占用；未安装 TMP 时自动降级到 Legacy `Text` 并提示。
- Pro 与 Lite 不能同时装入同一工程（同命名空间 `Azur.UXP`、同类型名）。
- 依赖 `com.unity.ugui`；`com.unity.textmeshpro` 为可选。
