using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Engine.Editor;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Vista;

namespace Engine.Logic
{
    /// <summary>
    /// Vista UI layers opened by scripts (menus, HUDs). Layers draw over the scene, under the debug
    /// overlay, in the order they were opened. A script opens its layer in Start and closes it in
    /// Stop; anything left open is closed when Play stops or the scene changes, except layers opened by
    /// scripts on persistent gameobjects, which stay open while those carry on into the next scene.
    ///
    /// Documents are loose files: <c>Content/&lt;path&gt;.xml</c> + <c>.css</c>. In a dev checkout the
    /// source copies are read and watched, so saving the XML/CSS reloads the layer in place
    /// (<see cref="UIManager.Loaded"/> fires so the script can re-apply its state).
    /// </summary>
    public static class GameUI
    {
        private sealed class Layer
        {
            public UIManager UI;
            // The gameobject whose script opened it (null for the main camera or outside a script).
            public Entities.BasicEntity Owner;
            // Engine overlays (the loading screen) draw above every script layer and survive CloseAll.
            public bool Overlay;
            public string Xml, Css;
            public DateTime XmlTime, CssTime;
        }

        private static GraphicsDevice _device;
        private static UIFontRegistry _fonts;
        private static readonly List<Layer> Layers = new List<Layer>();
        private static double _watchTimer;
        private static UIRenderer _renderer;

        /// <summary>The UI pixel shaders (Content/Shaders/UI), loaded with the fonts.</summary>
        public static UIEffectRegistry Effects { get; } = new UIEffectRegistry();

        /// <summary>Fonts available to game UI ("display", "heading", "body", "caption", "default", "monospace").</summary>
        public static UIFontRegistry Fonts => _fonts;

        public static int Count => Layers.Count;

        internal static void Bind(GraphicsDevice device, UIFontRegistry fonts)
        {
            _renderer?.Dispose();
            _renderer = null;
            _device = device;
            _fonts = fonts;
            UIManager.Log = EditorBridge.Log;
        }

        /// <summary>
        /// Opens <c>Content/&lt;path&gt;.xml</c> with <c>Content/&lt;path&gt;.css</c> ("UI/MainMenu").
        /// <paramref name="referenceHeight"/> is the design height: the layer scales with the window
        /// (0 = one UI unit per pixel). Returns null (and logs) when the files can't be loaded.
        /// </summary>
        public static UIManager Open(string path, float referenceHeight = 1080f) => Open(path, referenceHeight, overlay: false);

        /// <summary>An engine layer (the loading screen): drawn over every script layer, left open by scene changes and Stop.</summary>
        internal static UIManager OpenOverlay(string path) => Open(path, 1080f, overlay: true);

        private static UIManager Open(string path, float referenceHeight, bool overlay)
        {
            if (_device == null)
            {
                EditorBridge.Log($"GameUI.Open('{path}'): no graphics device yet");
                return null;
            }
            var layer = new Layer
            {
                Owner = overlay ? null : Scripting.ScriptBehaviour.Running?.GameObject,
                Overlay = overlay,
                Xml = GameInfo.ResolveContentFile(path + ".xml"),
                Css = GameInfo.ResolveContentFile(path + ".css"),
            };
            var ui = new UIManager(_device, _fonts) { ReferenceHeight = referenceHeight };
            try
            {
                ui.Load(layer.Xml, layer.Css);
            }
            catch (Exception ex)
            {
                EditorBridge.Log($"GameUI.Open('{path}') failed: {ex.Message}");
                ui.Dispose();
                return null;
            }
            layer.UI = ui;
            layer.XmlTime = File.GetLastWriteTimeUtc(layer.Xml);
            layer.CssTime = File.GetLastWriteTimeUtc(layer.Css);
            Layers.Add(layer);
            return ui;
        }

        public static void Close(UIManager ui)
        {
            if (ui == null) return;
            int index = Layers.FindIndex(l => l.UI == ui);
            if (index >= 0) Layers.RemoveAt(index);
            ui.Dispose();
        }

        public static void CloseAll() => CloseAll(null);

        /// <summary>Closes every layer except those opened by scripts on <paramref name="keepOwnedBy"/> (carried gameobjects).</summary>
        internal static void CloseAll(IReadOnlyCollection<Entities.BasicEntity> keepOwnedBy)
        {
            for (int i = Layers.Count - 1; i >= 0; i--)
            {
                Layer layer = Layers[i];
                if (layer.Overlay) continue;
                if (layer.Owner != null && keepOwnedBy?.Contains(layer.Owner) == true) continue;
                layer.UI.Dispose();
                Layers.RemoveAt(i);
            }
        }

        /// <summary>Topmost layer element under a viewport position, or null (for "is the cursor over UI").</summary>
        public static UIElement ElementAt(Point viewportPosition)
        {
            for (int pass = 0; pass < 2; pass++)
                for (int i = Layers.Count - 1; i >= 0; i--)
                {
                    if (Layers[i].Overlay != (pass == 0)) continue;
                    UIElement hit = Layers[i].UI.ElementAt(viewportPosition);
                    if (hit != null && hit != Layers[i].UI.RootView) return hit;
                }
            return null;
        }

        internal static void Update(GameTime gameTime)
        {
            WatchFiles(gameTime);
            Layer[] layers = InDrawOrder().ToArray();

            // The mouse belongs to the topmost layer with something under it, otherwise to the topmost layer.
            bool usable = !DebugScreen.ConsoleOpen && !GameInput.IsMouseCaptureActive;
            Vector2 mouse = GameInput.MousePosition.ToVector2();
            Layer target = layers.LastOrDefault(l => l.UI.ElementAt(GameInput.MousePosition) is { } hit && hit != l.UI.RootView)
                           ?? layers.LastOrDefault();
            bool down = usable && Input.mouseState.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;
            foreach (var layer in layers)
                layer.UI.SetPointer(mouse, down && layer == target, GameInput.MouseScroll, usable && layer == target);

            // Keyboard and gamepad: only layers that mark elements with data-focus take part.
            Layer focus = usable ? layers.LastOrDefault(l => l.UI.Query("[data-focus]") != null) : null;
            if (focus != null) Navigate(focus.UI);

            foreach (var layer in layers) layer.UI.Update(gameTime);
        }

        private static void Navigate(UIManager ui)
        {
            if (GameInput.MenuUp) ui.MoveFocus(-Vector2.UnitY);
            else if (GameInput.MenuDown) ui.MoveFocus(Vector2.UnitY);
            else if (GameInput.MenuLeft) Sideways(ui, -1);
            else if (GameInput.MenuRight) Sideways(ui, 1);
            else if (GameInput.WasPressed(Microsoft.Xna.Framework.Input.Keys.Tab))
            {
                var before = ui.Focused;
                ui.MoveFocus(Vector2.UnitX);
                if (ui.Focused == before) ui.MoveFocus(Vector2.UnitY);
            }
            else if (GameInput.MenuConfirm) ui.ActivateFocused();
        }

        // Left and right change a focused slider instead of moving the focus.
        private static void Sideways(UIManager ui, int direction)
        {
            var slider = ui.Focused?.Component<Slider>();
            if (slider != null) slider.Value += direction * 0.08f;
            else ui.MoveFocus(new Vector2(direction, 0));
        }

        /// <summary>Script layers in the order they were opened, then the engine overlays on top.</summary>
        private static IEnumerable<Layer> InDrawOrder() => Layers.Where(l => !l.Overlay).Concat(Layers.Where(l => l.Overlay));

        /// <summary>Renders what the layers need as textures (blur, glass). Before the frame is drawn.</summary>
        internal static void Prepare()
        {
            if (Layers.Count == 0 || _device == null) return;
            var targets = _device.GetRenderTargets();
            _renderer ??= new UIRenderer(_device, Effects);
            _renderer.ReleaseLayers();
            foreach (var layer in InDrawOrder()) layer.UI.Prepare(_renderer);
            _device.SetRenderTargets(targets);
        }

        internal static void Draw()
        {
            if (Layers.Count == 0 || _device == null) return;
            _renderer ??= new UIRenderer(_device, Effects);
            foreach (var layer in InDrawOrder()) layer.UI.Draw(_renderer);
        }

        private static void WatchFiles(GameTime gameTime)
        {
            if (Layers.Count == 0) return;
            _watchTimer -= gameTime.ElapsedGameTime.TotalSeconds;
            if (_watchTimer > 0) return;
            _watchTimer = 0.5;

            foreach (var layer in Layers.ToArray())
            {
                DateTime xml, css;
                try
                {
                    xml = File.GetLastWriteTimeUtc(layer.Xml);
                    css = File.GetLastWriteTimeUtc(layer.Css);
                }
                catch { continue; }
                if (xml == layer.XmlTime && css == layer.CssTime) continue;
                layer.XmlTime = xml;
                layer.CssTime = css;
                try
                {
                    layer.UI.Load(layer.Xml, layer.Css);
                    EditorBridge.Log($"GameUI: reloaded '{Path.GetFileName(layer.Xml)}'");
                }
                catch (Exception ex)
                {
                    // Usually caught mid-save; the next change retries.
                    EditorBridge.Log($"GameUI: reload of '{Path.GetFileName(layer.Xml)}' failed: {ex.Message}");
                }
            }
        }
    }
}
