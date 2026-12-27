# UXML Prefab Lite

**XML layout → a clean UGUI prefab in one step.** This is the free edition, and it keeps the complete
core pipeline: write one readable XML file, and a deterministic compiler turns it into a proper prefab.
Edit one line, save, and the prefab rebuilds — no dragging nodes in the Hierarchy.

* Unity 2021.3 LTS or newer (validated on Unity 2022.3.62f3)
* UGUI / TextMeshPro (TMP optional — falls back to Legacy `Text` with a warning when absent)
* All scripts compile under `Editor/` only: **zero runtime dependency, zero build footprint, zero scene pollution**

> 中文版：[`README.md`](README.md)

---

## 1. Installation

Recommended: install via Unity Package Manager (Unity 2021.3 LTS or newer):

* **Menu**: `Window > Package Manager` → `+` → `Add package from git URL...`, then enter
  `https://github.com/heyazur/UXmlPrefabLite.git#v1.0.0`
* **Or add to `Packages/manifest.json`** under `dependencies`:

  ```json
  "com.azur.uxp.lite": "https://github.com/heyazur/UXmlPrefabLite.git#v1.0.0"
  ```

* **Offline / manual**: download this repository into `Assets/UXMLPrefabLite/`, or use
  `Add package from tarball...` in Package Manager with a `.tgz`.

> Pin the `#v1.0.0` tag: without it Unity tracks the latest `main` commit, which may change behavior in an existing project.
> Pro and Lite cannot be installed together — remove this package before upgrading to Pro.

---

## 2. Your first prefab in five minutes

1. Create a project and install this package as described above.
2. Create `UI/Source`, `UI/Generated` and `UI/Art` under `Assets/` — or simply copy `Samples~/UI` into `Assets/UI`.
3. Create `UI/Source/MyPanel.xml`:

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

4. Save → the Console prints `[UXML Prefab] Generated 'Assets/UI/Generated/MyPanel.prefab'`.
5. Drop the prefab onto a scene with a `Canvas`. From now on edit the XML only — **never hand-edit the generated prefab**.

You can also use `Tools > UXML Prefab > Generate Window (XML to Prefab)` to search and batch-generate.

> Want to see what a production-grade result looks like? Import `Samples~/UI` from the package and
> generate `Sample_BasicPanel.xml`: a complete player-profile panel (header bar / profile card / status
> badge / XP bar / 2×2 stats / quest progress / bottom button pair) with 65 nodes, 26 Images, 33 Texts and
> 5 Buttons. It uses Lite components only, so you can copy it wholesale as a starting point for your own project.

---

## 3. What Lite includes

| Capability | Details |
| :--- | :--- |
| Deterministic XML → prefab compilation | Three-stage build (tree → components → properties); a failed build never overwrites the existing prefab |
| Rebuild on save | Watches `Assets/UI/Source/`, debounces changes, survives domain reloads |
| Manual generate window | Search / filter / batch / status (Up to date · Out of date · Not generated) |
| Read-only preview window | Resolution presets, wireframe, hot reload; renders to a RenderTexture without touching the scene |
| Inspector preview | Select an XML and see the result at the bottom of the Inspector |
| XSD validation | Bundled schema catches structural and enum-level errors |
| Chinese / English editor UI | Switch in project settings or the window toolbar dropdown (menu paths stay English) |
| AI prompt pack | `AI_SPEC.md` + `Documentation~/AIPromptSpec.md` |
| Full sample | `Sample_BasicPanel` in `Samples~/UI`: a player-profile panel, 65 nodes, Lite components only |
| Base components | `RectTransform` `CanvasRenderer` `Image` `Text` `TextMeshProUGUI` `TextMeshPro` `Button` |

---

## 4. What Lite omits (available in Pro)

| Capability | Pro |
| :--- | :--- |
| Three-column workbench (hierarchy tree / drag-and-snap canvas / inspector) | ✅ |
| In-memory undo / redo / revert to source | ✅ |
| Full interaction and layout components: `ScrollRect` `Toggle` `Slider` `Scrollbar` `Dropdown` `InputField` `EventTrigger`, `Horizontal/Vertical/GridLayoutGroup`, `LayoutElement` `ContentSizeFitter` `AspectRatioFitter`, `Mask` `RectMask2D` `CanvasGroup` `RawImage` `Shadow` `Outline` | ✅ |
| 5 composite templates (list item / scroll list / popup, …) | ✅ |
| AI Prompt Library window (9 scenario templates, one-click copy, whitelist built from your project) | ✅ |
| Template variables / styles / `Include` fragments | ✅ |
| `textKey` localization + CSV import-export | ✅ |
| CI batch processing (generate + XSD + PNG snapshots + report) | ✅ |
| Custom component whitelist registration | ✅ |

Using a Pro-only component in Lite never fails silently: the Console reports
`组件 'ScrollRect' 仅专业版支持…已跳过该组件` and every other node is generated as usual.

**Upgrading**: delete `Assets/UXMLPrefabLite/` and import the Pro package — your XML and settings carry
over as-is. See `Documentation~/UpgradeFromLite.md` in the Pro package. Do not install both editions at once.

---

## 5. Package layout

```text
Assets/UXMLPrefabLite/
├── package.json
├── README.md                        # Chinese
├── README.en.md                     # This file (English)
├── CHANGELOG.md
├── AI_SPEC.md                       # Machine-readable spec for AI agents
├── Documentation~/
│   ├── UserGuide.md                 # Syntax / preview / troubleshooting
│   └── AIPromptSpec.md              # Ready-to-paste prompts
├── Samples~/UI/{Demo.unity,Source,Generated,Art}
└── Editor/
    ├── Azur.UXP.Lite.Editor.asmdef
    ├── UXP.xsd
    ├── Core/                        # Compiler / whitelist / settings / watcher / edition boundary
    ├── Localization/                # Editor text (ed.* keys) + [LHeader] / [LTooltip]
    └── Preview/                     # Off-screen rendering + read-only preview + Inspector preview + XSD
```

---

## 6. Support

* Troubleshooting checklist: `Documentation~/UserGuide.md`, chapter 6
* When asking for help, include: Unity version, the XML snippet, and Console lines starting with `[UXML Prefab]`
* Contact: azur.devlab@gmail.com

---

## 7. License

This asset is distributed through the Unity Asset Store, and the Lite repository on GitHub is
provided under the same terms: the **Unity Asset Store End User License Agreement (EULA)**: <https://unity.com/legal/as-terms>.
Lite applies no additional or substitute terms.

* Full terms: `LICENSE.md`; third-party components: `Third-Party Notices.txt` (this package bundles no third-party content);
* XML and prefabs you produce with this asset are yours and may be used freely in commercial projects.
