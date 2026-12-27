// Menu path constants: Tools entries and the Assets context-menu entries.
//
// Menu paths are compile-time constants and cannot follow the editor UI language,
// so they are always English. The editor UI itself still follows the language
// selected in Project Settings > UXML Prefab.

namespace Azur.UXP
{
    /// <summary>
    /// 菜单路径常量集合：集中定义 Tools 菜单与 Assets 右键菜单的入口，供各处 [MenuItem] 复用。
    /// 菜单路径是编译期常量、无法跟随编辑器语言，因此固定使用英文。
    /// </summary>
    public static class UXPMenu
    {
        public const string ToolsRoot = "Tools/UXML Prefab";
        public const string ContextRoot = "Assets/UXML Prefab";

        // Tools menu
        public const string GenerateWindow = ToolsRoot + "/Generate Window (XML to Prefab)";
        public const string PreviewReadOnly = ToolsRoot + "/UI Preview (Read-only)";
        public const string PreviewEditor = ToolsRoot + "/UI Preview & Edit (Two-way Write-back)";
        public const string ValidateSchema = ToolsRoot + "/Validate XML Schema";
        public const string PromptLibrary = ToolsRoot + "/AI Prompt Library (Copy to Clipboard)";
        public const string PromptExportConfig = ToolsRoot + "/Export AI Prompt Config";
        public const string Settings = ToolsRoot + "/Settings";
        public const string LocalizationExport = ToolsRoot + "/Localization/Export Keys CSV";
        public const string LocalizationValidate = ToolsRoot + "/Localization/Validate Coverage";
        public const string BatchPipeline = ToolsRoot + "/Batch/Generate All + XSD + PNG Snapshots";
        public const string SelfTestPipeline = ToolsRoot + "/Self-Test/Pipeline (Build, Idempotent, Preview)";
        public const string SelfTestPreviewEditor = ToolsRoot + "/Self-Test/Preview Editor (Write-back, Undo, Reentrancy)";
        public const string SelfTestAdvanced = ToolsRoot + "/Self-Test/Advanced (Components, Templates, Undo)";

        // Assets context menu
        public const string ContextGenerate = ContextRoot + "/Generate Prefab (Current XML)";
        public const string ContextValidate = ContextRoot + "/Validate XML Schema";
        public const string ContextPreview = ContextRoot + "/Preview UI (Read-only)";
        public const string ContextEdit = ContextRoot + "/Edit UI (Two-way Write-back)";
    }
}
