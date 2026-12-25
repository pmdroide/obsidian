using System;
using System.Collections.Generic;
using System.Linq;
using Engine.Renderer.Helper;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Editor
{
    public sealed partial class EditorBridge
    {
        private UiPreviewRenderer _uiPreview;

        private UiPreviewRenderer UiPreview =>
            _uiPreview ??= _assets?.GraphicsDevice == null ? null : new UiPreviewRenderer(_assets.GraphicsDevice);

        private void OnUiPreview(Action<UiPreviewRenderer> action) => _pendingOps.Enqueue(() =>
        {
            try
            {
                if (UiPreview != null) action(UiPreview);
            }
            catch (Exception ex) { Log("UI preview threw: " + ex); }
        });

        public void SetUiPreviewVisible(bool visible) => OnUiPreview(p =>
        {
            p.Visible = visible;
            // The next time it is shown, the scene behind is taken again.
            if (!visible) p.SetSceneStill(null);
        });

        public void EnqueueUiPreviewDocument(string xml, string css, string folder, int revision) =>
            OnUiPreview(p => p.SetDocument(xml, css, folder, revision));

        public void SetUiPreviewOptions(UiPreviewOptions options)
        {
            UiPreviewOptions copy = options == null ? null
                : options with { Hidden = options.Hidden.ToArray(), States = options.States.ToArray() };
            OnUiPreview(p => p.SetOptions(copy));
        }

        public void RestartUiPreview() => OnUiPreview(p => p.Restart());
        public void ScrollUiPreview(Point pixel, float wheel) => OnUiPreview(p => p.Scroll(pixel, wheel));
        public void ScrollUiPreviewTo(int element) => OnUiPreview(p => p.ScrollTo(element));

        public void SetUiPreviewDrag(IReadOnlyList<UiPreviewDrag> drags)
        {
            var copy = drags?.ToArray();
            OnUiPreview(p => p.SetDrags(copy));
        }

        public bool TryGetUiPreviewFrame(ref int lastFrameId, byte[] buffer, out int width, out int height)
        {
            width = height = 0;
            return _uiPreview != null && _uiPreview.TryGetFrame(ref lastFrameId, buffer, out width, out height);
        }

        public UiPreviewLayout GetUiPreviewLayout() => _uiPreview?.Layout ?? UiPreviewLayout.Empty;

        public void EnqueueCaptureUiPreview(Action<byte[]> onCompleted) => _pendingOps.Enqueue(() =>
        {
            byte[] png = null;
            try { png = UiPreview?.CapturePng(); }
            catch (Exception ex) { Log("UI preview capture threw: " + ex); }
            onCompleted?.Invoke(png);
        });

        /// <summary>Game thread, before the frame is drawn.</summary>
        internal void RenderUiPreview() => _uiPreview?.Render();

        /// <summary>Game thread, once the scene is on the back buffer and before the game's UI covers it.</summary>
        internal void CaptureUiPreviewScene()
        {
            if (_uiPreview?.WantsSceneStill != true) return;
            try
            {
                GraphicsDevice device = _assets.GraphicsDevice;
                int width = device.PresentationParameters.BackBufferWidth, height = device.PresentationParameters.BackBufferHeight;
                var pixels = new Color[width * height];
                device.GetBackBufferData(pixels);
                var still = new Texture2D(device, width, height);
                still.SetData(pixels);
                _uiPreview.SetSceneStill(still);
            }
            catch (Exception ex) { Log("UI preview scene picture failed: " + ex.Message); }
        }
    }
}
