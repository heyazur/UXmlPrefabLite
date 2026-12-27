# AIPromptSpec（Lite 版）—— 可直接复制给 AI 的提示词

Lite 版只支持基础组件，下面的提示词已把白名单收紧到 Lite 范围。
机器可读的完整规格见 `../AI_SPEC.md`，Schema 在 `Editor/UXP.xsd`。

---

## 1. 从截图生成初版 UI XML（Lite）

```text
你是 Unity UGUI 版式架构师。请根据我提供的 UI 截图，生成“初版 UI XML”。
只输出一个合法 XML 代码块，不要解释、不要额外的 Markdown。

【组件白名单（严格限制）】
- 只能使用：RectTransform, Image, TextMeshProUGUI（TMP 缺失时可退回 Text）, Button
- 允许的组件子元素：<RectTransform/> <Image/> <TextMeshProUGUI/> <Text/> <Button/>
- 不要使用 ScrollRect / Toggle / Slider / 任何 LayoutGroup / CanvasGroup / Mask / Dropdown / InputField

【结构原则】
1. 层级：全屏背景 → 主面板容器 → 顶部标题（+ 关闭按钮）→ 中间内容区 → 底部按钮区。
2. 根节点固定写成 <Prefab name="<Name>" path="Assets/UI/Generated/<Name>.prefab">，恰好一个顶层 <Node>。
3. 组件用逗号列表声明：type="RectTransform,Image,Button"；属性写在同名子元素里。
4. 固定尺寸节点写 sizeDelta + anchoredPosition；拉伸节点写 anchorMin="0,0" anchorMax="1,1"
   并配合 offsetMin/offsetMax，不要混用。
5. 颜色用 #RRGGBB 或 #RRGGBBAA。图片只能引用 @Assets/UI/Art/ 下已存在的文件，
   不确定就写纯色 Image（不带 sprite）。
6. 同一节点只能挂一个 Graphic：文字与底图必须分节点（文字放子节点）。
7. 不要写 onClick 等事件绑定，不要写业务脚本组件；name 全文档唯一（跨分支重名会让 Prefab fileID 不稳定）。
8. 由于没有 LayoutGroup，列表类内容请用固定 sizeDelta + 等差 anchoredPosition 手工排布，
   最多排 3 个代表性条目。

【截图】
（在此粘贴或上传图片）

输出：仅 XML。
```

---

## 2. 在现有 XML 上做局部迭代

```text
下面是当前 XML 版式。请在保留原有层级、命名和组件的前提下按要求修改，返回完整 XML，
不要省略未改动节点，不要输出解释。

【修改要求】
（在此填写修改内容）

【当前 XML】
<!-- 在此粘贴现有 XML -->
```

---

## 3. 常见失败模式（Lite）

| AI 输出 | 结果 | 修正 |
| :--- | :--- | :--- |
| 用了 `ScrollRect` / `VerticalLayoutGroup` | 该组件被跳过，告警“仅专业版支持” | 改成固定坐标手工排布，或升级 Pro |
| 同一节点写 `type="RectTransform,Image,Text"` | 文字被跳过（Graphic 互斥） | 文字放子节点 |
| 拉伸节点只写 `sizeDelta` | 尺寸不受控 | 拉伸必须 `anchorMin/anchorMax` + `offsetMin/offsetMax` |
| 自定义根标签 `<Root>` / `<Panel>` | 根校验失败，不生成 | 只用 `<Prefab>` / `<Node>` |
| 引用不存在的切图 | 告警 + 属性置空 | 只引用已存在文件或改用纯色 |

---

## 4. 生成后自检

1. `Tools > UXML Prefab > Validate XML Schema` 查结构错误。
2. 选中 XML 看 Inspector 底部预览，或打开 `UI 预览（只读）` 切分辨率检查拉伸表现。
3. 需要拖拽微调位置 / 尺寸，请升级 Pro 版（Lite 无可视化编辑）。
