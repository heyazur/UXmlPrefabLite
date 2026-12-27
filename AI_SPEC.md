> **Lite 体验版说明**：本文是完整规格（含专业版组件）。Lite 版实际可用组件只有
> `RectTransform` / `CanvasRenderer` / `Image` / `Text` / `TextMeshProUGUI` / `TextMeshPro` / `Button`；
> 其余组件会被跳过并提示升级。给 Lite 生成 XML 时，请按 `Documentation~/AIPromptSpec.md` 里收紧后的白名单来写。
# UXML Prefab — AI 生成规格（AI_SPEC）

> **给 AI 的唯一入口。** 如果你是 AI 代理，只需读本文件 + 同目录的 `UXP.xsd` + `Assets/UI/Source/*.xml` 样例，即可生成合法的 XML。
>
> 本文件是**规格真相**；`README.md` 面向人，`UXP.xsd` 面向 IDE 校验。三者冲突时以**转换器的实际运行结果**为准。

---

## 1. 你的任务

产出一个 `.xml` 文件，转换器会把它编译成 UGUI Prefab。你**只写 XML**，不写 C#、不写事件绑定、不手改 Prefab YAML。

输出路径约定（第三方工程里通常已存在）：

- XML 输入：`Assets/UI/Source/<Name>.xml`
- Prefab 输出：由根节点 `path` 指定，通常 `Assets/UI/Generated/<Name>.prefab`

---

## 2. 骨架（必须遵守）

```xml
<?xml version="1.0" encoding="utf-8"?>
<Prefab name="MainMenu" path="Assets/UI/Generated/MainMenu.prefab">
  <Node name="Root" type="RectTransform,Image">
    <RectTransform anchorMin="0,0" anchorMax="1,1" offsetMin="0,0" offsetMax="0,0"/>
    <Image color="#FFFFFFFF"/>
    <!-- 子节点继续嵌套 <Node> -->
  </Node>
</Prefab>
```

硬性规则：

1. 根元素必须是 `<Prefab>`（大小写不敏感），且**至少有一个**直接 `<Node>` 子元素，否则报错、不生成。
2. 根节点只有 `name` 和 `path` 两个有效属性；其他属性会被忽略并产生 Warning。
   - `path` 必须在 `Assets/` 下、以 `.prefab` 结尾、**不含 `..`**，否则报错、不生成。
   - 省略 `path` 时回退到 `Assets/UI/Generated/{name 或 xml 文件名}.prefab`，并产生 Warning。
   - Unity 会用输出文件名重命名根 GameObject；XML 里根 `<Node name>` 不决定最终根名，子节点名称保持原样。
3. 只有**一个**顶层 `<Node>` 时它就是 Prefab 根；**多个**顶层 `<Node>` 时转换器自动包一层容器（用 `name` 或 `PrefabRoot`），层级不丢。
4. `<Node name>` 全文档唯一（不只是同一父节点下）。重名会让 Unity 分配不稳定的 Prefab fileID，
   同一份 XML 两次生成的 YAML 字节不一致；`@ref:` 引用也会产生歧义。
   习惯做法：子节点名带上父节点前缀，如 `QuestPlayName` / `QuestPlayCount`，而不是两个都叫 `Name` / `Count`。
5. `<Prefab>` 下除 `<Node>` 外的元素会被忽略并警告；`<Node>` 下只放 `<Node>` 或组件元素。
6. schema 提示属性可以写、也可以不写；转换器会忽略 `xmlns` 与 `xsi:noNamespaceSchemaLocation`/`xsi:schemaLocation`，不产生 Warning。

---

## 3. `<Node>` 的属性

| 属性 | 默认 | 说明 |
| :--- | :--- | :--- |
| `name` | `Node` | GameObject 名称；同级唯一。 |
| `type` | 空 | 逗号分隔的组件类型列表，例如 `RectTransform,Image,Button`。`RectTransform` 总是自动包含，可省略不写。 |
| `tag` | `Untagged` | 必须是工程 Tag Manager 里已存在的标签；未知标签只警告并回退。 |
| `hideFlags` | `None` | `HideFlags` 枚举名，多个用逗号分隔，如 `DontSaveInEditor,DontSaveInBuild`。**不要写** `HideAndDontSave` / `HideInHierarchy`，否则节点可能不进 Prefab。 |

其他属性（如 `active`）会被忽略并警告。

组件挂载有两条路径，**都生效且自动去重**：

- `type="..."` 里列出；
- 写成同名子元素（如 `<Image .../>`）会**隐式挂载**对应组件，即使 `type` 里没写。

组件挂载顺序：`type` 列表顺序 → 子元素出现顺序。`Text`/`Image` 依赖的 `CanvasRenderer` 由 Unity 自动补齐，不要手写。

---

## 4. 组件白名单（唯一权威表）

以下名称均**大小写不敏感**；括号中是可用别名/完整类型名。不在表里的组件会被跳过并警告，**不会**让 Prefab 生成失败。

### 基础与显示
`RectTransform`（核心，自动挂）、`CanvasRenderer`（核心，自动补）、`Image`、`RawImage`、`Text`（兼容，建议 TMP）、`Shadow`、`Outline`、`Mask`、`RectMask2D`（别名 `Mask2D`）、`CanvasGroup`
可选 TMP（需安装 TextMeshPro）：`TextMeshProUGUI`（别名 `TMP`、`TMP_Text`、`TMPText`、`TMPro.TextMeshProUGUI`）、`TextMeshPro`（别名 `TMP_TextWorld`、`TMPro.TextMeshPro`）

### 交互类
`Button`、`Toggle`、`ToggleGroup`（别名 `Toggle Group`）、`Slider`、`Scrollbar`、`Selectable`、`EventTrigger`
兼容：`Dropdown`（建议 `TMP_Dropdown`）、`InputField`（建议 `TMP_InputField`）
可选 TMP：`TMP_Dropdown`（`TMPro.TMP_Dropdown`）、`TMP_InputField`（`TMPro.TMP_InputField`）

### 布局类
`HorizontalLayoutGroup`、`VerticalLayoutGroup`、`GridLayoutGroup`、`LayoutElement`、`ContentSizeFitter`（别名 `Fitter`）、`AspectRatioFitter`

### 滚动与列表
`ScrollRect`（别名 `ScrollView`、`ScrollList`、`Scroll`）

> **Graphic 互斥**：同一节点只能挂一个 `Graphic` 派生组件（`Text`/`Image`/`RawImage`/`TextMeshProUGUI` 等）。需要"底图 + 文字"时，把文字放到**子节点**。冲突组件会被跳过并警告。

---

## 5. 属性值写法

属性按"组件类型 + 公开可写属性/字段"反射赋值，名称**大小写不敏感**，优先属性其次字段。找不到的成员/类型只会警告并忽略，不中断生成。

| 类型 | 写法示例 | 规则 |
| :--- | :--- | :--- |
| `string` | `text="Hello"` | 原样保留（含首尾空格）。 |
| `int` / `long` | `fontSize="48"` | InvariantCulture 整数。 |
| `float` / `double` | `spacing="16.5"` | InvariantCulture 浮点。 |
| `bool` | `interactable="true"` / `"1"` / `"false"` / `"0"` | `true/false/1/0`。 |
| `Vector2` | `sizeDelta="300,100"` | 2 个逗号分隔数。 |
| `Vector3` | `localScale="1,1,1"` | 3 个逗号分隔数。 |
| `Vector4` | `spriteBorder="4,4,4,4"` | 4 个逗号分隔数。 |
| `Vector2Int` / `Vector3Int` | `cellSize="2,2"` | 2/3 个逗号分隔整数。 |
| `Rect` | `rect="0,0,100,50"` | `x,y,width,height`。 |
| `RectOffset` | `padding="24,24,24,24"` 或 `padding="24"` | 4 个整数 `left,right,top,bottom`；单值表示四边相同。 |
| `Color` | `color="#RRGGBB"` / `"#RRGGBBAA"` / `"1,1,1,1"` / `"255,255,255,255"` / `"#RGB"` | Hex 走 `ColorUtility.TryParseHtmlString`；数值任一分量 `>1` 则整体按 0~255 除以 255。 |
| `Color32` | `color="255,255,255,255"` | 0~255 字节，3 或 4 分量。 |
| 枚举 | `alignment="MiddleCenter"`、`type="Sliced"`、`horizontalFit="PreferredSize"` | `Enum.Parse`，不区分大小写。 |
| 资源引用 | `sprite="@Assets/.../img.png"` | 见 §6。 |
| 节点引用 | `content="@ref:Content"` | 见 §7。 |

**不支持**：`AnimationCurve`、`ColorBlock`、数组/列表、事件绑定（`onClick` 等）。写了只会被警告忽略。

---

## 6. 资源引用 `@`

以 `@` 开头、后接以 `Assets/` 开头的项目内路径（正/反斜杠均可）：

```xml
<Image sprite="@Assets/UI/Art/panel_bg.png" type="Sliced"/>
```

- 安全限制：必须在 `Assets/` 下，且**不能含 `..`**；否则警告并置空。
- 目标类型支持 `Sprite`、`Texture2D`、`Font`、`Material`、`AudioClip` 等所有 Unity 资源类型。
- `Sprite` 有子资源兜底：纹理以 Sprite 子资源导入时也能取到主 Sprite。
- 资源不存在/类型不符 → 警告、属性置空，Prefab 仍生成。
- `.png` 必须按 **Sprite (2D and UI)** 导入；`Sliced` 需要设置 Border。

---

## 7. 跨节点引用 `@ref:` 与自动绑定

显式引用（全部节点建好后统一解析）：

```xml
<ScrollRect viewport="@ref:Viewport" content="@ref:Viewport/Content"/>
<Button targetGraphic="@ref:Image"/>
```

- 写法：`@ref:节点名` 或 `@ref:父节点/子节点`（按 GameObject 名匹配，大小写不敏感）。
- 解析不到 → 警告、属性留空，不中断生成。

**命名约定自动绑定**（未显式写对应属性时生效）：

| 组件 | 自动绑定到 |
| :--- | :--- |
| `Button.targetGraphic` | 同节点 `Image` |
| `Toggle.targetGraphic` | 同节点 `Image` |
| `Toggle.graphic` | 名为 `Checkmark` / `Check` / `On` 的后代 `Graphic` |
| `Slider.fillRect` | 名为 `Fill` / `Fill Area` 的后代 |
| `Slider.handleRect` | 名为 `Handle` / `Handle Slide Area` 的后代 |
| `Scrollbar.handleRect` | 名为 `Handle` / `Handle Slide Area` 的后代 |
| `ScrollRect.viewport` | 名为 `Viewport` 的后代；兜底为带 `RectMask2D`/`Mask` 的子节点，再兜底第一个子节点 |
| `ScrollRect.content` | `Viewport` 下名为 `Content` 的后代；兜底为 `Viewport` 第一个子节点 |
| `Dropdown` / `TMP_Dropdown` | 按 Unity 命名约定自动绑定模板/内容 |
| `InputField` / `TMP_InputField` | 按 Unity 命名约定自动绑定文本/占位符 |

显式写 `@ref:` 的属性优先级高于自动绑定。

---

## 8. 常用枚举候选值

这些是 IDE 补全用的常用值；转换器实际用 `Enum.Parse`，**任何该枚举的合法成员名都可写**（不区分大小写），下表只是最常用集合。

- `TextAnchor`（原生 `Text.alignment`）：`UpperLeft` `UpperCenter` `UpperRight` `MiddleLeft` `MiddleCenter` `MiddleRight` `LowerLeft` `LowerCenter` `LowerRight`
- TMP 对齐：`TopLeft` `Top` `TopRight` `Left` `Center` `Right` `BottomLeft` `Bottom` `BottomRight` `BaselineLeft` `Baseline` `BaselineRight` `MidlineLeft` `Midline` `MidlineRight` `CaplineLeft` `Capline` `CaplineRight`
- `FontStyle`：`Normal` `Bold` `Italic` `BoldAndItalic`（TMP 另有 `Underline` `LowerCase` `UpperCase` `SmallCaps` `Strikethrough` `Superscript` `Subscript` `Highlight`）
- `Image.Type`：`Simple` `Sliced` `Tiled` `Filled`
- `Image.FillMethod`：`Horizontal` `Vertical` `Radial90` `Radial180` `Radial360`
- `Selectable.Transition`：`None` `ColorTint` `SpriteSwap` `Animation`
- `ContentSizeFitter.FitMode`：`Unconstrained` `MinSize` `PreferredSize`
- `GridLayoutGroup.Corner`：`UpperLeft` `UpperRight` `LowerLeft` `LowerRight`
- `GridLayoutGroup.Axis`：`Horizontal` `Vertical`
- `GridLayoutGroup.Constraint`：`Flexible` `FixedColumnCount` `FixedRowCount`

---

## 9. 常用属性速查

按组件列出高频属性（完整集合由反射决定，可写任意公开可写成员；未列出的属性写错只会警告）。

| 组件 | 常用属性 |
| :--- | :--- |
| `RectTransform` | `anchorMin` `anchorMax` `pivot` `sizeDelta` `anchoredPosition` `offsetMin` `offsetMax` `localScale` `localRotation` |
| `Image` | `sprite` `color` `type` `fillMethod` `fillAmount` `preserveAspect` `raycastTarget` |
| `RawImage` | `texture` `color` `uvRect` `raycastTarget` |
| `Text` | `text` `font` `fontSize` `color` `alignment` `fontStyle` `raycastTarget` |
| `TextMeshProUGUI` | `text` `fontSize` `color` `alignment` `fontStyle` `raycastTarget` |
| `Button` | `interactable` `transition` `targetGraphic`(ref) |
| `Toggle` | `isOn` `interactable` `transition` `graphic`(ref) `group`(ref) |
| `ToggleGroup` | `allowSwitchOff` |
| `Slider` | `minValue` `maxValue` `value` `wholeNumbers` `direction` `interactable` `fillRect`(ref) `handleRect`(ref) |
| `Scrollbar` | `value` `size` `numberOfSteps` `direction` `interactable` `handleRect`(ref) |
| `ScrollRect` | `horizontal` `vertical` `movementType` `elasticity` `inertia` `decelerationRate` `scrollSensitivity` `viewport`(ref) `content`(ref) |
| `CanvasGroup` | `alpha` `interactable` `blocksRaycasts` `ignoreParentGroups` |
| `Horizontal/VerticalLayoutGroup` | `spacing` `padding` `childAlignment` `childControlWidth` `childControlHeight` `childForceExpandWidth` `childForceExpandHeight` |
| `GridLayoutGroup` | `cellSize` `spacing` `constraint` `constraintCount` `padding` `childAlignment` `startCorner` `startAxis` |
| `LayoutElement` | `ignoreLayout` `minWidth` `minHeight` `preferredWidth` `preferredHeight` `flexibleWidth` `flexibleHeight` |
| `ContentSizeFitter` | `horizontalFit` `verticalFit` |
| `AspectRatioFitter` | `aspectMode` `aspectRatio` |
| `Shadow` / `Outline` | `effectColor` `effectDistance` `useGraphicAlpha` |
| `Mask` | `showMaskGraphic` |
| `RectMask2D` | `padding` |

---

## 10. 默认补全

| 场景 | 行为 |
| :--- | :--- |
| 同节点同时有 `Image` 与 `Button` | 未写 `targetGraphic` 时自动把同节点 `Image` 赋给 `Button.targetGraphic`。 |
| 原生 `Text` 未指定 `font` | 自动赋内置字体 `LegacyRuntime.ttf`（旧版回退 `Arial.ttf`）。 |
| `TextMeshProUGUI` / `TextMeshPro` 未指定 `font` | 自动取 `TMP_Settings.defaultFontAsset`；取不到保持 TMP 默认行为。 |
| `type` 未写 `RectTransform` | 自动创建 RectTransform。 |

---

## 11. 完整示例（可直接复制）

### 11.1 基础面板

```xml
<?xml version="1.0" encoding="utf-8"?>
<Prefab name="MainMenu" path="Assets/UI/Generated/MainMenu.prefab">
  <Node name="Root" type="RectTransform,Image">
    <RectTransform anchorMin="0,0" anchorMax="1,1" offsetMin="0,0" offsetMax="0,0"/>
    <Image sprite="@Assets/UI/Art/panel_bg.png" type="Sliced" color="#FFFFFFF2"/>

    <Node name="Title" type="RectTransform,TextMeshProUGUI">
      <RectTransform anchorMin="0.5,0.9" anchorMax="0.5,0.9" pivot="0.5,0.5" sizeDelta="600,100"/>
      <TextMeshProUGUI text="Main Menu" fontSize="48" alignment="Center" color="#FFFFFF"/>
    </Node>

    <Node name="PlayButton" type="RectTransform,Image,Button">
      <RectTransform anchorMin="0.5,0.4" anchorMax="0.5,0.4" pivot="0.5,0.5" sizeDelta="300,100"/>
      <Image sprite="@Assets/UI/Art/btn_primary.png" type="Sliced" color="1,1,1,1"/>
      <Button interactable="true"/>
      <Node name="Label" type="RectTransform,TextMeshProUGUI">
        <RectTransform anchorMin="0,0" anchorMax="1,1" offsetMin="0,0" offsetMax="0,0"/>
        <TextMeshProUGUI text="Play" fontSize="32" alignment="Center" color="#FFFFFF"/>
      </Node>
    </Node>
  </Node>
</Prefab>
```

### 11.2 滚动列表（命名约定自动绑定）

```xml
<?xml version="1.0" encoding="utf-8"?>
<Prefab name="ItemList" path="Assets/UI/Generated/ItemList.prefab">
  <Node name="ScrollView" type="RectTransform,Image,ScrollRect">
    <RectTransform anchorMin="0.5,0.5" anchorMax="0.5,0.5" sizeDelta="720,480"/>
    <Image color="#1B2130FF"/>
    <ScrollRect horizontal="false" vertical="true"/>

    <Node name="Viewport" type="RectTransform,Image,RectMask2D">
      <RectTransform anchorMin="0,0" anchorMax="1,1" offsetMin="0,0" offsetMax="0,0"/>
      <Image color="#FFFFFF00"/>
      <RectMask2D/>

      <Node name="Content" type="RectTransform,VerticalLayoutGroup,ContentSizeFitter">
        <RectTransform anchorMin="0,1" anchorMax="1,1" pivot="0.5,1" sizeDelta="0,0"/>
        <VerticalLayoutGroup spacing="12" padding="12,12,12,12"
                             childControlWidth="true" childControlHeight="false"
                             childForceExpandWidth="true" childForceExpandHeight="false"/>
        <ContentSizeFitter horizontalFit="Unconstrained" verticalFit="PreferredSize"/>
      </Node>
    </Node>
  </Node>
</Prefab>
```

---

## 12. 常见错误清单

- 根节点不是 `<Prefab>` / 没有 `<Node>` → **硬错误**，不生成。
- `path` 不在 `Assets/` 下、不是 `.prefab`、含 `..` → **硬错误**，不生成。
- 同一节点同时写 `Text` 和 `Image` → Graphic 互斥，其中一个被跳过。
- 兄弟 `<Node>` 重名 → Prefab fileID 不稳定，警告。
- 组件名拼错 / 不在白名单 / TMP 未装 → 跳过 + 警告。
- 属性名拼错 / 类型不可写 / 值格式错 → 忽略 + 警告。
- `Sliced` 图片没设 Border、`.png` 没按 Sprite 导入 → 白块。
- `hideFlags="HideAndDontSave"` → 节点可能不进 Prefab。

---

## 13. 生成提示词（可直接给用户）

```text
你是 Unity UGUI 布局工程师。只输出一份可直接保存到
Assets/UI/Source/<Name>.xml 的精简 XML，不要输出解释。

先读插件目录里的 AI_SPEC.md，严格遵守其中的骨架、白名单、属性写法、
@ 资源引用、@ref 节点引用、命名约定自动绑定和完整示例。

约束：
1. 根节点 <Prefab name="<Name>" path="Assets/UI/Generated/<Name>.prefab">，
   恰好一个顶层 <Node>。
2. 只用 AI_SPEC.md 第 4 节白名单里的组件；文字优先 TextMeshProUGUI（项目未装 TMP 时用 Text）。
3. 每个 <Node> 用 type="RectTransform,Image,Button" 声明组件，属性写在同名子元素里。
4. 所有 RectTransform 显式写 anchorMin / anchorMax；固定尺寸再写 sizeDelta + anchoredPosition，
   拉伸节点写 offsetMin / offsetMax。
5. 颜色用 #RRGGBB 或 #RRGGBBAA，不要 0~255 与 0~1 混写。
6. 图片只引用实际存在的资源；不确定就用纯色 Image。
7. 不写 onClick 等事件绑定；不写业务脚本组件；同一父节点下 name 唯一。
8. 需要跨节点引用用 @ref:节点名；ScrollRect / Toggle / Slider 用命名约定自动绑定。

面板需求：
<在这里写 UI 需求>

输出：仅 XML。
```

