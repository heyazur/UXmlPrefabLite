# UXML Prefab Lite 使用说明

> 本文件对应**免费体验版**。若你已安装 Pro 完整版，请读 Pro 包里的 `Documentation~/UserGuide.md`
> （多出三栏编辑工作台、撤销栈、全量组件、组合模板、多语言与批处理章节）。

* **适用版本**：Unity 2021.3 LTS 及以上（验证环境 Unity 2022.3.62f3）
* **核心思想**：XML 是唯一可读真源，Prefab 是确定性的编译产物；改 XML → 保存 → 自动重建。

---

## 1. 一句话流程

> 把 XML 写进 `Assets/UI/Source/` 并保存 → 自动在 `Assets/UI/Generated/` 生成同名 `.prefab`。

不需要点菜单、不需要跑外部脚本，也**不要手改生成的 Prefab**（下次保存 XML 会被覆盖）。

手动入口两个：

* Project 窗口选中 `.xml`（可多选）→ 右键 → `Tools > UXML Prefab > Generate Prefab (Current XML)`
* 菜单 `Tools > UXML Prefab > Generate Window (XML to Prefab)`，搜索后 `Generate Selected`

---

## 2. XML 骨架

```xml
<?xml version="1.0" encoding="utf-8"?>
<Prefab name="MainMenu" path="Assets/UI/Generated/MainMenu.prefab">
  <Node name="Root" type="RectTransform,Image">
    <RectTransform anchorMin="0,0" anchorMax="1,1" offsetMin="0,0" offsetMax="0,0"/>
    <Image sprite="@Assets/UI/Art/panel_bg.png" type="Sliced" color="#FFFFFFF2"/>

    <Node name="Title" type="RectTransform,Text">
      <RectTransform anchorMin="0.5,0.9" anchorMax="0.5,0.9" sizeDelta="600,100"/>
      <Text text="Hello UI" fontSize="48" alignment="MiddleCenter" color="#FFFFFF"/>
    </Node>

    <Node name="PlayButton" type="RectTransform,Image,Button">
      <RectTransform anchorMin="0.5,0.4" anchorMax="0.5,0.4" sizeDelta="300,100"/>
      <Image sprite="@Assets/UI/Art/btn_primary.png" type="Sliced"/>
    </Node>
  </Node>
</Prefab>
```

### 2.1 根节点 `<Prefab>`

| 属性 | 必填 | 说明 |
| :--- | :--- | :--- |
| `name` | 否 | 展示名 / 缺省输出文件名 |
| `path` | 否 | 输出路径，必须在 `Assets/` 下并以 `.prefab` 结尾；缺省回退 `Assets/UI/Generated/{name}.prefab` 并告警 |

* 至少一个 `<Node>`；只有一个顶层节点时它就是 Prefab 根，多个顶层节点会自动包一层容器。
* 最终根节点名由输出文件名决定（Unity 的 `SaveAsPrefabAsset` 行为），子节点名保持 XML 里的 `name`。

### 2.2 节点 `<Node>`

| 属性 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `name` | `Node` | GameObject 名，同一父节点下必须唯一（重名会导致 Prefab fileID 不稳定） |
| `tag` | `Untagged` | 必须是工程里已存在的 Tag，未知只告警并回退 |
| `hideFlags` | `None` | 逗号分隔的 HideFlags 名，例如 `DontSaveInEditor,DontSaveInBuild` |
| `type` | （空） | 逗号分隔的组件列表；`RectTransform` 自动包含 |

组件属性写在**与组件同名的子元素**里（`<Image …/>`、`<Text …/>`）。写了该元素就会隐式挂载对应组件，
即使 `type` 里没列出来。

### 2.3 Lite 支持的组件

| 类别 | 组件 |
| :--- | :--- |
| 基础 | `RectTransform`、`CanvasRenderer`（自动补齐） |
| 显示 | `Image`、`TextMeshProUGUI`（主推）、`TextMeshPro`、`Text`（兼容） |
| 交互 | `Button` |

其它组件（`ScrollRect`、`Toggle`、`Slider`、各 LayoutGroup、`CanvasGroup`…）属于专业版能力：
Lite 会跳过并给出 `仅专业版支持` 的告警，其余节点照常生成。

### 2.4 数据类型写法

| 类型 | 示例 |
| :--- | :--- |
| `string` | `text="Hello"`（原样保留，含首尾空格） |
| `int` / `float` | `fontSize="48"`、`spacing="16.5"`（InvariantCulture） |
| `bool` | `interactable="true"` / `"1"` |
| `Vector2` / `Vector3` / `Vector4` | `sizeDelta="300,100"`、`spriteBorder="12,12,12,12"` |
| `Color` | `#RRGGBB`、`#RRGGBBAA`、`1,1,1,1`、`255,255,255,255`（任一分量 >1 时按 0~255 处理） |
| `Rect` | `rect="0,0,100,50"`（x,y,w,h） |
| `RectOffset` | `padding="24,24,24,24"`（left,right,top,bottom，单值表示四边相同） |
| 枚举 | `alignment="MiddleCenter"`、`type="Sliced"`（不区分大小写） |
| 资源引用 | `sprite="@Assets/UI/Art/btn.png"` |

资源引用必须以 `@` + `Assets/` 开头，通过 `AssetDatabase.LoadAssetAtPath` 加载（Prefab 里存的是引用，
不是字符串）。路径不存在 / 类型不符只告警并置空，Prefab 继续生成。

### 2.5 默认补全

| 场景 | 行为 |
| :--- | :--- |
| 同节点有 `Image` + `Button` | 未写 `targetGraphic` 时自动指向同节点 `Image` |
| `Text` 未指定 `font` | 自动用内置 `LegacyRuntime.ttf`（旧版本回退 `Arial.ttf`） |
| `TextMeshProUGUI` 未指定 `font` | 用 `TMP_Settings.defaultFontAsset`；TMP 未导入时该组件被跳过 |

> **Graphic 互斥**：同一节点只能挂一个 Graphic，`Text` 与 `Image` 不能共存。
> 需要“底图 + 文字”时把文字放子节点。

---

## 3. 自动监听与防抖

* 只监听 `Assets/UI/Source/` 及其子目录下的 `.xml`。
* 忽略 `.prefab`、`.meta`、`~$` 临时文件、`.` 隐藏文件、`.tmp`。
* 导入回调里不做资产保存，只入队 + `delayCall` 延迟处理；队列写进 `SessionState`，域重载不丢任务。
* 同批多个 XML 逐个执行并隔离异常，单个失败不影响其它文件。
* 删除 / 重命名源 XML **不会**自动删除已生成的 Prefab（避免误删被场景引用的资产）。

**CI 边界**：batchmode 下 `delayCall` 不保证在 `-executeMethod` 前执行，请直接调用
`Azur.UXP.UXML Prefab.Generate(path)`。

---

## 4. 预览

| 入口 | 说明 |
| :--- | :--- |
| 选中 `.xml` 的 Inspector | 底部出现 UI Preview，可切背景、看告警、看源文本 |
| `Tools > UXML Prefab > UI Preview (Read-only)` | 可停靠窗口：分辨率预设、线框、Auto reload、Follow selection |

预览复用转换器的内存构建路径：**不生成 Prefab、不改当前场景**。预览对象全部 `HideAndDontSave`，
窗口关闭或切文件即销毁，不会在 Hierarchy 里留下垃圾节点。

已知边界：

| 限制 | 说明 |
| :--- | :--- |
| 只支持 UGUI | 不渲染 UI Toolkit / SpriteRenderer / 3D 物体 |
| 静态单帧 | 不播放动画、粒子；按钮只有静态外观 |
| CanvasScaler | 预览画布是 WorldSpace Canvas，编辑器用等价换算模拟 `ScaleWithScreenSize` |
| TMP 可选 | 未导入 TMP Essentials 时 TMP 节点被跳过 |
| 图片导入设置 | `Sliced` 需要 Sprite 有 Border；`@Assets/...` 必须按 Sprite (2D and UI) 导入 |

---

## 5. 日志与错误保护

所有日志以 `[UXML Prefab]` 开头，便于 Console 过滤。

| 级别 | 场景 |
| :--- | :--- |
| `Log` | 生成成功：源 XML、输出 Prefab、耗时、节点 / 组件 / 属性 / 资源 / 告警统计 |
| `Warning` | 未知组件、未知属性、类型转换失败、资源缺失、缺 `path` 回退、兄弟节点重名 |
| `Error` | XML 语法错误、缺 `<Prefab>`、无 `<Node>`、输出路径非法、保存失败 |

**旧文件保护**：解析与全部校验都在内存里完成，任何一步失败都在写盘前终止；
只有完整构建成功才 `SaveAsPrefabAsset`，语法写坏不会破坏已有合法 Prefab。

---

## 6. 排错清单

| 现象 | 可能原因 | 处理 |
| :--- | :--- | :--- |
| 保存后没生成 | XML 不在 `Assets/UI/Source/`；或脚本编译报错导致监听器未加载 | 看 Console 编译错误；把文件放进 `Source/`；用生成窗口手动试一次 |
| 右键没有生成菜单 | 当前选择不是 `.xml`；或 Editor 脚本编译失败 | 选中 XML 再看；查编译错误 |
| 生成窗口列表为空 | XML 未被导入为 TextAsset；刚新建未刷新 | 等导入完成，点 `Refresh` |
| `Error: invalid output path` | `path` 不在 `Assets/`、不是 `.prefab`、含 `..` | 改成 `Assets/UI/Generated/X.prefab` |
| `Warning: component 'ScrollRect' is only supported in the Pro edition` | 用了 Pro 组件 | 删掉该组件，或升级 Pro |
| 图片是白块 | `@` 路径错；未按 Sprite 导入；`Sliced` 无 Border | 检查路径大小写；Texture Type 设为 Sprite；设置 Border |
| 某节点只有底图没有文字 | 同节点同时挂了 `Image` 和 `Text` | 把文字放到子节点 |
| 文字不显示 | 未指定字体且内置字体加载失败；TMP 未导入 Essentials | 看告警；TMP 需导入 Essentials |
| 按钮点不动 | Prefab 只是 UI 子树，场景缺 `Canvas` / `GraphicRaycaster` / `EventSystem` | 在场景端补全 |

---

## 7. XSD 校验与 IDE 补全

`Editor/UXP.xsd` 随包分发，覆盖根元素结构、组件白名单、常用属性与枚举。

* 手动校验：`Tools > UXML Prefab > Validate XML Schema`（有选中校验选中项，否则校验整个源目录）
* IDE 关联：在 XML 根节点写

  ```xml
  xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
  xsi:noNamespaceSchemaLocation="../UXMLPrefabLite/Editor/UXP.xsd"
  ```

  相对路径按你的实际目录调整；转换器会忽略这两个属性，不产生告警。
* Schema 与转换器冲突时以**转换器实际运行结果**为准，Schema 只是编辑期护栏。

---

## 8. 给 AI 用

把 `AI_SPEC.md`（机器可读规格）+ `Documentation~/AIPromptSpec.md`（提示词）+ `Samples~/UI/Source/*.xml`
一起交给 AI，让它只输出 XML；保存到 `Assets/UI/Source/` 即自动生成。
**注意**：给 Lite 生成时要把提示词里的组件白名单限制为
`RectTransform / Image / TextMeshProUGUI / Text / Button`。

`Samples~/UI/Source/Sample_BasicPanel.xml` 建议一并喂给 AI —— 它是一份只用 Lite 组件的完整面板
（65 节点），比文字规则更能让 AI 照抄写法：锚点怎么算、九宫格怎么切、进度条怎么用 `Image.Filled`、
按钮里的 `Label` 怎么摆，都能直接对照。

---

## 9. 升级到 Pro

Pro 版在此之上提供：三栏可视化微调（拖拽即回写 XML）、纯内存撤销 / 重做、全量交互与布局 / 滚动组件、
5 类常用组合模板、模板变量与 `Include`、多语言词条表、CI 批处理、自定义组件注册。

升级只需删掉 `Assets/UXMLPrefabLite/` 后导入 Pro 包 —— XML 语法完全一致，已有 XML 无需改动。
