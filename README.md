# UXML Prefab Lite

**XML 版式 → 一键生成干净的 UGUI Prefab。** 免费体验版，保留完整主链路：写一份可读的 XML，
插件用确定性编译器把它翻译成规范 Prefab，改一行 XML 保存即自动重建，全程不用在 Hierarchy 里拖节点。

* Unity 2021.3 LTS 及以上（验证环境 Unity 2022.3.62f3）
* UGUI / TextMeshPro（TMP 可选，未安装时自动降级到 Legacy `Text`）
* 所有脚本只在 `Editor/` 下编译：**零运行时依赖、零包体占用、零场景污染**

> English version: [`README.en.md`](README.en.md)

---

## 1. 安装

推荐通过 Unity Package Manager 接入（Unity 2021.3 LTS 及以上）：

* **菜单安装**：`Window > Package Manager` → `+` → `Add package from git URL...`，填入
  `https://github.com/heyazur/UXmlPrefabLite.git#v1.0.0?path=com.azur.uxp.lite`
* **或写入 `Packages/manifest.json`** 在 `dependencies` 中添加一行：

  ```json
  "com.azur.uxp.lite": "https://github.com/heyazur/UXmlPrefabLite.git#v1.0.0?path=com.azur.uxp.lite"
  ```

* **离线 / tarball**：从 [v1.0.0 Release](https://github.com/heyazur/UXmlPrefabLite/releases/tag/v1.0.0)
  下载 `com.azur.uxp.lite-1.0.0.tgz`，在 Package Manager 用 `Add package from tarball...` 导入；
  或在 `manifest.json` 中写本地路径 `"com.azur.uxp.lite": "file:<path>/com.azur.uxp.lite-1.0.0.tgz"`。
* **手动复制**：把 `com.azur.uxp.lite/` 目录（或解压后的 tgz）放到工程 `Assets/UXMLPrefabLite/` 下。

> 包位于仓库的 `com.azur.uxp.lite/` 子目录，因此 Git URL 必须带 `?path=com.azur.uxp.lite`。
> 固定 `#v1.0.0` 标签可避免跟随 `main` 后续变更；Lite 与 Pro 不能同时安装。

---

## 2. 五分钟跑通第一个 Prefab

1. 新建工程，导入本包（目录为 `Assets/UXMLPrefabLite/`）。
2. 在 `Assets/` 下建 `UI/Source`、`UI/Generated`、`UI/Art` 三个目录（或直接复制 `Samples~/UI` 到 `Assets/UI`）。
3. 在 `UI/Source` 新建 `MyPanel.xml`：

   ```xml
   <?xml version="1.0" encoding="utf-8"?>
   <Prefab name="MyPanel" path="Assets/UI/Generated/MyPanel.prefab">
     <Node name="Root" type="RectTransform,Image">
       <RectTransform anchorMin="0,0" anchorMax="1,1" offsetMin="0" offsetMax="0"/>
       <Image color="#1E1E1EEB"/>
       <Node name="Title" type="RectTransform,Text">
         <RectTransform anchorMin="0.5,0.85" anchorMax="0.5,0.85" sizeDelta="600,90"/>
         <Text text="Hello UI" fontSize="44" alignment="MiddleCenter" color="#FFFFFF"/>
       </Node>
       <Node name="Play" type="RectTransform,Image,Button">
         <RectTransform anchorMin="0.5,0.5" anchorMax="0.5,0.5" sizeDelta="320,110"/>
         <Image color="#3D7EFF"/>
       </Node>
     </Node>
   </Prefab>
   ```

4. 保存 → Console 出现 `[UXML Prefab] Generated 'Assets/UI/Generated/MyPanel.prefab'`。
5. 把 Prefab 拖进带 `Canvas` 的场景看效果。之后只改 XML，**不要手改生成的 Prefab**。

也可以用菜单 `Tools > UXML Prefab > Generate Window (XML to Prefab)` 手动搜索 / 批量生成。

> 想直接看“像样的成品”长什么样？导入包里的 `Samples~/UI`，生成 `Sample_BasicPanel.xml`：
> 它是一份完整玩家资料面板（标题栏 / 资料卡 / 状态徽章 / 经验条 / 战绩 2×2 / 任务进度 / 底部双按钮），
> 65 个节点、26 个 Image、33 个 Text、5 个 Button，**只用 Lite 版组件**，
> 可以整份复制过去当自己项目的起点。

---

## 3. Lite 版包含什么

| 能力 | 说明 |
| :--- | :--- |
| XML → Prefab 确定性编译 | 三阶段构建（建树 → 挂组件 → 写属性），失败不覆盖已有 Prefab |
| 保存即重建 | 监听 `Assets/UI/Source/`，防抖合并，域重载不丢任务 |
| 手动生成窗口 | 搜索 / 筛选 / 批量 / 状态（Up to date · Out of date · Not generated） |
| 只读 UI 预览窗口 | 分辨率预设、线框、热重载，渲染到 RenderTexture，不污染场景 |
| Inspector 底部预览 | 选中 XML 直接看画面 |
| XSD 校验 | 随包 Schema，结构 / 枚举层面的硬错误 |
| 界面中英双语 | 工程设置或窗口工具栏下拉切换（菜单固定英文） |
| AI 提示词包 | `AI_SPEC.md` + `Documentation~/AIPromptSpec.md` |
| 完整样例 | `Samples~/UI` 的 `Sample_BasicPanel`：玩家资料面板，65 节点，只用 Lite 组件 |
| 基础组件 | `RectTransform` `CanvasRenderer` `Image` `Text` `TextMeshProUGUI` `TextMeshPro` `Button` |

---

## 4. Lite 不含什么（Pro 版提供）

| 能力 | Pro |
| :--- | :--- |
| 三栏可视化微调工作台（层级树 / 画布拖拽吸附 / 属性检查器） | ✅ |
| 纯内存撤销 / 重做 / 回退原文 | ✅ |
| 全量交互与布局组件：`ScrollRect` `Toggle` `Slider` `Scrollbar` `Dropdown` `InputField` `EventTrigger`、`Horizontal/Vertical/GridLayoutGroup`、`LayoutElement` `ContentSizeFitter` `AspectRatioFitter`、`Mask` `RectMask2D` `CanvasGroup` `RawImage` `Shadow` `Outline` | ✅ |
| 5 类常用组合模板（列表项 / 滚动列表 / 弹窗…） | ✅ |
| AI 提示词库窗口（9 个场景模板 + 一键复制，白名单随工程生成） | ✅ |
| 模板变量 / 样式 / `Include` 片段复用 | ✅ |
| 多语言 `textKey` + 词条 CSV 导入导出 | ✅ |
| CI 批处理（生成 + XSD + PNG 快照 + 报告） | ✅ |
| 自定义组件白名单注册 | ✅ |

在 Lite 里写专业版组件不会静默失败：Console 会给出
`组件 'ScrollRect' 仅专业版支持…已跳过该组件`，其余节点照常生成。

**升级**：删掉 `Assets/UXMLPrefabLite/` 后导入 Pro 包即可，XML 与配置可直接沿用，
步骤见 Pro 包的 `Documentation~/UpgradeFromLite.md`。两个版本不要同时安装。

---

## 5. 仓库与包结构

根目录放仓库说明、安装指南与许可证；`com.azur.uxp.lite/` 是完整的 UPM 包目录，与构建输出
`dist/com.azur.uxp.lite` 逐字节一致（包含全部 `.meta`、演示场景与生成物 Prefab）：

```text
UXmlPrefabLite/
├── README.md / README.en.md             # 本文件：介绍 / 安装 / 使用说明
├── LICENSE.md / LICENSE-EN.md           # MIT 许可证（中文说明 / English）
├── .gitignore / .gitattributes
└── com.azur.uxp.lite/                   # UPM 包目录（package.json 所在处）
    ├── package.json
    ├── README.md / README.en.md
    ├── LICENSE.md / LICENSE.en.md
    ├── CHANGELOG.md
    ├── AI_SPEC.md                       # 给 AI 的机器可读规格
    ├── Third-Party Notices.txt
    ├── Documentation~/
    │   ├── UserGuide.md                 # 语法 / 预览 / 排错
    │   └── AIPromptSpec.md              # 可直接复制给 AI 的提示词
    ├── Samples~/UI/{Demo.unity,Source,Generated,Art}
    └── Editor/
        ├── Azur.UXP.Lite.Editor.asmdef
        ├── UXP.xsd
        ├── Core/                        # 转换器 / 白名单 / 配置 / 监听 / 版本边界
        ├── Localization/                # 编辑器界面文案（ed.* key）+ [LHeader] / [LTooltip]
        └── Preview/                     # 离屏渲染 + 只读预览 + Inspector 预览 + XSD 校验
```

---

## 6. 技术支持

* 排错清单：`com.azur.uxp.lite/Documentation~/UserGuide.md` 第 6 章
* 提问请附：Unity 版本、XML 片段、Console 里 `[UXML Prefab]` 开头的日志
* 反馈邮箱：azur.devlab@gmail.com

---

## 7. 授权

本资源（**UXML Prefab Lite**）以 **MIT License** 开源发布：可自由使用、修改、复制、
合并、发布、再分发与商用，只需在副本或实质性部分中保留版权声明与许可声明。

* 完整条款见仓库根目录 `LICENSE.md`（中文，含适用范围说明）与 `LICENSE-EN.md`（English），
  包内 `LICENSE.md` / `LICENSE.en.md` 为相同条款；第三方组件清单见 `Third-Party Notices.txt`（本包不含第三方内容）；
* 基于本资源产出的 XML / Prefab 归你所有，可自由用于商业项目；
* 完整版 UXML Prefab Pro 另行遵循 Unity Asset Store EULA，详见 Pro 包内 `LICENSE.md`。
