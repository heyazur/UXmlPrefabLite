// 把 UGUI 树渲染成 RenderTexture：对象放在当前 Scene 并标记 HideAndDontSave，
// 因为 Unity 的 PreviewScene 不参与 UGUI Canvas 批处理。

using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Azur.UXP
{
    /// <summary>
    /// 离屏 UGUI 预览渲染器：在当前 Scene 中搭建相机与 WorldSpace 画布，
    /// 把接管进来的 UGUI 树渲染到 RenderTexture，供预览窗口与 Inspector 显示。
    /// 临时对象全部标记 HideAndDontSave，只读，不写盘也不影响生成结果。
    /// </summary>
    public sealed class UXPPreviewRenderer : IDisposable
    {
        Scene _scene;
        Camera _camera;
        Canvas _canvas;
        RectTransform _canvasRect;
        RectTransform _content;
        GameObject _contentInstance;
        GameObject _cameraObject;
        GameObject _canvasObject;
        RenderTexture _texture;

        int _width;
        int _height;
        float _scaleFactor = 1f;
        UXPBackground _background = UXPBackground.Dark;
        bool _disposed;
        bool _sceneChanged;

        public UXPPreviewRenderer(int width, int height, UXPBackground background)
        {
            width = Mathf.Clamp(width, 16, 4096);
            height = Mathf.Clamp(height, 16, 4096);

            // PreviewScene 不参与 UGUI Canvas 批处理，因此放在当前 Scene，
            // 但全部标记 HideAndDontSave，避免出现在 Hierarchy 或被保存。
            _scene = SceneManager.GetActiveScene();
            if (!_scene.IsValid())
            {
                throw new InvalidOperationException("No active Unity scene is available for the XML UI preview.");
            }

            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
            CreateCameraAndCanvas();
            SetBackground(background);
            SetResolution(width, height);
        }

        public Camera Camera => _camera;

        /// <summary>
        /// 预览内容所在 Scene 被切换后为 true；调用方应丢弃并重建渲染器。
        /// </summary>
        public bool SceneChanged => _sceneChanged;

        public Texture Texture => _texture;

        public GameObject ContentInstance => _contentInstance;

        public RectTransform Content => _content;

        public Canvas Canvas => _canvas;

        public int Width => _width;

        public int Height => _height;

        /// <summary>
        /// 世界单位到像素的缩放系数。
        /// </summary>
        public float PixelsPerUnit => _scaleFactor;

        /// <summary>
        /// Canvas 的逻辑尺寸（参考分辨率单位）。
        /// </summary>
        public float CanvasWidth => _width / _scaleFactor;

        public float CanvasHeight => _height / _scaleFactor;

        public UXPBackground Background => _background;

        public bool HasContent => _contentInstance != null;

        void CreateCameraAndCanvas()
        {
            _cameraObject = new GameObject("UXPPreviewCamera", typeof(Camera))
            {
                hideFlags = HideFlags.HideAndDontSave,
            };

            _camera = _cameraObject.GetComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.orthographic = true;
            _camera.nearClipPlane = 0.01f;
            _camera.farClipPlane = 5000f;
            _camera.allowHDR = false;
            _camera.allowMSAA = true;
            _camera.useOcclusionCulling = false;
            _camera.cullingMask = ~0;
            _camera.depth = -100f;
            _camera.transform.position = new Vector3(0f, 0f, -100f);
            _camera.transform.rotation = Quaternion.identity;

            _canvasObject = new GameObject("UXPPreviewCanvas", typeof(RectTransform), typeof(Canvas))
            {
                hideFlags = HideFlags.HideAndDontSave,
            };

            _canvas = _canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.worldCamera = _camera;
            _canvas.sortingOrder = 0;

            _canvasRect = _canvasObject.GetComponent<RectTransform>();
            _canvasRect.pivot = new Vector2(0.5f, 0.5f);
            _canvasRect.anchoredPosition = Vector2.zero;
            _canvasRect.localPosition = Vector3.zero;
            _canvasRect.localRotation = Quaternion.identity;
            _canvasRect.localScale = Vector3.one;

            var contentObject = new GameObject("Content", typeof(RectTransform))
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            contentObject.transform.SetParent(_canvasObject.transform, false);
            _content = contentObject.GetComponent<RectTransform>();
            _content.anchorMin = Vector2.zero;
            _content.anchorMax = Vector2.one;
            _content.offsetMin = Vector2.zero;
            _content.offsetMax = Vector2.zero;
            _content.pivot = new Vector2(0.5f, 0.5f);
            _content.localScale = Vector3.one;
        }

        public void SetResolution(int width, int height)
        {
            ThrowIfDisposed();

            width = Mathf.Clamp(width, 16, 4096);
            height = Mathf.Clamp(height, 16, 4096);
            if (_texture != null && _width == width && _height == height)
            {
                return;
            }

            _width = width;
            _height = height;
            ApplyCanvasSize();

            var texture = new RenderTexture(
                width,
                height,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default)
            {
                name = $"UXPPreview_{width}x{height}",
                hideFlags = HideFlags.HideAndDontSave,
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.Create();

            RenderTexture old = _texture;
            _texture = texture;
            if (_camera != null)
            {
                _camera.targetTexture = _texture;
            }

            if (old != null)
            {
                old.Release();
                UnityEngine.Object.DestroyImmediate(old);
            }
        }

        /// <summary>
        /// 模拟 CanvasScaler 的缩放；WorldSpace 画布不能直接挂 CanvasScaler，只能等价换算。
        /// </summary>
        public void SetCanvasScale(float scaleFactor)
        {
            ThrowIfDisposed();

            scaleFactor = Mathf.Clamp(scaleFactor, 0.01f, 100f);
            if (Mathf.Approximately(scaleFactor, _scaleFactor))
            {
                return;
            }

            _scaleFactor = scaleFactor;
            ApplyCanvasSize();
        }

        void ApplyCanvasSize()
        {
            if (_scaleFactor <= 0f)
            {
                _scaleFactor = 1f;
            }

            float logicalWidth = _width / _scaleFactor;
            float logicalHeight = _height / _scaleFactor;

            if (_canvasRect != null)
            {
                _canvasRect.sizeDelta = new Vector2(logicalWidth, logicalHeight);
            }

            if (_camera != null)
            {
                _camera.orthographicSize = logicalHeight / 2f;
                _camera.aspect = _width / (float)Mathf.Max(1, _height);
            }
        }

        public void SetBackground(UXPBackground background)
        {
            ThrowIfDisposed();

            _background = background;
            if (_camera == null)
            {
                return;
            }

            Color color = UXPUtility.GetBackgroundColor(background);
            if (UXPUtility.IsTransparent(background))
            {
                color = new Color(0f, 0f, 0f, 0f);
            }
            else
            {
                color.a = 1f;
            }

            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = color;
        }

        /// <summary>
        /// 接管一棵 UGUI 树；旧内容立即销毁，传入实例不能是 Prefab 资产。
        /// </summary>
        public void SetContent(GameObject instance)
        {
            ThrowIfDisposed();

            if (instance == null)
            {
                ClearContent();
                return;
            }

            if (!instance.scene.IsValid())
            {
                throw new ArgumentException(
                    "The preview content must be a scene instance, not a prefab asset. Use Object.Instantiate first.",
                    nameof(instance));
            }

            ClearContent();

            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene != _scene)
            {
                _scene = activeScene;
                _sceneChanged = true;
            }

            _contentInstance = instance;
            SetHideFlagsRecursive(instance, HideFlags.HideAndDontSave);
            SceneManager.MoveGameObjectToScene(instance, _scene);
            instance.transform.SetParent(_content, false);

            if (!instance.activeSelf)
            {
                instance.SetActive(true);
            }
        }

        static void SetHideFlagsRecursive(GameObject root, HideFlags flags)
        {
            foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
            {
                transform.gameObject.hideFlags = flags;
            }
        }

        public void ClearContent()
        {
            if (_contentInstance == null)
            {
                return;
            }

            UnityEngine.Object.DestroyImmediate(_contentInstance);
            _contentInstance = null;
        }

        /// <summary>
        /// 自底向上刷新布局（与生成后的 Prefab 共用同一套刷新逻辑）。
        /// </summary>
        public void RebuildLayout()
        {
            if (_content == null)
            {
                return;
            }

            UXPBuilder.ForceRebuildLayout(_content.gameObject);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            Canvas.ForceUpdateCanvases();
        }

        public void Render()
        {
            Render(true);
        }

        /// <summary>
        /// 渲染一帧；rebuildLayout=false 用于拖拽等布局不会变化的高频刷新。
        /// </summary>
        public void Render(bool rebuildLayout)
        {
            ThrowIfDisposed();

            if (_texture == null || _camera == null)
            {
                return;
            }

            if (rebuildLayout)
            {
                RebuildLayout();
            }

            _camera.targetTexture = _texture;
            _camera.Render();
        }

        /// <summary>
        /// 把当前画面读回 Texture2D；调用方负责 Destroy。
        /// </summary>
        public Texture2D Capture()
        {
            ThrowIfDisposed();
            Render();
            if (_texture == null)
            {
                return null;
            }

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _texture;
            var texture = new Texture2D(_width, _height, TextureFormat.RGBA32, false)
            {
                name = $"UXPPreviewCapture_{_width}x{_height}",
            };

            texture.ReadPixels(new Rect(0f, 0f, _width, _height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            return texture;
        }

        /// <summary>
        /// 把 RectTransform 投影为 GUI 矩形；points 为四个角点（支持旋转线框），guiRect 为包围盒。
        /// </summary>
        public bool TryProjectRect(
            RectTransform rectTransform,
            Rect displayRect,
            out Rect guiRect,
            out Vector2[] points)
        {
            points = null;
            if (!TryProjectRect(rectTransform, displayRect, out guiRect, out _, _cornerScratch))
            {
                return false;
            }

            // 需要角点时再算一次并填充（调用方要画旋转线框，不是热路径）。
            points = new Vector2[4];
            rectTransform.GetWorldCorners(_cornerScratch);
            for (int i = 0; i < 4; i++)
            {
                Vector3 viewport = _camera.WorldToViewportPoint(_cornerScratch[i]);
                points[i] = new Vector2(
                    displayRect.x + viewport.x * displayRect.width,
                    displayRect.y + (1f - viewport.y) * displayRect.height);
            }

            return true;
        }

        /// <summary>
        /// 只要包围盒、不要角点时的轻量重载（命中测试 / 线框热路径）。
        /// </summary>
        public bool TryProjectRectBounds(RectTransform rectTransform, Rect displayRect, out Rect guiRect)
        {
            return TryProjectRect(rectTransform, displayRect, out guiRect, out _, _cornerScratch);
        }

        /// <summary>
        /// 复用调用方的角点缓冲，避免每帧为每个节点分配数组。
        /// </summary>
        public bool TryProjectRect(
            RectTransform rectTransform,
            Rect displayRect,
            out Rect guiRect,
            out Vector2[] points,
            Vector3[] worldCorners)
        {
            guiRect = default;
            points = null;
            if (_camera == null || rectTransform == null || displayRect.width <= 0f || displayRect.height <= 0f)
            {
                return false;
            }

            if (worldCorners == null || worldCorners.Length < 4)
            {
                worldCorners = new Vector3[4];
            }

            rectTransform.GetWorldCorners(worldCorners);

            float minX = float.PositiveInfinity;
            float minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;

            for (int i = 0; i < 4; i++)
            {
                Vector3 viewport = _camera.WorldToViewportPoint(worldCorners[i]);
                if (viewport.z < 0f)
                {
                    return false;
                }

                var point = new Vector2(
                    displayRect.x + viewport.x * displayRect.width,
                    displayRect.y + (1f - viewport.y) * displayRect.height);
                minX = Mathf.Min(minX, point.x);
                minY = Mathf.Min(minY, point.y);
                maxX = Mathf.Max(maxX, point.x);
                maxY = Mathf.Max(maxY, point.y);
            }

            guiRect = Rect.MinMaxRect(minX, minY, maxX, maxY);
            return true;
        }

        readonly Vector3[] _cornerScratch = new Vector3[4];

        void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(UXPPreviewRenderer));
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;

            ClearContent();

            if (_camera != null)
            {
                _camera.targetTexture = null;
            }

            if (_texture != null)
            {
                _texture.Release();
                UnityEngine.Object.DestroyImmediate(_texture);
                _texture = null;
            }

            if (_cameraObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_cameraObject);
                _cameraObject = null;
            }

            if (_canvasObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_canvasObject);
                _canvasObject = null;
            }

            _camera = null;
            _canvas = null;
            _canvasRect = null;
            _content = null;
            _scene = default;
        }

        void OnActiveSceneChanged(Scene oldScene, Scene newScene)
        {
            if (newScene.IsValid() && newScene != _scene)
            {
                _sceneChanged = true;
            }
        }
    }
}
